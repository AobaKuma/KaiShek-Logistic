using System.Collections.Generic;
using Exosuit;
using Mechsuit;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCAExosuit
{
    /// <summary>Ammunition of a gun module, one charge per burst. Reloaded like any other reloadable apparel: by the pilot, or at the gantry.</summary>
    public class CompProperties_ModuleAmmo : CompProperties_ApparelReloadable
    {
        public CompProperties_ModuleAmmo()
        {
            compClass = typeof(CompModuleAmmo);
        }

        public override void ResolveReferences(ThingDef parentDef)
        {
            base.ResolveReferences(parentDef);
            chargeNoun = "ROCA_ModuleAmmo_Burst".Translate();
        }
    }

    /// <summary>Only counts rounds. The gun's verb belongs to the turret or to the weapon in hand, so this component offers none of its own.</summary>
    public class CompModuleAmmo : CompApparelReloadable, IVerbOwner
    {
        private static readonly List<VerbProperties> NoVerbs = new List<VerbProperties>();

        List<VerbProperties> IVerbOwner.VerbProperties => NoVerbs;

        List<Tool> IVerbOwner.Tools => null;

        public override IEnumerable<Gizmo> CompGetWornGizmosExtra()
        {
            foreach (Gizmo g in base.CompGetWornGizmosExtra())
            {
                yield return g;
            }
            if (Wearer?.Faction == Faction.OfPlayer)
            {
                yield return new Gizmo_ModuleAmmo(this);
            }
        }

        /// <summary>Whether the gun may fire; tells the player what is missing if not.</summary>
        public bool CheckLoaded(bool showMessage)
        {
            if (RemainingCharges > 0)
            {
                return true;
            }
            if (showMessage)
            {
                Messages.Message(DisabledReason(MinAmmoNeeded(true), MaxAmmoNeeded(true)), Wearer, MessageTypeDefOf.RejectInput, historical: false);
            }
            return false;
        }
    }

    /// <summary>The walker frame's turret verb, paying one charge at the first shot of a burst.</summary>
    public class AsyncShootVerb_ModuleAmmo : AsyncShootVerb
    {
        private CompModuleAmmo Ammo => turretComp?.parent.GetComp<CompModuleAmmo>();

        /// <summary>With no range the mount looks for no targets while it is empty.</summary>
        public override float EffectiveRange => state == VerbState.Bursting || Ammo?.RemainingCharges != 0 ? base.EffectiveRange : 0f;

        public override void OrderForceTarget(LocalTargetInfo target)
        {
            if (Ammo?.CheckLoaded(true) != false)
            {
                base.OrderForceTarget(target);
            }
        }

        public override bool TryCastShot() => ModuleAmmoUtility.Fire(Ammo, burstShotsLeft == BurstShotCount, base.TryCastShot);
    }

    /// <summary>A module weapon in the pilot's hands, fed from the module it belongs to.</summary>
    public class Verb_ShootModuleAmmo : Verb_Shoot
    {
        private CompModuleAmmo Ammo => EquipmentSource?.GetComp<CompApparelForcedWeapon>()?.ParentComp?.parent.GetComp<CompModuleAmmo>();

        public override bool Available() => base.Available() && (state == VerbState.Bursting || Ammo?.RemainingCharges != 0);

        public override bool ValidateTarget(LocalTargetInfo target, bool showMessages = true) =>
            Ammo?.CheckLoaded(showMessages) != false && base.ValidateTarget(target, showMessages);

        protected override bool TryCastShot() => ModuleAmmoUtility.Fire(Ammo, burstShotsLeft == ShotsPerBurst, base.TryCastShot);
    }

    public static class ModuleAmmoUtility
    {
        public static bool Fire(CompModuleAmmo ammo, bool firstShot, System.Func<bool> shoot)
        {
            if (firstShot && ammo?.RemainingCharges == 0)
            {
                return false;
            }
            bool fired = shoot();
            if (fired && firstShot)
            {
                ammo?.UsedOnce();
            }
            return fired;
        }
    }

    [StaticConstructorOnStartup]
    public class Gizmo_ModuleAmmo : Gizmo
    {
        private static readonly Texture2D Full = SolidColorMaterials.NewSolidColorTexture(new Color(0.35f, 0.35f, 0.2f));
        private static readonly Texture2D Empty = SolidColorMaterials.NewSolidColorTexture(Color.clear);

        private readonly CompModuleAmmo ammo;

        public Gizmo_ModuleAmmo(CompModuleAmmo ammo)
        {
            this.ammo = ammo;
        }

        public override float GetWidth(float maxWidth) => 140f;

        public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
        {
            Rect outer = new Rect(topLeft.x, topLeft.y, GetWidth(maxWidth), Height);
            Widgets.DrawWindowBackground(outer);
            Rect inner = outer.ContractedBy(6f);
            Text.Font = GameFont.Tiny;
            Widgets.Label(inner.TopHalf(), ammo.parent.LabelNoParenthesisCap);
            Rect bar = inner.BottomHalf();
            Widgets.FillableBar(bar, (float)ammo.RemainingCharges / ammo.MaxCharges, Full, Empty, doBorder: false);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(bar, ammo.LabelRemaining);
            Text.Anchor = TextAnchor.UpperLeft;
            TooltipHandler.TipRegion(outer, "ROCA_ModuleAmmo_Tip".Translate(ammo.Props.ammoCountPerCharge, ammo.AmmoDef.label));
            return new GizmoResult(GizmoState.Clear);
        }
    }
}
