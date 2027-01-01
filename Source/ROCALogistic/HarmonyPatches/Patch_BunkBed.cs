using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic.HarmonyPatches
{
    // Beds with CompBunkBed: four berths on 2x2 cells, each with its own cell.

    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.SleepingSlotsCount), MethodType.Getter)]
    public static class Patch_BunkBed_Count
    {
        public static void Postfix(Building_Bed __instance, ref int __result)
        {
            if (__instance.GetComp<CompBunkBed>() != null) { __result = CompBunkBed.Berths; }
        }
    }

    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.GetSleepingSlotPos))]
    public static class Patch_BunkBed_Cell
    {
        public static bool Prefix(Building_Bed __instance, int index, ref IntVec3 __result)
        {
            CompBunkBed bunk = __instance.GetComp<CompBunkBed>();
            if (bunk == null) { return true; }
            __result = bunk.CellOf(index);
            return false;
        }
    }

    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.GetFootSlotPos))]
    public static class Patch_BunkBed_FootCell
    {
        public static bool Prefix(Building_Bed __instance, int index, ref IntVec3 __result)
        {
            CompBunkBed bunk = __instance.GetComp<CompBunkBed>();
            if (bunk == null) { return true; }
            __result = bunk.FootCellOf(index);
            return false;
        }
    }

    // A berth is a bed for one: strangers take a free one, nobody minds the others, and couples need a double bed for lovin'.

    [HarmonyPatch(typeof(RestUtility), nameof(RestUtility.BedOwnerWillShare))]
    public static class Patch_BunkBed_WillShare
    {
        public static bool Prefix(Building_Bed bed, ref bool __result)
        {
            if (bed.GetComp<CompBunkBed>() == null) { return true; }
            __result = bed.AnyUnownedSleepingSlot;
            return false;
        }
    }

    [HarmonyPatch(typeof(LovePartnerRelationUtility), nameof(LovePartnerRelationUtility.GetMostDislikedNonPartnerBedOwner))]
    public static class Patch_BunkBed_SharedBedThought
    {
        public static bool Prefix(Pawn p) => p.ownership.OwnedBed?.GetComp<CompBunkBed>() == null;
    }

    [HarmonyPatch(typeof(LovePartnerRelationUtility), nameof(LovePartnerRelationUtility.GetPartnerInMyBed))]
    public static class Patch_BunkBed_Lovin
    {
        public static void Postfix(Pawn pawn, ref Pawn __result)
        {
            if (__result != null && pawn.CurrentBed()?.GetComp<CompBunkBed>() != null) { __result = null; }
        }
    }

    /// <summary>One bunk bed makes a barracks: vanilla calls every room with a single bed a bedroom.</summary>
    [HarmonyPatch(typeof(RoomRoleWorker_Bedroom), nameof(RoomRoleWorker_Bedroom.IsBedroom))]
    public static class Patch_BunkBed_Barracks
    {
        public static void Postfix(List<Building_Bed> beds, ref bool __result)
        {
            if (__result && beds.Exists(b => b.GetComp<CompBunkBed>() != null)) { __result = false; }
        }
    }

    /// <summary>The "need colonist beds" alert counts a bed with more than one berth as room for one colonist or one couple.</summary>
    [HarmonyPatch(typeof(Alert_NeedColonistBeds), nameof(Alert_NeedColonistBeds.AvailableColonistBeds))]
    public static class Patch_BunkBed_Alert
    {
        public static void Postfix(Map map, ref int singleBeds)
        {
            foreach (Building building in map.listerBuildings.allBuildingsColonist)
            {
                if (building is Building_Bed { ForColonists: true, Medical: false } bed && bed.GetComp<CompBunkBed>() != null) { singleBeds += CompBunkBed.Berths - 1; }
            }
        }
    }

    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.DrawColorTwo), MethodType.Getter)]
    public static class Patch_BunkBed_SheetColor
    {
        public static void Postfix(Building_Bed __instance, ref Color __result)
        {
            if (!__instance.Medical && __instance.ForOwnerType == BedOwnerType.Colonist && __instance.GetComp<CompBunkBed>() is CompBunkBed bunk) { __result = bunk.SheetColor; }
        }
    }

    // Drawing the sleepers on their pillows. The first one also runs on the parallel pre-draw threads.

    [HarmonyPatch(typeof(PawnRenderer), "GetBodyPos")]
    public static class Patch_BunkBed_BodyPos
    {
        public static void Postfix(Pawn ___pawn, ref Vector3 __result)
        {
            if (!CompBunkBed.TryGetBerth(___pawn, out CompBunkBed bunk, out int berth)) { return; }
            // Vanilla has put the head on the pawn's cell; keep the way from the head to the body.
            Vector3 toBody = __result - ___pawn.Position.ToVector3Shifted();
            Vector3 head = bunk.HeadPos(berth);
            __result = (head + toBody).WithY(head.y);
        }
    }

    /// <summary>Clicks, selection brackets and anything else that follows the pawn.</summary>
    [HarmonyPatch(typeof(Pawn_DrawTracker), nameof(Pawn_DrawTracker.DrawPos), MethodType.Getter)]
    public static class Patch_BunkBed_DrawPos
    {
        public static void Postfix(Pawn ___pawn, ref Vector3 __result)
        {
            if (CompBunkBed.TryGetBerth(___pawn, out CompBunkBed bunk, out int berth)) { __result = bunk.MarkPos(berth).WithY(__result.y); }
        }
    }

    [HarmonyPatch(typeof(GenMapUI), nameof(GenMapUI.LabelDrawPosFor), typeof(Thing), typeof(float))]
    public static class Patch_BunkBed_SleeperLabel
    {
        public static void Postfix(Thing thing, ref Vector2 __result)
        {
            if (thing is Pawn pawn && CompBunkBed.TryGetBerth(pawn, out CompBunkBed bunk, out int berth)) { __result = bunk.LabelPos(berth); }
        }
    }

    /// <summary>Names of the owners who are not in bed.</summary>
    [HarmonyPatch(typeof(Building_Bed), "GetMultiOwnersLabelScreenPosFor")]
    public static class Patch_BunkBed_OwnerLabel
    {
        public static bool Prefix(Building_Bed __instance, int slotIndex, ref Vector3 __result)
        {
            CompBunkBed bunk = __instance.GetComp<CompBunkBed>();
            if (bunk == null) { return true; }
            __result = bunk.LabelPos(slotIndex);
            return false;
        }
    }
}
