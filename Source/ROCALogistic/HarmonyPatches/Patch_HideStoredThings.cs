using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ROCALogistic.HarmonyPatches
{
    /// <summary>
    /// Put on a storage building's def: items lying in its cells are not drawn (no sprite, no stack count),
    /// as if behind closed doors. They stay ordinary spawned items for hauling, trade and selection.
    /// No def uses it at the moment; the patches are only applied once one does.
    /// </summary>
    public class DefModExtension_HideStoredThings : DefModExtension
    {
        internal static bool UsedByAnyDef => DefDatabase<ThingDef>.AllDefs.Any(d => d.HasModExtension<DefModExtension_HideStoredThings>());

        public static bool Hides(Thing t)
        {
            return t.def.category == ThingCategory.Item
                && t.Spawned
                && t.Position.GetEdifice(t.Map) is Building_Storage storage
                && storage.def.HasModExtension<DefModExtension_HideStoredThings>();
        }
    }

    /// <summary>Items printed into the map mesh (most items).</summary>
    [HarmonyPatch(typeof(SectionLayer_ThingsGeneral), "TakePrintFrom")]
    public static class Patch_HideStoredThings_Print
    {
        public static bool Prepare() => DefModExtension_HideStoredThings.UsedByAnyDef;

        public static bool Prefix(Thing t) => !DefModExtension_HideStoredThings.Hides(t);
    }

    /// <summary>Items drawn every frame (corpses, books and the like). Also runs on the parallel pre-draw threads.</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.DynamicDrawPhase))]
    public static class Patch_HideStoredThings_Dynamic
    {
        public static bool Prepare() => DefModExtension_HideStoredThings.UsedByAnyDef;

        public static bool Prefix(Thing __instance)
        {
            return __instance.def.drawerType == DrawerType.MapMeshOnly || !DefModExtension_HideStoredThings.Hides(__instance);
        }
    }

    /// <summary>Stack counts and quality labels.</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.DrawGUIOverlay))]
    public static class Patch_HideStoredThings_Overlay
    {
        public static bool Prepare() => DefModExtension_HideStoredThings.UsedByAnyDef;

        public static bool Prefix(Thing __instance) => !DefModExtension_HideStoredThings.Hides(__instance);
    }
}
