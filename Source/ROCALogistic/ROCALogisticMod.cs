using HarmonyLib;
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
            Log.Message("[ROCA] assembly loaded.");
        }
    }
}
