using HarmonyLib;
using RimWorld;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Entry point. Runs once on game load and applies all Harmony patches in this assembly.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class ROCALogisticStartup
    {
        public const string HarmonyId = "AOBA.ROCA.Logistic";

        static ROCALogisticStartup()
        {
            var harmony = new Harmony(HarmonyId);
            harmony.PatchAll();
            ToxicFloors.CopyToColours();
            ROCABossgroups.RestoreAnalysisLocks();
            if (ModsConfig.OdysseyActive)
            {
                // Building_OutfitStand loads its swap-outfit gizmo icon the first time a stand is drawn dynamically;
                // the footlocker (MapMeshOnly) never is, so load it here.
                AccessTools.Method(typeof(Building_OutfitStand), "InitGraphics")?.Invoke(null, null);
            }
            Log.Message("[ROCA] assembly loaded.");
        }
    }
}
