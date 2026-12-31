using Fortified;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Main gun on a hull that several pawn kinds use at different sizes and colours: the offsets are given for one size, the default weapon follows the hull's size and wears its colour.
    /// The comp itself stays the framework's.
    /// </summary>
    public class CompProperties_HullWeapon : CompProperties_VehicleWeapon
    {
        /// <summary>drawSize of the body that the offsets and the weapon's drawSize were measured on.</summary>
        public float hullDrawSize = 1f;

        public static bool TryGet(CompVehicleWeapon comp, out Graphic body, out float scale)
        {
            body = comp.Props is CompProperties_HullWeapon ? comp.pawn.Drawer.renderer.BodyGraphic : null;
            scale = body == null ? 1f : body.drawSize.x / ((CompProperties_HullWeapon)comp.Props).hullDrawSize;
            return body != null;
        }
    }

    [HarmonyPatch(typeof(CompVehicleWeapon), nameof(CompVehicleWeapon.GetOffsetByRot))]
    public static class Patch_HullWeapon_Offset
    {
        public static void Postfix(CompVehicleWeapon __instance, ref Vector3 __result)
        {
            if (CompProperties_HullWeapon.TryGet(__instance, out _, out float scale)) { __result *= scale; }
        }
    }

    [HarmonyPatch(typeof(CompVehicleWeapon), nameof(CompVehicleWeapon.TurretGraphicFor))]
    public static class Patch_HullWeapon_Graphic
    {
        public static void Postfix(CompVehicleWeapon __instance, Thing weapon, ref Graphic __result)
        {
            // Another weapon (from an old save) keeps its own look.
            if (weapon.def != __instance.Props.defaultWeapon || !CompProperties_HullWeapon.TryGet(__instance, out Graphic body, out float scale)) { return; }
            // From the def: the thing's own graphic is wrapped in a Graphic_RandomRotated, which cannot be copied.
            GraphicData gun = weapon.def.graphicData;
            __result = GraphicDatabase.Get(gun.graphicClass, gun.texPath, (gun.shaderType ?? ShaderTypeDefOf.Cutout).Shader, gun.drawSize * scale, body.Color, body.ColorTwo);
        }
    }
}
