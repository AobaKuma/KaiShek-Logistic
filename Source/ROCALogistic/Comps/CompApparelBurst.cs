using RimWorld;
using Verse;

namespace ROCALogistic
{
    /// <summary>Verb_LaunchProjectile that honours burstShotCount; the game's own always fires one round.</summary>
    public class Verb_LaunchProjectileBurst : Verb_LaunchProjectile
    {
        protected override int ShotsPerBurst => BurstShotCount;
    }

    /// <summary>Lets a weapon worn as apparel fire bursts: the game never ticks the verbs of worn apparel, so a burst stops after its first shot.
    /// The apparel needs tickerType Normal and a CompApparelVerbOwner (such as CompProperties_ApparelReloadable).</summary>
    public class CompApparelBurst : ThingComp
    {
        private CompApparelVerbOwner owner;

        public override void CompTick()
        {
            owner ??= parent.GetComp<CompApparelVerbOwner>();
            if (owner?.Wearer?.Spawned == true) { owner.VerbTracker.VerbsTick(); }
        }
    }
}
