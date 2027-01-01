using System.Reflection;
using Fortified;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Muzzle Flash learns where a pawn's weapon is from PawnRenderUtility.DrawEquipmentAiming. The framework draws the guns of our vehicles
    /// (CompVehicleWeapon and sub-turrets) itself, so those stay unknown and their flashes would appear at the corner of the map.
    /// Applied only when Muzzle Flash is there; the offsets are in 1.7/MuzzleFlash/Patches.
    /// </summary>
    [HarmonyPatch]
    public static class Patch_MuzzleFlashOnMounts
    {
        private const float HiddenUnderHull = 0.55f;

        private static MethodBase target;

        public static bool Prepare()
        {
            if (target == null && ModsConfig.IsActive("IssacZhuang.MuzzleFlash"))
            {
                target = AccessTools.Method(AccessTools.TypeByName("MuzzleFlash.WeaponPositionCache"), "GetDrawPos");
            }
            return target != null;
        }

        public static MethodBase TargetMethod() => target;

        public static void Postfix(Thing eq, ref Vector3 __result)
        {
            // Other mods' vehicles are left to their own mod.
            if (eq.TryGetComp<CompEquippable>()?.PrimaryVerb?.caster is not Pawn { Spawned: true } pawn
                || pawn.def.modContentPack != ROCA_DMCMission_DefOf.ROCA_PLAN.modContentPack)
            {
                return;
            }
            if (pawn.TryGetComp<CompMultipleTurretGun>()?.turrets.Find(t => t.turret == eq) is { } roof)
            {
                __result = SubTurretPos(pawn, roof);
            }
            else if (pawn.TryGetComp<CompVehicleWeapon>() is { } mount)
            {
                float drawn = mount.Props.drawSize != 0f ? mount.Props.drawSize : mount.TurretGraphicFor(eq).drawSize.x;
                __result = pawn.DrawPos + mount.GetOffsetByRot() + Lengthened(eq, drawn, mount.CurrentAngle);
            }
        }

        private static Vector3 SubTurretPos(Pawn pawn, SubTurret gun)
        {
            PawnRenderTree tree = pawn.Drawer.renderer.renderTree;
            PawnRenderNode node = NodeOf(tree.rootNode, gun);
            PawnDrawParms parms = new PawnDrawParms { pawn = pawn, facing = pawn.Rotation, matrix = Matrix4x4.TRS(pawn.DrawPos, Quaternion.identity, Vector3.one) };
            if (node == null || !tree.TryGetMatrix(node, parms, out Matrix4x4 matrix))
            {
                return pawn.DrawPos;
            }
            float aim = gun.curRotation - gun.TurretProp.angleOffset;
            Vector3 pos = matrix.Position() + Lengthened(gun.turret, node.Worker.ScaleFor(node, parms).x, aim);
            // The walkers' chin gun is wholly under the hull when they face away. Flashes are drawn above everything, so this one goes out to the hull's edge.
            return pawn.Rotation == Rot4.North && node.Props.baseLayer < 0f ? pos + Vector3.forward.RotatedBy(aim) * HiddenUnderHull : pos;
        }

        private static PawnRenderNode NodeOf(PawnRenderNode node, SubTurret gun)
        {
            if (node == null || node is PawnRenderNode_SubTurretGun g && g.subturret == gun)
            {
                return node;
            }
            if (node.children != null)
            {
                foreach (PawnRenderNode child in node.children)
                {
                    if (NodeOf(child, gun) is { } found) { return found; }
                }
            }
            return null;
        }

        /// <summary>The offsets are measured at the def's drawSize. A gun drawn bigger on a bigger hull has its muzzle, at the right edge of its picture, that much further out.</summary>
        private static Vector3 Lengthened(Thing gun, float drawnSize, float aimAngle) =>
            Vector3.forward.RotatedBy(aimAngle) * ((drawnSize - gun.def.graphicData.drawSize.x) / 2f);
    }
}
