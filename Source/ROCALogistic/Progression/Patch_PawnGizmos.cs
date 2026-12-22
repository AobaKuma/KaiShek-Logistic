using System.Collections.Generic;
using HarmonyLib;
using Verse;

namespace ROCALogistic.HarmonyPatches
{
    /// <summary>
    /// Adds the service record / support call gizmos to player soldiers.
    /// </summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    public static class Patch_Pawn_GetGizmos
    {
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, Pawn __instance)
        {
            foreach (Gizmo g in __result)
            {
                yield return g;
            }
            foreach (Gizmo g in ROCARankUtil.GetRankGizmos(__instance))
            {
                yield return g;
            }
        }
    }
}
