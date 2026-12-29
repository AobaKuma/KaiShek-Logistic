using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace ROCALogistic
{
    public abstract class SupportWorker
    {
        public ROCA_SupportDef def;

        /// <summary>Extra availability check beyond cooldown/radio (e.g. an allied faction must exist).</summary>
        public virtual AcceptanceReport CanUseNow(Pawn caller) => true;

        public virtual AcceptanceReport ValidTarget(Map map, IntVec3 cell)
        {
            if (!cell.InBounds(map))
            {
                return false;
            }
            if (cell.Fogged(map))
            {
                return "ROCA_Support_TargetFogged".Translate();
            }
            return true;
        }

        /// <summary>Shows what the support would do at the cell under the mouse.</summary>
        public virtual void DrawTarget(Map map, IntVec3 cell) => GenDraw.DrawRadiusRing(cell, def.targetingRadius);

        /// <summary>Where the soldiers of a support come from, or null while that faction does not help us.</summary>
        protected Faction SourceFaction()
        {
            if (def.factionDef == null)
            {
                return null;
            }
            return Find.FactionManager.AllFactions.FirstOrDefault(f =>
                f.def == def.factionDef && !f.defeated && !f.temporary && !f.HostileTo(Faction.OfPlayer));
        }

        protected AcceptanceReport SourceFactionHelps() =>
            SourceFaction() != null ? true : (AcceptanceReport)"ROCA_Support_NoFriendlyFaction".Translate(def.factionDef?.label ?? "?");

        /// <summary>Carry out the support. Return false if nothing happened (cooldown is not consumed).</summary>
        public abstract bool Execute(Pawn caller, IntVec3 cell);
    }

    /// <summary>Mortar / artillery / recoilless fire: N rounds scattered around the target after a flight delay.</summary>
    public class SupportWorker_Barrage : SupportWorker
    {
        public override AcceptanceReport ValidTarget(Map map, IntVec3 cell)
        {
            AcceptanceReport baseReport = base.ValidTarget(map, cell);
            if (!baseReport.Accepted)
            {
                return baseReport;
            }
            RoofDef roof = cell.GetRoof(map);
            if (roof != null && roof.isThickRoof)
            {
                return "ROCA_Support_TargetThickRoof".Translate();
            }
            return true;
        }

        public override bool Execute(Pawn caller, IntVec3 cell)
        {
            Map map = caller.Map;
            if (def.projectileDef == null)
            {
                return false;
            }
            int now = Find.TickManager.TicksGame;
            // One firing position per mission: rounds come in over the caller's head from the map edge.
            float bearing = SupportBarrageUtility.EntryBearing(cell, caller.Position);
            for (int i = 0; i < def.shells; i++)
            {
                IntVec3 impact = cell;
                if (def.scatterRadius > 0f)
                {
                    impact = cell + GenRadial.RadialPattern[Rand.Range(0, GenRadial.NumCellsInRadius(def.scatterRadius))];
                }
                if (!impact.InBounds(map))
                {
                    impact = cell;
                }
                int impactTick = now + def.initialDelayTicks + i * def.intervalTicks + Rand.Range(0, def.intervalTicks / 2 + 1);
                SupportBarrageUtility.ScheduleRound(def, map, caller, impact, impactTick, bearing + Rand.Range(-8f, 8f));
            }
            Messages.Message("ROCA_Support_RoundsIncoming".Translate(def.LabelCap, (def.initialDelayTicks / 60f).ToString("0")),
                new TargetInfo(cell, map), MessageTypeDefOf.NeutralEvent, historical: false);
            return true;
        }
    }

    /// <summary>Supply air drop: drop pods with fixed contents near the target.</summary>
    public class SupportWorker_SupplyDrop : SupportWorker
    {
        public override AcceptanceReport ValidTarget(Map map, IntVec3 cell)
        {
            AcceptanceReport baseReport = base.ValidTarget(map, cell);
            if (!baseReport.Accepted)
            {
                return baseReport;
            }
            if (!DropCellFinder.IsGoodDropSpot(cell, map, allowFogged: false, canRoofPunch: false))
            {
                return "ROCA_Support_TargetBadDrop".Translate();
            }
            return true;
        }

        public override bool Execute(Pawn caller, IntVec3 cell)
        {
            List<Thing> list = new List<Thing>();
            foreach (ThingDefCountClass tc in def.things)
            {
                if (tc?.thingDef == null)
                {
                    continue;
                }
                int remaining = tc.count;
                while (remaining > 0)
                {
                    Thing t = ThingMaker.MakeThing(tc.thingDef, tc.thingDef.MadeFromStuff ? GenStuff.DefaultStuffFor(tc.thingDef) : null);
                    t.stackCount = System.Math.Min(remaining, tc.thingDef.stackLimit);
                    remaining -= t.stackCount;
                    list.Add(t);
                }
            }
            if (list.Count == 0)
            {
                return false;
            }
            DropPodUtility.DropThingsNear(cell, caller.Map, list, canRoofPunch: false, forbid: false, allowFogged: false);
            Messages.Message("ROCA_Support_SupplyInbound".Translate(def.LabelCap), new TargetInfo(cell, caller.Map),
                MessageTypeDefOf.PositiveEvent, historical: false);
            return true;
        }
    }

    /// <summary>Reinforcements from the (non-hostile) garrison faction, dropped in to assist the colony.</summary>
    public class SupportWorker_Reinforcement : SupportWorker
    {
        public override AcceptanceReport CanUseNow(Pawn caller) => SourceFactionHelps();

        public override AcceptanceReport ValidTarget(Map map, IntVec3 cell)
        {
            AcceptanceReport baseReport = base.ValidTarget(map, cell);
            if (!baseReport.Accepted)
            {
                return baseReport;
            }
            if (!DropCellFinder.IsGoodDropSpot(cell, map, allowFogged: false, canRoofPunch: false))
            {
                return "ROCA_Support_TargetBadDrop".Translate();
            }
            return true;
        }

        public override bool Execute(Pawn caller, IntVec3 cell)
        {
            Faction faction = SourceFaction();
            if (faction == null)
            {
                return false;
            }
            IncidentParms parms = new IncidentParms
            {
                target = caller.Map,
                faction = faction,
                // DMC reinforcements grow with the cooperation level (DESIGN §14, decision 6).
                points = def.points * WorldComponent_DMC.ReinforcementFactor(def.factionDef),
                raidArrivalMode = PawnsArrivalModeDefOf.CenterDrop,
                raidStrategy = RaidStrategyDefOf.ImmediateAttackFriendly,
                spawnCenter = cell,
                forced = true,
            };
            return IncidentDefOf.RaidFriendly.Worker.TryExecute(parms);
        }
    }
}
