using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace ROCALogistic
{
    // ====================================================================== storage conditions

    /// <summary>One storage standard the quest can ask for. Which one: <see cref="ROCAWarehouse.ChooseTerms"/>.</summary>
    public class ROCAStorageStandard
    {
        /// <summary>Key of the highest standard.</summary>
        public const string Strict = "Strict";

        public string key = "Basic";
        public float minPoints;
        public bool roofed = true;
        public bool indoors;
        public bool temperature;
        public FloatRange temperatureRange = new FloatRange(-10f, 40f);
        public bool clean;
        /// <summary>Garrison version: reward multiplier for meeting this standard.</summary>
        public float rewardFactor = 1f;

        public ROCAStorageStandard Copy() => (ROCAStorageStandard)MemberwiseClone();

        public void Expose()
        {
            Scribe_Values.Look(ref key, "key", "Basic");
            Scribe_Values.Look(ref roofed, "roofed", true);
            Scribe_Values.Look(ref indoors, "indoors");
            Scribe_Values.Look(ref temperature, "temperature");
            Scribe_Values.Look(ref temperatureRange, "temperatureRange", new FloatRange(-10f, 40f));
            Scribe_Values.Look(ref clean, "clean");
            Scribe_Values.Look(ref rewardFactor, "rewardFactor", 1f);
        }

        /// <summary>Bullet list of the requirements, for the quest description and letters.</summary>
        public string Describe()
        {
            StringBuilder sb = new StringBuilder();
            void Line(string s) => sb.AppendLine("  - " + s);
            Line("ROCA_Storage_Cond_Pallet".Translate());
            if (roofed) Line("ROCA_Storage_Cond_Roofed".Translate());
            if (indoors) Line("ROCA_Storage_Cond_Indoors".Translate());
            if (temperature) Line("ROCA_Storage_Cond_Temperature".Translate(temperatureRange.min.ToStringTemperature("F0"), temperatureRange.max.ToStringTemperature("F0")));
            if (clean) Line("ROCA_Storage_Cond_Clean".Translate());
            return sb.ToString().TrimEndNewlines();
        }

        /// <summary>What this standard lacks on this footprint. The one check for stored crates and for the free pallets of a store.</summary>
        public List<string> Violations(CellRect rect, Map map)
        {
            List<string> list = new List<string>();
            if (ROCACrates.PalletUnder(rect, map) == null)
            {
                list.Add("ROCA_Storage_Cond_Pallet".Translate());
            }
            if (roofed && rect.Cells.Any(c => !map.roofGrid.Roofed(c)))
            {
                list.Add("ROCA_Storage_Cond_Roofed".Translate());
            }
            Room room = rect.Min.GetRoom(map);
            if (indoors && (room == null || room.PsychologicallyOutdoors))
            {
                list.Add("ROCA_Storage_Cond_Indoors".Translate());
            }
            if (temperature && !temperatureRange.Includes(GenTemperature.GetTemperatureForCell(rect.Min, map)))
            {
                list.Add("ROCA_Storage_Cond_Temperature".Translate(temperatureRange.min.ToStringTemperature("F0"), temperatureRange.max.ToStringTemperature("F0")));
            }
            if (clean && (room == null || room.PsychologicallyOutdoors || room.GetStat(RoomStatDefOf.Cleanliness) < 0f))
            {
                list.Add("ROCA_Storage_Cond_Clean".Translate());
            }
            return list;
        }
    }

    public class CompProperties_ROCAStoredCargo : CompProperties
    {
        /// <summary>What is inside (general, ammo, gun, missile, instrument, fuel, chemical): quest text can test it as the constant "cargoKind".</summary>
        public string cargoKind = "general";

        public CompProperties_ROCAStoredCargo()
        {
            compClass = typeof(CompROCAStoredCargo);
        }
    }

    /// <summary>
    /// Long-term storage container. Holds the cargo integrity and the storage standard of its quest.
    /// Driven hourly by <see cref="QuestPart_ROCALongStorage"/>. Where it may stand and how it is moved: Pallets.cs.
    /// </summary>
    public class CompROCAStoredCargo : ThingComp
    {
        public float integrity = 1f;
        public bool active;
        public ROCAStorageStandard standard;
        /// <summary>Until this tick, bad storage costs no integrity.</summary>
        public int graceUntilTick = -1;
        /// <summary>The storage period is over and the lifter is waiting: how the cargo stands no longer matters.</summary>
        public bool awaitingPickup;
        /// <summary>The player bought the crate with its contents (StoragePurchase.cs).</summary>
        public bool purchased;
        private bool wasViolated;

        private int GraceTicksLeft => graceUntilTick - Find.TickManager.TicksGame;

        /// <summary>Losing integrity where it stands. Not while it is being moved, which is how that gets mended.</summary>
        public bool Spoiling => active && !awaitingPickup && parent.Spawned && GraceTicksLeft <= 0 && Violations().Count > 0;

        /// <summary>Unmet requirements right now. Being moved counts as unmet; a pallet is required by every standard.</summary>
        public List<string> Violations()
        {
            if (standard == null)
            {
                return new List<string>();
            }
            return parent.Spawned ? standard.Violations(parent.OccupiedRect(), parent.Map) : new List<string> { "ROCA_Storage_Viol_Moving".Translate() };
        }

        /// <summary>Hourly check. Returns true when the cargo has just started being stored badly (for a warning).</summary>
        public bool HourlyCheck(float lossPerHour)
        {
            if (!active || GraceTicksLeft > 0)
            {
                return false;
            }
            bool violated = Violations().Count > 0;
            if (violated)
            {
                integrity = Mathf.Max(0f, integrity - lossPerHour);
            }
            bool started = violated && !wasViolated;
            wasViolated = violated;
            return started;
        }

        public override string CompInspectStringExtra()
        {
            if (purchased)
            {
                return "ROCA_Storage_PurchasedInspect".Translate();
            }
            StringBuilder sb = new StringBuilder();
            sb.Append("ROCA_Storage_Integrity".Translate(integrity.ToStringPercent()));
            if (!active)
            {
                if (standard != null)
                {
                    sb.Append(" (" + "ROCA_Storage_Inactive".Translate() + ")");
                }
                return sb.ToString();
            }
            if (awaitingPickup)
            {
                return sb.ToString();
            }
            sb.AppendLine();
            if (!parent.Spawned)
            {
                return sb.Append("ROCA_Storage_Viol_Moving".Translate().CapitalizeFirst()).ToString();
            }
            List<string> v = Violations();
            string needs = string.Join("ROCA_Hazard_Separator".Translate(), v);
            sb.Append((v.Count == 0 ? "ROCA_Storage_AllMet".Translate()
                : GraceTicksLeft > 0 ? "ROCA_Storage_UnmetGrace".Translate(GraceTicksLeft.ToStringTicksToPeriod(), needs)
                : "ROCA_Storage_Unmet".Translate(needs)).Resolve());
            return sb.ToString();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref integrity, "integrity", 1f);
            Scribe_Values.Look(ref active, "active");
            Scribe_Values.Look(ref wasViolated, "wasViolated");
            Scribe_Values.Look(ref graceUntilTick, "graceUntilTick", -1);
            Scribe_Values.Look(ref awaitingPickup, "awaitingPickup");
            Scribe_Values.Look(ref purchased, "purchased");
            if (Scribe.mode == LoadSaveMode.Saving && standard == null)
            {
                return;
            }
            if (Scribe.EnterNode("standard"))
            {
                try
                {
                    standard ??= new ROCAStorageStandard();
                    standard.Expose();
                }
                finally
                {
                    Scribe.ExitNode();
                }
            }
        }
    }

    // ====================================================================== quest root

    /// <summary>
    /// 長期倉儲 (DESIGN_LogisticsQuest.md; DMC mission M7, one version per cooperation level).
    /// Accept → sealed containers are dropped as buildings → keep them on pallets, to the storage standard, for
    /// the storage period (integrity drops every hour the standard is not met; PLAN may raid) → a liaison transport lands
    /// and the containers must be moved to it and handed over within the delivery window.
    /// </summary>
    public class QuestNode_Root_ROCALongStorage : QuestNode
    {
        /// <summary>Slate variable: the order follows from the player's first supply contract.</summary>
        public const string FromContractVar = "storageFromContract";

        public List<ThingDef> containerDefs = new List<ThingDef>();
        /// <summary>The terms of an ordinary order.</summary>
        public ROCAStorageOrderTerms terms = new ROCAStorageOrderTerms();
        /// <summary>Garrison version: other terms while the player is still learning. Which one: <see cref="ROCAWarehouse.ChooseTerms"/>.</summary>
        public List<ROCAStorageOrderTerms> stages = new List<ROCAStorageOrderTerms>();
        public float deliveryDays = 3f;
        public float integrityLossPerHour = 0.01f;
        public float minIntegrity = 0.5f;
        /// <summary>Chance that the cargo is offered for merit before it is collected, if the player can pay.</summary>
        public float purchaseChance = 0f;
        public float purchaseOfferHours = 24f;
        public float raidPointsFactor = 0.8f;
        /// <summary>Variant B: a raid on the cargo itself leaves once it has done this fraction of damage to it.</summary>
        public float cargoRaidDamageFraction = 0.4f;
        public float inspectionDays = 1f;
        public float inspectionPassRatio = 0.75f;
        public float inspectionBonus = 0.1f;
        public float inspectionPenalty = 0.15f;
        public PawnKindDef inspectorKind;
        public PawnKindDef escortKind;
        public List<ROCAStorageStandard> standards = new List<ROCAStorageStandard>();
        /// <summary>Key of the highest standard this quest may ask for. Empty = all of them.</summary>
        public string maxStandard;
        /// <summary>Cargo with danger labels comes first, as long as a store has room for it.</summary>
        public bool dangerousFirst;
        public ThingDef lifterDef;
        public ThingDef lifterSkyfaller;
        /// <summary>
        /// Garrison version (non-DMC): set to the issuing faction. The quest then comes from an asker of that faction,
        /// pays a reward choice on success and costs goodwill on failure, instead of the DMC front/merit rules.
        /// </summary>
        public FactionDef giverFactionDef;
        public PawnKindDef askerKind;
        /// <summary>Reward value per container per storage day, before the standard's rewardFactor.</summary>
        public float rewardValuePerContainerDay = 12f;
        /// <summary>What each danger label on the cargo adds to the reward value.</summary>
        public float rewardPerHazard = 0.25f;

        /// <summary>The standards this quest may ask for, lowest first.</summary>
        public List<ROCAStorageStandard> OrderedStandards
        {
            get
            {
                List<ROCAStorageStandard> ordered = standards.OrderBy(s => s.minPoints).ToList();
                int top = maxStandard.NullOrEmpty() ? -1 : ordered.FindIndex(s => s.key == maxStandard);
                return top < 0 ? ordered : ordered.Take(top + 1).ToList();
            }
        }

        public ROCAStorageOrderTerms TermsFor(ROCAStorageStage stage) => stages.FirstOrDefault(t => t.stage == stage) ?? terms;

        /// <summary>Garrison version: what the reward choices of an order are worth.</summary>
        public float RewardValue(ThingDef crate, int count, float days, ROCAStorageStandard standard) =>
            rewardValuePerContainerDay * count * days * standard.rewardFactor * (1f + rewardPerHazard * (CompROCACargoHazards.For(crate)?.hazards.Count ?? 0));

        private bool GarrisonMode => giverFactionDef != null;

        private Map MapFor(Slate slate) => GarrisonMode ? slate.Get<Map>("map") ?? QuestGen_Get.GetMap(false, null) : DMCQuestGen.MapFromSlate(slate);

        private Faction Giver()
        {
            Faction f = giverFactionDef != null ? Find.FactionManager.FirstFactionOfDef(giverFactionDef) : null;
            return f != null && !f.defeated && !f.HostileTo(Faction.OfPlayer) ? f : null;
        }

        protected override bool TestRunInt(Slate slate)
        {
            if (GarrisonMode && (Giver() == null || WorldComponent_ROCAStorage.GarrisonOrderOpen))
            {
                return false;
            }
            return MapFor(slate) != null && containerDefs.Count > 0 && lifterDef != null && lifterSkyfaller != null;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            Quest quest = QuestGen.quest;
            Map map = MapFor(slate);
            slate.Set("map", map);
            float points = slate.Get("points", StorytellerUtility.DefaultThreatPointsNow(map));

            ROCAStorageOffer offer = ROCAWarehouse.ChooseTerms(map, points, this);
            ROCAStorageOrderTerms terms = offer.terms;
            ROCAStorageStandard standard = offer.standard;
            ThingDef containerDef = offer.crate;
            int count = offer.count;
            float days = terms.storageDays.RandomInRange;
            // NORIMCO has no quarrel with a colony outside the command.
            bool mayRaid = terms.raidCount.max > 0 && WorldComponent_DMC.NorimcoHostile;

            QuestPart_ROCALongStorage part = new QuestPart_ROCALongStorage
            {
                inSignalEnable = GarrisonMode ? quest.InitiateSignal : DMCQuestGen.InSignal(slate),
                mapParent = map.Parent,
                containerDef = containerDef,
                containerCount = count,
                storageTicks = Mathf.RoundToInt(days * GenDate.TicksPerDay),
                deliveryTicks = Mathf.RoundToInt(deliveryDays * GenDate.TicksPerDay),
                lossPerHour = integrityLossPerHour,
                minIntegrity = minIntegrity,
                purchaseOffer = Rand.Chance(purchaseChance),
                offerTicks = Mathf.RoundToInt(purchaseOfferHours * GenDate.TicksPerHour),
                graceTicks = Mathf.RoundToInt(terms.graceHours * GenDate.TicksPerHour),
                raids = mayRaid ? terms.raidCount.RandomInRange : 0,
                raidPoints = points * raidPointsFactor,
                cargoRaidChance = terms.cargoRaidChance,
                cargoRaidDamageFraction = cargoRaidDamageFraction,
                inspection = inspectorKind != null && Rand.Chance(terms.inspectionChance),
                inspectionTicks = Mathf.RoundToInt(inspectionDays * GenDate.TicksPerDay),
                inspectionPassRatio = inspectionPassRatio,
                inspectionBonus = inspectionBonus,
                inspectionPenalty = inspectionPenalty,
                inspectorKind = inspectorKind,
                escortKind = escortKind,
                standard = standard,
                lifterDef = lifterDef,
                lifterSkyfaller = lifterSkyfaller,
                lifterTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("storageLifter"),
            };
            part.lifterDeliveredSignal = part.lifterTag + ".Delivered";
            quest.AddPart(part);
            quest.AddPart(new QuestPart_ROCAStoreReport());

            if (GarrisonMode)
            {
                Faction giver = Giver();
                part.issuer = giver;
                part.successSignal = QuestGenUtility.HardcodedSignalWithQuestID("storage.Success");
                part.failSignal = QuestGenUtility.HardcodedSignalWithQuestID("storage.Fail");
                Pawn asker = QuestGen_Pawns.GetPawn(quest, new QuestGen_Pawns.GetPawnParms
                {
                    mustBeOfKind = askerKind,
                    mustBeOfFaction = giver,
                    mustBeWorldPawn = true,
                    canGeneratePawn = true,
                    ifWorldPawnThenMustBeFree = true,
                    mustBeNonHostileToPlayer = true,
                });
                slate.Set("asker", asker);
                slate.Set("faction", giver);
                if (!terms.fixedReward.NullOrEmpty())
                {
                    AddFixedReward(quest, slate, terms.fixedReward, part.successSignal);
                }
                else
                {
                    // Vanilla GiveRewards reads asker.royalty when giverFaction is set: no asker → items only.
                    Faction rewardFaction = asker != null ? giver : null;
                    QuestGen_Rewards.GiveRewards(quest, new RewardsGeneratorParams
                    {
                        rewardValue = RewardValue(containerDef, count, days, standard),
                        thingRewardItemsOnly = true,
                        allowGoodwill = rewardFaction != null,
                        giverFaction = rewardFaction,
                    }, part.successSignal, null, null, asker: asker);
                }
                quest.AddPart(new QuestPart_FactionGoodwillChange { inSignal = part.failSignal, faction = giver, change = terms.goodwillOnFail });
                Verse.Grammar.Rule_String issuerName = new Verse.Grammar.Rule_String("issuerFactionName", giver.Name);
                QuestGen.AddQuestNameRules(new List<Verse.Grammar.Rule> { issuerName });
                QuestGen.AddQuestDescriptionRules(new List<Verse.Grammar.Rule>
                {
                    new Verse.Grammar.Rule_String("goodwillOnFail", (-terms.goodwillOnFail).ToString()),
                    issuerName,
                });
            }
            else
            {
                DMCQuestGen.AddRewards();
                QuestGen.AddQuestDescriptionRules(new List<Verse.Grammar.Rule>
                {
                    new Verse.Grammar.Rule_String("handlingNote", (ROCACrates.NeedsJack(containerDef) ? "ROCA_Storage_HandlingJack" : "ROCA_Storage_HandlingHand").Translate().Resolve()),
                });
            }
            // For rules with conditions. What may happen is told, not what was rolled.
            Dictionary<string, string> constants = new Dictionary<string, string>
            {
                { "cargoKind", containerDef.GetCompProperties<CompProperties_ROCAStoredCargo>()?.cargoKind ?? "general" },
                { "stage", terms.stage.ToString() },
                { "dangerous", (CompROCACargoHazards.For(containerDef) != null).ToString() },
                { "needsJack", ROCACrates.NeedsJack(containerDef).ToString() },
                { "raids", mayRaid.ToString() },
                { "inspection", inspectorKind == null || terms.inspectionChance <= 0f ? "none" : terms.inspectionChance >= 1f ? "certain" : "possible" },
                { "fromContract", slate.Get(FromContractVar, false).ToString() },
            };
            QuestGen.AddQuestDescriptionConstants(constants);
            QuestGen.AddQuestNameConstants(constants);
            string hazards = CompROCACargoHazards.Note(containerDef);
            QuestGen.AddQuestDescriptionRules(new List<Verse.Grammar.Rule>
            {
                new Verse.Grammar.Rule_String("containerCount", count.ToString()),
                new Verse.Grammar.Rule_String("containerLabel", count > 1 ? Find.ActiveLanguageWorker.Pluralize(containerDef.label, count) : containerDef.label),
                new Verse.Grammar.Rule_String("storageDays", days.ToString("0")),
                new Verse.Grammar.Rule_String("deliveryDays", deliveryDays.ToString("0.#")),
                new Verse.Grammar.Rule_String("minIntegrity", minIntegrity.ToStringPercent()),
                new Verse.Grammar.Rule_String("storageStandard", ("ROCA_Storage_Standard_" + standard.key).Translate().Resolve()),
                new Verse.Grammar.Rule_String("storageConditions", standard.Describe()),
                new Verse.Grammar.Rule_String("graceHours", terms.graceHours.ToString("0")),
                new Verse.Grammar.Rule_String("hazardNote", hazards.Length == 0 ? "" : "\n\n" + hazards),
                // Ends a rule in the Def that has to keep a trailing space.
                new Verse.Grammar.Rule_String("blank", ""),
            });
        }

        /// <summary>A reward row with a single option: these items, dropped when the signal comes.</summary>
        private static void AddFixedReward(Quest quest, Slate slate, List<ThingDefCountClass> items, string inSignal)
        {
            Reward_Items reward = new Reward_Items();
            foreach (ThingDefCountClass item in items)
            {
                for (int left = item.count; left > 0; left -= item.thingDef.stackLimit)
                {
                    Thing t = ThingMaker.MakeThing(item.thingDef);
                    t.stackCount = Mathf.Min(left, item.thingDef.stackLimit);
                    reward.items.Add(t.TryMakeMinified());
                }
            }
            QuestPart_Choice.Choice choice = new QuestPart_Choice.Choice();
            choice.rewards.Add(reward);
            Slate.VarRestoreInfo restore = slate.GetRestoreInfo("inSignal");
            slate.Set("inSignal", inSignal);
            try
            {
                foreach (QuestPart p in reward.GenerateQuestParts(0, default, null, null, null, null))
                {
                    quest.AddPart(p);
                    choice.questParts.Add(p);
                }
            }
            finally
            {
                slate.Restore(restore);
            }
            QuestPart_Choice row = new QuestPart_Choice { inSignalChoiceUsed = inSignal };
            row.choices.Add(choice);
            quest.AddPart(row);
        }
    }

    [DefOf]
    public static class ROCA_StorageDefOf
    {
        public static ThingDef ROCA_StorageCrateIncoming;
        public static QuestScriptDef ROCA_Garrison_LongStorage;
        public static LetterDef ROCA_CargoPurchase;

        static ROCA_StorageDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(ROCA_StorageDefOf));
        }
    }

    // ====================================================================== quest part

    public class QuestPart_ROCALongStorage : QuestPartActivable
    {
        private const int CheckInterval = 250;

        public MapParent mapParent;
        public ThingDef containerDef;
        public int containerCount;
        public int storageTicks;
        public int deliveryTicks;
        /// <summary>Time to put the crates away before they lose integrity.</summary>
        public int graceTicks;
        public float lossPerHour = 0.01f;
        public float minIntegrity = 0.5f;
        /// <summary>Ask, before the cargo is collected, whether to keep it for merit.</summary>
        public bool purchaseOffer;
        public int offerTicks;
        public int raids;
        public float raidPoints;
        public float cargoRaidChance;
        public float cargoRaidDamageFraction = 0.4f;
        public bool inspection;
        public int inspectionTicks;
        public float inspectionPassRatio = 0.75f;
        public float inspectionBonus = 0.1f;
        public float inspectionPenalty = 0.15f;
        public PawnKindDef inspectorKind;
        public PawnKindDef escortKind;
        public ROCAStorageStandard standard;
        public ThingDef lifterDef;
        public ThingDef lifterSkyfaller;
        public string lifterTag;
        public string lifterDeliveredSignal;
        /// <summary>Garrison version: the issuing faction (null = the DMC), and signals sent when the order ends.</summary>
        public Faction issuer;
        public string successSignal;
        public string failSignal;

        private enum Phase { Waiting, Storing, Offer, Pickup, Done }

        private Phase phase = Phase.Waiting;
        private int storeStartTick = -1;
        private int pickupStartTick = -1;
        private int offerStartTick = -1;
        private List<Thing> containers = new List<Thing>();
        private List<int> raidTicks = new List<int>();
        private Thing lifter;
        private int inspectionTick = -1;
        private Pawn inspector;
        private int inspectionHours;
        private int inspectionCompliantHours;
        private bool inspectionPassed;

        /// <summary>An inspector has seen the cargo and was content.</summary>
        public bool InspectionPassed => inspectionPassed;

        private IEnumerable<Thing> LiveContainers => containers.Where(c => c != null && !c.Destroyed);

        /// <summary>Who issued the order: the garrison faction in the garrison version, else the DMC.</summary>
        private Faction Issuer => issuer ?? WorldComponent_DMC.Get?.Faction;

        private string IssuerName => Issuer?.Name ?? "ROCA_Storage_FallbackIssuer".Translate().ToString();

        private static Thing Outermost(Thing t) => t.ParentHolder is MinifiedThing m ? m : t;

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                foreach (Thing c in LiveContainers)
                {
                    Thing o = Outermost(c);
                    if (o.Spawned)
                    {
                        yield return o;
                    }
                }
                if (lifter != null && lifter.Spawned)
                {
                    yield return lifter;
                }
                if (inspector != null && inspector.Spawned)
                {
                    yield return inspector;
                }
            }
        }

        public override IEnumerable<GlobalTargetInfo> QuestSelectTargets => QuestLookTargets;

        public override string DescriptionPart
        {
            get
            {
                if (phase != Phase.Storing && phase != Phase.Offer && phase != Phase.Pickup)
                {
                    return null;
                }
                int now = Find.TickManager.TicksGame;
                string time = phase == Phase.Storing
                    ? "ROCA_Storage_DescStoring".Translate((storeStartTick + storageTicks - now).ToStringTicksToPeriod())
                    : phase == Phase.Offer
                    ? "ROCA_Storage_DescOffer".Translate((offerStartTick + offerTicks - now).ToStringTicksToPeriod(), PurchasePrice)
                    : "ROCA_Storage_DescPickup".Translate((pickupStartTick + deliveryTicks - now).ToStringTicksToPeriod());
                return time + "\n" + "ROCA_Storage_DescIntegrity".Translate(AverageIntegrity().ToStringPercent(), minIntegrity.ToStringPercent());
            }
        }

        private float AverageIntegrity()
        {
            List<CompROCAStoredCargo> comps = containers.Where(c => c != null).Select(c => c.TryGetComp<CompROCAStoredCargo>()).Where(c => c != null).ToList();
            return comps.Count == 0 ? 0f : comps.Average(c => c.integrity);
        }

        protected override void Enable(SignalArgs receivedArgs)
        {
            base.Enable(receivedArgs);
            Map map = mapParent?.Map;
            if (map == null)
            {
                quest.End(QuestEndOutcome.Unknown);
                return;
            }
            IntVec3 spot = DropCellFinder.TradeDropSpot(map);
            List<CellRect> taken = new List<CellRect>();
            for (int i = 0; i < containerCount; i++)
            {
                Thing c = ThingMaker.MakeThing(containerDef);
                c.SetFactionDirect(Faction.OfPlayer);
                CompROCAStoredCargo comp = c.TryGetComp<CompROCAStoredCargo>();
                if (comp != null)
                {
                    comp.active = true;
                    comp.integrity = 1f;
                    comp.standard = standard.Copy();
                    comp.graceUntilTick = Find.TickManager.TicksGame + graceTicks;
                }
                containers.Add(c);
                if (!ROCACrates.TryFindLanding(containerDef, spot, map, taken, out IntVec3 cell, out Rot4 rot))
                {
                    cell = spot;
                    rot = Rot4.North;
                }
                c.Rotation = rot;
                SkyfallerMaker.SpawnSkyfaller(ROCA_StorageDefOf.ROCA_StorageCrateIncoming, c, cell, map);
            }

            int now = Find.TickManager.TicksGame;
            phase = Phase.Storing;
            storeStartTick = now;
            for (int i = 0; i < raids; i++)
            {
                raidTicks.Add(now + Mathf.RoundToInt(storageTicks * Rand.Range(0.2f, 0.9f)));
            }
            if (inspection)
            {
                // Leave the inspector room to finish before the storage period ends.
                int latest = Mathf.Max(GenDate.TicksPerDay, storageTicks - inspectionTicks - GenDate.TicksPerDay);
                inspectionTick = now + Mathf.RoundToInt(Rand.Range(Mathf.Min(GenDate.TicksPerDay * 2, latest * 0.5f), latest));
            }
            Find.LetterStack.ReceiveLetter("ROCA_Storage_ArrivedLabel".Translate(),
                "ROCA_Storage_ArrivedText".Translate(containerCount, containerDef.label, (storageTicks / (float)GenDate.TicksPerDay).ToString("0"),
                    ("ROCA_Storage_Standard_" + standard.key).Translate(), standard.Describe(), minIntegrity.ToStringPercent(), IssuerName, "",
                    (graceTicks / (float)GenDate.TicksPerHour).ToString("0")).Resolve().TrimEndNewlines(),
                LetterDefOf.PositiveEvent, new LookTargets(containers.Select(c => c.ParentHolder as Thing)), null, quest);
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (phase != Phase.Storing && phase != Phase.Offer && phase != Phase.Pickup)
            {
                return;
            }
            int now = Find.TickManager.TicksGame;
            if (now % CheckInterval != 0)
            {
                return;
            }
            Map map = mapParent?.Map;
            if (map == null)
            {
                Finish(QuestEndOutcome.Fail, null);
                return;
            }
            // A container destroyed, sold, or taken off the map fails the order.
            foreach (Thing c in containers)
            {
                if (c != null)
                {
                    ROCACrates.UnpackLegacy(c);
                }
                if (c == null || c.Destroyed || Outermost(c).Destroyed || c.MapHeld != map)
                {
                    Finish(QuestEndOutcome.Fail, "ROCA_Storage_FailLost".Translate());
                    return;
                }
            }

            if (now % GenDate.TicksPerHour == 0)
            {
                bool warn = false;
                foreach (Thing c in containers)
                {
                    CompROCAStoredCargo comp = c.TryGetComp<CompROCAStoredCargo>();
                    if (comp == null)
                    {
                        continue;
                    }
                    comp.awaitingPickup = phase != Phase.Storing;
                    // During pickup the cargo is expected to leave its pallets; only count real damage to the standard while storing.
                    warn |= phase == Phase.Storing && comp.HourlyCheck(lossPerHour);
                    if (comp.integrity <= 0f)
                    {
                        Finish(QuestEndOutcome.Fail, "ROCA_Storage_FailSpoiled".Translate());
                        return;
                    }
                }
                if (warn)
                {
                    Messages.Message("ROCA_Storage_Warning".Translate(), new LookTargets(QuestLookTargets), MessageTypeDefOf.NegativeEvent);
                }
                if (InspectionUnderway(map))
                {
                    inspectionHours++;
                    if (containers.All(c => c.TryGetComp<CompROCAStoredCargo>()?.Violations().Count == 0))
                    {
                        inspectionCompliantHours++;
                    }
                }
            }

            if (inspection && inspectionTick >= 0 && inspector == null && now >= inspectionTick && phase == Phase.Storing)
            {
                StartInspection(map);
            }
            if (inspector != null && CheckInspection(map))
            {
                return;
            }

            for (int i = raidTicks.Count - 1; i >= 0; i--)
            {
                if (now >= raidTicks[i])
                {
                    raidTicks.RemoveAt(i);
                    TryRaid(map);
                }
            }

            if (phase == Phase.Storing && now - storeStartTick >= storageTicks)
            {
                if (!TryOfferPurchase(map))
                {
                    BeginPickup(map);
                }
            }
            else if (phase == Phase.Offer && now - offerStartTick >= offerTicks)
            {
                DeclineOffer();
            }
            else if (phase == Phase.Pickup)
            {
                if (lifter == null || lifter.Destroyed)
                {
                    Finish(QuestEndOutcome.Fail, "ROCA_Storage_FailLifter".Translate());
                }
                else if (now - pickupStartTick >= deliveryTicks)
                {
                    Finish(QuestEndOutcome.Fail, "ROCA_Storage_FailDeadline".Translate());
                }
            }
        }

        // ------------------------------------------------------------------ the cargo offered for merit (StoragePurchase.cs)

        public bool OfferOpen => phase == Phase.Offer;

        public int PurchasePrice => containerCount * (ROCA_CargoContentsDef.For(containerDef)?.MeritFor(containerDef) ?? 0);

        /// <summary>Asks whether to keep the cargo for merit, if this order is to ask and the player could say yes. The transport waits for the answer.</summary>
        private bool TryOfferPurchase(Map map)
        {
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            // Crates from older saves cannot be opened.
            if (!purchaseOffer || c == null || !c.Active || PurchasePrice <= 0 || c.SpendableMerit < PurchasePrice || !containers.All(x => x is Building_ROCAStorageCrate))
            {
                return false;
            }
            if (inspector != null)
            {
                FinishInspection();
            }
            // Cargo that would be rejected is not for sale either: that would be a way out of a failed order.
            if (AverageIntegrity() < minIntegrity)
            {
                return false;
            }
            EndStorage();
            phase = Phase.Offer;
            offerStartTick = Find.TickManager.TicksGame;
            ChoiceLetter_ROCACargoPurchase letter = (ChoiceLetter_ROCACargoPurchase)LetterMaker.MakeLetter("ROCA_Storage_PurchaseLabel".Translate(),
                "ROCA_Storage_PurchaseText".Translate(IssuerName, containers.Count, containerDef.label, PurchasePrice, c.SpendableMerit, offerTicks.ToStringTicksToPeriod()),
                ROCA_StorageDefOf.ROCA_CargoPurchase, new LookTargets(containers.Select(Outermost)), Issuer, quest);
            letter.title = "ROCA_Storage_PurchaseLabel".Translate();
            letter.StartTimeout(offerTicks);
            Find.LetterStack.ReceiveLetter(letter);
            return true;
        }

        /// <summary>Keeps the cargo. The storage was done as ordered, so the order is a success.</summary>
        public void AcceptOffer()
        {
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            if (!OfferOpen || c == null || c.SpendableMerit < PurchasePrice || containers.Any(x => x == null || x.Destroyed))
            {
                return;
            }
            int price = PurchasePrice;
            c.SpendMerit(price, containerDef.LabelCap);
            foreach (Thing t in containers)
            {
                t.TryGetComp<CompROCAStoredCargo>().purchased = true;
            }
            CloseOfferLetter();
            Messages.Message("ROCA_Storage_Purchased".Translate(price), new LookTargets(QuestLookTargets), MessageTypeDefOf.PositiveEvent);
            Finish(QuestEndOutcome.Success, null);
        }

        /// <summary>The cargo is collected as usual.</summary>
        public void DeclineOffer()
        {
            Map map = mapParent?.Map;
            if (!OfferOpen || map == null)
            {
                return;
            }
            BeginPickup(map);
            CloseOfferLetter();
        }

        private void CloseOfferLetter()
        {
            foreach (ChoiceLetter_ROCACargoPurchase letter in Find.LetterStack.LettersListForReading.OfType<ChoiceLetter_ROCACargoPurchase>().Where(l => l.quest == quest).ToList())
            {
                Find.LetterStack.RemoveLetter(letter);
            }
        }

        /// <summary>The storage period is over: how the crates stand no longer matters, and nobody comes for them but the transport.</summary>
        private void EndStorage()
        {
            raidTicks.Clear();
            inspectionTick = -1;
            foreach (Thing c in containers)
            {
                if (c.TryGetComp<CompROCAStoredCargo>() is CompROCAStoredCargo cargo)
                {
                    cargo.awaitingPickup = true;
                }
            }
        }

        private void BeginPickup(Map map)
        {
            EndStorage();
            Thing pod = ThingMaker.MakeThing(lifterDef);
            pod.SetFactionDirect(Faction.OfPlayer);
            CompROCASupplyRequest comp = pod.TryGetComp<CompROCASupplyRequest>();
            if (comp != null)
            {
                comp.requestedThings = containers.ToList();
                comp.requestedCount = containers.Count;
                comp.requestLabel = containerDef.label;
            }
            QuestUtility.AddQuestTag(pod, lifterTag);
            IntVec3 cell = QuestPart_ROCASpawnSupplyPod.FindLandingCell(map, out Rot4 facing);
            pod.Rotation = facing;
            SkyfallerMaker.SpawnSkyfaller(lifterSkyfaller, pod, cell, map);
            lifter = pod;
            phase = Phase.Pickup;
            pickupStartTick = Find.TickManager.TicksGame;
            Find.LetterStack.ReceiveLetter("ROCA_Storage_PickupLabel".Translate(),
                "ROCA_Storage_PickupText".Translate(containers.Count, containerDef.label, (deliveryTicks / (float)GenDate.TicksPerDay).ToString("0.#")),
                LetterDefOf.NeutralEvent, new LookTargets(new TargetInfo(cell, map)), null, quest);
        }

        private void TryRaid(Map map)
        {
            Faction plan = Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);
            // Orders from older saves may have raids planned. With a neutral faction the incident would pick another one.
            if (plan == null || plan.defeated || !WorldComponent_DMC.NorimcoHostile)
            {
                return;
            }
            if (Rand.Chance(cargoRaidChance) && TryCargoRaid(map, plan))
            {
                return;
            }
            IncidentParms parms = new IncidentParms
            {
                target = map,
                faction = plan,
                points = Mathf.Max(raidPoints, plan.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, null)),
                raidStrategy = RaidStrategyDefOf.ImmediateAttack,
                raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn,
                forced = true,
                quest = quest,
                customLetterLabel = "ROCA_Storage_RaidLabel".Translate(),
                customLetterText = "ROCA_Storage_RaidText".Translate(IssuerName),
            };
            IncidentDefOf.RaidEnemy.Worker.TryExecute(parms);
        }

        /// <summary>
        /// Variant B (劫貨襲擊): the raiders go for the cargo itself rather than the colony, and pull out once they have
        /// done <see cref="cargoRaidDamageFraction"/> of its hit points in damage.
        /// </summary>
        public bool TryCargoRaid(Map map, Faction plan)
        {
            List<Thing> targets = LiveContainers.Select(Outermost).Where(t => t.Spawned && t.Map == map).ToList();
            if (targets.Count == 0)
            {
                return false;
            }
            IncidentParms parms = new IncidentParms
            {
                target = map,
                faction = plan,
                points = Mathf.Max(raidPoints, plan.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, null)),
                raidStrategy = RaidStrategyDefOf.ImmediateAttack,
                raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn,
                forced = true,
                quest = quest,
            };
            if (!parms.raidArrivalMode.Worker.TryResolveRaidSpawnCenter(parms))
            {
                return false;
            }
            List<Pawn> pawns = PawnGroupMakerUtility.GeneratePawns(IncidentParmsUtility.GetDefaultPawnGroupMakerParms(PawnGroupKindDefOf.Combat, parms, true)).ToList();
            if (pawns.Count == 0)
            {
                return false;
            }
            parms.raidArrivalMode.Worker.Arrive(pawns, parms);
            LordMaker.MakeNewLord(plan, new LordJob_AssaultThings(plan, targets, cargoRaidDamageFraction, useAvoidGridSmart: true), map, pawns);
            Find.LetterStack.ReceiveLetter("ROCA_Storage_CargoRaidLabel".Translate(), "ROCA_Storage_CargoRaidText".Translate(plan.Name),
                LetterDefOf.ThreatBig, new LookTargets(pawns.Cast<Thing>().Concat(targets)), plan, quest);
            return true;
        }

        // ------------------------------------------------------------------ variant A: inspection

        private bool InspectionUnderway(Map map) => inspector != null && inspector.Spawned && inspector.Map == map && !inspector.Downed;

        /// <summary>Variant A (NPC 檢查): a command inspector and escort walk in and stay by the cargo for the inspection period.</summary>
        public bool StartInspection(Map map)
        {
            inspectionTick = -1;
            Faction dmc = Issuer;
            Thing anchor = LiveContainers.Select(Outermost).FirstOrDefault(t => t.Spawned && t.Map == map);
            if (dmc == null || inspectorKind == null || anchor == null
                || !RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entry, map, CellFinder.EdgeRoadChance_Friendly))
            {
                return false;
            }
            List<Pawn> group = new List<Pawn>();
            inspector = PawnGenerator.GeneratePawn(new PawnGenerationRequest(inspectorKind, dmc, PawnGenerationContext.NonPlayer, map.Tile, mustBeCapableOfViolence: false));
            group.Add(inspector);
            if (escortKind != null)
            {
                group.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(escortKind, dmc, PawnGenerationContext.NonPlayer, map.Tile)));
            }
            foreach (Pawn p in group)
            {
                GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(entry, map, 4), map);
            }
            if (!CellFinder.TryFindRandomCellNear(anchor.Position, map, 6, c => c.Standable(map) && !c.Fogged(map), out IntVec3 spot))
            {
                spot = anchor.Position;
            }
            LordMaker.MakeNewLord(dmc, new LordJob_VisitColony(dmc, spot, inspectionTicks), map, group);
            inspectionHours = 0;
            inspectionCompliantHours = 0;
            Find.LetterStack.ReceiveLetter("ROCA_Storage_InspectionLabel".Translate(),
                "ROCA_Storage_InspectionText".Translate(inspector.LabelShort, (inspectionTicks / (float)GenDate.TicksPerDay).ToString("0.#"),
                    inspectionPassRatio.ToStringPercent(), inspectionBonus.ToStringPercent(), inspectionPenalty.ToStringPercent(), dmc.Name),
                LetterDefOf.NeutralEvent, new LookTargets(group), null, quest);
            return true;
        }

        /// <summary>Ends the inspection when the inspector has left (or died). Returns true if the order failed.</summary>
        private bool CheckInspection(Map map)
        {
            if (inspector.Dead)
            {
                inspector = null;
                Finish(QuestEndOutcome.Fail, "ROCA_Storage_FailInspector".Translate(IssuerName));
                return true;
            }
            if (inspector.Spawned && inspector.Map == map && phase == Phase.Storing)
            {
                return false;
            }
            // Left the map, or the storage period ended while still here: grade the hours seen.
            FinishInspection();
            return false;
        }

        public void FinishInspection()
        {
            float ratio = inspectionHours == 0 ? 1f : inspectionCompliantHours / (float)inspectionHours;
            bool passed = ratio >= inspectionPassRatio;
            inspectionPassed |= passed && inspectionHours > 0;
            foreach (Thing c in containers)
            {
                CompROCAStoredCargo comp = c?.TryGetComp<CompROCAStoredCargo>();
                if (comp != null)
                {
                    comp.integrity = Mathf.Clamp01(comp.integrity + (passed ? inspectionBonus : -inspectionPenalty));
                }
            }
            Find.LetterStack.ReceiveLetter(passed ? "ROCA_Storage_InspectionPassLabel".Translate() : "ROCA_Storage_InspectionFailLabel".Translate(),
                (passed ? "ROCA_Storage_InspectionPassText" : "ROCA_Storage_InspectionFailText").Translate(ratio.ToStringPercent(), inspectionPassRatio.ToStringPercent(),
                    (passed ? inspectionBonus : inspectionPenalty).ToStringPercent(), AverageIntegrity().ToStringPercent()),
                passed ? LetterDefOf.PositiveEvent : LetterDefOf.NegativeEvent, new LookTargets(QuestLookTargets), null, quest);
            inspector = null;
        }

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (phase != Phase.Pickup || signal.tag != lifterDeliveredSignal)
            {
                return;
            }
            float avg = AverageIntegrity();
            if (avg >= minIntegrity)
            {
                Finish(QuestEndOutcome.Success, null);
                Messages.Message("ROCA_Storage_Delivered".Translate(avg.ToStringPercent()), MessageTypeDefOf.PositiveEvent);
            }
            else
            {
                Finish(QuestEndOutcome.Fail, "ROCA_Storage_FailRejected".Translate(avg.ToStringPercent(), minIntegrity.ToStringPercent(), IssuerName));
            }
        }

        private void Finish(QuestEndOutcome outcome, string reason)
        {
            if (phase == Phase.Done)
            {
                return;
            }
            phase = Phase.Done;
            if (!reason.NullOrEmpty())
            {
                Find.LetterStack.ReceiveLetter("ROCA_Storage_FailLabel".Translate(), reason, LetterDefOf.NegativeEvent, new LookTargets(QuestLookTargets), null, quest);
            }
            string signal = outcome == QuestEndOutcome.Success ? successSignal : outcome == QuestEndOutcome.Fail ? failSignal : null;
            if (!signal.NullOrEmpty())
            {
                // Reward / goodwill parts listen for these; they act synchronously, before the quest ends.
                Find.SignalManager.SendSignal(new Signal(signal));
            }
            quest.End(outcome, sendLetter: false);
            if (outcome == QuestEndOutcome.Success)
            {
                WorldComponent_ROCAStorage.Get?.Notify_OrderSucceeded(this);
            }
        }

        public override void Cleanup()
        {
            base.Cleanup();
            CloseOfferLetter();
            if (lifter != null && !lifter.Destroyed)
            {
                lifter.TryGetComp<CompROCASupplyRequest>()?.SendAway();
            }
            lifter = null;
            // Whatever is left stays as plain, deconstructible containers.
            foreach (Thing c in containers)
            {
                CompROCAStoredCargo comp = c?.TryGetComp<CompROCAStoredCargo>();
                if (comp != null)
                {
                    comp.active = false;
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_Defs.Look(ref containerDef, "containerDef");
            Scribe_Values.Look(ref containerCount, "containerCount");
            Scribe_Values.Look(ref storageTicks, "storageTicks");
            Scribe_Values.Look(ref deliveryTicks, "deliveryTicks");
            Scribe_Values.Look(ref graceTicks, "graceTicks");
            Scribe_Values.Look(ref lossPerHour, "lossPerHour", 0.01f);
            Scribe_Values.Look(ref minIntegrity, "minIntegrity", 0.5f);
            Scribe_Values.Look(ref purchaseOffer, "purchaseOffer");
            Scribe_Values.Look(ref offerTicks, "offerTicks");
            Scribe_Values.Look(ref offerStartTick, "offerStartTick", -1);
            Scribe_Values.Look(ref raids, "raids");
            Scribe_Values.Look(ref raidPoints, "raidPoints");
            Scribe_Values.Look(ref cargoRaidChance, "cargoRaidChance");
            Scribe_Values.Look(ref cargoRaidDamageFraction, "cargoRaidDamageFraction", 0.4f);
            Scribe_Values.Look(ref inspection, "inspection");
            Scribe_Values.Look(ref inspectionTicks, "inspectionTicks");
            Scribe_Values.Look(ref inspectionPassRatio, "inspectionPassRatio", 0.75f);
            Scribe_Values.Look(ref inspectionBonus, "inspectionBonus", 0.1f);
            Scribe_Values.Look(ref inspectionPenalty, "inspectionPenalty", 0.15f);
            Scribe_Defs.Look(ref inspectorKind, "inspectorKind");
            Scribe_Defs.Look(ref escortKind, "escortKind");
            Scribe_Values.Look(ref inspectionTick, "inspectionTick", -1);
            Scribe_References.Look(ref inspector, "inspector");
            Scribe_Values.Look(ref inspectionHours, "inspectionHours");
            Scribe_Values.Look(ref inspectionCompliantHours, "inspectionCompliantHours");
            Scribe_Values.Look(ref inspectionPassed, "inspectionPassed");
            Scribe_Defs.Look(ref lifterDef, "lifterDef");
            Scribe_Defs.Look(ref lifterSkyfaller, "lifterSkyfaller");
            Scribe_Values.Look(ref lifterTag, "lifterTag");
            Scribe_Values.Look(ref lifterDeliveredSignal, "lifterDeliveredSignal");
            Scribe_References.Look(ref issuer, "issuer");
            Scribe_Values.Look(ref successSignal, "successSignal");
            Scribe_Values.Look(ref failSignal, "failSignal");
            Scribe_Values.Look(ref phase, "phase", Phase.Waiting);
            Scribe_Values.Look(ref storeStartTick, "storeStartTick", -1);
            Scribe_Values.Look(ref pickupStartTick, "pickupStartTick", -1);
            // Containers stand on the map or are held by a skyfaller, FFF's relocation transit or the lifter; they are always deep-saved there.
            Scribe_Collections.Look(ref containers, "containers", LookMode.Reference);
            Scribe_Collections.Look(ref raidTicks, "raidTicks", LookMode.Value);
            Scribe_References.Look(ref lifter, "lifter");
            if (Scribe.EnterNode("standard"))
            {
                try
                {
                    standard ??= new ROCAStorageStandard();
                    standard.Expose();
                }
                finally
                {
                    Scribe.ExitNode();
                }
            }
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                containers ??= new List<Thing>();
                raidTicks ??= new List<int>();
                standard ??= new ROCAStorageStandard();
            }
        }
    }
}
