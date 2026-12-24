using System.Collections.Generic;
using System.Linq;
using Verse;

namespace ROCALogistic
{
    /// <summary>One condition for a promotion or reorganisation, with whether the colony meets it now.</summary>
    public struct DMCRequirement
    {
        public string text;
        public bool met;

        public DMCRequirement(string text, bool met)
        {
            this.text = text;
            this.met = met;
        }

        /// <summary>Accepted when all are met; otherwise the first unmet condition is the reason.</summary>
        public static AcceptanceReport Report(IEnumerable<DMCRequirement> requirements)
        {
            foreach (DMCRequirement r in requirements)
            {
                if (!r.met)
                {
                    return r.text;
                }
            }
            return true;
        }
    }

    /// <summary>
    /// Echelon of the player's force (編制層級: 排/連/營/旅). Colony-wide, promoted one step at a time and
    /// never lost. It decides which <see cref="ROCA_UnitTypeDef"/> the colony may become, which command posts
    /// exist, and which support units (three beside the colony's own at every size below) can be formed.
    /// See DESIGN_SupplyRequisition.md §3.2.
    /// </summary>
    public class ROCA_EchelonDef : Def
    {
        public int order = 0;
        public int minCooperationLevel = 1;

        /// <summary>Texture path of the size mark above a unit's symbol.</summary>
        public string sizeMark;

        public int minSoldiers = 0;

        /// <summary>Someone in the colony must hold this rank or higher on the same track. Null = no such condition.</summary>
        public ROCA_RankDef minRankHeld;

        /// <summary>What one unit of this size is called, e.g. "platoon", and its commander.</summary>
        [MustTranslate]
        public string unitNoun;

        [MustTranslate]
        public string commanderTitle;

        /// <summary>Its commander must hold this rank or a more senior one on either track, and have these skills when appointed.</summary>
        public ROCA_RankDef commanderRank;
        public List<ROCA_SkillReq> commanderSkills = new List<ROCA_SkillReq>();

        /// <summary>The colony's own unit of this size has a type of its own (platoon, then company); larger ones follow it.</summary>
        public bool choosesType = false;

        /// <summary>Paperwork for reorganising a unit of this size: forms, and their total work in ticks at 100% research speed.</summary>
        public int reorganizeDocuments = 2;
        public float reorganizeWork = 30000f;

        /// <summary>"2nd platoon"</summary>
        public string NodeLabel(int index) => "ROCA_DMC_NodeLabel".Translate(index, unitNoun);

        private static List<ROCA_EchelonDef> ordered;

        public static List<ROCA_EchelonDef> Ordered =>
            ordered ??= DefDatabase<ROCA_EchelonDef>.AllDefsListForReading.OrderBy(d => d.order).ToList();

        public static ROCA_EchelonDef Lowest => Ordered.FirstOrDefault();

        public ROCA_EchelonDef Next => Ordered.FirstOrDefault(d => d.order > order);

        public IEnumerable<DMCRequirement> Requirements(WorldComponent_DMC c)
        {
            if (minCooperationLevel > 1)
            {
                yield return ROCA_UnitTypeDef.CooperationRequirement(c, minCooperationLevel);
            }
            if (minSoldiers > 0)
            {
                int soldiers = ROCARankUtil.ColonySoldierCount();
                yield return new DMCRequirement("ROCA_DMC_Req_Soldiers".Translate(minSoldiers, soldiers), soldiers >= minSoldiers);
            }
            if (minRankHeld != null)
            {
                yield return ROCA_UnitTypeDef.RankRequirement(minRankHeld, null);
            }
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors())
            {
                yield return e;
            }
            if (unitNoun.NullOrEmpty() || commanderTitle.NullOrEmpty())
            {
                yield return "unitNoun and commanderTitle are required.";
            }
            if (DefDatabase<ROCA_EchelonDef>.AllDefsListForReading.Any(d => d != this && d.order == order))
            {
                yield return "another echelon uses order " + order + ".";
            }
        }
    }
}
