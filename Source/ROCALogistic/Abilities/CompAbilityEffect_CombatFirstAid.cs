using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// 戰傷救護 — fully heals the target's worst bleeding wound, but inflicts crush damage
    /// scaled inversely to the medic's Medicine skill (a poor medic can kill the patient).
    /// </summary>
    public class CompProperties_AbilityCombatFirstAid : CompProperties_AbilityEffect
    {
        public int minCrush = 1;   // crush inflicted at Medicine 20
        public int maxCrush = 12;  // crush inflicted at Medicine 0

        public CompProperties_AbilityCombatFirstAid()
        {
            compClass = typeof(CompAbilityEffect_CombatFirstAid);
        }
    }

    public class CompAbilityEffect_CombatFirstAid : CompAbilityEffect
    {
        public new CompProperties_AbilityCombatFirstAid Props => (CompProperties_AbilityCombatFirstAid)props;

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn patient = target.Pawn;
            if (patient == null || patient.health == null)
            {
                return;
            }
            Pawn medic = parent.pawn;

            // Heal the single worst bleeding wound.
            Hediff worst = null;
            float worstRate = 0f;
            foreach (Hediff h in patient.health.hediffSet.hediffs)
            {
                if (h.Bleeding && h.BleedRate > worstRate)
                {
                    worstRate = h.BleedRate;
                    worst = h;
                }
            }
            if (worst != null)
            {
                worst.Heal(worst.Severity + 1f);
            }

            // Inflict crush, scaled by inverse Medicine skill.
            int skill = medic?.skills?.GetSkill(SkillDefOf.Medicine)?.Level ?? 0;
            float t = Mathf.Clamp01(skill / 20f);
            int crush = Mathf.RoundToInt(Mathf.Lerp(Props.maxCrush, Props.minCrush, t));
            if (crush > 0)
            {
                patient.TakeDamage(new DamageInfo(DamageDefOf.Crush, crush, 0f, -1f, medic));
            }

            Messages.Message("ROCA_FirstAid_Done".Translate(medic.LabelShortCap, patient.LabelShortCap),
                patient, MessageTypeDefOf.NeutralEvent, historical: false);
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest)
        {
            return Valid(target);
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Pawn p = target.Pawn;
            if (p == null || p.health == null)
            {
                return false;
            }
            if (p.health.hediffSet.BleedRateTotal <= 0f)
            {
                if (throwMessages)
                {
                    Messages.Message("ROCA_FirstAid_NoBleed".Translate(p.LabelShortCap),
                        p, MessageTypeDefOf.RejectInput, historical: false);
                }
                return false;
            }
            return true;
        }
    }
}
