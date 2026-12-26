using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>categoryPool entry: a category plus a count multiplier (lower for high-value categories).</summary>
    public class ROCASupplyCategoryOption
    {
        public ThingCategoryDef category;
        public float countFactor = 1f;
    }

    /// <summary>
    /// Supply chain contract (後勤供應鏈), ported from DMS. The parent quest picks one ThingCategory and attaches a
    /// stage generator; on acceptance it spawns the first delivery subquest, and each confirmed delivery schedules the next.
    /// </summary>
    public class QuestNode_Root_ROCASupplyChain : QuestNode
    {
        public List<ROCASupplyCategoryOption> categoryPool;
        public QuestScriptDef subquestDef;
        /// <summary>Generates the requesting unit's name.</summary>
        public RulePackDef issuerNamePack;
        /// <summary>PawnKind of the quartermaster officer (generated if no free world pawn fits).</summary>
        public PawnKindDef askerKind;

        public SimpleCurve pointsToChallengeRatingCurve;
        public SimpleCurve pointsToStagesCurve;
        public IntRange stagesJitter = new IntRange(-1, 1);
        public IntRange stagesClamp = new IntRange(2, 5);
        public float countGrowthPerStage = 1.6f;
        /// <summary>Threat points → total market value asked for in the first stage.</summary>
        public SimpleCurve pointsToRequestValueCurve;
        /// <summary>Payment = delivered market value × markup.</summary>
        public float rewardMarkup = 1.35f;
        public float rewardGrowthPerStage = 1.1f;
        /// <summary>Delivered value is credited up to contract value × this, so luxury goods can't inflate pay.</summary>
        public float rewardValueCapFactor = 1.5f;
        /// <summary>Per-stage count cap = pod capacity × fraction ÷ category median unit mass.</summary>
        public float massCapacityUseFraction = 0.9f;
        /// <summary>Completion bonus = total contract cargo value × factor, as vanilla reward choices.</summary>
        public float completionBonusFactor = 0.4f;
        public FactionDef giverFactionDef;
        public float stageDeadlineDays = 5f;
        public float deadlineDaysPerStage = 1f;
        public FloatRange stageIntervalDaysRange = new FloatRange(1f, 3f);

        protected override bool TestRunInt(Slate slate)
        {
            if (categoryPool.NullOrEmpty() || subquestDef == null || QuestGen_Get.GetMap(false, null) == null
                || !categoryPool.Any(o => MedianUnitValue(o.category) > 0f))
            {
                return false;
            }
            Faction f = giverFactionDef != null ? Find.FactionManager.FirstFactionOfDef(giverFactionDef) : null;
            return f != null && !f.defeated && !f.HostileTo(Faction.OfPlayer);
        }

        public static float MedianUnitValue(ThingCategoryDef cat) => MedianStat(cat, StatDefOf.MarketValue);

        public static float MedianUnitMass(ThingCategoryDef cat) => MedianStat(cat, StatDefOf.Mass);

        private static float MedianStat(ThingCategoryDef cat, StatDef stat)
        {
            if (cat == null)
            {
                return 0f;
            }
            List<float> vals = new List<float>();
            foreach (ThingDef d in cat.DescendantThingDefs)
            {
                if (d.category != ThingCategory.Item || !d.PlayerAcquirable)
                {
                    continue;
                }
                float v = d.GetStatValueAbstract(stat);
                if (v > 0f)
                {
                    vals.Add(v);
                }
            }
            if (vals.Count == 0)
            {
                return 0f;
            }
            vals.Sort();
            return vals[vals.Count / 2];
        }

        private float PodMassCapacity()
        {
            ThingDef pod = (subquestDef?.root as QuestNode_Root_ROCASupplyDelivery)?.podDef;
            return pod?.GetCompProperties<CompProperties_Transporter>()?.massCapacity ?? 0f;
        }

        public int ChallengeRatingFor(float points) =>
            Mathf.Clamp(Mathf.RoundToInt(pointsToChallengeRatingCurve?.Evaluate(points) ?? 1f), 1, 3);

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            Quest quest = QuestGen.quest;
            Map map = QuestGen_Get.GetMap(false, null);
            slate.Set("map", map);

            Faction giverFaction = giverFactionDef != null ? Find.FactionManager.FirstFactionOfDef(giverFactionDef) : null;

            ROCASupplyCategoryOption pick = categoryPool
                .Where(o => MedianUnitValue(o.category) > 0f)
                .RandomElement();

            float points = slate.Get("points", 300f);
            int challengeRating = ChallengeRatingFor(points);
            quest.challengeRating = challengeRating;

            int totalStages = Mathf.Clamp(
                Mathf.RoundToInt(pointsToStagesCurve?.Evaluate(points) ?? 3f) + stagesJitter.RandomInRange,
                stagesClamp.min, stagesClamp.max);
            float requestValue = pointsToRequestValueCurve?.Evaluate(points) ?? points * 2f;
            float unitValue = MedianUnitValue(pick.category);

            int maxCountPerStage = int.MaxValue;
            float unitMass = MedianUnitMass(pick.category);
            float massCap = PodMassCapacity();
            if (unitMass > 0f && massCap > 0f)
            {
                maxCountPerStage = Mathf.Max(1, Mathf.FloorToInt(massCap * massCapacityUseFraction / unitMass));
            }
            int baseCount = Mathf.Clamp(Mathf.RoundToInt(requestValue / unitValue * pick.countFactor), 1, maxCountPerStage);

            slate.Set("category", pick.category);
            slate.Set("categoryLabel", pick.category.label);
            slate.Set("totalStages", totalStages);
            slate.Set("firstCount", baseCount);
            slate.Set("deadlineDays", stageDeadlineDays);

            int approxTotalCount = 0;
            float totalCargoValue = 0f;
            for (int s = 0; s < totalStages; s++)
            {
                int stageCount = QuestPart_ROCASupplyChainGenerator.StageCount(baseCount, countGrowthPerStage, s, maxCountPerStage);
                approxTotalCount += stageCount;
                totalCargoValue += stageCount * unitValue;
            }
            if (approxTotalCount >= 100)
            {
                approxTotalCount = approxTotalCount / 10 * 10;
            }
            else if (approxTotalCount >= 20)
            {
                approxTotalCount = approxTotalCount / 5 * 5;
            }
            slate.Set("approxTotalCount", approxTotalCount);

            // Quartermaster: a free world pawn of the command, or a newly generated one.
            Pawn asker = null;
            if (giverFaction != null)
            {
                asker = QuestGen_Pawns.GetPawn(quest, new QuestGen_Pawns.GetPawnParms
                {
                    mustBeOfKind = askerKind,
                    mustBeOfFaction = giverFaction,
                    mustBeWorldPawn = true,
                    canGeneratePawn = true,
                    ifWorldPawnThenMustBeFree = true,
                    mustBeNonHostileToPlayer = true,
                });
            }
            slate.Set("asker", asker);
            string issuerFactionName = giverFaction?.Name ?? "ROCA_SupplyChain_FallbackIssuer".Translate().ToString();
            slate.Set("issuerFactionName", issuerFactionName);

            string issuerUnit = issuerNamePack != null
                ? NameGenerator.GenerateName(issuerNamePack)
                : "ROCA_SupplyChain_FallbackIssuer".Translate().ToString();
            slate.Set("issuerUnit", issuerUnit);

            string chainCompleted = QuestGenUtility.HardcodedSignalWithQuestID("chain.Completed");
            string chainSettled = QuestGenUtility.HardcodedSignalWithQuestID("chain.Settled");
            string chainAllFailed = QuestGenUtility.HardcodedSignalWithQuestID("chain.AllFailed");

            quest.AddPart(new QuestPart_ROCASupplyChainGenerator
            {
                inSignalEnable = slate.Get<string>("inSignal"),
                issuerUnit = issuerUnit,
                issuerFactionName = issuerFactionName,
                challengeRating = challengeRating,
                category = pick.category,
                subquestDef = subquestDef,
                totalStages = totalStages,
                baseCount = baseCount,
                countGrowth = countGrowthPerStage,
                maxCountPerStage = maxCountPerStage,
                unitValue = unitValue,
                rewardMarkup = rewardMarkup,
                rewardGrowth = rewardGrowthPerStage,
                rewardValueCapFactor = rewardValueCapFactor,
                stageDeadlineDays = stageDeadlineDays,
                deadlineDaysPerStage = deadlineDaysPerStage,
                stageIntervalTicksRange = new IntRange(
                    (int)(stageIntervalDaysRange.min * GenDate.TicksPerDay),
                    (int)(stageIntervalDaysRange.max * GenDate.TicksPerDay)),
                mapParent = map.Parent,
                signalChainCompleted = chainCompleted,
                signalChainSettled = chainSettled,
                signalChainAllFailed = chainAllFailed,
            });

            // Completion reward choice. Must come before QuestPart_QuestEnd, or the end part
            // would close the quest before the reward part sees the signal.
            float bonusValue = totalCargoValue * completionBonusFactor;
            // Vanilla GiveRewards reads asker.royalty when giverFaction is set: no asker → items only.
            Faction rewardFaction = asker != null ? giverFaction : null;
            RewardsGeneratorParams rewardParms = new RewardsGeneratorParams
            {
                rewardValue = bonusValue,
                thingRewardItemsOnly = true,
                allowGoodwill = rewardFaction != null,
                giverFaction = rewardFaction,
            };
            QuestGen_Rewards.GiveRewards(quest, rewardParms, chainCompleted,
                "ROCA_SupplyChain_BonusLetterLabel".Translate(),
                "ROCA_SupplyChain_BonusLetterText".Translate(),
                asker: asker);
            DMCQuestGen.AttachRewardIfIssued();

            // Every stage done = success / stopped partway = settled / nothing delivered = failure.
            quest.AddPart(new QuestPart_QuestEnd { inSignal = chainCompleted, outcome = QuestEndOutcome.Success, sendLetter = true, playSound = true });
            quest.AddPart(new QuestPart_QuestEnd { inSignal = chainSettled, outcome = QuestEndOutcome.Unknown, sendLetter = true, playSound = true });
            quest.AddPart(new QuestPart_QuestEnd { inSignal = chainAllFailed, outcome = QuestEndOutcome.Fail, sendLetter = true, playSound = true });
        }
    }

    /// <summary>
    /// Chain generator (like QuestPart_SubquestGenerator_RelicHunt): builds one delivery subquest per stage at runtime
    /// and listens for its success/fail signal to advance or settle.
    /// </summary>
    public class QuestPart_ROCASupplyChainGenerator : QuestPartActivable
    {
        public ThingCategoryDef category;
        public QuestScriptDef subquestDef;
        public RimWorld.Planet.MapParent mapParent;
        public string issuerUnit;
        public string issuerFactionName;
        public int challengeRating = 1;

        public int totalStages;
        public int baseCount;
        public float countGrowth;
        public int maxCountPerStage = int.MaxValue;
        public float unitValue;
        public float rewardMarkup;
        public float rewardGrowth;
        public float rewardValueCapFactor = 1.5f;
        public float stageDeadlineDays;
        public float deadlineDaysPerStage;
        public IntRange stageIntervalTicksRange;

        public string signalChainCompleted;
        public string signalChainSettled;
        public string signalChainAllFailed;

        public int currentStage;
        public int stagesCompleted;
        private string activeStageSuccessSignal;
        private string activeStageFailSignal;
        private Quest activeSubquest;
        private bool started;
        private int nextStageTick = -1;

        public static int StageCount(int baseCount, float growth, int stage, int maxCount)
        {
            int n = Mathf.RoundToInt(baseCount * Mathf.Pow(growth, stage));
            return Mathf.Clamp(n, 1, Mathf.Max(1, maxCount));
        }

        public override string DescriptionPart => "ROCA_SupplyChain_Progress".Translate(stagesCompleted, totalStages);

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (State != QuestPartState.Enabled)
            {
                return;
            }
            if (!started && signal.tag == inSignalEnable)
            {
                started = true;
                GenerateStage();
                return;
            }
            if (activeStageSuccessSignal != null && signal.tag == activeStageSuccessSignal)
            {
                stagesCompleted++;
                currentStage++;
                activeSubquest = null;
                if (currentStage >= totalStages)
                {
                    Complete();
                    Find.SignalManager.SendSignal(new Signal(signalChainCompleted));
                    WorldComponent_ROCAStorage.Get?.Notify_ContractCompleted();
                }
                else
                {
                    ScheduleNextStage();
                }
                return;
            }
            if (activeStageFailSignal != null && signal.tag == activeStageFailSignal)
            {
                activeSubquest = null;
                nextStageTick = -1;
                Settle();
            }
        }

        private void Settle()
        {
            Complete();
            Find.SignalManager.SendSignal(new Signal(stagesCompleted > 0 ? signalChainSettled : signalChainAllFailed));
        }

        private void ScheduleNextStage()
        {
            int interval = stageIntervalTicksRange.RandomInRange;
            if (interval <= 0)
            {
                GenerateStage();
                return;
            }
            nextStageTick = Find.TickManager.TicksGame + interval;
            Messages.Message(
                ROCAQuestText.Resolve(ROCA_QuestDefOf.ROCA_SupplyChainLetters, "intervalMessage",
                    "issuerUnit", issuerUnit,
                    "days", ((float)interval / GenDate.TicksPerDay).ToString("0.#")),
                MessageTypeDefOf.NeutralEvent, false);
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (nextStageTick >= 0 && Find.TickManager.TicksGame >= nextStageTick)
            {
                nextStageTick = -1;
                GenerateStage();
            }
        }

        private void GenerateStage()
        {
            Map map = mapParent?.Map ?? Find.AnyPlayerHomeMap;
            if (map == null)
            {
                Settle();
                return;
            }

            int count = StageCount(baseCount, countGrowth, currentStage, maxCountPerStage);
            float rewardFactor = rewardMarkup * Mathf.Pow(rewardGrowth, currentStage);
            float contractValue = count * unitValue;
            float deadline = stageDeadlineDays + deadlineDaysPerStage * currentStage;

            activeStageSuccessSignal = $"Quest{quest.id}.Stage{currentStage}Success";
            activeStageFailSignal = $"Quest{quest.id}.Stage{currentStage}Fail";

            Slate slate = new Slate();
            slate.Set("map", map);
            slate.Set("category", category);
            slate.Set("categoryLabel", category.label);
            slate.Set("targetCount", count);
            slate.Set("stage", currentStage + 1);
            slate.Set("totalStages", totalStages);
            slate.Set("rewardValue", contractValue * rewardFactor);
            slate.Set("rewardFactor", rewardFactor);
            slate.Set("rewardValueCap", contractValue * rewardValueCapFactor);
            slate.Set("deadlineDays", deadline);
            slate.Set("stageSuccessSignal", activeStageSuccessSignal);
            slate.Set("stageFailSignal", activeStageFailSignal);
            slate.Set("issuerUnit", issuerUnit);
            slate.Set("issuerFactionName", issuerFactionName);
            slate.Set("challengeRating", challengeRating);

            activeSubquest = QuestUtility.GenerateQuestAndMakeAvailable(subquestDef, slate);
            if (activeSubquest == null)
            {
                Log.Error($"[ROCA] Failed to generate supply delivery subquest for quest {quest.id}, stage {currentStage + 1}.");
                Settle();
                return;
            }
            activeSubquest.parent = quest;
            // autoAccept: the stage letter comes from QuestPart_ROCASpawnSupplyPod when the pod lands.
            if (activeSubquest.State != QuestState.Ongoing)
            {
                QuestUtility.SendLetterQuestAvailable(activeSubquest);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref category, "category");
            Scribe_Defs.Look(ref subquestDef, "subquestDef");
            Scribe_Values.Look(ref issuerUnit, "issuerUnit");
            Scribe_Values.Look(ref issuerFactionName, "issuerFactionName");
            Scribe_Values.Look(ref challengeRating, "challengeRating", 1);
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_Values.Look(ref totalStages, "totalStages");
            Scribe_Values.Look(ref baseCount, "baseCount");
            Scribe_Values.Look(ref countGrowth, "countGrowth");
            Scribe_Values.Look(ref maxCountPerStage, "maxCountPerStage", int.MaxValue);
            Scribe_Values.Look(ref unitValue, "unitValue");
            Scribe_Values.Look(ref rewardMarkup, "rewardMarkup");
            Scribe_Values.Look(ref rewardGrowth, "rewardGrowth");
            Scribe_Values.Look(ref rewardValueCapFactor, "rewardValueCapFactor", 1.5f);
            Scribe_Values.Look(ref stageDeadlineDays, "stageDeadlineDays");
            Scribe_Values.Look(ref deadlineDaysPerStage, "deadlineDaysPerStage");
            Scribe_Values.Look(ref stageIntervalTicksRange, "stageIntervalTicksRange");
            Scribe_Values.Look(ref nextStageTick, "nextStageTick", -1);
            Scribe_Values.Look(ref signalChainCompleted, "signalChainCompleted");
            Scribe_Values.Look(ref signalChainSettled, "signalChainSettled");
            Scribe_Values.Look(ref signalChainAllFailed, "signalChainAllFailed");
            Scribe_Values.Look(ref currentStage, "currentStage");
            Scribe_Values.Look(ref stagesCompleted, "stagesCompleted");
            Scribe_Values.Look(ref activeStageSuccessSignal, "activeStageSuccessSignal");
            Scribe_Values.Look(ref activeStageFailSignal, "activeStageFailSignal");
            Scribe_References.Look(ref activeSubquest, "activeSubquest");
            Scribe_Values.Look(ref started, "started");
        }
    }
}
