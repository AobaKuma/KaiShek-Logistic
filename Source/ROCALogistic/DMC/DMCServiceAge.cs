using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Service age (兵籍年齡): only colonists below the limit may enlist, and a soldier who reaches it without
    /// being an officer is discharged. Biological age counts. Limit 0 in ROCA_DMC_Settings turns the rule off.
    /// </summary>
    public static class DMCServiceAge
    {
        public static int Limit => ROCA_DMCSettingsDef.Settings.serviceAgeLimit;

        public static bool TooOld(Pawn p) => Limit > 0 && p.ageTracker.AgeBiologicalYears >= Limit;

        public static float YearsLeft(Pawn p) => Limit - p.ageTracker.AgeBiologicalYearsFloat;

        /// <summary>Whether the pawn has to become an officer in time.</summary>
        public static bool Bound(Hediff_ROCARank h) => Limit > 0 && h?.rank != null && h.rank.track != ROCARankTrack.Officer && !h.serviceAgeExempt;

        /// <summary>On a course, or in the middle of a ceremony: the outcome is awaited first.</summary>
        private static bool PromotionUnderWay(Pawn p) =>
            ROCAOfficerTrainingUtil.GetActiveTraining(p)?.State == QuestState.Ongoing
            || p.MapHeld?.GetComponent<MapComponent_ROCACeremony>()?.ForPawn(p)?.candidate == p;

        /// <summary>Discharges everyone past the limit and gives notice to those close to it.</summary>
        public static void Check()
        {
            if (Limit <= 0)
            {
                return;
            }
            List<Pawn> bound = ROCARankUtil.AllSoldiers().Where(p => Bound(ROCARankUtil.RankHediff(p))).ToList();
            List<Pawn> over = bound.Where(p => TooOld(p) && !PromotionUnderWay(p)).ToList();
            List<Pawn> soon = bound.Where(p => !TooOld(p) && !ROCARankUtil.RankHediff(p).serviceAgeWarned && YearsLeft(p) <= ROCA_DMCSettingsDef.Settings.serviceAgeWarnYears).ToList();
            if (over.Count > 0)
            {
                string names = Names(over, p => p.LabelShortCap + " (" + ROCARankUtil.RankHediff(p).Label + ")");
                foreach (Pawn p in over)
                {
                    ROCARankUtil.Discharge(p);
                }
                Find.LetterStack.ReceiveLetter("ROCA_DMC_AgeDischargeLabel".Translate(), "ROCA_DMC_AgeDischargeText".Translate(Limit, names),
                    LetterDefOf.NegativeEvent, new LookTargets(over));
            }
            if (soon.Count > 0)
            {
                foreach (Pawn p in soon)
                {
                    ROCARankUtil.RankHediff(p).serviceAgeWarned = true;
                }
                Find.LetterStack.ReceiveLetter("ROCA_DMC_AgeWarnLabel".Translate(), "ROCA_DMC_AgeWarnText".Translate(Limit,
                        Names(soon, p => "ROCA_DMC_AgeWarnRow".Translate(p.LabelShortCap, Mathf.Max(1, Mathf.CeilToInt(YearsLeft(p) * GenDate.DaysPerYear))))),
                    LetterDefOf.NeutralEvent, new LookTargets(soon));
            }
        }

        private static string Names(IEnumerable<Pawn> pawns, System.Func<Pawn, string> row) => string.Join("\n", pawns.Select(p => "  - " + row(p)));
    }
}
