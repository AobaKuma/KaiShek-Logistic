using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    // ====================================================================== 倉儲入門流程 (DESIGN_WarehouseOnboarding.md)
    //
    // The garrison's storage orders come in stages, each teaching one thing: a pallet under a roof, a warehouse, a clean
    // warehouse that passes an inspection, cargo with a danger label. After that every order is open.

    public enum ROCAStorageStage : byte
    {
        /// <summary>No stage: every order of the DMC, and the garrison's once the player knows it all.</summary>
        Open,
        Trial,
        Regular,
        Certification,
        Dangerous,
    }

    /// <summary>What a storage order is like, apart from the storage standard. Given in the quest root, for each stage.</summary>
    public class ROCAStorageOrderTerms
    {
        public ROCAStorageStage stage = ROCAStorageStage.Open;
        public IntRange containerCount = new IntRange(1, 3);
        public FloatRange storageDays = new FloatRange(15f, 30f);
        /// <summary>Hours after the arrival during which badly stored cargo keeps its integrity.</summary>
        public float graceHours = 12f;
        public IntRange raidCount = new IntRange(0, 2);
        /// <summary>Variant B: chance that a raid goes for the cargo itself.</summary>
        public float cargoRaidChance = 0.5f;
        /// <summary>Variant A: chance that the issuer sends an inspector during the storage period.</summary>
        public float inspectionChance = 0.5f;
        /// <summary>Garrison version only.</summary>
        public int goodwillOnFail = -15;
        /// <summary>Garrison version: pays exactly this, instead of a choice of rewards worth the usual value.</summary>
        public List<ThingDefCountClass> fixedReward;
    }

    /// <summary>
    /// How far the player has come with storage orders, and the orders the garrison sends by itself until they know it all.
    /// Successful orders are counted in the quest log, so they also count for saves from before this component.
    /// </summary>
    public class WorldComponent_ROCAStorage : WorldComponent
    {
        private static readonly FloatRange DaysAfterContract = new FloatRange(3f, 5f);
        private static readonly FloatRange DaysAfterOrder = new FloatRange(4f, 8f);

        /// <summary>Handed over a garrison order of the strict standard after passing its inspection: the garrison no longer inspects every one.</summary>
        public bool certified;
        /// <summary>Handed over cargo with a danger label.</summary>
        public bool keptDangerous;
        /// <summary>The first supply contract has led to a storage order.</summary>
        private bool introduced;
        private bool nextFromContract;
        private int nextOrderTick = -1;

        public WorldComponent_ROCAStorage(World world) : base(world)
        {
        }

        public static WorldComponent_ROCAStorage Get => Find.World?.GetComponent<WorldComponent_ROCAStorage>();

        /// <summary>Storage orders handed over so far, the garrison's and the DMC's.</summary>
        public static int CompletedOrders => Find.QuestManager.QuestsListForReading.Count(q => q.State == QuestState.EndedSuccess && q.root?.root is QuestNode_Root_ROCALongStorage);

        /// <summary>The garrison has one storage order out at a time.</summary>
        public static bool GarrisonOrderOpen => Find.QuestManager.QuestsListForReading.Any(q => q.root == ROCA_StorageDefOf.ROCA_Garrison_LongStorage && !q.Historical);

        private void Schedule(FloatRange days, bool fromContract)
        {
            nextOrderTick = Find.TickManager.TicksGame + Mathf.RoundToInt(days.RandomInRange * GenDate.TicksPerDay);
            nextFromContract = fromContract;
        }

        public override void WorldComponentTick()
        {
            if (nextOrderTick < 0)
            {
                return;
            }
            int now = Find.TickManager.TicksGame;
            if (now >= nextOrderTick && now % GenDate.TicksPerHour == 0)
            {
                IssueOrder();
            }
        }

        /// <summary>Sends the scheduled order. While the garrison is hostile or there is no colony, it waits.</summary>
        public Quest IssueOrder()
        {
            if (GarrisonOrderOpen)
            {
                nextOrderTick = -1;
                return null;
            }
            Map map = WorldComponent_DMCMissions.TargetMap();
            if (map == null)
            {
                return null;
            }
            QuestScriptDef def = ROCA_StorageDefOf.ROCA_Garrison_LongStorage;
            Slate slate = new Slate();
            slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
            slate.Set("map", map);
            slate.Set(QuestNode_Root_ROCALongStorage.FromContractVar, nextFromContract);
            if (!def.CanRun(slate, map))
            {
                return null;
            }
            nextOrderTick = -1;
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
            QuestUtility.SendLetterQuestAvailable(quest);
            return quest;
        }

        /// <summary>A supply contract was completed. The first one gets the garrison to ask for storage, too.</summary>
        public void Notify_ContractCompleted()
        {
            if (!introduced && CompletedOrders == 0)
            {
                introduced = true;
                Schedule(DaysAfterContract, true);
            }
        }

        /// <summary>
        /// The garrison was added to an old save. It asks for storage without a supply contract first: the storyteller may take
        /// very long to draw one, above all with Royalty, where quests without royal favor all but stop at times.
        /// </summary>
        public void Notify_GarrisonAdded()
        {
            if (nextOrderTick < 0 && !(certified && keptDangerous))
            {
                introduced = true;
                Schedule(DaysAfterContract, false);
            }
        }

        /// <summary>A storage order was handed over. The quest has already ended.</summary>
        public void Notify_OrderSucceeded(QuestPart_ROCALongStorage order)
        {
            if (CompROCACargoHazards.For(order.containerDef) != null)
            {
                keptDangerous = true;
            }
            if (order.issuer == null)
            {
                return;
            }
            if (!certified && order.InspectionPassed && order.standard.key == ROCAStorageStandard.Strict)
            {
                certified = true;
                Find.LetterStack.ReceiveLetter("ROCA_Storage_CertifiedLabel".Translate(), "ROCA_Storage_CertifiedText".Translate(order.issuer.Name),
                    LetterDefOf.PositiveEvent, LookTargets.Invalid, order.issuer, order.quest);
            }
            if (!certified || !keptDangerous)
            {
                Schedule(DaysAfterOrder, false);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref certified, "certified");
            Scribe_Values.Look(ref keptDangerous, "keptDangerous");
            Scribe_Values.Look(ref introduced, "introduced");
            Scribe_Values.Look(ref nextFromContract, "nextFromContract");
            Scribe_Values.Look(ref nextOrderTick, "nextOrderTick", -1);
        }
    }
}
