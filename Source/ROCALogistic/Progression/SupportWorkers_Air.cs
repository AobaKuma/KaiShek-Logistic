using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace ROCALogistic
{
    /// <summary>A support that comes with the liaison transport, which lands on the chosen cell in any direction that fits.</summary>
    public abstract class SupportWorker_Transport : SupportWorker
    {
        private static readonly Rot4[] Facings = { Rot4.East, Rot4.North, Rot4.West, Rot4.South };

        private static AcceptanceReport CanLand(Map map, IntVec3 cell, Rot4 facing) =>
            RoyalTitlePermitWorker_CallShuttle.ShuttleCanLandHere(cell, map, ROCATransports.Def.shipThing, facing);

        /// <summary>The first direction it can stand in at the cell; east if there is none.</summary>
        public static Rot4 FacingAt(Map map, IntVec3 cell) => Facings.FirstOrFallback(f => CanLand(map, cell, f).Accepted, Facings[0]);

        public override AcceptanceReport ValidTarget(Map map, IntVec3 cell)
        {
            AcceptanceReport baseReport = base.ValidTarget(map, cell);
            return baseReport.Accepted ? CanLand(map, cell, FacingAt(map, cell)) : baseReport;
        }

        public override void DrawTarget(Map map, IntVec3 cell) =>
            RoyalTitlePermitWorker_CallShuttle.DrawShuttleGhost(cell, map, ROCATransports.Def.shipThing, FacingAt(map, cell));
    }

    /// <summary>A transport sets down a fixed squad (<see cref="ROCA_SupportDef.pawns"/>) that fights beside the colony, then leaves.</summary>
    public class SupportWorker_AirAssault : SupportWorker_Transport
    {
        public override AcceptanceReport CanUseNow(Pawn caller) => SourceFactionHelps();

        public override bool Execute(Pawn caller, IntVec3 cell)
        {
            Faction faction = SourceFaction();
            if (faction == null)
            {
                return false;
            }
            Map map = caller.Map;
            List<Pawn> squad = new List<Pawn>();
            foreach (PawnKindDefCount p in def.pawns)
            {
                for (int i = 0; i < p.count; i++)
                {
                    squad.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(p.kindDef, faction, PawnGenerationContext.NonPlayer, map.Tile,
                        forceGenerateNewPawn: true, mustBeCapableOfViolence: true)));
                }
            }
            TargetInfo spot = ROCATransports.Deliver(map, squad, cell, FacingAt(map, cell));
            // Given now, so each of them fights from the moment they step off. They leave on foot like any friendly reinforcements.
            LordMaker.MakeNewLord(faction, new LordJob_AssistColony(faction, cell), map, squad);
            Messages.Message("ROCA_Support_SupplyInbound".Translate(def.LabelCap), spot, MessageTypeDefOf.PositiveEvent, historical: false);
            return true;
        }
    }

    /// <summary>A transport on standby for one flight; see <see cref="ROCATransports.StandBy"/>.</summary>
    public class SupportWorker_Airlift : SupportWorker_Transport
    {
        public override bool Execute(Pawn caller, IntVec3 cell)
        {
            Map map = caller.Map;
            ROCATransports.StandBy(map, cell, FacingAt(map, cell));
            Messages.Message("ROCA_Support_SupplyInbound".Translate(def.LabelCap), new TargetInfo(cell, map), MessageTypeDefOf.PositiveEvent, historical: false);
            return true;
        }
    }
}
