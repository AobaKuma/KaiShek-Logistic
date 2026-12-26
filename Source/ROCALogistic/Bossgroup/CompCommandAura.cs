using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace ROCALogistic
{
    public class CompProperties_ROCACommandAura : CompProperties
    {
        /// <summary>Must carry HediffComp_Disappears.</summary>
        public HediffDef hediff;
        public float radius = 14.9f;
        public int interval = 60;

        public CompProperties_ROCACommandAura()
        {
            compClass = typeof(CompROCACommandAura);
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string e in base.ConfigErrors(parentDef))
            {
                yield return e;
            }
            if (hediff?.HasComp(typeof(HediffComp_Disappears)) != true)
            {
                yield return "CompProperties_ROCACommandAura needs a hediff with HediffComp_Disappears";
            }
        }
    }

    /// <summary>
    /// Vanilla's CompCauseHediff_AoE does not look at factions. This one only links machines of the same side, and lets
    /// go of all of them the moment the vehicle is destroyed.
    /// </summary>
    public class CompROCACommandAura : ThingComp
    {
        private CompProperties_ROCACommandAura Props => (CompProperties_ROCACommandAura)props;

        public override void CompTick()
        {
            base.CompTick();
            if (!parent.IsHashIntervalTick(Props.interval) || !(parent is Pawn { Spawned: true, Dead: false, Downed: false } me))
            {
                return;
            }
            foreach (Pawn p in me.Map.mapPawns.SpawnedPawnsInFaction(me.Faction))
            {
                if (p != me && p.RaceProps.IsMechanoid && p.Position.InHorDistOf(me.Position, Props.radius))
                {
                    Hediff link = p.health.hediffSet.GetFirstHediffOfDef(Props.hediff) ?? p.health.AddHediff(Props.hediff);
                    HediffComp_Disappears timer = link.TryGetComp<HediffComp_Disappears>();
                    if (timer != null)
                    {
                        timer.ticksToDisappear = Props.interval + 5;
                    }
                }
            }
        }

        public override void Notify_Killed(Map prevMap, DamageInfo? dinfo = null)
        {
            base.Notify_Killed(prevMap, dinfo);
            if (prevMap == null || parent.Faction == null)
            {
                return;
            }
            // Those in reach of a second vehicle are linked again within a second.
            foreach (Pawn p in prevMap.mapPawns.SpawnedPawnsInFaction(parent.Faction).ToList())
            {
                if (p.health.hediffSet.GetFirstHediffOfDef(Props.hediff) is Hediff link)
                {
                    p.health.RemoveHediff(link);
                }
            }
        }

        public override void PostDrawExtraSelectionOverlays()
        {
            base.PostDrawExtraSelectionOverlays();
            GenDraw.DrawRadiusRing(parent.Position, Props.radius);
        }
    }
}
