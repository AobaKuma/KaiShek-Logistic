using System.Collections.Generic;
using System.Linq;
using System.Text;
using Fortified;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    // ====================================================================== 倉庫評估 (DESIGN_LogisticsQuest.md)
    //
    // The storage quests fit their terms to the player's stores. What counts is the free pallets, each checked against the
    // storage standard, not the room role: the basic standard needs no room at all, and a room with a bench is no warehouse.

    /// <summary>What a new storage order asks for.</summary>
    public class ROCAStorageOffer
    {
        public ROCAStorageOrderTerms terms;
        public ROCAStorageStandard standard;
        public ThingDef crate;
        public int count;
    }

    /// <summary>What the player's free pallets can take.</summary>
    public static class ROCAWarehouse
    {
        /// <summary>How many crates of this size still fit on the pallet, keeping clear of what stands there or is being moved there.</summary>
        public static int RoomOn(Building_ROCAPallet pallet, IntVec2 crate)
        {
            Map map = pallet.Map;
            CellRect deck = pallet.OccupiedRect();
            MapComponent_RelocationTransit transit = map.GetComponent<MapComponent_RelocationTransit>();
            int best = 0;
            foreach (Rot4 rot in new[] { Rot4.North, Rot4.East })
            {
                List<CellRect> taken = new List<CellRect>();
                foreach (IntVec3 c in deck)
                {
                    CellRect rect = GenAdj.OccupiedRect(c, rot, crate);
                    if (deck.Contains(rect.Min) && deck.Contains(rect.Max) && !taken.Any(rect.Overlaps)
                        && rect.Cells.All(x => x.GetEdifice(map) == null) && transit?.TargetedByOrder(rect) != true)
                    {
                        taken.Add(rect);
                    }
                }
                best = Mathf.Max(best, taken.Count);
            }
            return best;
        }

        private static IEnumerable<Building_ROCAPallet> PlayerPallets(Map map) => ROCACrates.PalletsOn(map).Where(p => p.Faction == Faction.OfPlayer);

        /// <summary>How many crates of this kind the player can store to this standard right now.</summary>
        public static int Capacity(Map map, ThingDef crate, ROCAStorageStandard standard) =>
            PlayerPallets(map).Where(p => standard.Violations(p.OccupiedRect(), map).Count == 0).Sum(p => RoomOn(p, crate.size));

        private static bool Harmless(ThingDef crate) => CompROCACargoHazards.For(crate) == null;

        /// <summary>
        /// The terms of a new storage order. The standard is the one the points or the orders completed so far ask for, whichever
        /// is higher, but at most one step above what the stores meet now. The crates are of a kind the stores have room for, and
        /// no more than they have room for. Without any usable store: crates that can be moved by hand and are not dangerous.
        /// An issuer with stages (the garrison) starts with a trial, brings no dangerous cargo until a store has passed the
        /// inspection of the highest standard, and then begins with a single danger label.
        /// </summary>
        public static ROCAStorageOffer ChooseTerms(Map map, float points, QuestNode_Root_ROCALongStorage root)
        {
            List<ThingDef> crates = root.containerDefs;
            List<ROCAStorageStandard> ordered = root.OrderedStandards;
            int completed = WorldComponent_ROCAStorage.CompletedOrders;
            int asked = Mathf.Max(ordered.FindLastIndex(s => points >= s.minPoints), Mathf.Min(completed, ordered.Count - 1));
            int met = ordered.FindLastIndex(s => crates.Any(c => Capacity(map, c, s) > 0));
            int chosen = Mathf.Min(asked, met + 1);

            ROCAStorageStage stage = ROCAStorageStage.Open;
            WorldComponent_ROCAStorage progress = WorldComponent_ROCAStorage.Get;
            if (root.stages.Count > 0 && ordered.Count > 0 && progress != null)
            {
                if (completed == 0 && met < 1 && !progress.certified)
                {
                    stage = ROCAStorageStage.Trial;
                    chosen = 0;
                    crates = crates.Where(c => Harmless(c) && !ROCACrates.NeedsJack(c)).ToList();
                }
                else if (!progress.certified)
                {
                    stage = chosen == ordered.Count - 1 ? ROCAStorageStage.Certification : ROCAStorageStage.Regular;
                    crates = crates.Where(Harmless).ToList();
                }
                else if (!progress.keptDangerous)
                {
                    List<ThingDef> oneLabel = met < 0 ? new List<ThingDef>()
                        : crates.Where(c => CompROCACargoHazards.For(c)?.hazards.Count == 1 && Capacity(map, c, ordered[Mathf.Min(chosen, met)]) > 0).ToList();
                    // No room for any of it: one more ordinary order.
                    stage = oneLabel.Count > 0 ? ROCAStorageStage.Dangerous : ROCAStorageStage.Regular;
                    crates = oneLabel.Count > 0 ? oneLabel : crates.Where(Harmless).ToList();
                }
                if (crates.Count == 0)
                {
                    crates = root.containerDefs;
                }
            }

            ROCAStorageOffer offer = new ROCAStorageOffer
            {
                terms = root.TermsFor(stage),
                standard = chosen < 0 ? new ROCAStorageStandard() : ordered[chosen].Copy(),
            };
            IntRange countRange = offer.terms.containerCount;
            offer.count = countRange.RandomInRange;

            // Asked for more than the stores meet now: the player will improve the same store, so its present room is what counts.
            int fit = Mathf.Min(chosen, met);
            Dictionary<ThingDef, int> room = fit < 0 ? new Dictionary<ThingDef, int>()
                : crates.Distinct().ToDictionary(c => c, c => Capacity(map, c, ordered[fit]));
            List<ThingDef> fitting = crates.Where(c => room.TryGetValue(c, out int n) && n >= Mathf.Max(1, countRange.min)).ToList();
            if (root.dangerousFirst && fitting.Any(c => !Harmless(c)))
            {
                fitting.RemoveAll(Harmless);
            }
            if (fitting.TryRandomElement(out offer.crate))
            {
                offer.count = Mathf.Min(offer.count, room[offer.crate]);
            }
            // No store for any of it yet: something that can be pushed by hand and is not dangerous.
            else if (!crates.Where(c => !ROCACrates.NeedsJack(c) && Harmless(c)).TryRandomElement(out offer.crate))
            {
                offer.crate = crates.RandomElement();
            }
            return offer;
        }

        private static List<ROCAStorageStandard> palletStandards;

        /// <summary>For the inspect pane of a free pallet: the standard it meets, and what the next one needs.</summary>
        public static string PalletReport(Building_ROCAPallet pallet)
        {
            palletStandards ??= (ROCA_StorageDefOf.ROCA_Garrison_LongStorage.root as QuestNode_Root_ROCALongStorage)?.OrderedStandards ?? new List<ROCAStorageStandard>();
            string met = "None";
            foreach (ROCAStorageStandard s in palletStandards)
            {
                List<string> unmet = s.Violations(pallet.OccupiedRect(), pallet.Map);
                if (unmet.Count > 0)
                {
                    return StandardLine(met) + "\n" + "ROCA_Pallet_NextStandard".Translate(string.Join("ROCA_Hazard_Separator".Translate(), unmet)).Resolve();
                }
                met = s.key;
            }
            return StandardLine(met);
        }

        private static string StandardLine(string key) => "ROCA_Pallet_Standard".Translate(("ROCA_Storage_Standard_" + key).Translate()).Resolve();

        /// <summary>Whether a pallet jack that can take this crate is on the map, parked or in use.</summary>
        private static bool HasJack(Map map, ThingDef crate)
        {
            CompProperties_Relocatable props = crate.GetCompProperties<CompProperties_Relocatable>();
            MapComponent_RelocationTransit transit = map.GetComponent<MapComponent_RelocationTransit>();
            return props != null && transit != null && (transit.Carts.Any(c => c.CanTow(props))
                || transit.Entries.Any(e => (e.CartThing ?? e.building)?.TryGetComp<CompTowCart>()?.CanTow(props) == true));
        }

        /// <summary>How ready the player's stores are for an order, and what is missing.</summary>
        public static string Report(Map map, ThingDef crate, int count, ROCAStorageStandard standard)
        {
            StringBuilder sb = new StringBuilder();
            int room = Capacity(map, crate, standard);
            if (room >= count)
            {
                sb.Append("ROCA_Storage_SurveyReady".Translate(count).Resolve());
            }
            else
            {
                sb.Append("ROCA_Storage_SurveyShort".Translate(room, count).Resolve());
                // The free pallets that come closest to the standard show what to improve.
                List<string> unmet = PlayerPallets(map).Where(p => RoomOn(p, crate.size) > 0)
                    .Select(p => standard.Violations(p.OccupiedRect(), map)).Where(v => v.Count > 0).OrderBy(v => v.Count).FirstOrDefault();
                sb.Append(" ").Append((unmet == null ? "ROCA_Storage_SurveyNoPallet".Translate() : "ROCA_Storage_SurveyUnmet".Translate(string.Join("ROCA_Hazard_Separator".Translate(), unmet))).Resolve());
            }
            if (ROCACrates.NeedsJack(crate) && !HasJack(map, crate))
            {
                sb.Append(" ").Append("ROCA_Storage_SurveyNoJack".Translate().Resolve());
            }
            // The standards allow more warmth than corrodible cargo stands.
            CompProperties_ROCACargoHazards hazards = CompROCACargoHazards.For(crate);
            if (hazards != null && hazards.hazards.Contains(ROCACargoHazard.Corrodible))
            {
                List<Building_ROCAPallet> usable = PlayerPallets(map).Where(p => RoomOn(p, crate.size) > 0).ToList();
                if (usable.Count > 0 && usable.All(p => GenTemperature.GetTemperatureForCell(p.Position, map) > hazards.corrodeAbove))
                {
                    sb.Append(" ").Append("ROCA_Storage_SurveyTooWarm".Translate(hazards.corrodeAbove.ToStringTemperature("F0")).Resolve());
                }
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Until the order is accepted, tells in the quest tab how ready the stores are. A part of its own, because the tab skips
    /// the text of an activable part such as <see cref="QuestPart_ROCALongStorage"/> until it is enabled.
    /// </summary>
    public class QuestPart_ROCAStoreReport : QuestPart
    {
        private const float RefreshSeconds = 1f;

        private string cached;
        private float cachedAt = -1f;

        public override string DescriptionPart
        {
            get
            {
                if (quest.State != QuestState.NotYetAccepted)
                {
                    return null;
                }
                // The quest tab asks every frame.
                if (cachedAt < 0f || Time.realtimeSinceStartup - cachedAt > RefreshSeconds)
                {
                    QuestPart_ROCALongStorage order = quest.PartsListForReading.OfType<QuestPart_ROCALongStorage>().FirstOrDefault();
                    Map map = order?.mapParent?.Map;
                    cached = map == null ? null : ROCAWarehouse.Report(map, order.containerDef, order.containerCount, order.standard);
                    cachedAt = Time.realtimeSinceStartup;
                }
                return cached;
            }
        }
    }

    /// <summary>A room with cargo pallets is a warehouse. A name only: vanilla's storeroom counts shelves (Building_Storage), which pallets are not.</summary>
    public class RoomRoleWorker_ROCAWarehouse : RoomRoleWorker
    {
        /// <summary>Per pallet: above a shelf (1), below a workbench (27) or a laboratory bench (60).</summary>
        private const float ScorePerPallet = 5f;

        public override float GetScore(Room room) => ScorePerPallet * room.ContainedAndAdjacentThings.Count(t => t is Building_ROCAPallet);

        public override float GetScoreDeltaIfBuildingPlaced(Room room, ThingDef buildingDef) =>
            typeof(Building_ROCAPallet).IsAssignableFrom(buildingDef.thingClass) ? ScorePerPallet : 0f;
    }
}
