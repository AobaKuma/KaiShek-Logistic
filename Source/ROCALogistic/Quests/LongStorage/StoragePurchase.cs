using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    // ====================================================================== 戰功認購 (DESIGN_LogisticsQuest.md)
    //
    // When the storage period of an order ends, its owner may ask whether the player wants to keep the cargo for merit
    // instead of handing it over. The crates then stay where they are; what is in them shows only when they are opened.

    public class ROCACargoItem
    {
        public ThingDef thingDef;
        public float weight = 1f;

        /// <summary>&lt;Steel&gt;3&lt;/Steel&gt; = Steel at weight 3.</summary>
        public void LoadDataFromXmlCustom(System.Xml.XmlNode node)
        {
            DirectXmlCrossRefLoader.RegisterObjectWantsCrossRef(this, nameof(thingDef), node.Name);
            weight = ParseHelper.FromString<float>(node.InnerText);
        }
    }

    /// <summary>What may be in the crates of one kind of storage cargo, and what they cost.</summary>
    public class ROCA_CargoContentsDef : Def
    {
        /// <summary>The cargoKind of <see cref="CompProperties_ROCAStoredCargo"/> this is for.</summary>
        public string cargoKind = "general";
        /// <summary>Price per cell of the crate. What is inside is worth missionRewardSilverPerPoint for each point on average.</summary>
        public int meritPerCell = 15;
        /// <summary>Different items in a crate, limited by its cells.</summary>
        public IntRange kinds = new IntRange(1, 3);
        /// <summary>Cheap goods (CE cartridges) would fill a crate by the ten thousand; the rest of the value goes to something else.</summary>
        public int maxCountPerCell = 500;
        public FloatRange valueFactor = new FloatRange(0.6f, 1.2f);
        public float luckyChance = 0.1f;
        public float luckyFactor = 2.5f;
        public List<ROCACargoItem> items = new List<ROCACargoItem>();

        public static ROCA_CargoContentsDef For(ThingDef crate)
        {
            string kind = crate.GetCompProperties<CompProperties_ROCAStoredCargo>()?.cargoKind;
            return kind == null ? null : DefDatabase<ROCA_CargoContentsDef>.AllDefsListForReading.FirstOrDefault(d => d.cargoKind == kind);
        }

        public int MeritFor(ThingDef crate) => meritPerCell * crate.size.Area;

        /// <summary>One roll of what is in such a crate. The same seed gives the same cargo, so there is nothing to save, or to look up beforehand.</summary>
        public List<Thing> Generate(ThingDef crate, int seed)
        {
            List<Thing> things = new List<Thing>();
            Rand.PushState(seed);
            try
            {
                float value = MeritFor(crate) * ROCA_DMCSettingsDef.Settings.missionRewardSilverPerPoint
                    * (Rand.Chance(luckyChance) ? luckyFactor : valueFactor.RandomInRange);
                float total = value;
                List<ROCACargoItem> left = items.ToList();
                int n = Mathf.Min(kinds.RandomInRange, crate.size.Area, left.Count);
                for (int i = n; left.Count > 0 && (i > 0 || value > total * 0.25f); i--)
                {
                    ROCACargoItem item = left.RandomElementByWeight(x => x.weight);
                    left.Remove(item);
                    float share = i <= 1 ? value : value / i * Rand.Range(0.6f, 1.4f);
                    int count = Mathf.Clamp(GenMath.RoundRandom(share / item.thingDef.BaseMarketValue), 1, maxCountPerCell * crate.size.Area);
                    value = Mathf.Max(0f, value - count * item.thingDef.BaseMarketValue);
                    things.AddRange(DMCIssue.Make(item.thingDef, count, QualityUtility.GenerateQualityBaseGen(), WorldComponent_DMC.Get?.UnitType?.uniformPaint));
                }
            }
            finally
            {
                Rand.PopState();
            }
            return things;
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors())
            {
                yield return e;
            }
            if (items.Count == 0)
            {
                yield return "no items.";
            }
            if (meritPerCell <= 0)
            {
                yield return "meritPerCell must be above 0.";
            }
        }
    }

    /// <summary>A storage crate. Bought from its owner, it can be opened, which uses it up; taking it apart does the same.</summary>
    public class Building_ROCAStorageCrate : Building, IOpenable
    {
        public bool Purchased => GetComp<CompROCAStoredCargo>()?.purchased == true;

        public bool CanOpen => Purchased && Spawned;

        public int OpenTicks => 300;

        public void Open()
        {
            if (CanOpen)
            {
                Destroy(DestroyMode.Deconstruct);
            }
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            Map map = Map;
            IntVec3 at = Position;
            string label = LabelNoCount;
            ROCA_CargoContentsDef contents = mode == DestroyMode.Deconstruct && CanOpen ? ROCA_CargoContentsDef.For(def) : null;
            base.Destroy(mode);
            if (contents == null)
            {
                return;
            }
            List<Thing> things = contents.Generate(def, Gen.HashCombineInt(thingIDNumber, Find.World.info.Seed));
            string list = things.GroupBy(t => t.GetInnerIfMinified().def).Select(g => g.Key.label + " x" + g.Sum(t => t.stackCount)).ToCommaList();
            foreach (Thing t in things)
            {
                GenPlace.TryPlaceThing(t, at, map, ThingPlaceMode.Near);
            }
            Messages.Message("ROCA_Storage_PurchaseOpened".Translate(label, list).CapitalizeFirst(), new TargetInfo(at, map), MessageTypeDefOf.PositiveEvent, historical: false);
        }
    }

    /// <summary>Asks whether to keep the cargo. No answer in time counts as no.</summary>
    public class ChoiceLetter_ROCACargoPurchase : ChoiceLetter
    {
        private QuestPart_ROCALongStorage Order => quest?.PartsListForReading.OfType<QuestPart_ROCALongStorage>().FirstOrDefault();

        public override bool CanDismissWithRightClick => false;

        public override bool CanShowInLetterStack => base.CanShowInLetterStack && Order?.OfferOpen == true;

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                if (ArchivedOnly || Order?.OfferOpen != true)
                {
                    yield return Option_Close;
                    yield break;
                }
                QuestPart_ROCALongStorage order = Order;
                DiaOption buy = new DiaOption("ROCA_Storage_PurchaseAccept".Translate(order.PurchasePrice)) { action = order.AcceptOffer, resolveTree = true };
                if ((WorldComponent_DMC.Get?.SpendableMerit ?? 0) < order.PurchasePrice)
                {
                    buy.Disable("ROCA_DMC_ExchangeNeedMerit".Translate());
                }
                yield return buy;
                yield return new DiaOption("ROCA_Storage_PurchaseDecline".Translate()) { action = order.DeclineOffer, resolveTree = true };
                yield return Option_Postpone;
                if (lookTargets.IsValid())
                {
                    yield return Option_JumpToLocationAndPostpone;
                }
                yield return Option_ViewInQuestsTab("ViewRelatedQuest", postpone: true);
            }
        }
    }
}
