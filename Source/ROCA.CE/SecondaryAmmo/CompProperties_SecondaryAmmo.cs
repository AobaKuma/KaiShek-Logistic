using System.Collections.Generic;
using CombatExtended;
using Verse;

namespace ROCALogistic.CE
{
    /// <summary>
    /// A second launcher on a CE gun (e.g. an underbarrel grenade launcher) with its own ammo set,
    /// magazine and verb. A gizmo switches the gun between the two.
    /// </summary>
    public class CompProperties_SecondaryAmmo : CompProperties
    {
        public CompProperties_AmmoUser secondaryAmmoProps;

        public VerbPropertiesCE secondaryVerb;

        /// <summary>Bulk factor applied to the ammo loaded in the inactive launcher.</summary>
        public float loadedAmmoBulkFactor;

        public bool showSecondaryAmmoStat = true;

        public string mainCommandIcon = DefaultIcon;

        public string secondaryCommandIcon = DefaultIcon;

        public string mainWeaponLabel = "";

        public string secondaryWeaponLabel = "";

        public string description = "";

        private const string DefaultIcon = "UI/Buttons/Reload";

        public CompProperties_SecondaryAmmo()
        {
            compClass = typeof(CompSecondaryAmmo);
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef))
            {
                yield return error;
            }
            if (secondaryAmmoProps?.ammoSet == null)
            {
                yield return "secondaryAmmoProps with an ammoSet is required.";
            }
            else if (secondaryAmmoProps.ammoSet.ammoTypes.NullOrEmpty())
            {
                yield return $"secondary ammo set {secondaryAmmoProps.ammoSet.defName} has no ammo types.";
            }
            if (secondaryVerb == null)
            {
                yield return "secondaryVerb is required.";
            }
            if (parentDef.GetCompProperties<CompProperties_AmmoUser>() == null)
            {
                yield return "requires CombatExtended.CompProperties_AmmoUser on the same weapon.";
            }
        }
    }
}
