using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// 快反射擊 — self buff usable only while holding a ROCA_Gun. Speeds aiming for a short
    /// time at the cost of weapon durability (rough handling).
    /// </summary>
    public class CompProperties_AbilityQuickFire : CompProperties_AbilityEffect
    {
        public HediffDef hediffDef;
        public int durationTicks = 600;
        public int weaponHpCost = 10;
        public string requiredWeaponTag = "ROCA_Gun";

        public CompProperties_AbilityQuickFire()
        {
            compClass = typeof(CompAbilityEffect_QuickFire);
        }
    }

    public class CompAbilityEffect_QuickFire : CompAbilityEffect
    {
        public new CompProperties_AbilityQuickFire Props => (CompProperties_AbilityQuickFire)props;

        private bool HasRequiredWeapon =>
            parent.pawn.equipment?.Primary?.def.weaponTags?.Contains(Props.requiredWeaponTag) ?? false;

        // The ability casts on click with no targeting step, so the weapon requirement shows on the button.
        public override bool GizmoDisabled(out string reason)
        {
            if (!HasRequiredWeapon)
            {
                reason = "ROCA_QuickFire_NeedWeapon".Translate();
                return true;
            }
            return base.GizmoDisabled(out reason);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn p = parent.pawn;
            if (Props.hediffDef != null)
            {
                ROCAAbilityUtil.GiveOrRefreshHediff(p, Props.hediffDef, Props.durationTicks);
            }
            ThingWithComps weapon = p.equipment?.Primary;
            if (weapon != null && Props.weaponHpCost > 0 && weapon.def.useHitPoints)
            {
                weapon.HitPoints = Mathf.Max(1, weapon.HitPoints - Props.weaponHpCost);
            }
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest) => Valid(target);

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            bool ok = HasRequiredWeapon;
            if (!ok && throwMessages)
            {
                Messages.Message("ROCA_QuickFire_NeedWeapon".Translate(), parent.pawn, MessageTypeDefOf.RejectInput, historical: false);
            }
            return ok;
        }
    }
}
