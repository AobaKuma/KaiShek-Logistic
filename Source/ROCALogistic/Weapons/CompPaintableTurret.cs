using System.Collections.Generic;
using Fortified;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ROCALogistic
{
    /// <summary>
    /// Paint for a turret whose gun and folded picture have paint masks. FFF itself only paints the base of a building;
    /// this adds the gun on top and the folded item (<see cref="MinifiedThingDeployableGraphicExt"/>).
    /// XML: CompProperties_Paintable with this as compClass.
    /// </summary>
    public class CompPaintableTurret : CompPaintable
    {
        private Graphic gun;
        private Graphic folded;

        // guns lie at a random angle on the ground, so theirs comes wrapped in a rotating graphic that cannot be painted
        private static Graphic GunBase(ThingDef def)
        {
            Graphic g = def.building?.turretGunDef?.graphicData?.Graphic;
            return g is Graphic_RandomRotated wrapped ? wrapped.SubGraphic : g;
        }
        public Graphic FoldedBase => parent.def.GetModExtension<MinifiedThingDeployableGraphicExt>()?.graphicData?.Graphic;

        public Material GunMaterial
        {
            get
            {
                if (gun == null && GunBase(parent.def) is { } g)
                {
                    gun = PaintGraphic(g);
                }
                return gun?.MatSingle;
            }
        }

        public Graphic Folded => folded ??= FoldedBase is { } g ? PaintGraphic(g) : null;

        public override void Notify_ColorChanged()
        {
            gun = folded = null;
            base.Notify_ColorChanged();
        }

        /// <summary>Paints it before it is handed out; the faction's own colours no longer replace that when it is set up.</summary>
        public void PaintForIssue(FFF_FactionPaintDef paint)
        {
            ModExtension_UniformPaint.Apply(paint, parent);
            initialized = true;
        }
    }

    /// <summary>On a turret gun: the only ammunition its crew loads. Vanilla crews only look for mortar shells.</summary>
    public class ModExtension_TurretAmmo : DefModExtension
    {
        public ThingDef ammo;

        public override IEnumerable<string> ConfigErrors()
        {
            if (ammo?.projectileWhenLoaded == null)
            {
                yield return nameof(ModExtension_TurretAmmo) + " needs ammo with a projectileWhenLoaded";
            }
        }
    }
}

namespace ROCALogistic.HarmonyPatches
{
    [HarmonyPatch(typeof(Building_Turret), nameof(Building_Turret.TurretTopMaterial), MethodType.Getter)]
    public static class Patch_TurretTopPaint
    {
        public static void Postfix(Building_Turret __instance, ref Material __result)
        {
            if (__instance.GetComp<CompPaintableTurret>()?.GunMaterial is { } painted)
            {
                __result = painted;
            }
        }
    }

    [HarmonyPatch(typeof(MinifiedThingDeployable), nameof(MinifiedThingDeployable.Graphic), MethodType.Getter)]
    public static class Patch_FoldedTurretPaint
    {
        public static void Postfix(MinifiedThingDeployable __instance, ref Graphic __result)
        {
            if (__instance.InnerThing.TryGetComp<CompPaintableTurret>()?.Folded is { } painted)
            {
                __result = painted;
            }
        }
    }

    /// <summary>The paint window shows the whole folded turret instead of its bare base.</summary>
    [HarmonyPatch(typeof(Dialog_PaintConfig), "BakeAllPreviews")]
    public static class Patch_TurretPaintPreview
    {
        private static readonly System.Reflection.FieldInfo comp = AccessTools.Field(typeof(Dialog_PaintConfig), "comp");
        private static readonly System.Reflection.FieldInfo picture = AccessTools.Field(typeof(Dialog_PaintConfig), "itemGraphic");

        public static void Prefix(Dialog_PaintConfig __instance)
        {
            if (comp?.GetValue(__instance) is CompPaintableTurret turret && turret.FoldedBase is { } g)
            {
                picture?.SetValue(__instance, g);
            }
        }
    }

    [HarmonyPatch(typeof(JobDriver_ManTurret), nameof(JobDriver_ManTurret.FindAmmoForTurret))]
    public static class Patch_TurretAmmo
    {
        private const float SearchRadius = 40f; // as vanilla

        public static bool Prefix(Pawn pawn, Building_TurretGun gun, ref Thing __result)
        {
            if (gun?.gun?.def.GetModExtension<ModExtension_TurretAmmo>()?.ammo is not { } ammo)
            {
                return true;
            }
            __result = GenClosest.ClosestThingReachable(gun.Position, gun.Map, ThingRequest.ForDef(ammo), PathEndMode.OnCell,
                TraverseParms.For(pawn), SearchRadius, t => !t.IsForbidden(pawn) && pawn.CanReserve(t, 10, 1));
            return false;
        }
    }
}
