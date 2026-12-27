using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// "Already enlisted" start (DESIGN §3.4): the colony begins attached to the Defense Mobilization
    /// Command at <see cref="startingLevel"/>, and every starting colonist fit for service holds a rank. Skips the recruiter.
    /// Used by the Lost Squad scenario.
    /// </summary>
    public class ScenPart_DMCContacted : ScenPart
    {
        /// <summary>Rank given to every starting colonist. Null = the entry rank (private).</summary>
        public ROCA_RankDef startingRank;

        /// <summary>Cooperation level the colony starts at. Null = the lowest.</summary>
        public ROCA_CooperationLevelDef startingLevel;

        private ROCA_CooperationLevelDef Level => startingLevel ?? ROCA_CooperationLevelDef.Lowest;

        private ROCA_RankDef Rank => startingRank ?? ROCARankUtil.LowestRank;

        public override string Summary(Scenario scen)
        {
            return "ROCA_DMC_ScenPartSummary".Translate(Rank?.label ?? "-", Level?.level ?? 1);
        }

        public override void DoEditInterface(Listing_ScenEdit listing)
        {
            Rect rect = listing.GetScenPartRect(this, RowHeight * 2f);
            if (Widgets.ButtonText(rect.TopHalf(), Rank?.LabelCap ?? "-"))
            {
                FloatMenuUtility.MakeMenu(ROCARankUtil.RanksAscending, r => r.LabelCap, r => () => startingRank = r);
            }
            if (Widgets.ButtonText(rect.BottomHalf(), WorldComponent_DMC.LevelLabel(Level)))
            {
                FloatMenuUtility.MakeMenu(ROCA_CooperationLevelDef.Ordered, l => WorldComponent_DMC.LevelLabel(l), l => () => startingLevel = l);
            }
        }

        /// <summary>The whole squad serves, and nobody who is incapable of violence can.</summary>
        public override bool AllowPlayerStartingPawn(Pawn pawn, bool tryingToRedress, PawnGenerationRequest req) => !DMCComms.CannotFight(pawn);

        public override void PostGameStart()
        {
            base.PostGameStart();
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            if (c == null)
            {
                return;
            }
            c.StartContact(sendLetter: false, startLevel: Level);
            ROCA_RankDef rank = Rank;
            if (rank == null)
            {
                return;
            }
            foreach (Pawn p in PawnsFinder.AllMaps_FreeColonists)
            {
                if (p.RaceProps.Humanlike && !ROCARankUtil.IsSoldier(p) && !DMCComms.CannotFight(p) && (rank.track == ROCARankTrack.Officer || !DMCServiceAge.TooOld(p)))
                {
                    ROCARankUtil.SetRank(p, rank, null);
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref startingRank, "startingRank");
            Scribe_Defs.Look(ref startingLevel, "startingLevel");
        }

        public override int GetHashCode() => base.GetHashCode() ^ (startingRank?.shortHash ?? 0) ^ ((startingLevel?.shortHash ?? 0) << 16);
    }
}
