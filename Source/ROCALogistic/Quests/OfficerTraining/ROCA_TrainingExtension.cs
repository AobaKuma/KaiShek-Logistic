using System.Collections.Generic;
using RimWorld;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Put on a <see cref="ROCA_RankDef"/>: promotion into this rank is not granted on the spot but through the
    /// promotion training quest (ROCA_OfficerTraining). The garrison command flies the candidate to a course,
    /// and the rank is conferred on graduation. Ported from DMS TitleTrainingExtension.
    /// </summary>
    public class ROCA_TrainingExtension : DefModExtension
    {
        /// <summary>Course length in days (boarding to graduation).</summary>
        public IntRange trainingDaysRange = new IntRange(15, 20);

        /// <summary>XP granted to the course skill on graduation. Vanilla curve: level L to L+1 costs 1000 x (L+1).</summary>
        public float skillXp = 35000f;

        /// <summary>Chance to gain a minor passion in the course skill (minor to major at half this chance).</summary>
        public float passionUpgradeChance = 0.25f;

        /// <summary>Extra XP (1 + this) when there is no bad trait for the instructors to correct.</summary>
        public float noTraitBonusXpFactor = 0.5f;

        /// <summary>Courses this rank's training may run. One is drawn at quest generation.</summary>
        public List<ROCATrainingCourse> courses = new List<ROCATrainingCourse>();
    }

    /// <summary>One course: a skill it trains and the Keyed label of its name.</summary>
    public class ROCATrainingCourse
    {
        public SkillDef skill;

        [NoTranslate]
        public string labelKey;

        public float weight = 1f;

        /// <summary>If set, the course is only offered to officers of this branch.</summary>
        public ROCA_BranchDef branch;

        public string ResolvedLabel =>
            labelKey.NullOrEmpty() ? (skill?.LabelCap.ToString() ?? "?") : labelKey.Translate().ToString();
    }

    /// <summary>
    /// Bad-trait whitelist entry. Resolved lazily by defName instead of a TraitDef reference, so a typo or a trait
    /// from a missing DLC is simply skipped instead of raising load errors.
    /// </summary>
    public class ROCATraitEntry
    {
        [NoTranslate]
        public string trait;

        /// <summary>Specific degree; int.MinValue (unset) means any degree.</summary>
        public int degree = int.MinValue;

        private TraitDef resolved;
        private bool resolvedOnce;

        public TraitDef Def
        {
            get
            {
                if (!resolvedOnce)
                {
                    resolvedOnce = true;
                    resolved = trait.NullOrEmpty() ? null : DefDatabase<TraitDef>.GetNamedSilentFail(trait);
                }
                return resolved;
            }
        }

        public bool Matches(Trait t)
        {
            if (t?.def == null || Def == null || t.def != Def)
            {
                return false;
            }
            return degree == int.MinValue || t.Degree == degree;
        }

        public static bool AnyMatch(List<ROCATraitEntry> entries, Trait t)
        {
            if (entries == null)
            {
                return false;
            }
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] != null && entries[i].Matches(t))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
