using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Vanilla hands a caravan the very shuttle it arrived in. The liaison transport is not ours and cannot be launched from a caravan,
    /// so it sets down its load and flies home.
    /// </summary>
    [HarmonyPatch]
    public static class Patch_LiaisonTransportLeavesCaravan
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            // Visiting and trading with a settlement go through the first one too.
            yield return AccessTools.Method(typeof(TransportersArrivalAction_FormCaravan), nameof(TransportersArrivalAction_FormCaravan.Arrived));
            yield return AccessTools.Method(typeof(TransportersArrivalAction_GiveToCaravan), nameof(TransportersArrivalAction_GiveToCaravan.Arrived));
        }

        private static void Prefix(ref List<ActiveTransporterInfo> transporters)
        {
            if (!transporters.IsShuttle() || transporters[0].GetShuttle() is not { } transport || transport.def != ROCATransports.Def.shipThing)
            {
                return;
            }
            // The info would still count as a shuttle without its shuttle, so the load moves to a fresh one.
            ActiveTransporterInfo load = new ActiveTransporterInfo();
            transporters[0].RemoveShuttle();
            load.innerContainer.TryAddRangeOrTransfer(transporters[0].innerContainer, canMergeWithExistingStacks: false);
            transporters = new List<ActiveTransporterInfo> { load };
            if (transport.TryGetComp<CompShuttle>()?.shipParent is { } ship)
            {
                ship.Dispose();
            }
            else if (!transport.Destroyed)
            {
                transport.Destroy(DestroyMode.QuestLogic);
            }
        }
    }

    /// <summary>Where vanilla picks the landing spot itself, it does so for its own shuttle, which stands facing east.</summary>
    [HarmonyPatch(typeof(TransportersArrivalAction_TransportShip), nameof(TransportersArrivalAction_TransportShip.Arrived))]
    public static class Patch_LiaisonTransportLandsFacingEast
    {
        private static void Prefix(TransportersArrivalAction_TransportShip __instance)
        {
            if (!__instance.cell.IsValid && __instance.transportShip?.shipThing is { } transport && transport.def == ROCATransports.Def.shipThing)
            {
                transport.Rotation = Rot4.East;
            }
        }
    }
}
