using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace ROCALogistic
{
    /// <summary>What the DMC accepts as a donation at a cooperation level (used from phase D).</summary>
    public class ROCA_DonationStandard
    {
        public QualityCategory minQuality = QualityCategory.Awful;
        public TechLevel minTechLevel = TechLevel.Undefined;
        public float minHitPointsPct = 0f;
        public bool allowTainted = true;
    }

    /// <summary>
    /// One cooperation level (合作等級) with the Defense Mobilization Command. Higher levels unlock
    /// higher ranks and missions but raise the front's monthly attrition. Levels are requested by the
    /// player once enough merit is earned and cannot be undone. See DESIGN §5.
    /// </summary>
    public class ROCA_CooperationLevelDef : Def
    {
        public int level = 1;

        /// <summary>Total merit needed before this level can be requested.</summary>
        public int meritRequired = 0;

        /// <summary>The front must be at least this high when requesting this level (no upgrading while losing).</summary>
        public float minFrontToRequest = 0f;

        /// <summary>Someone in the colony must hold this rank or a higher one on the same track to request this level.</summary>
        public ROCA_RankDef requiredRankHeld;

        /// <summary>This intelligence must have been analyzed to request this level (DESIGN_ProgressionFlow.md §6.1).</summary>
        public ThingDef requiredIntel;

        /// <summary>Front loss per operational month while at this level (before difficulty scaling).</summary>
        public float monthlyDecay = 40f;

        /// <summary>Highest enlisted/NCO rank that may be promoted into. Null = none on this track.</summary>
        public ROCA_RankDef enlistedRankCap;

        /// <summary>Highest officer rank that may be promoted into. Null = no commissions yet.</summary>
        public ROCA_RankDef officerRankCap;

        public ROCA_DonationStandard donation = new ROCA_DonationStandard();

        /// <summary>Quality of equipment the DMC issues. Kept below donation.minQuality so issued gear cannot be donated back.</summary>
        public QualityCategory supplyQuality = QualityCategory.Poor;

        /// <summary>Multiplier on DMC reinforcement support points at this level.</summary>
        public float reinforcementPointsFactor = 1f;

        /// <summary>Highest mission tier offered (phase E).</summary>
        public int missionTier = 1;

        private static List<ROCA_CooperationLevelDef> ordered;

        public static List<ROCA_CooperationLevelDef> Ordered =>
            ordered ??= DefDatabase<ROCA_CooperationLevelDef>.AllDefsListForReading.OrderBy(d => d.level).ToList();

        public static ROCA_CooperationLevelDef Lowest => Ordered.FirstOrDefault();

        public ROCA_CooperationLevelDef Next => Ordered.FirstOrDefault(d => d.level > level);

        public ROCA_RankDef CapFor(ROCARankTrack track) => track == ROCARankTrack.Officer ? officerRankCap : enlistedRankCap;

        /// <summary>Whether this level lets a soldier be promoted into <paramref name="rank"/>.</summary>
        public bool Allows(ROCA_RankDef rank)
        {
            ROCA_RankDef cap = CapFor(rank.track);
            return cap != null && rank.rankOrder <= cap.rankOrder;
        }

        /// <summary>Lowest level that allows the rank; null if none does.</summary>
        public static ROCA_CooperationLevelDef LowestAllowing(ROCA_RankDef rank) => Ordered.FirstOrDefault(d => d.Allows(rank));

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors())
            {
                yield return e;
            }
            if (enlistedRankCap != null && enlistedRankCap.track != ROCARankTrack.Enlisted)
            {
                yield return "enlistedRankCap " + enlistedRankCap.defName + " is not an enlisted rank.";
            }
            if (officerRankCap != null && officerRankCap.track != ROCARankTrack.Officer)
            {
                yield return "officerRankCap " + officerRankCap.defName + " is not an officer rank.";
            }
            if (level > 1 && supplyQuality >= donation.minQuality)
            {
                yield return "supplyQuality " + supplyQuality + " meets the donation standard, so free supplies could be donated back.";
            }
            if (DefDatabase<ROCA_CooperationLevelDef>.AllDefsListForReading.Any(d => d != this && d.level == level))
            {
                yield return "another cooperation level uses level " + level + ".";
            }
        }
    }
}
