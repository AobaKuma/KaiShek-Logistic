using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Grammar;

namespace ROCALogistic
{
    /// <summary>A reward that is only displayed in the quest's reward row; the quest's own parts hand it out.</summary>
    public abstract class Reward_ROCADisplay : Reward
    {
        public override void InitFromValue(float rewardValue, RewardsGeneratorParams parms, out float valueActuallyUsed)
        {
            valueActuallyUsed = 0f;
        }

        public override IEnumerable<QuestPart> GenerateQuestParts(int index, RewardsGeneratorParams parms, string customLetterLabel,
            string customLetterText, RulePack customLetterLabelRules, RulePack customLetterTextRules)
        {
            yield break;
        }

        /// <summary>Gives the quest a reward row with a single option.</summary>
        public static void AddRow(Quest quest, Reward reward)
        {
            QuestPart_Choice part = new QuestPart_Choice();
            QuestPart_Choice.Choice choice = new QuestPart_Choice.Choice();
            choice.rewards.Add(reward);
            part.choices.Add(choice);
            quest.AddPart(part);
        }
    }

    /// <summary>The new rank a course or conferral ends in, and the skill the course teaches.</summary>
    public class Reward_ROCAPromotion : Reward_ROCADisplay
    {
        public string pawnName;
        public string rankLabel;

        /// <summary>Above 0: days credited toward the time in rank instead of a promotion.</summary>
        public int creditDays;
        public SkillDef skill;
        public float skillXp;

        public override IEnumerable<GenUI.AnonymousStackElement> StackElements
        {
            get
            {
                yield return QuestPartUtility.GetStandardRewardStackElement(creditDays > 0 ? "ROCA_Reward_Credit".Translate(creditDays) : "ROCA_Reward_Promotion".Translate(rankLabel),
                    (Rect r) =>
                    {
                        if (RewardDMCTex.Merit != null)
                        {
                            GUI.DrawTexture(r, RewardDMCTex.Merit);
                        }
                    },
                    () => GetDescription(default));
                if (skill != null && skillXp > 0f)
                {
                    yield return QuestPartUtility.GetStandardRewardStackElement("ROCA_Reward_SkillXp".Translate(skill.LabelCap, skillXp.ToString("0")),
                        (Rect r) => GUI.DrawTexture(r, DefDatabase<ThingDef>.GetNamedSilentFail("TextBook")?.uiIcon ?? BaseContent.WhiteTex),
                        () => "ROCA_Reward_SkillXpTip".Translate(pawnName, skill.label, skillXp.ToString("0")).Resolve());
                }
            }
        }

        public override string GetDescription(RewardsGeneratorParams parms) =>
            (creditDays > 0 ? "ROCA_Reward_CreditTip".Translate(pawnName, creditDays) : "ROCA_Reward_PromotionTip".Translate(pawnName, rankLabel)).Resolve();

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref pawnName, "pawnName");
            Scribe_Values.Look(ref rankLabel, "rankLabel");
            Scribe_Values.Look(ref creditDays, "creditDays");
            Scribe_Defs.Look(ref skill, "skill");
            Scribe_Values.Look(ref skillXp, "skillXp");
        }
    }

    /// <summary>The payment for one supply delivery. The final amount follows the goods actually handed over.</summary>
    public class Reward_ROCAPayment : Reward_ROCADisplay
    {
        public float value;

        public override IEnumerable<GenUI.AnonymousStackElement> StackElements
        {
            get
            {
                yield return QuestPartUtility.GetStandardRewardStackElement("ROCA_Reward_Payment".Translate(value.ToStringMoney("F0")),
                    (Rect r) => GUI.DrawTexture(r, ThingDefOf.Silver.uiIcon), () => GetDescription(default));
            }
        }

        public override string GetDescription(RewardsGeneratorParams parms) => "ROCA_Reward_PaymentTip".Translate(value.ToStringMoney("F0")).Resolve();

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref value, "value");
        }
    }
}
