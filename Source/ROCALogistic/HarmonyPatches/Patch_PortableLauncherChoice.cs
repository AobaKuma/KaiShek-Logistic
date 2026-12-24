using System.Collections.Generic;
using Fortified;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// FFF assumes one portable launcher per pawn and takes the first one worn. A pilot can wear one on the belt and another on the
    /// walker frame, so pick one that can fire at air targets: otherwise an order to shoot down a drop pod may go to a Javelin or an empty launcher.
    /// </summary>
    [HarmonyPatch(typeof(CompManPortableSAM), nameof(CompManPortableSAM.WornBy))]
    public static class Patch_PortableLauncherChoice
    {
        public static void Postfix(Pawn pawn, ref CompManPortableSAM __result)
        {
            if (__result == null || CanIntercept(__result))
            {
                return;
            }
            List<Apparel> worn = pawn.apparel.WornApparel;
            for (int i = 0; i < worn.Count; i++)
            {
                if (worn[i].GetComp<CompManPortableSAM>() is { } other && CanIntercept(other))
                {
                    __result = other;
                    return;
                }
            }
        }

        private static bool CanIntercept(CompManPortableSAM launcher) =>
            launcher.RemainingCharges > 0 && !launcher.OnCooldown && launcher.Props.interceptorSkyfaller != null
            && MissileRoleExtension.RoleOf(launcher.NextAmmoDef) != MissileRole.Strike;
    }
}
