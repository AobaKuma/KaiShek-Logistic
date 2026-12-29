using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Service age (服役年齡), after the ROC service acts: an age ceiling for enlisting, and for each rank the age at which
    /// its holder is discharged (<see cref="ROCA_RankDef.maxServiceAge"/>). Biological age counts.
    /// serviceLimits in ROCA_DMC_Settings turns the rule off.
    /// </summary>
    public static class DMCServiceAge
    {
        private static ROCA_DMCSettingsDef S => ROCA_DMCSettingsDef.Settings;

        public static bool Enabled => S.serviceLimits;

        public static bool TooOldToEnlist(Pawn p) => Enabled && p.ageTracker.AgeBiologicalYears > S.enlistAgeMax;

        /// <summary>Whether the pawn is past the age at which this rank must leave.</summary>
        public static bool TooOldFor(Pawn p, ROCA_RankDef rank) => Enabled && YearsLeft(p, rank) <= 0f;

        /// <summary>Whether this soldier will be discharged at an age.</summary>
        public static bool Bound(Hediff_ROCARank h) => Enabled && h?.rank != null && !h.serviceAgeExempt && h.rank.maxServiceAge > 0;

        /// <summary>Years left in this rank, the present one or one to be promoted to. Infinite without a limit.</summary>
        public static float YearsLeft(Pawn p, ROCA_RankDef rank) =>
            rank.maxServiceAge > 0 ? rank.maxServiceAge - p.ageTracker.AgeBiologicalYearsFloat : float.PositiveInfinity;

        /// <summary>Why the soldier would be past the limit of this rank by the time it is granted; null when not.</summary>
        public static string PromotionBlocker(Hediff_ROCARank h, ROCA_RankDef target)
        {
            if (!Enabled || h.serviceAgeExempt)
            {
                return null;
            }
            float course = (target.GetModExtension<ROCA_TrainingExtension>()?.trainingDaysRange.max ?? 0f) / GenDate.DaysPerYear;
            return YearsLeft(h.pawn, target) <= course ? "ROCA_Block_ServiceAge".Translate(target.maxServiceAge).ToString() : null;
        }

        /// <summary>On a course, or presiding over or promoted at a ceremony: the outcome is awaited first.</summary>
        private static bool Awaited(Pawn p)
        {
            if (ROCAOfficerTrainingUtil.GetActiveTraining(p)?.State == QuestState.Ongoing)
            {
                return true;
            }
            PromotionCeremony c = p.MapHeld?.GetComponent<MapComponent_ROCACeremony>()?.ForPawn(p);
            return c != null && (c.candidate == p || c.presider == p);
        }

        /// <summary>Discharges everyone past the limit and gives notice to those close to it.</summary>
        public static void Check()
        {
            if (!Enabled)
            {
                return;
            }
            List<Pawn> bound = ROCARankUtil.AllSoldiers().Where(p => Bound(ROCARankUtil.RankHediff(p))).ToList();
            List<Pawn> over = bound.Where(p => TooOldFor(p, ROCARankUtil.GetRank(p)) && !Awaited(p)).ToList();
            List<Pawn> soon = bound.Where(p =>
            {
                Hediff_ROCARank h = ROCARankUtil.RankHediff(p);
                return !h.serviceAgeWarned && !TooOldFor(p, h.rank) && YearsLeft(p, h.rank) <= S.serviceAgeWarnYears;
            }).ToList();
            if (over.Count > 0)
            {
                string rows = Rows(over, h => "ROCA_DMC_AgeDischargeRow".Translate(h.pawn.LabelShortCap, h.Label, h.rank.maxServiceAge));
                foreach (Pawn p in over)
                {
                    ROCARankUtil.Discharge(p);
                }
                Find.LetterStack.ReceiveLetter("ROCA_DMC_AgeDischargeLabel".Translate(), "ROCA_DMC_AgeDischargeText".Translate(rows),
                    LetterDefOf.NegativeEvent, new LookTargets(over));
            }
            if (soon.Count > 0)
            {
                string rows = Rows(soon, h => "ROCA_DMC_AgeWarnRow".Translate(h.pawn.LabelShortCap, h.Label, h.rank.maxServiceAge,
                    Mathf.Max(1, Mathf.CeilToInt(YearsLeft(h.pawn, h.rank) * GenDate.DaysPerYear))));
                foreach (Pawn p in soon)
                {
                    ROCARankUtil.RankHediff(p).serviceAgeWarned = true;
                }
                Find.LetterStack.ReceiveLetter("ROCA_DMC_AgeWarnLabel".Translate(), "ROCA_DMC_AgeWarnText".Translate(rows),
                    LetterDefOf.NeutralEvent, new LookTargets(soon));
            }
        }

        private static string Rows(IEnumerable<Pawn> pawns, System.Func<Hediff_ROCARank, string> row) =>
            string.Join("\n", pawns.Select(p => "  - " + row(ROCARankUtil.RankHediff(p))));
    }
}
