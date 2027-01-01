using Fortified;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Where the flame of a projectile with FFF's CompAfterBurner starts, in cells behind its centre. Without it the flame starts at the
    /// centre and covers a long missile. Keep it at the tail of the picture: see graphicData/drawSize.
    /// </summary>
    public class TailExhaustExtension : DefModExtension
    {
        public float distance;
    }

    [HarmonyPatch(typeof(CompAfterBurner), nameof(CompAfterBurner.ThrowExhaust))]
    public static class Patch_TailExhaust
    {
        public static void Prefix(CompAfterBurner __instance, ref Vector3 drawPos)
        {
            if (__instance.parent is Projectile missile && missile.def.GetModExtension<TailExhaustExtension>() is TailExhaustExtension tail)
            {
                // The flame is made before the missile makes this tick's move, and both are drawn after it.
                float behind = tail.distance - missile.def.projectile.SpeedTilesPerTick;
                drawPos -= (missile.ExactRotation * Vector3.forward).Yto0().normalized * behind;
            }
        }
    }
}
