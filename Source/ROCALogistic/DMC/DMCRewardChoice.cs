using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>One way the DMC can pay for a mission, as a share of its standard front and merit.</summary>
    public class DMCRewardOption
    {
        public float front = 1f;
        public float merit = 1f;

        /// <summary>The front and merit given up are paid out as supplies instead.</summary>
        public bool supplies;
    }

    /// <summary>
    /// Builds the vanilla "accept for" reward choice of a DMC mission from ROCA_DMC_Settings.missionRewardOptions.
    /// Front and merit are credited from the option that was picked (<see cref="Chosen"/>); supplies are dropped by the
    /// vanilla drop pod part when the success signal fires.
    /// </summary>
    public static class DMCRewardChoice
    {
        private const float MinSupplyValue = 200f;

        /// <summary>Sent just before a DMC mission ends in success, while its quest parts still listen.</summary>
        public static string SuccessSignal(Quest quest) => "Quest" + quest.id + ".dmcMissionSuccess";

        public static void Add(Quest quest, Map map, float front, int merit, string inSignal, float noOfficerFactor = 1f, bool campLoot = false)
        {
            if (front <= 0f && merit <= 0)
            {
                return;
            }
            Slate slate = QuestGen.slate;
            if (map != null && slate.Get<Map>("map") == null)
            {
                slate.Set("map", map);
            }
            ROCA_DMCSettingsDef settings = ROCA_DMCSettingsDef.Settings;
            QuestPart_Choice part = new QuestPart_Choice { inSignalChoiceUsed = inSignal };
            foreach (DMCRewardOption option in settings.missionRewardOptions)
            {
                QuestPart_Choice.Choice choice = new QuestPart_Choice.Choice();
                Reward_ROCADMC reward = new Reward_ROCADMC
                {
                    front = Mathf.Round(front * option.front),
                    merit = Mathf.RoundToInt(merit * option.merit),
                    noOfficerFactor = noOfficerFactor,
                };
                bool supplies = option.supplies && slate.Get<Map>("map") != null;
                if (!supplies && part.choices.Any(c => c.rewards.OfType<Reward_ROCADMC>().Any(r => r.front == reward.front && r.merit == reward.merit)))
                {
                    continue; // too small a reward for this option to differ
                }
                choice.rewards.Add(reward);
                if (supplies)
                {
                    float givenUp = Mathf.Max(0f, front - reward.front) + Mathf.Max(0f, merit - reward.merit);
                    AddSupplies(quest, choice, givenUp * settings.missionRewardSilverPerPoint, inSignal);
                }
                if (campLoot)
                {
                    choice.rewards.Add(new Reward_CampLoot());
                }
                part.choices.Add(choice);
            }
            quest.AddPart(part);
        }

        private static void AddSupplies(Quest quest, QuestPart_Choice.Choice choice, float value, string inSignal)
        {
            Slate slate = QuestGen.slate;
            Slate.VarRestoreInfo restore = slate.GetRestoreInfo("inSignal");
            slate.Set("inSignal", inSignal);
            try
            {
                RewardsGeneratorParams parms = default;
                Reward_Items items = new Reward_Items();
                float target = Mathf.Max(MinSupplyValue, value * Find.Storyteller.difficulty.EffectiveQuestRewardValueFactor);
                items.InitFromValue(target, parms, out float used);
                TopUpWithSilver(items.items, target - used);
                choice.rewards.Add(items);
                foreach (QuestPart p in items.GenerateQuestParts(0, parms, null, null, null, null))
                {
                    quest.AddPart(p);
                    choice.questParts.Add(p);
                }
            }
            finally
            {
                slate.Restore(restore);
            }
        }

        /// <summary>The vanilla item generator can land far below its target value; make up the rest in silver.</summary>
        private static void TopUpWithSilver(List<Thing> items, float missing)
        {
            int silver = Mathf.RoundToInt(missing / ThingDefOf.Silver.BaseMarketValue);
            if (silver < 20)
            {
                return;
            }
            while (silver > 0)
            {
                Thing stack = ThingMaker.MakeThing(ThingDefOf.Silver);
                stack.stackCount = Mathf.Min(silver, ThingDefOf.Silver.stackLimit);
                silver -= stack.stackCount;
                items.Add(stack);
            }
        }

        /// <summary>The front and merit of the option the player accepted the quest for; null for quests from older saves.</summary>
        public static Reward_ROCADMC Chosen(Quest quest) =>
            quest?.PartsListForReading.OfType<QuestPart_Choice>().Select(p => p.choices.FirstOrDefault()?.rewards.OfType<Reward_ROCADMC>().FirstOrDefault())
                .FirstOrDefault(r => r != null);
    }
}
