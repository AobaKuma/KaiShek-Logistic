using CombatExtended;
using RimWorld;
using Verse;

namespace ROCALogistic.CE
{
    // Stat parts patched onto Mass / MagazineCapacity / ReloadTime by 1.7/CombatExtended/Patches/General.xml.

    internal static class SecondaryAmmoStatUtility
    {
        /// <summary>The comp, only when the gun keeps a separate magazine for its second launcher.</summary>
        public static CompSecondaryAmmo SeparateAmmoComp(StatRequest req)
        {
            CompSecondaryAmmo comp = req.HasThing ? req.Thing.TryGetComp<CompSecondaryAmmo>() : null;
            return comp != null && !comp.IsSharedAmmo ? comp : null;
        }
    }

    /// <summary>Adds the mass (and scaled bulk) of the ammo parked in the launcher that is not in use.</summary>
    public class StatPart_LoadedSecondaryAmmo : StatPart
    {
        public override void TransformValue(StatRequest req, ref float val)
        {
            if (TryGetValue(req, out float num))
            {
                val += num;
            }
        }

        public override string ExplanationPart(StatRequest req)
        {
            return TryGetValue(req, out float num)
                ? "CE_StatsReport_LoadedAmmo".Translate() + ": " + parentStat.ValueToString(num)
                : null;
        }

        private bool TryGetValue(StatRequest req, out float num)
        {
            num = 0f;
            CompSecondaryAmmo comp = SecondaryAmmoStatUtility.SeparateAmmoComp(req);
            if (comp?.InactiveAmmo == null)
            {
                return false;
            }
            num = comp.InactiveAmmo.GetStatValueAbstract(parentStat) * comp.InactiveMagCount;
            if (parentStat == CE_StatDefOf.Bulk)
            {
                num *= comp.Props.loadedAmmoBulkFactor;
            }
            return num != 0f;
        }
    }

    /// <summary>Magazine capacity of the second launcher while it is selected.</summary>
    public class StatPart_SecondaryMagazineCapacity : StatPart
    {
        public override void TransformValue(StatRequest req, ref float val)
        {
            CompSecondaryAmmo comp = SecondaryAmmoStatUtility.SeparateAmmoComp(req);
            if (comp != null && comp.IsSecondaryAmmoSelected)
            {
                val = comp.Props.secondaryAmmoProps.magazineSize;
            }
        }

        public override string ExplanationPart(StatRequest req) => null;
    }

    /// <summary>Reload time of the second launcher while it is selected.</summary>
    public class StatPart_SecondaryReloadTime : StatPart
    {
        public override void TransformValue(StatRequest req, ref float val)
        {
            CompSecondaryAmmo comp = SecondaryAmmoStatUtility.SeparateAmmoComp(req);
            if (comp != null && comp.IsSecondaryAmmoSelected)
            {
                val = comp.Props.secondaryAmmoProps.reloadTime;
            }
        }

        public override string ExplanationPart(StatRequest req) => null;
    }
}
