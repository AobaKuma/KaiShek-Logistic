using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// A transport that lands and leaves in the direction it faces. The curves in the def describe one facing east; west is their
    /// mirror image, north and south fly straight without tilting. Vanilla's PassengerShuttleIncoming does the same but only
    /// carries a Building_PassengerShuttle.
    /// </summary>
    public class LiaisonTransportIncoming : ShuttleIncoming
    {
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!respawningAfterLoad && !BeingTransportedOnGravship)
            {
                angle = LiaisonTransportFlight.Angle(angle, Rotation, Rotation.Opposite);
            }
        }

        protected override void GetDrawPositionAndRotation(ref Vector3 drawLoc, out float extraRotation)
        {
            base.GetDrawPositionAndRotation(ref drawLoc, out extraRotation);
            angle = LiaisonTransportFlight.Angle(angle, Rotation, Rotation.Opposite);
            extraRotation = LiaisonTransportFlight.Tilt(extraRotation, Rotation);
        }

        public override float DrawAngle() => LiaisonTransportFlight.Tilt(base.DrawAngle(), Rotation);
    }

    /// <inheritdoc cref="LiaisonTransportIncoming"/>
    public class LiaisonTransportLeaving : FlyShipLeaving
    {
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!respawningAfterLoad && !BeingTransportedOnGravship)
            {
                angle = LiaisonTransportFlight.Angle(angle, Rotation, Rotation);
            }
        }

        protected override void GetDrawPositionAndRotation(ref Vector3 drawLoc, out float extraRotation)
        {
            base.GetDrawPositionAndRotation(ref drawLoc, out extraRotation);
            angle = LiaisonTransportFlight.Angle(angle, Rotation, Rotation);
            extraRotation = LiaisonTransportFlight.Tilt(extraRotation, Rotation);
        }

        public override float DrawAngle() => LiaisonTransportFlight.Tilt(base.DrawAngle(), Rotation);
    }

    internal static class LiaisonTransportFlight
    {
        /// <param name="east">Where the ship is, seen from its landing spot, when facing east.</param>
        /// <param name="side">The side of the landing spot it flies on.</param>
        public static float Angle(float east, Rot4 facing, Rot4 side) =>
            facing == Rot4.East ? east : facing == Rot4.West ? -east : side.AsAngle;

        public static float Tilt(float east, Rot4 facing) =>
            facing == Rot4.East ? east : facing == Rot4.West ? -east : 0f;
    }
}
