using Fortified;
using RimWorld;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Reactive armour built into a pawn. FFF's damage blocker only works on worn apparel: nothing calls it when it sits on the pawn itself,
    /// and its self-damage looks for a wearer. This makes the same settings work for a vehicle.
    /// XML: Fortified.CompProperties_DamageBlocker with this as compClass.
    /// </summary>
    public class CompReactiveArmor : Comp_DamageBlocker
    {
        private bool detonating;

        public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            base.PostPreApplyDamage(ref dinfo, out absorbed);
            if (absorbed || detonating || parent is not Pawn pawn)
            {
                return;
            }
            int before = CurrentCharges;
            HandlePreApplyDamage(ref dinfo, out absorbed);
            if (CurrentCharges >= before)
            {
                return;
            }
            CompProperties_DamageBlocker p = (CompProperties_DamageBlocker)props;
            if (pawn.Spawned && !p.aboveThresholdTextKey.NullOrEmpty())
            {
                MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, p.aboveThresholdTextKey.Translate());
            }
            if (p.eraOnConsumeCharge)
            {
                detonating = true;
                try { DamageBlockerUtility.ApplyERAEntries(p.eraEntries, pawn); }
                finally { detonating = false; }
            }
        }
    }
}
