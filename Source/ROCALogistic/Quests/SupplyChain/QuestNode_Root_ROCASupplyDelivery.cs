using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// One delivery stage (subquest). Slate input from <see cref="QuestPart_ROCASupplyChainGenerator"/>.
    /// Flow: auto-accept → cargo lifter drops → countdown.
    ///   Delivered → payment dropped → parent notified → success.
    ///   Deadline / lifter destroyed → lifter leaves → parent notified → failure.
    /// </summary>
    public class QuestNode_Root_ROCASupplyDelivery : QuestNode
    {
        public ThingDef podDef;
        public ThingDef incomingSkyfaller;

        protected override bool TestRunInt(Slate slate)
        {
            return podDef != null && incomingSkyfaller != null
                && slate.Get<ThingCategoryDef>("category") != null
                && slate.Get<int>("targetCount") > 0;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            Quest quest = QuestGen.quest;

            Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
            ThingCategoryDef category = slate.Get<ThingCategoryDef>("category");
            int targetCount = slate.Get<int>("targetCount");
            float deadlineDays = slate.Get("deadlineDays", 5f);
            string stageSuccessSignal = slate.Get<string>("stageSuccessSignal");
            string stageFailSignal = slate.Get<string>("stageFailSignal");
            string issuerUnit = slate.Get<string>("issuerUnit");
            string inSignal = slate.Get<string>("inSignal");

            quest.challengeRating = slate.Get("challengeRating", 1);

            string podTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("pod");
            string deliveredSignal = QuestGenUtility.HardcodedSignalWithQuestID("pod.Delivered");
            // Thing.Destroy sends "<tag>.Destroyed" to quest tags (except DestroyMode.QuestLogic).
            string podDestroyedSignal = QuestGenUtility.HardcodedSignalWithQuestID("pod.Destroyed");
            string deadlineSignal = QuestGenUtility.HardcodedSignalWithQuestID("deadline");

            quest.AddPart(new QuestPart_ROCASpawnSupplyPod
            {
                inSignal = inSignal,
                inSignalSendAway = deadlineSignal,
                mapParent = map.Parent,
                podDef = podDef,
                skyfallerDef = incomingSkyfaller,
                category = category,
                count = targetCount,
                questTagToAdd = podTag,
                issuerUnit = issuerUnit,
                stage = slate.Get("stage", 1),
                totalStages = slate.Get("totalStages", 1),
            });

            QuestPart_Delay delay = new QuestPart_Delay
            {
                inSignalEnable = inSignal,
                inSignalDisable = deliveredSignal,
                delayTicks = (int)(deadlineDays * GenDate.TicksPerDay),
                expiryInfoPart = "ROCA_SupplyChain_DeadlineTitle".Translate(),
                expiryInfoPartTip = "ROCA_SupplyChain_DeadlineTip".Translate(),
                isBad = true,
                alertLabel = "ROCA_SupplyChain_AlertLabel".Translate(),
                alertExplanation = "ROCA_SupplyChain_AlertExplanation".Translate(targetCount, category.label),
                ticksLeftAlertCritical = GenDate.TicksPerDay,
            };
            delay.outSignalsCompleted.Add(deadlineSignal);
            quest.AddPart(delay);

            // Lifter destroyed (raid etc.) counts as a missed deadline, right away.
            quest.AddPart(new QuestPart_Pass { inSignal = podDestroyedSignal, outSignal = deadlineSignal });

            quest.AddPart(new QuestPart_ROCASupplyReward
            {
                inSignal = deliveredSignal,
                marketValue = slate.Get<float>("rewardValue"),
                rewardFactor = slate.Get("rewardFactor", 0f),
                rewardValueCap = slate.Get("rewardValueCap", 0f),
                mapParent = map.Parent,
                issuerUnit = issuerUnit,
            });
            Reward_ROCADisplay.AddRow(quest, new Reward_ROCAPayment { value = slate.Get<float>("rewardValue") });

            if (!stageSuccessSignal.NullOrEmpty())
            {
                quest.AddPart(new QuestPart_Pass { inSignal = deliveredSignal, outSignal = stageSuccessSignal });
            }
            if (!stageFailSignal.NullOrEmpty())
            {
                quest.AddPart(new QuestPart_Pass { inSignal = deadlineSignal, outSignal = stageFailSignal });
            }

            quest.AddPart(new QuestPart_QuestEnd { inSignal = deliveredSignal, outcome = QuestEndOutcome.Success });
            quest.AddPart(new QuestPart_QuestEnd { inSignal = deadlineSignal, outcome = QuestEndOutcome.Fail, sendLetter = true, playSound = true });
        }
    }

    /// <summary>inSignal: drops the cargo lifter at the colony and sets its request. inSignalSendAway: lifter unloads and leaves.</summary>
    public class QuestPart_ROCASpawnSupplyPod : QuestPart
    {
        public string inSignal;
        public string inSignalSendAway;
        public MapParent mapParent;
        public ThingDef podDef;
        public ThingDef skyfallerDef;
        public ThingCategoryDef category;
        public int count;
        public string questTagToAdd;
        public string issuerUnit;
        public int stage = 1;
        public int totalStages = 1;

        private Thing pod;
        private bool spawned;

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                foreach (GlobalTargetInfo t in base.QuestLookTargets)
                {
                    yield return t;
                }
                if (pod != null && pod.Spawned)
                {
                    yield return pod;
                }
            }
        }

        // Makes the lifter a quest select target: it gets the "open related quest" gizmo, and the quest tab can jump to it.
        public override IEnumerable<GlobalTargetInfo> QuestSelectTargets
        {
            get
            {
                foreach (GlobalTargetInfo t in base.QuestSelectTargets)
                {
                    yield return t;
                }
                if (pod != null && pod.Spawned)
                {
                    yield return pod;
                }
            }
        }

        public override string QuestSelectTargetsLabel => "ROCA_SupplyPod_SelectLabel".Translate();

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag == inSignal && !spawned)
            {
                spawned = true;
                SpawnPod();
            }
            else if (signal.tag == inSignalSendAway)
            {
                TrySendAway();
            }
        }

        private void SpawnPod()
        {
            Map map = mapParent?.Map ?? Find.AnyPlayerHomeMap;
            if (map == null)
            {
                return;
            }
            pod = ThingMaker.MakeThing(podDef);
            pod.SetFactionDirect(Faction.OfPlayer);
            CompROCASupplyRequest comp = pod.TryGetComp<CompROCASupplyRequest>();
            if (comp != null)
            {
                comp.requestedCategory = category;
                comp.requestedCount = count;
            }
            QuestUtility.AddQuestTag(pod, questTagToAdd);

            IntVec3 cell = FindLandingCell(map);
            SkyfallerMaker.SpawnSkyfaller(skyfallerDef, pod, cell, map);

            string[] vars =
            {
                "issuerUnit", issuerUnit,
                "categoryLabel", category.label,
                "count", count.ToString(),
                "stage", stage.ToString(),
                "totalStages", totalStages.ToString(),
            };
            Find.LetterStack.ReceiveLetter(
                ROCAQuestText.Resolve(ROCA_QuestDefOf.ROCA_SupplyChainLetters, "stageLetterLabel", vars),
                ROCAQuestText.Resolve(ROCA_QuestDefOf.ROCA_SupplyChainLetters, "stageLetterText", vars),
                LetterDefOf.PositiveEvent, new TargetInfo(cell, map), null, quest);
        }

        /// <summary>The centre of a clear landing-beacon zone if there is one, else the trade drop spot.</summary>
        internal static IntVec3 FindLandingCell(Map map)
        {
            // The player's loading dock comes first (LoadingDock.cs), then vanilla ship landing beacons.
            if (CompROCALoadingDock.TryFindLandingCell(map, out IntVec3 dockCell))
            {
                return dockCell;
            }
            List<ShipLandingArea> zones = ShipLandingBeaconUtility.GetLandingZones(map);
            for (int i = 0; i < zones.Count; i++)
            {
                if (zones[i].Active && zones[i].Clear)
                {
                    return zones[i].CenterCell;
                }
            }
            return DropCellFinder.TradeDropSpot(map);
        }

        private void TrySendAway()
        {
            if (pod == null || pod.Destroyed)
            {
                return;
            }
            pod.TryGetComp<CompROCASupplyRequest>()?.SendAway();
            pod = null;
        }

        public override void Cleanup()
        {
            base.Cleanup();
            TrySendAway(); // don't leave the lifter behind if the quest ended some other way
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignal, "inSignal");
            Scribe_Values.Look(ref inSignalSendAway, "inSignalSendAway");
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_Defs.Look(ref podDef, "podDef");
            Scribe_Defs.Look(ref skyfallerDef, "skyfallerDef");
            Scribe_Defs.Look(ref category, "category");
            Scribe_Values.Look(ref count, "count");
            Scribe_Values.Look(ref questTagToAdd, "questTagToAdd");
            Scribe_Values.Look(ref issuerUnit, "issuerUnit");
            Scribe_Values.Look(ref stage, "stage", 1);
            Scribe_Values.Look(ref totalStages, "totalStages", 1);
            Scribe_References.Look(ref pod, "pod");
            Scribe_Values.Look(ref spawned, "spawned");
        }
    }

    /// <summary>
    /// Pays out on delivery. With a VALUE arg (actual delivered market value), pay = min(VALUE, cap) × rewardFactor;
    /// otherwise the contract estimate.
    /// </summary>
    public class QuestPart_ROCASupplyReward : QuestPart
    {
        public string inSignal;
        public float marketValue;
        public float rewardFactor;
        public float rewardValueCap;
        public MapParent mapParent;
        public string issuerUnit;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag != inSignal)
            {
                return;
            }
            Map map = mapParent?.Map ?? Find.AnyPlayerHomeMap;
            if (map == null)
            {
                return;
            }
            float value = marketValue;
            if (rewardFactor > 0f && signal.args.TryGetArg("VALUE", out float delivered) && delivered > 0f)
            {
                if (rewardValueCap > 0f)
                {
                    delivered = Mathf.Min(delivered, rewardValueCap);
                }
                value = delivered * rewardFactor;
            }
            if (value <= 0f)
            {
                return;
            }
            ThingSetMakerParams parms = default;
            parms.totalMarketValueRange = new FloatRange(value * 0.95f, value * 1.05f);
            List<Thing> things = ThingSetMakerDefOf.Reward_ItemsStandard.root.Generate(parms);

            IntVec3 spot = DropCellFinder.TradeDropSpot(map);
            DropPodUtility.DropThingsNear(spot, map, things);

            RulePackDef pack = ROCA_QuestDefOf.ROCA_SupplyChainLetters;
            Find.LetterStack.ReceiveLetter(
                ROCAQuestText.Resolve(pack, "paymentLetterLabel", "issuerUnit", issuerUnit),
                ROCAQuestText.Resolve(pack, "paymentLetterText", "issuerUnit", issuerUnit),
                LetterDefOf.PositiveEvent, new TargetInfo(spot, map), null, quest);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignal, "inSignal");
            Scribe_Values.Look(ref marketValue, "marketValue");
            Scribe_Values.Look(ref rewardFactor, "rewardFactor", 0f);
            Scribe_Values.Look(ref rewardValueCap, "rewardValueCap", 0f);
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_Values.Look(ref issuerUnit, "issuerUnit");
        }
    }
}
