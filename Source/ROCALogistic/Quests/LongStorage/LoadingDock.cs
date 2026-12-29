using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    // ====================================================================== 裝卸場 (DESIGN_LogisticsQuest.md §2.3 / §3.2)
    //
    // A 9x9 platform painted on the ground, which the player builds next to the depot: the landing pad (the H) in the
    // middle of one side and six 3x3 bays as the staging apron. It lies flat like a floor covering, so people walk over
    // it, and goods, pallets and crates stand on it. Liaison transports that come for goods (supply contracts, long-term
    // storage pickup; "lifters" in the code) land on the H when it is clear, broadside to the bays, and while one stands
    // there the dock crew loads whatever goods it asked for from the apron: they only need to be brought to the apron,
    // not carried aboard. (Storage crates are taken in by the transport itself, on or off a dock.)

    /// <summary>
    /// Vanilla puts a skyfaller's building beside its cell when a pawn or item stands there on impact. The dock only
    /// works for a lifter exactly on the pad, so whatever is in the way is moved aside instead.
    /// </summary>
    public class Skyfaller_ROCALifter : LiaisonTransportIncoming
    {
        protected override void SpawnThings()
        {
            Map map = Map;
            Thing pod = innerContainer.FirstOrDefault(t => t.TryGetComp<CompROCASupplyRequest>() != null);
            if (pod != null && GenSpawn.CanSpawnAt(pod.def, Position, map, pod.Rotation, canWipeEdifices: false))
            {
                GenSpawn.CheckMoveItemsAside(Position, pod.Rotation, pod.def, map);
                innerContainer.Remove(pod);
                GenSpawn.Spawn(pod, Position, map, pod.Rotation);
                foreach (IntVec3 c in pod.OccupiedRect())
                {
                    PawnUtility.RecoverFromUnwalkablePositionOrKill(c, map);
                }
            }
            base.SpawnThings();
        }
    }

    public class CompProperties_ROCALoadingDock : CompProperties
    {
        /// <summary>The landing pad in the middle of the platform's bottom side, as the transport stands on it: length along the side, depth into the platform (both odd).</summary>
        public int padLength = 5;
        public int padDepth = 3;
        /// <summary>The dock crew loads one thing (or stack) every this many ticks.</summary>
        public int loadIntervalTicks = 250;

        public CompProperties_ROCALoadingDock()
        {
            compClass = typeof(CompROCALoadingDock);
        }
    }

    public class CompROCALoadingDock : ThingComp
    {
        public CompProperties_ROCALoadingDock Props => (CompProperties_ROCALoadingDock)props;

        /// <summary>
        /// 0: a dock from a save made when it was a 1x1 mast at the edge of the area it faced. 1: the platform itself.
        /// </summary>
        private int layout = 1;

        public CellRect PadRect => PadRectFor(parent.def, parent.Position, parent.Rotation, Props);
        /// <summary>The whole platform: everything on it that is not under the transport is the staging apron.</summary>
        public CellRect ApronRect => parent.OccupiedRect();
        public IntVec3 PadCenter => PadRect.CenterCell;
        /// <summary>The way a transport on the pad faces: broadside to the bays.</summary>
        public Rot4 PadFacing => parent.Rotation.Rotated(RotationDirection.Clockwise);

        public static CellRect PadRectFor(ThingDef dock, IntVec3 pos, Rot4 rot, CompProperties_ROCALoadingDock p)
        {
            IntVec3 center = pos + rot.Opposite.FacingCell * (dock.size.z / 2 - p.padDepth / 2);
            return rot.IsHorizontal ? CellRect.CenteredOn(center, p.padDepth, p.padLength) : CellRect.CenteredOn(center, p.padLength, p.padDepth);
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref layout, "dockLayout", 0);
            if (Scribe.mode == LoadSaveMode.LoadingVars && layout == 0)
            {
                // The mast stood in the middle of the near edge and faced across the platform, towards the pad. Its cell and
                // rotation are still only numbers here: the building is put on the map after everything is loaded.
                parent.Position += parent.Rotation.FacingCell * (parent.def.size.z / 2);
                parent.Rotation = parent.Rotation.Opposite;
                layout = 1;
            }
        }

        public static IEnumerable<CompROCALoadingDock> DocksOn(Map map)
        {
            if (map == null)
            {
                yield break;
            }
            foreach (Building b in map.listerBuildings.allBuildingsColonist)
            {
                CompROCALoadingDock dock = b.TryGetComp<CompROCALoadingDock>();
                if (dock != null)
                {
                    yield return dock;
                }
            }
        }

        /// <summary>A clear dock pad for a lifter to land on, if the player has one.</summary>
        public static bool TryFindLandingCell(Map map, out IntVec3 cell, out Rot4 facing)
        {
            foreach (CompROCALoadingDock dock in DocksOn(map))
            {
                if (dock.PadBlockedReason() == null)
                {
                    // The crew clears the pad: vanilla only puts a skyfaller's building exactly on its cell when the
                    // spot is "perfect", and grass or bushes there would push the lifter off the pad.
                    foreach (IntVec3 c in dock.PadRect)
                    {
                        List<Thing> things = c.GetThingList(map);
                        for (int i = things.Count - 1; i >= 0; i--)
                        {
                            if (things[i].def.category == ThingCategory.Plant)
                            {
                                things[i].Destroy();
                            }
                        }
                    }
                    cell = dock.PadCenter;
                    facing = dock.PadFacing;
                    return true;
                }
            }
            cell = IntVec3.Invalid;
            facing = default;
            return false;
        }

        /// <summary>The dock whose pad has its centre here, if any.</summary>
        public static CompROCALoadingDock WithPadCenter(Map map, IntVec3 cell) => DocksOn(map).FirstOrDefault(d => d.PadCenter == cell);

        /// <summary>A lifter cannot stand on mud or in a marsh: it would be pushed off the pad at touchdown.</summary>
        public static bool FirmGround(IntVec3 c, Map map) => c.SupportsStructureType(map, TerrainAffordanceDefOf.Light);

        /// <summary>Null when a lifter can land; otherwise why not.</summary>
        public string PadBlockedReason()
        {
            Map map = parent.Map;
            if (map == null)
            {
                return "?";
            }
            foreach (IntVec3 c in PadRect)
            {
                if (!c.InBounds(map) || !c.Walkable(map))
                {
                    return "ROCA_Dock_PadImpassable".Translate();
                }
                if (!FirmGround(c, map))
                {
                    return "ROCA_Dock_PadSoft".Translate();
                }
                if (map.roofGrid.Roofed(c))
                {
                    return "ROCA_Dock_PadRoofed".Translate();
                }
                foreach (Thing t in c.GetThingList(map))
                {
                    if ((t.def.category == ThingCategory.Building && t != parent) || t.def.IsBlueprint || t.def.IsFrame || t is Skyfaller)
                    {
                        return "ROCA_Dock_PadOccupied".Translate(t.LabelShort);
                    }
                }
            }
            return null;
        }

        /// <summary>The lifter standing on the pad and still waiting for cargo, if any.</summary>
        public CompROCASupplyRequest LifterOnPad()
        {
            Map map = parent.Map;
            if (map == null || !PadCenter.InBounds(map))
            {
                return null;
            }
            foreach (Thing t in PadCenter.GetThingList(map))
            {
                CompROCASupplyRequest pod = t.TryGetComp<CompROCASupplyRequest>();
                if (pod != null && t.Position == PadCenter && !pod.Sent && t.Faction == Faction.OfPlayer)
                {
                    return pod;
                }
            }
            return null;
        }

        public override void CompTick()
        {
            base.CompTick();
            if (parent.IsHashIntervalTick(Props.loadIntervalTicks))
            {
                TryLoadOne();
            }
        }

        /// <summary>The dock crew loads one requested thing (or as much of one stack as is still needed) from the apron.</summary>
        public bool TryLoadOne()
        {
            CompROCASupplyRequest pod = LifterOnPad();
            if (pod == null || pod.WaitsForCrates)
            {
                return false;
            }
            int need = pod.requestedCount - pod.MatchingCount;
            if (need <= 0)
            {
                return false;
            }
            Map map = parent.Map;
            CellRect pad = PadRect;
            foreach (IntVec3 c in ApronRect)
            {
                if (!c.InBounds(map))
                {
                    continue;
                }
                List<Thing> things = c.GetThingList(map);
                for (int i = things.Count - 1; i >= 0; i--)
                {
                    Thing t = things[i];
                    if (t == pod.parent || t is Pawn || t.Position != c || !pod.Matches(t) || t.IsForbidden(Faction.OfPlayer)
                        || map.reservationManager.IsReservedByAnyoneOf(t, Faction.OfPlayer))
                    {
                        continue;
                    }
                    Thing cargo = Load(pod, t, need);
                    if (cargo != null)
                    {
                        MoteMaker.ThrowText(pod.parent.DrawPos, map, "ROCA_Dock_Loaded".Translate(cargo.LabelShort), 4f);
                        return true;
                    }
                }
            }
            return false;
        }

        private static Thing Load(CompROCASupplyRequest pod, Thing t, int need)
        {
            ThingOwner hold = pod.GetDirectlyHeldThings();
            Thing part = t.stackCount > need ? t.SplitOff(need) : t;
            if (part.Spawned)
            {
                part.DeSpawn();
            }
            if (!hold.TryAdd(part, true))
            {
                GenPlace.TryPlaceThing(part, t.PositionHeld, pod.parent.Map, ThingPlaceMode.Near);
                return null;
            }
            return part;
        }

        public override string CompInspectStringExtra()
        {
            StringBuilder sb = new StringBuilder();
            CompROCASupplyRequest pod = LifterOnPad();
            if (pod != null)
            {
                sb.Append("ROCA_Dock_Loading".Translate(pod.MatchingCount, pod.requestedCount, pod.RequestLabel));
            }
            else
            {
                string blocked = PadBlockedReason();
                sb.Append(blocked == null ? "ROCA_Dock_PadClear".Translate().Resolve() : "ROCA_Dock_PadBlocked".Translate(blocked).Resolve());
            }
            return sb.ToString();
        }

        public override void PostDrawExtraSelectionOverlays()
        {
            base.PostDrawExtraSelectionOverlays();
            GenDraw.DrawFieldEdges(PadRect.Cells.ToList(), Color.white);
        }
    }

    /// <summary>Outlines the landing pad while placing the dock.</summary>
    public class PlaceWorker_ROCALoadingDock : PlaceWorker
    {
        public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null)
        {
            ThingDef dock = GenConstruct.BuiltDefOf(def) as ThingDef;
            CompProperties_ROCALoadingDock p = dock?.GetCompProperties<CompProperties_ROCALoadingDock>();
            if (p != null)
            {
                GenDraw.DrawFieldEdges(CompROCALoadingDock.PadRectFor(dock, center, rot, p).Cells.ToList(), Color.white);
            }
        }
    }
}
