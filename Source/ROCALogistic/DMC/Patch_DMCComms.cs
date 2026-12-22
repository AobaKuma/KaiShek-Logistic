using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ROCALogistic.HarmonyPatches
{
    /// <summary>
    /// The DMC faction is hidden, so vanilla never lists it on the comms console. We add the
    /// <see cref="Faction"/> object itself as a comm target: Job.commTarget is saved through
    /// ILoadReferenceable, which Faction implements, so a save taken mid-call stays valid.
    /// </summary>
    [HarmonyPatch(typeof(Building_CommsConsole), nameof(Building_CommsConsole.GetCommTargets))]
    public static class Patch_CommsConsole_GetCommTargets
    {
        public static IEnumerable<ICommunicable> Postfix(IEnumerable<ICommunicable> __result)
        {
            foreach (ICommunicable c in __result)
            {
                yield return c;
            }
            Faction dmc = WorldComponent_DMC.Get?.Faction;
            if (dmc != null)
            {
                yield return dmc;
            }
        }
    }

    /// <summary>Our own menu entry for the DMC: no goodwill readout, a dead channel after collapse.</summary>
    [HarmonyPatch(typeof(Faction), nameof(Faction.CommFloatMenuOption))]
    public static class Patch_Faction_CommFloatMenuOption
    {
        public static bool Prefix(Faction __instance, Building_CommsConsole console, Pawn negotiator, ref FloatMenuOption __result)
        {
            if (__instance.def != ROCA_DMC_DefOf.ROCA_DefenseMobilization)
            {
                return true;
            }
            __result = DMCComms.MenuOption(__instance, negotiator, () => console.GiveUseCommsJob(negotiator, __instance));
            if (__result.action != null)
            {
                __result = FloatMenuUtility.DecoratePrioritizedTask(__result, negotiator, console);
            }
            return false;
        }
    }

    /// <summary>Opening comms with the DMC shows its own dialog instead of the faction negotiation tree.</summary>
    [HarmonyPatch(typeof(Faction), nameof(Faction.TryOpenComms))]
    public static class Patch_Faction_TryOpenComms
    {
        public static bool Prefix(Faction __instance, Pawn negotiator)
        {
            if (__instance.def != ROCA_DMC_DefOf.ROCA_DefenseMobilization)
            {
                return true;
            }
            DMCComms.OpenComms(negotiator, __instance);
            return false;
        }
    }
}
