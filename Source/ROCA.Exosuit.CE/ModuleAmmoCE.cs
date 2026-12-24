using CombatExtended;
using Exosuit;
using Exosuit.CE;
using Verse;

namespace ROCAExosuit.CE
{
    /// <summary><see cref="AsyncShootVerb_ModuleAmmo"/> for Combat Extended.</summary>
    public class AsyncShootVerbCE_ModuleAmmo : AsyncShootVerbCE
    {
        private CompModuleAmmo Ammo => turretComp?.parent.GetComp<CompModuleAmmo>();

        public override float EffectiveRange => state == VerbState.Bursting || Ammo?.RemainingCharges != 0 ? base.EffectiveRange : 0f;

        public override void OrderForceTarget(LocalTargetInfo target)
        {
            if (Ammo?.CheckLoaded(true) != false)
            {
                base.OrderForceTarget(target);
            }
        }

        public override bool TryCastShot() => ModuleAmmoUtility.Fire(Ammo, burstShotsLeft == ShotsPerBurst, base.TryCastShot);
    }

    /// <summary><see cref="Verb_ShootModuleAmmo"/> for Combat Extended. The gun has no magazine of its own.</summary>
    public class Verb_ShootCEModuleAmmo : Verb_ShootCE
    {
        private CompModuleAmmo Ammo => EquipmentSource?.GetComp<CompApparelForcedWeapon>()?.ParentComp?.parent.GetComp<CompModuleAmmo>();

        public override bool Available() => base.Available() && (state == VerbState.Bursting || Ammo?.RemainingCharges != 0);

        public override bool ValidateTarget(LocalTargetInfo target, bool showMessages = true) =>
            Ammo?.CheckLoaded(showMessages) != false && base.ValidateTarget(target, showMessages);

        public override bool TryCastShot() => ModuleAmmoUtility.Fire(Ammo, burstShotsLeft == ShotsPerBurst, base.TryCastShot);
    }
}
