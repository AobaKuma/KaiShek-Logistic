using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>Days of credit for the soldier who destroys one enemy of this kind.</summary>
    public class ROCA_KillCredit
    {
        public PawnKindDef kind;
        public float days;
    }

    /// <summary>
    /// Time in rank (停年) and what counts toward it besides waiting: missions, first victories over the boss groups,
    /// notable kills and time away on a course or on loan (DESIGN_ProgressionFlow.md §6.2).
    /// The standard itself never changes, and credit covers at most part of it.
    /// </summary>
    public static class ROCATimeInRank
    {
        private static ROCA_DMCSettingsDef S => ROCA_DMCSettingsDef.Settings;

        /// <summary>Days a soldier must hold the previous rank before this one.</summary>
        public static float StandardDays(ROCA_RankDef target) => target.minYearsInPreviousRank * GenDate.DaysPerYear;

        // Only -1 means "not set": a rank held since before the game began has a negative tick.
        public static float ServedDays(Hediff_ROCARank h) =>
            h.tickRankAchieved == -1 ? 0f : (Find.TickManager.TicksGame - h.tickRankAchieved) / (float)GenDate.TicksPerDay;

        private static float CreditCap(float standard) => standard * S.creditCapFraction;

        /// <summary>The credit that counts toward this rank.</summary>
        public static float CreditDays(Hediff_ROCARank h, ROCA_RankDef target) => Mathf.Min(h.creditTicks / (float)GenDate.TicksPerDay, CreditCap(StandardDays(target)));

        /// <summary>
        /// Days still missing. For a rank that needs a course: until the soldier may leave for it, since the shortest course
        /// counts double (away and credited) and the rank is only granted on graduation.
        /// </summary>
        public static float DaysMissing(Hediff_ROCARank h, ROCA_RankDef target)
        {
            float standard = StandardDays(target);
            if (standard <= 0f)
            {
                return 0f;
            }
            float course = target.GetModExtension<ROCA_TrainingExtension>()?.trainingDaysRange.min ?? 0f;
            float credit = Mathf.Min(h.creditTicks / (float)GenDate.TicksPerDay + course, CreditCap(standard));
            return Mathf.Max(0f, standard - ServedDays(h) - course - credit);
        }

        public static IEnumerable<ROCA_RankDef> NextRanks(ROCA_RankDef rank) =>
            ROCARankUtil.RanksAscending.Where(r => r.promoteFrom != null && r.promoteFrom.Contains(rank) && StandardDays(r) > 0f);

        /// <summary>Whole days, rounded down so an unmet requirement never reads as met.</summary>
        private static string Days(float days) => Mathf.FloorToInt(days + 0.001f).ToString();

        /// <summary>"served 32 + 12 credited / 60 days"; all standards when the next ranks differ.</summary>
        public static string Text(Hediff_ROCARank h, ROCA_RankDef target = null)
        {
            List<ROCA_RankDef> targets = target != null ? new List<ROCA_RankDef> { target } : NextRanks(h.rank).ToList();
            string text = "ROCA_TimeInRank_Served".Translate(Days(ServedDays(h)));
            if (targets.Count == 0)
            {
                return text;
            }
            float credit = targets.Max(t => CreditDays(h, t));
            if (credit >= 1f)
            {
                text += "ROCA_TimeInRank_Credit".Translate(Days(credit));
            }
            return text + "ROCA_TimeInRank_Standard".Translate(string.Join("/", targets.Select(StandardDays).Distinct().OrderBy(d => d).Select(d => d.ToString("0"))));
        }

        /// <summary>Why time in rank does not allow this promotion yet; null when it does.</summary>
        public static string Blocker(Hediff_ROCARank h, ROCA_RankDef target)
        {
            float missing = DaysMissing(h, target);
            if (missing <= 0f)
            {
                return null;
            }
            string left = Mathf.CeilToInt(missing).ToString();
            return (ROCAOfficerTrainingUtil.RequiresTraining(target) ? "ROCA_Block_TimeInRankCourse" : "ROCA_Block_TimeInRank").Translate(Text(h, target), left);
        }

        /// <summary>
        /// Credits everyone it still helps; returns them. Nothing after the command has collapsed: nobody is left to promote anyone.
        /// </summary>
        public static List<Pawn> Give(IEnumerable<Pawn> pawns, float days, string reason, bool message = true)
        {
            List<Pawn> given = new List<Pawn>();
            if (days <= 0f || WorldComponent_DMC.Get?.Active != true)
            {
                return given;
            }
            foreach (Pawn p in pawns.Distinct())
            {
                if (p == null || p.Dead || p.Discarded || p.IsSlave || !ROCARankUtil.IsColonySoldier(p))
                {
                    continue;
                }
                Hediff_ROCARank h = ROCARankUtil.RankHediff(p);
                if (!NextRanks(h.rank).Any(t => CreditDays(h, t) < CreditCap(StandardDays(t)) - 0.001f))
                {
                    continue; // highest rank, or nothing more can count
                }
                h.creditTicks += Mathf.RoundToInt(days * GenDate.TicksPerDay);
                given.Add(p);
            }
            if (message && given.Count > 0)
            {
                Messages.Message("ROCA_Credit_Message".Translate(reason, given.Select(p => p.LabelShort).ToCommaList(true), days.ToString("0.#")), given, MessageTypeDefOf.PositiveEvent);
            }
            return given;
        }

        public static float MissionDays(int tier) =>
            S.creditMissionDays.NullOrEmpty() ? 0f : S.creditMissionDays[Mathf.Clamp(tier, 1, S.creditMissionDays.Count) - 1];
    }

    /// <summary>Credit for the soldier who lands the last hit on a notable enemy.</summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    public static class Patch_Pawn_Kill_ROCACredit
    {
        public static void Postfix(Pawn __instance, DamageInfo? dinfo)
        {
            if (!(dinfo?.Instigator is Pawn soldier) || !__instance.Dead || soldier.Faction != Faction.OfPlayerSilentFail
                || __instance.Faction?.HostileTo(Faction.OfPlayer) != true)
            {
                return;
            }
            ROCA_KillCredit credit = ROCA_DMCSettingsDef.Settings.creditKills.FirstOrDefault(k => k.kind == __instance.kindDef);
            if (credit != null)
            {
                ROCATimeInRank.Give(new[] { soldier }, credit.days, "ROCA_Boss_LogReason".Translate(__instance.kindDef.label));
            }
        }
    }
}
