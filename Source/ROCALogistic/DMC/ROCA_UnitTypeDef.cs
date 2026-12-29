using System.Collections.Generic;
using System.Linq;
using Fortified;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>One item a unit type is issued, from a cooperation level on.</summary>
    public class ROCA_SupplyItem
    {
        public ThingDef thingDef;
        public int minCooperationLevel = 1;
    }

    /// <summary>
    /// A group of interchangeable items sharing one quota: Clamp(Ceil(soldiers × perSoldier), minCount, maxCount).
    /// </summary>
    public class ROCA_SupplySlot
    {
        /// <summary>Names the slot through the keyed string ROCA_DMC_Slot_&lt;key&gt;.</summary>
        public string key;

        public float perSoldier = 0.5f;
        public int minCount = 2;
        public int maxCount = 12;

        /// <summary>Ammunition is asked for on its own form, with its own cooldown.</summary>
        public bool ammo = false;

        /// <summary>How many one press of + or - asks for; rounds are ordered by the magazine.</summary>
        public int step = 1;

        public List<ROCA_SupplyItem> items = new List<ROCA_SupplyItem>();

        public string Label => ("ROCA_DMC_Slot_" + key).Translate();

        /// <summary>Most items of this slot one request may hold, all its items together.</summary>
        public int Quota(int soldiers) => soldiers <= 0 ? 0 : Mathf.Clamp(Mathf.CeilToInt(soldiers * perSoldier), minCount, maxCount);

        public IEnumerable<ThingDef> ItemsAt(int cooperationLevel) =>
            items.Where(i => i.minCooperationLevel <= cooperationLevel).Select(i => i.thingDef);
    }

    /// <summary>A unit type as an off-map support unit of one size (虛編單位): its name and the support it gives.</summary>
    public class ROCA_UnitFormation
    {
        public ROCA_EchelonDef size;

        [MustTranslate]
        public string label;

        public List<ROCA_SupportDef> supports = new List<ROCA_SupportDef>();

        /// <summary>Texture path of its symbol from this size up, where it differs from the type's.</summary>
        public string symbol;
    }

    /// <summary>
    /// What kind of unit the colony is (部隊類型). One at a time for the whole colony; decides which
    /// equipment the DMC issues. Not to be confused with <see cref="ROCA_BranchDef"/>, which belongs to a
    /// single officer. See DESIGN_SupplyRequisition.md §3.
    /// </summary>
    public class ROCA_UnitTypeDef : Def
    {
        public int order = 0;

        /// <summary>Only ever a support unit: the colony itself cannot become one, so it needs no brigade tag and no equipment.</summary>
        public bool supportOnly = false;

        /// <summary>The type as it appears in the brigade's name.</summary>
        [MustTranslate]
        public string brigadeTag;

        /// <summary>Texture path of its NATO symbol, drawn by Source/Art/nato_symbols.py.</summary>
        public string symbol;

        /// <summary>The support units it can form, one entry per size. A type without any gives no off-map support.</summary>
        public List<ROCA_UnitFormation> formations = new List<ROCA_UnitFormation>();

        /// <summary>Echelon the force must have reached. Null = any.</summary>
        public ROCA_EchelonDef minEchelon;

        /// <summary>Extra cooperation level condition on top of the echelon's own.</summary>
        public int minCooperationLevel = 1;

        /// <summary>One officer must hold this rank or higher, and be of <see cref="requiredOfficerBranch"/> if set.</summary>
        public ROCA_RankDef requiredOfficerRank;

        public ROCA_BranchDef requiredOfficerBranch;

        /// <summary>Paint on issued apparel that can be painted. Null = as made.</summary>
        public FFF_FactionPaintDef uniformPaint;

        public List<ROCA_SupplySlot> supplySlots = new List<ROCA_SupplySlot>();

        private static List<ROCA_UnitTypeDef> ordered;

        public static List<ROCA_UnitTypeDef> Ordered =>
            ordered ??= DefDatabase<ROCA_UnitTypeDef>.AllDefsListForReading.OrderBy(d => d.order).ToList();

        /// <summary>What every colony starts as (infantry).</summary>
        public static ROCA_UnitTypeDef Default => Ordered.FirstOrDefault(u => !u.supportOnly);

        /// <summary>Whether any unit type can request this item, at any cooperation level.</summary>
        public static bool IssuesAnywhere(ThingDef def) =>
            Ordered.SelectMany(u => u.supplySlots).Concat(ROCA_DMCSettingsDef.Settings.ammoSlots).Any(s => s.items.Any(i => i.thingDef == def));

        public IEnumerable<ThingDef> ItemsAt(int cooperationLevel) =>
            supplySlots.SelectMany(s => s.ItemsAt(cooperationLevel)).Distinct();

        public ROCA_UnitFormation FormationFor(ROCA_EchelonDef size) => formations.FirstOrDefault(f => f.size == size);

        /// <summary>Its symbol as a unit of this size, or null.</summary>
        public Texture2D SymbolFor(ROCA_EchelonDef size)
        {
            string path = formations.Where(f => f.symbol != null && f.size.order <= size.order).OrderByDescending(f => f.size.order).FirstOrDefault()?.symbol ?? symbol;
            return path.NullOrEmpty() ? null : ContentFinder<Texture2D>.Get(path);
        }

        public bool CanBeCommandedBy(Pawn p) => requiredOfficerRank == null || HasRank(p, requiredOfficerRank, requiredOfficerBranch);

        /// <summary>Who must command it, in words.</summary>
        public string OfficerText => requiredOfficerRank == null ? "" : RankText(requiredOfficerRank, requiredOfficerBranch);

        /// <param name="main">As the colony's own unit, whose commander must suit the type; support units are led off the map.</param>
        public IEnumerable<DMCRequirement> Requirements(WorldComponent_DMC c, bool main = true)
        {
            if (minEchelon != null && minEchelon != ROCA_EchelonDef.Lowest)
            {
                yield return new DMCRequirement("ROCA_DMC_Req_Echelon".Translate(minEchelon.LabelCap), c.Echelon != null && c.Echelon.order >= minEchelon.order);
            }
            if (minCooperationLevel > 1)
            {
                yield return CooperationRequirement(c, minCooperationLevel);
            }
            if (main && requiredOfficerRank != null)
            {
                ROCA_EchelonDef post = c.MainEchelon;
                Pawn commander = c.Commander(post);
                yield return new DMCRequirement("ROCA_DMC_Req_Commander".Translate(post?.commanderTitle ?? "-", OfficerText), commander != null && CanBeCommandedBy(commander));
            }
        }

        public static DMCRequirement CooperationRequirement(WorldComponent_DMC c, int level) =>
            new DMCRequirement("ROCA_DMC_Req_Cooperation".Translate(level), c.level != null && c.level.level >= level);

        /// <summary>One and the same soldier must hold the rank and, if given, the branch.</summary>
        public static DMCRequirement RankRequirement(ROCA_RankDef rank, ROCA_BranchDef branch)
        {
            return new DMCRequirement(RankText(rank, branch), ROCARankUtil.AllSoldiers().Any(p => HasRank(p, rank, branch)));
        }

        private static string RankText(ROCA_RankDef rank, ROCA_BranchDef branch) => branch != null
            ? "ROCA_DMC_Req_OfficerBranch".Translate(rank.LabelCap, branch.LabelCap)
            : "ROCA_DMC_Req_Officer".Translate(rank.LabelCap);

        private static bool HasRank(Pawn p, ROCA_RankDef rank, ROCA_BranchDef branch) =>
            ROCARankUtil.GetRank(p) is ROCA_RankDef r && r.track == rank.track && r.rankOrder >= rank.rankOrder
            && (branch == null || ROCARankUtil.GetBranch(p) == branch);

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors())
            {
                yield return e;
            }
            if (DefDatabase<ROCA_UnitTypeDef>.AllDefsListForReading.Any(d => d != this && d.order == order))
            {
                yield return "another unit type uses order " + order + ".";
            }
            if (requiredOfficerBranch != null && requiredOfficerRank == null)
            {
                yield return "requiredOfficerBranch needs requiredOfficerRank.";
            }
            if (brigadeTag.NullOrEmpty() && !supportOnly)
            {
                yield return "brigadeTag is required.";
            }
            if (supportOnly && formations.NullOrEmpty())
            {
                yield return "supportOnly needs formations.";
            }
            if (formations.Any(f => f.size == null || f.label.NullOrEmpty() || f.supports.NullOrEmpty()))
            {
                yield return "every formation needs size, label and supports.";
            }
            if (supplySlots.SelectMany(s => s.items).GroupBy(i => i.thingDef).Any(g => g.Count() > 1))
            {
                yield return "an item is listed in more than one supply slot.";
            }
            foreach (ROCA_SupplySlot s in supplySlots)
            {
                if (s.key.NullOrEmpty())
                {
                    yield return "a supply slot has no key.";
                }
                if (s.items.NullOrEmpty() || s.items.Any(i => i.thingDef == null))
                {
                    yield return "supply slot " + s.key + " has no items or an item without thingDef.";
                }
                if (s.minCount > s.maxCount)
                {
                    yield return "supply slot " + s.key + " has minCount above maxCount.";
                }
            }
        }
    }
}
