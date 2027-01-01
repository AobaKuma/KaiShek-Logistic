using System.Collections.Generic;
using System.Linq;
using Fortified;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    // ====================================================================== 貨盤與貨箱 (DESIGN_LogisticsQuest.md §3.4)
    //
    // Storage crates cannot be uninstalled. They are moved with FFF's CompRelocatable, the large ones only with a pallet
    // jack (CompTowCart), and may only be set down on a pallet: the same pattern as FFF aircraft and their hangar pads
    // (PlaceWorker_AerocraftParking). The one other place is the loading area of a lifter that is waiting for that crate.

    /// <summary>Cargo pallet: a floor-level, non-edifice building that a storage crate stands on.</summary>
    public class Building_ROCAPallet : Building
    {
        public bool Occupied => Spawned && this.OccupiedRect().Cells.Any(c => c.GetEdifice(Map) != null);

        /// <summary>While it is free, how good a place for a crate it is.</summary>
        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            if (!Spawned || Faction != Faction.OfPlayer || Occupied)
            {
                return text;
            }
            return text.NullOrEmpty() ? ROCAWarehouse.PalletReport(this) : text + "\n" + ROCAWarehouse.PalletReport(this);
        }
    }

    /// <summary>A crate must stand on one pallet with its whole footprint, or in the loading area of the lifter that wants it. Applies to every CompRelocatable move.</summary>
    public class PlaceWorker_ROCAOnPallet : PlaceWorker
    {
        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            CellRect rect = GenAdj.OccupiedRect(loc, rot, checkingDef.Size);
            if (ROCACrates.PalletUnder(rect, map) != null || (thing != null && ROCACrates.LiftersOn(map).Any(l => l.TakesCrateAt(thing, rect))))
            {
                return true;
            }
            return "ROCA_Pallet_MustBeOn".Translate();
        }

        /// <summary>Outlines the free pallets the crate fits on, and the loading area of a lifter waiting for it.</summary>
        public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null)
        {
            Map map = Find.CurrentMap;
            foreach (Building_ROCAPallet p in ROCACrates.PalletsOn(map))
            {
                if (!p.Occupied && ROCACrates.Fits(def.size, p.def.size))
                {
                    GenDraw.DrawFieldEdges(p.OccupiedRect().Cells.ToList(), Color.green);
                }
            }
            foreach (CompROCASupplyRequest l in ROCACrates.LiftersOn(map))
            {
                if (thing == null || l.TakesCrateAt(thing, l.LoadingArea))
                {
                    GenDraw.DrawFieldEdges(l.LoadingArea.Cells.Where(c => c.InBounds(map)).ToList(), Color.cyan);
                }
            }
        }
    }

    /// <summary>A pallet cannot be slid under a crate that already stands there: move the crate onto it instead.</summary>
    public class PlaceWorker_ROCAPallet : PlaceWorker
    {
        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            foreach (IntVec3 c in GenAdj.OccupiedRect(loc, rot, checkingDef.Size))
            {
                if (c.InBounds(map) && c.GetEdifice(map) is Building b && ROCACrates.IsCrate(b))
                {
                    return "ROCA_Pallet_UnderCrate".Translate(b.LabelShort);
                }
            }
            return true;
        }
    }

    [StaticConstructorOnStartup]
    public static class ROCACrates
    {
        private static readonly List<ThingDef> palletDefs = DefDatabase<ThingDef>.AllDefs.Where(d => typeof(Building_ROCAPallet).IsAssignableFrom(d.thingClass)).ToList();
        private static readonly List<ThingDef> lifterDefs = DefDatabase<ThingDef>.AllDefs.Where(d => d.HasComp(typeof(CompROCASupplyRequest))).ToList();

        private static readonly List<ThingDef> crateDefs = DefDatabase<ThingDef>.AllDefs.Where(d => d.HasComp(typeof(CompROCAStoredCargo))).ToList();

        static ROCACrates()
        {
            // An empty pallet jack is not parked on a pallet, on a landing pad or in the way of a lifter that is being loaded.
            TowCartFinder.KeepClearRules.Add((map, rect) => PalletsOn(map).Any(p => p.OccupiedRect().Overlaps(rect))
                || CompROCALoadingDock.DocksOn(map).Any(d => d.PadRect.Overlaps(rect))
                || LiftersOn(map).Any(l => l.WaitsForCrates && l.LoadingArea.Overlaps(rect)));
        }

        public static bool IsCrate(Thing t) => t.TryGetComp<CompROCAStoredCargo>() != null;

        /// <summary>Whether crates of this kind can only be moved with a pallet jack.</summary>
        public static bool NeedsJack(ThingDef crate) => crate.GetCompProperties<CompProperties_Relocatable>()?.cartUse == TowCartUse.Required;

        public static IEnumerable<Building_ROCAPallet> PalletsOn(Map map) => palletDefs.SelectMany(d => map.listerThings.ThingsOfDef(d)).OfType<Building_ROCAPallet>();

        /// <summary>Storage crates standing on the map.</summary>
        public static IEnumerable<Thing> CratesOn(Map map) => crateDefs.SelectMany(d => map.listerThings.ThingsOfDef(d));

        /// <summary>Transports standing on the map to collect goods.</summary>
        public static IEnumerable<CompROCASupplyRequest> LiftersOn(Map map) => lifterDefs.SelectMany(d => map.listerThings.ThingsOfDef(d)).Select(t => t.TryGetComp<CompROCASupplyRequest>());

        /// <summary>The pallet that carries this whole footprint, if any.</summary>
        public static Building_ROCAPallet PalletUnder(CellRect rect, Map map)
        {
            if (!rect.InBounds(map))
            {
                return null;
            }
            foreach (Thing t in rect.Min.GetThingList(map))
            {
                if (t is Building_ROCAPallet p && p.OccupiedRect().Contains(rect.Max))
                {
                    return p;
                }
            }
            return null;
        }

        /// <summary>Whether a crate of this size fits a pallet of that size, turned or not.</summary>
        public static bool Fits(IntVec2 crate, IntVec2 pallet) => (crate.x <= pallet.x && crate.z <= pallet.z) || (crate.z <= pallet.x && crate.x <= pallet.z);

        /// <summary>Whether a crate can come down here from outside: walkable, firm, seen, and nothing but a pallet or a loading dock's platform in the way. Under the open sky also nothing else falling there.</summary>
        private static bool Free(CellRect rect, ThingDef crate, Map map, bool openSky)
        {
            foreach (IntVec3 c in rect)
            {
                if (!c.InBounds(map) || !c.Walkable(map) || !c.SupportsStructureType(map, crate.terrainAffordanceNeeded) || c.Fogged(map) || (openSky && c.Roofed(map)))
                {
                    return false;
                }
                foreach (Thing t in c.GetThingList(map))
                {
                    if ((openSky && t is Skyfaller) || t.def.IsBlueprint || t.def.IsFrame || (t.def.category == ThingCategory.Building && !(t is Building_ROCAPallet) && t.TryGetComp<CompROCALoadingDock>() == null))
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        /// <summary>
        /// Picks where a delivered crate lands: a free pallet under the open sky if there is one, else open ground near <paramref name="near"/>.
        /// Supply crates (<paramref name="usePallets"/> false) leave the pallets to the storage crates.
        /// <paramref name="taken"/> collects the footprints already given to other crates of the delivery.
        /// </summary>
        public static bool TryFindLanding(ThingDef crate, IntVec3 near, Map map, List<CellRect> taken, out IntVec3 cell, out Rot4 rot, bool usePallets = true)
        {
            foreach (Building_ROCAPallet p in PalletsOn(map).Where(p => usePallets && p.Faction == Faction.OfPlayer).OrderBy(p => p.Position.DistanceToSquared(near)))
            {
                CellRect deck = p.OccupiedRect();
                foreach (Rot4 r in new[] { p.Rotation, p.Rotation.Rotated(RotationDirection.Clockwise) })
                {
                    foreach (IntVec3 c in deck)
                    {
                        CellRect rect = GenAdj.OccupiedRect(c, r, crate.size);
                        if (deck.Contains(rect.Min) && deck.Contains(rect.Max) && !taken.Any(rect.Overlaps) && Free(rect, crate, map, true))
                        {
                            taken.Add(rect);
                            cell = c;
                            rot = r;
                            return true;
                        }
                    }
                }
            }
            rot = Rot4.North;
            List<CellRect> pads = CompROCALoadingDock.DocksOn(map).Select(d => d.PadRect).ToList();
            if (!usePallets)
            {
                pads.AddRange(PalletsOn(map).Select(p => p.OccupiedRect()));
            }
            foreach (IntVec3 c in GenRadial.RadialCellsAround(near, 50f, true))
            {
                // One free cell around it: room to get at the crate, and between the crates.
                CellRect rect = GenAdj.OccupiedRect(c, rot, crate.size), around = rect.ExpandedBy(1);
                if (Free(around, crate, map, true) && !taken.Any(around.Overlaps) && !pads.Any(around.Overlaps)
                    && map.reachability.CanReach(near, c, Verse.AI.PathEndMode.OnCell, TraverseParms.For(TraverseMode.PassDoors)))
                {
                    taken.Add(rect);
                    cell = c;
                    return true;
                }
            }
            cell = IntVec3.Invalid;
            return false;
        }

        /// <summary>Puts a crate that is held nowhere on the map: at this spot if it is free, else at the nearest free one.</summary>
        public static void PutDown(Thing crate, IntVec3 near, Rot4 rot, Map map)
        {
            IntVec3 cell = near;
            foreach (IntVec3 c in GenRadial.RadialCellsAround(near, 50f, true))
            {
                if (Free(GenAdj.OccupiedRect(c, rot, crate.def.size), crate.def, map, false))
                {
                    cell = c;
                    break;
                }
            }
            GenSpawn.CheckMoveItemsAside(cell, rot, crate.def, map);
            GenSpawn.Spawn(crate, cell, map, rot);
            foreach (IntVec3 c in crate.OccupiedRect())
            {
                PawnUtility.RecoverFromUnwalkablePositionOrKill(c, map);
            }
        }

        /// <summary>Crates packed by an older version of the mod, when they could still be uninstalled, are set down again.</summary>
        public static void UnpackLegacy(Thing crate)
        {
            if (crate.ParentHolder is MinifiedThing m && m.Spawned)
            {
                Map map = m.Map;
                IntVec3 at = m.Position;
                m.GetDirectlyHeldThings().Remove(crate);
                m.Destroy();
                PutDown(crate, at, crate.Rotation, map);
            }
        }
    }

    /// <summary>A storage or supply crate on its way down. Drawn as the crate itself, and set down as a building exactly where it was sent.</summary>
    public class Skyfaller_ROCACrate : Skyfaller
    {
        protected override void GetDrawPositionAndRotation(ref Vector3 drawLoc, out float extraRotation)
        {
            base.GetDrawPositionAndRotation(ref drawLoc, out extraRotation);
            if (innerContainer.Any)
            {
                Thing crate = innerContainer[0];
                Vector3 offset = GenThing.TrueCenter(Position, crate.Rotation, crate.def.size, 0f) - Position.ToVector3Shifted();
                drawLoc += new Vector3(offset.x, 0f, offset.z);
            }
        }

        protected override void SpawnThings()
        {
            foreach (Thing crate in innerContainer.ToList())
            {
                innerContainer.Remove(crate);
                ROCACrates.PutDown(crate, Position, crate.Rotation, Map);
            }
        }
    }
}
