using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// 戰傷救護 — stops the target's worst bleeding wound (heals it, or dresses the stump of a lost part), but inflicts
    /// crush damage scaled inversely to the medic's Medicine skill (a poor medic can kill the patient). That damage never bleeds.
    /// </summary>
    public class CompProperties_AbilityCombatFirstAid : CompProperties_AbilityEffect
    {
        public int minCrush = 1;   // crush inflicted at Medicine 20
        public int maxCrush = 12;  // crush inflicted at Medicine 0
        /// <summary>Must not leave bleeding injuries: vanilla's Crush cuts the skin, which bleeds like a gunshot.</summary>
        public DamageDef crushDamage;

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

            int skill = medic?.skills?.GetSkill(SkillDefOf.Medicine)?.Level ?? 0;
            float t = Mathf.Clamp01(skill / 20f);
            float dressing = Mathf.Lerp(0.3f, 1f, t);

            // Stop the single worst bleeding wound.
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
            if (worst is Hediff_MissingPart)
            {
                // A stump bleeds by the size of the lost part, not by severity, so healing does nothing to it.
                worst.Tended(dressing, 1f, 1);
            }
            else
            {
                worst?.Heal(worst.Severity + 1f);
            }

            // Inflict crush, scaled by inverse Medicine skill.
            int crush = Mathf.RoundToInt(Mathf.Lerp(Props.maxCrush, Props.minCrush, t));
            if (crush > 0)
            {
                HashSet<Hediff> before = patient.health.hediffSet.hediffs.ToHashSet();
                patient.TakeDamage(new DamageInfo(Props.crushDamage ?? DamageDefOf.Blunt, crush, 0f, -1f, medic));
                // It can still take off a finger or a toe: dressed on the spot, so first aid never opens a new bleeding wound.
                foreach (Hediff h in patient.health.hediffSet.hediffs.Where(h => h.Bleeding && !before.Contains(h)).ToList())
                {
                    h.Tended(dressing, 1f, 1);
                }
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
