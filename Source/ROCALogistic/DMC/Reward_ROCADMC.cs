using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.Grammar;

namespace ROCALogistic
{
    [StaticConstructorOnStartup]
    internal static class RewardDMCTex
    {
        public static readonly Texture2D Merit = ContentFinder<Texture2D>.Get("UI/Commands/ROCA/Promote", false);
    }

    /// <summary>
    /// Shows the DMC front progress and merit a quest pays out in the quest window's reward row, next to the item
    /// rewards (like vanilla's goodwill reward). Display only: the payout reads the accepted
    /// option through <see cref="DMCRewardChoice.Chosen"/>, so this generates no quest parts.
    /// </summary>
    public class Reward_ROCADMC : Reward
    {
        public float front;
        public int merit;

        /// <summary>Share of the reward credited when no officer is on the site; 1 when the quest does not ask for one.</summary>
        public float noOfficerFactor = 1f;

        public override IEnumerable<GenUI.AnonymousStackElement> StackElements
        {
            get
            {
                Faction dmcFaction = WorldComponent_DMC.Get?.Faction;
                if (front != 0f)
                {
                    yield return QuestPartUtility.GetStandardRewardStackElement(
                        "ROCA_Reward_DMCFront".Translate(ROCA_DMCSettingsDef.FrontDegree(front)),
                        delegate (Rect r)
                        {
                            if (dmcFaction != null)
                            {
                                GUI.color = dmcFaction.Color;
                                GUI.DrawTexture(r, dmcFaction.def.FactionIcon);
                                GUI.color = Color.white;
                            }
                        },
                        () => Tip("ROCA_Reward_DMCFrontTip".Translate(ROCA_DMCSettingsDef.FrontDegree(front), CurrentFront())));
                }
                if (merit > 0)
                {
                    yield return QuestPartUtility.GetStandardRewardStackElement(
                        "ROCA_Reward_DMCMerit".Translate(merit.ToString("+0")),
                        delegate (Rect r)
                        {
                            if (RewardDMCTex.Merit != null)
                            {
                                GUI.DrawTexture(r, RewardDMCTex.Merit);
                            }
                        },
                        () => Tip("ROCA_Reward_DMCMeritTip".Translate(merit, WorldComponent_DMC.Get?.merit ?? 0)));
                }
            }
        }

        private string Tip(TaggedString main)
        {
            if (noOfficerFactor < 1f)
            {
                main += "\n\n" + "ROCA_Reward_DMCNoOfficerTip".Translate(noOfficerFactor.ToStringPercent());
            }
            return main.Resolve();
        }

        private static string CurrentFront()
        {
            WorldComponent_DMC dmc = WorldComponent_DMC.Get;
            return dmc == null ? "?" : dmc.front.ToString("0");
        }

        public override void InitFromValue(float rewardValue, RewardsGeneratorParams parms, out float valueActuallyUsed)
        {
            valueActuallyUsed = 0f;
        }

        public override IEnumerable<QuestPart> GenerateQuestParts(int index, RewardsGeneratorParams parms, string customLetterLabel,
            string customLetterText, RulePack customLetterLabelRules, RulePack customLetterTextRules)
        {
            yield break;
        }

        public override string GetDescription(RewardsGeneratorParams parms)
        {
            return "ROCA_Reward_DMCDescription".Translate(ROCA_DMCSettingsDef.FrontDegree(front), merit).Resolve();
        }

        public override string ToString() => GetType().Name + " (front=" + front + ", merit=" + merit + ")";

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref front, "front");
            Scribe_Values.Look(ref merit, "merit");
            Scribe_Values.Look(ref noOfficerFactor, "noOfficerFactor", 1f);
        }

        /// <summary>
        /// Adds the reward to every choice of the quest's reward choice part, so it shows whichever option is picked.
        /// A quest that rolled no item rewards gets a single-choice part holding only this one.
        /// </summary>
        public static void AttachTo(Quest quest, float front, int merit, float noOfficerFactor)
        {
            if (quest == null || (front == 0f && merit <= 0))
            {
                return;
            }
            List<QuestPart_Choice> choiceParts = quest.PartsListForReading.OfType<QuestPart_Choice>().ToList();
            if (choiceParts.Count == 0)
            {
                QuestPart_Choice part = new QuestPart_Choice();
                part.choices.Add(new QuestPart_Choice.Choice());
                quest.AddPart(part);
                choiceParts.Add(part);
            }
            foreach (QuestPart_Choice.Choice choice in choiceParts.SelectMany(p => p.choices))
            {
                choice.rewards.Add(new Reward_ROCADMC { front = front, merit = merit, noOfficerFactor = noOfficerFactor });
            }
        }
    }
}
