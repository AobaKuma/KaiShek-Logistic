using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Service record of an enlisted colonist: current rank, officer branch, career history,
    /// time in rank and support-call cooldowns. Its stat effects are built from rank + branch.
    /// Permanent until discharged. Never listed on the health tab: the player reads it on <see cref="ITab_ROCAService"/>.
    /// </summary>
    public class Hediff_ROCARank : HediffWithComps
    {
        public ROCA_RankDef rank;
        public ROCA_BranchDef branch;
        public int tickRankAchieved = -1;

        /// <summary>Credited toward the time in rank besides the time served (<see cref="ROCATimeInRank"/>). Lost on promotion.</summary>
        public int creditTicks;

        /// <summary>The in-service course was already attended in this rank.</summary>
        public bool refresherTaken;

        public List<ROCA_RankDef> history = new List<ROCA_RankDef>();
        private Dictionary<ROCA_SupportDef, int> supportLastUsed = new Dictionary<ROCA_SupportDef, int>();

        /// <summary>Notice of the service age limit was given. / Was already past it when the limits by rank were introduced to this save.</summary>
        public bool serviceAgeWarned;
        public bool serviceAgeExempt;
        private bool serviceLimitKnown = true;

        private HediffStage cachedStage;

        // scribe work lists
        private List<ROCA_SupportDef> tmpSupportKeys;
        private List<int> tmpSupportValues;

        public override string Label
        {
            get
            {
                if (rank == null)
                {
                    return base.Label;
                }
                return branch != null
                    ? "ROCA_RankLabelWithBranch".Translate(rank.LabelCap, branch.label).ToString()
                    : rank.LabelCap.ToString();
            }
        }

        public override bool ShouldRemove => false;

        public override bool Visible => false;

        /// <summary>Time in rank (停年): served, credited, and what the next rank asks for.</summary>
        public string TimeInRankText => "ROCA_Tip_TimeInRank".Translate(ROCATimeInRank.Text(this));

        public override HediffStage CurStage
        {
            get
            {
                if (cachedStage == null)
                {
                    cachedStage = BuildStage();
                }
                return cachedStage;
            }
        }

        public void Notify_RankChanged()
        {
            cachedStage = null;
            nextSupportCheck = 0f;
            pawn?.health?.Notify_HediffChanged(this);
        }

        private HediffStage BuildStage()
        {
            HediffStage s = new HediffStage
            {
                becomeVisible = true,
                statOffsets = new List<StatModifier>(),
                statFactors = new List<StatModifier>(),
            };
            if (rank != null)
            {
                s.statOffsets.AddRange(rank.statOffsets);
                s.statFactors.AddRange(rank.statFactors);
            }
            if (branch != null)
            {
                foreach (ROCA_BranchGrant g in branch.grants)
                {
                    if (g.Active(rank))
                    {
                        s.statOffsets.AddRange(g.statOffsets);
                        s.statFactors.AddRange(g.statFactors);
                    }
                }
            }
            return s;
        }

        // ---- support cooldowns ----

        public int CooldownTicksLeft(ROCA_SupportDef s)
        {
            if (!supportLastUsed.TryGetValue(s, out int last))
            {
                return 0;
            }
            // The front situation stretches or shortens every cooldown, including ones already running.
            int cooldown = (int)(s.CooldownTicks * WorldComponent_DMC.SupportCooldownFactor);
            return System.Math.Max(0, last + cooldown - Find.TickManager.TicksGame);
        }

        public void Notify_SupportUsed(ROCA_SupportDef s)
        {
            supportLastUsed[s] = Find.TickManager.TicksGame;
            nextSupportCheck = 0f;
        }

        public void ResetCooldowns()
        {
            supportLastUsed.Clear();
            nextSupportCheck = 0f;
        }

        // The check looks for a radio on nearby allies and in every colony building, and gizmos are rebuilt every frame.
        // Real time, not ticks: it must also refresh while paused.
        private const float SupportCheckSeconds = 0.5f;

        private float nextSupportCheck;
        private bool anySupportReady;

        /// <summary>Whether any of the pawn's supports can be called, up to half a second old. For display only.</summary>
        public bool AnySupportReady(List<(DMCSupportUnit unit, ROCA_SupportDef support)> supports)
        {
            if (Time.realtimeSinceStartup >= nextSupportCheck)
            {
                nextSupportCheck = Time.realtimeSinceStartup + SupportCheckSeconds;
                anySupportReady = supports.Any(s => ROCARankUtil.CanCallSupport(pawn, s.support, s.unit).Accepted);
            }
            return anySupportReady;
        }

        public override string TipStringExtra
        {
            get
            {
                StringBuilder sb = new StringBuilder();
                if (rank != null)
                {
                    sb.AppendLine(TimeInRankText);
                }
                string baseTip = base.TipStringExtra;
                if (!baseTip.NullOrEmpty())
                {
                    sb.Append(baseTip);
                }
                return sb.ToString().TrimEndNewlines();
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref rank, "rocaRank");
            Scribe_Defs.Look(ref branch, "rocaBranch");
            Scribe_Values.Look(ref serviceAgeWarned, "rocaServiceAgeWarned");
            Scribe_Values.Look(ref serviceAgeExempt, "rocaServiceAgeExempt");
            Scribe_Values.Look(ref serviceLimitKnown, "rocaServiceLimitKnown");
            Scribe_Values.Look(ref tickRankAchieved, "rocaTickRankAchieved", -1);
            Scribe_Values.Look(ref creditTicks, "rocaCreditTicks");
            Scribe_Values.Look(ref refresherTaken, "rocaRefresherTaken");
            Scribe_Collections.Look(ref history, "rocaRankHistory", LookMode.Def);
            Scribe_Collections.Look(ref supportLastUsed, "rocaSupportLastUsed", LookMode.Def, LookMode.Value,
                ref tmpSupportKeys, ref tmpSupportValues);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                history ??= new List<ROCA_RankDef>();
                history.RemoveAll(r => r == null);
                supportLastUsed ??= new Dictionary<ROCA_SupportDef, int>();
                supportLastUsed.RemoveAll(kv => kv.Key == null);
                ROCARankUtil.FixupLoaded(this);
                // Which rank grants which ability can change between versions; the pawn is only complete after loading.
                LongEventHandler.ExecuteWhenFinished(() =>
                {
                    if (pawn != null && !pawn.Destroyed)
                    {
                        if (!serviceLimitKnown)
                        {
                            serviceLimitKnown = true;
                            serviceAgeWarned = false;
                            serviceAgeExempt = rank != null && DMCServiceAge.TooOldFor(pawn, rank);
                        }
                        ROCARankUtil.SyncAbilities(pawn);
                    }
                });
                cachedStage = null;
            }
        }
    }
}
