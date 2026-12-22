using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ROCALogistic.HarmonyPatches
{
    /// <summary>
    /// Makes a worn radio set (<see cref="CompRadioBackpack"/>) act as a mobile orbital-trade beacon:
    /// sellable items within its radius of the wearer are added to the orbital trade pool.
    /// Orbital trade resolution operates on these Thing references directly, so no further patch
    /// is needed for goods to actually change hands.
    /// </summary>
    [HarmonyPatch(typeof(TradeUtility), nameof(TradeUtility.AllLaunchableThingsForTrade))]
    public static class Patch_MobileTradeBeacon
    {
        public static IEnumerable<Thing> Postfix(IEnumerable<Thing> __result, Map map, ITrader trader)
        {
            HashSet<Thing> seen = new HashSet<Thing>();
            foreach (Thing t in __result)
            {
                seen.Add(t);
                yield return t;
            }

            if (map == null)
            {
                yield break;
            }

            foreach (Pawn pawn in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
            {
                if (pawn.apparel == null)
                {
                    continue;
                }

                CompRadioBackpack radio = null;
                foreach (Apparel ap in pawn.apparel.WornApparel)
                {
                    CompRadioBackpack c = ap.TryGetComp<CompRadioBackpack>();
                    if (c != null)
                    {
                        radio = c;
                        break;
                    }
                }
                if (radio == null)
                {
                    continue;
                }

                foreach (IntVec3 cell in GenRadial.RadialCellsAround(pawn.Position, radio.TradeBeaconRadius, useCenter: true))
                {
                    if (!cell.InBounds(map))
                    {
                        continue;
                    }
                    List<Thing> things = cell.GetThingList(map);
                    for (int i = 0; i < things.Count; i++)
                    {
                        Thing t = things[i];
                        if (t.def.category == ThingCategory.Item
                            && TradeUtility.PlayerSellableNow(t, trader)
                            && seen.Add(t))
                        {
                            yield return t;
                        }
                    }
                }
            }
        }
    }
}
