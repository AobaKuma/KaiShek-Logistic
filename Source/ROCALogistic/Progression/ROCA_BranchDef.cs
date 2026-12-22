using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>What a branch grants once its officer reaches <see cref="minRank"/> or higher.</summary>
    public class ROCA_BranchGrant
    {
        public ROCA_RankDef minRank;
        public List<AbilityDef> abilities = new List<AbilityDef>();
        public List<ROCA_SupportDef> supports = new List<ROCA_SupportDef>();
        public List<StatModifier> statOffsets = new List<StatModifier>();
        public List<StatModifier> statFactors = new List<StatModifier>();

        public bool Active(ROCA_RankDef rank) => minRank == null || (rank != null && rank.rankOrder >= minRank.rankOrder);
    }

    /// <summary>
    /// Officer branch (兵科/連隊類型), e.g. 步兵連 / 火力連 / 迫砲連. Chosen once, at commission.
    /// The company exists off-map: its strength reaches the colony as support calls and passive bonuses.
    /// </summary>
    public class ROCA_BranchDef : Def
    {
        public int order = 0;

        /// <summary>Extra skill requirements, applied to every officer rank of this branch.</summary>
        public List<ROCA_SkillReq> skillRequirements = new List<ROCA_SkillReq>();

        public List<ROCA_BranchGrant> grants = new List<ROCA_BranchGrant>();

        public string iconPath;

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
    }
}
