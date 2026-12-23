using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Apparel comp props for the carried protective-mask pouch (面具攜行袋 T3-75).
    /// While the pouch is worn the colonist gains a "deploy / stow mask" toggle.
    /// Deploying takes <see cref="deploySeconds"/> seconds, then applies <see cref="hediffDef"/>,
    /// which both renders the mask on the head and grants its protection.
    /// </summary>
    public class CompProperties_MaskPouch : CompProperties
    {
        /// <summary>Hediff applied while the mask is deployed (carries the render node + stat offsets).</summary>
        public HediffDef hediffDef;

        /// <summary>Seconds to don the mask after the deploy toggle is pressed.</summary>
        public float deploySeconds = 9f;

        /// <summary>Wearers outside the player's faction don the mask by themselves when tox gas is this close (cells).</summary>
        public float autoDeployRadius = 4.9f;

        /// <summary>Optional gas that exists as things in cells (Combat Extended's black smoke); standing in it also counts.</summary>
        public ThingDef autoDeployGasThing;

        /// <summary>Seconds without tox gas nearby before such a wearer stows the mask again.</summary>
        public float autoStowSeconds = 20f;

        public CompProperties_MaskPouch()
        {
            compClass = typeof(CompMaskPouch);
        }
    }
}
