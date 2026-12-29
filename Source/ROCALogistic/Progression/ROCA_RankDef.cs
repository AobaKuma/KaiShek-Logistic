using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>Enlisted (兵/士官) and officer (軍官/將官) careers are separate tracks.</summary>
    public enum ROCARankTrack
    {
        Enlisted,
        Officer,
    }

    /// <summary>A minimum skill level. Loaded from XML as &lt;li&gt;&lt;skill&gt;Shooting&lt;/skill&gt;&lt;minLevel&gt;6&lt;/minLevel&gt;&lt;/li&gt;.</summary>
    public class ROCA_SkillReq
    {
        public SkillDef skill;
        public int minLevel;

        public bool Satisfied(Pawn p)
        {
            SkillRecord rec = p?.skills?.GetSkill(skill);
            return rec != null && !rec.TotallyDisabled && rec.Level >= minLevel;
        }

        public int CurrentLevel(Pawn p)
        {
            SkillRecord rec = p?.skills?.GetSkill(skill);
            return (rec == null || rec.TotallyDisabled) ? 0 : rec.Level;
        }
    }

    /// <summary>
    /// One military rank (國軍官階). Ranks form a graph through <see cref="promoteFrom"/>, so the
    /// enlisted/NCO ladder and the officer ladder can be separate and joined by a commission step.
    /// The colony's soldier head count caps the highest rank anyone can reach.
    /// </summary>
    public class ROCA_RankDef : Def
    {
        /// <summary>Seniority. Higher = more senior. Used for sorting and billet counting.</summary>
        public int rankOrder = 0;

        public ROCARankTrack track = ROCARankTrack.Enlisted;

        public string labelShort;

        /// <summary>Ranks a soldier can be promoted from into this rank. Empty = entry rank (enlistment).</summary>
        public List<ROCA_RankDef> promoteFrom = new List<ROCA_RankDef>();

        /// <summary>Colony must field at least this many soldiers before anyone can hold this rank.</summary>
        public int requiredColonySoldiers = 0;

        /// <summary>Time in the previous rank (停年), in in-game years (60 days).</summary>
        public float minYearsInPreviousRank = 0f;

        /// <summary>Biological age at which a holder of this rank is discharged. 0 = no limit.</summary>
        public int maxServiceAge = 0;

        public List<ROCA_SkillReq> skillRequirements = new List<ROCA_SkillReq>();

        /// <summary>
        /// Billet quota (編制員額). If &gt; 0, at most max(soldiers / billetSoldiersPer, holders of higher ranks + billetMin)
        /// soldiers of this track may hold this rank or higher. 0 = unlimited.
        /// </summary>
        public int billetSoldiersPer = 0;
        /// <summary>Billets always kept for this rank itself. Two, so a holder who cannot advance does not block the ladder.</summary>
        public int billetMin = 2;
        /// <summary>Cap on the head count part of the billet; -1 = none. billetMin still applies.</summary>
        public int billetMax = -1;

        /// <summary>Entering this rank requires choosing an officer branch (only when the soldier has none yet).</summary>
        public bool requiresBranch = false;

        /// <summary>Abilities kept for the rest of the career once this rank has been held.</summary>
        public List<AbilityDef> abilities = new List<AbilityDef>();

        /// <summary>Support calls kept for the rest of the career once this rank has been held.</summary>
        public List<ROCA_SupportDef> supports = new List<ROCA_SupportDef>();

        /// <summary>Passive stat changes while currently holding this rank (not cumulative).</summary>
        public List<StatModifier> statOffsets = new List<StatModifier>();
        public List<StatModifier> statFactors = new List<StatModifier>();

        public string iconPath;

        /// <summary>Rank insignia (軍銜章) shown in the service record tab.</summary>
        public ROCA_Insignia insignia;

        [Unsaved]
        private Texture2D iconInt;

        public Texture2D Icon
        {
            get
            {
                if (iconInt == null && !iconPath.NullOrEmpty())
                {
                    iconInt = ContentFinder<Texture2D>.Get(iconPath, reportFailure: false);
                }
                return iconInt;
            }
        }

        public string LabelShortCap => labelShort.NullOrEmpty() ? LabelCap.ToString() : labelShort.CapitalizeFirst();

        public bool IsEntryRank => promoteFrom.NullOrEmpty();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors())
            {
                yield return e;
            }
            if (promoteFrom != null)
            {
                foreach (ROCA_RankDef r in promoteFrom)
                {
                    if (r != null && r.rankOrder >= rankOrder)
                    {
                        yield return "promoteFrom " + r.defName + " has rankOrder >= this rank's.";
                    }
                }
            }
        }
    }
}
