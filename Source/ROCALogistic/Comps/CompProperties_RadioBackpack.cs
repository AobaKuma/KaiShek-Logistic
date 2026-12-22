using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Apparel comp props for the worn radio set (背負式通訊電台).
    /// While worn it acts as a mobile orbital-trade beacon (goods within
    /// <see cref="tradeBeaconRadius"/> of the wearer become tradeable) and gives the
    /// wearer a gizmo that opens the comms menu from anywhere.
    /// </summary>
    public class CompProperties_RadioBackpack : CompProperties
    {
        /// <summary>Radius (cells) around the wearer treated as a trade beacon.</summary>
        public float tradeBeaconRadius = 8f;

        public CompProperties_RadioBackpack()
        {
            compClass = typeof(CompRadioBackpack);
        }
    }
}
