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
    // A signal mast the player builds next to the depot. It marks a landing pad in front of it and a staging apron
    // around the pad. Supply cargo lifters (supply contracts, long-term storage pickup) land on the pad when it is
    // clear, and while a lifter stands there the dock crew loads whatever it asked for from the apron: crates and goods
    // only need to be brought to the apron, not carried aboard. A lifter that leaves the pad leaves no platform behind.

    /// <summary>
    /// Vanilla puts a skyfaller's building beside its cell when a pawn or item stands there on impact. The dock only
    /// works for a lifter exactly on the pad, so on a pad whatever is in the way is moved aside instead.
    /// </summary>
    public class Skyfaller_ROCALifter : Skyfaller
    {
        protected override void SpawnThings()
        {
            Map map = Map;
            Thing pod = innerContainer.FirstOrDefault(t => t.TryGetComp<CompROCASupplyRequest>() != null);
            if (pod != null && CompROCALoadingDock.IsPadCenter(map, Position)
                && GenSpawn.CanSpawnAt(pod.def, Position, map, Rot4.North, canWipeEdifices: false))
            {
                GenSpawn.CheckMoveItemsAside(Position, Rot4.North, pod.def, map);
                innerContainer.Remove(pod);
                GenSpawn.Spawn(pod, Position, map, Rot4.North);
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
        /// <summary>Side of the square landing pad; matches the lifter's footprint.</summary>
        public int padSize = 3;
        /// <summary>Cells between the mast and the near edge of the pad.</summary>
        public int padGap = 1;
        /// <summary>Width of the staging apron around the pad.</summary>
        public int apronWidth = 2;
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

        public CellRect PadRect => PadRectFor(parent.Position, parent.Rotation, Props);
        public CellRect ApronRect => PadRect.ExpandedBy(Props.apronWidth);
        public IntVec3 PadCenter => PadRect.CenterCell;

        public static CellRect PadRectFor(IntVec3 pos, Rot4 rot, CompProperties_ROCALoadingDock p)
        {
            int half = p.padSize / 2;
            IntVec3 center = pos + rot.FacingCell * (p.padGap + 1 + half);
            return CellRect.CenteredOn(center, half);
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
        public static bool TryFindLandingCell(Map map, out IntVec3 cell)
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
                    return true;
                }
            }
            cell = IntVec3.Invalid;
            return false;
        }

        /// <summary>Whether this cell is the centre of a dock pad (the lifter then leaves no platform behind).</summary>
        public static bool IsPadCenter(Map map, IntVec3 cell) => DocksOn(map).Any(d => d.PadCenter == cell);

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
                if (map.roofGrid.Roofed(c))
                {
                    return "ROCA_Dock_PadRoofed".Translate();
                }
                foreach (Thing t in c.GetThingList(map))
                {
                    if (t.def.category == ThingCategory.Building || t.def.IsBlueprint || t.def.IsFrame || t is Skyfaller)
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
            if (pod == null)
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
                    // A crate set down partly on the pad still counts: any cell of it on the apron will do.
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
            if (t is Building && t.def.Minifiable)
            {
                // An installed crate: the crew uninstalls it and wheels it aboard.
                t.TryGetComp<CompROCAStoredCargo>()?.CancelMove();
                MinifiedThing m = t.MakeMinified();
                if (m == null)
                {
                    return null;
                }
                if (!hold.TryAdd(m))
                {
                    GenPlace.TryPlaceThing(m, pod.parent.Position, pod.parent.Map, ThingPlaceMode.Near);
                    return null;
                }
                return m;
            }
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
            (Inner(part).TryGetComp<CompROCAStoredCargo>())?.CancelMove();
            return part;
        }

        private static Thing Inner(Thing t) => t is MinifiedThing m ? m.InnerThing : t;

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
            DrawAreas(PadRect, ApronRect);
        }

        public static void DrawAreas(CellRect pad, CellRect apron)
        {
            GenDraw.DrawFieldEdges(apron.Cells.Where(c => !pad.Contains(c)).ToList(), new Color(0.4f, 0.8f, 1f));
            GenDraw.DrawFieldEdges(pad.Cells.ToList(), Color.white);
        }
    }

    /// <summary>Shows the landing pad and apron while placing the dock, and keeps the pad on the map.</summary>
    public class PlaceWorker_ROCALoadingDock : PlaceWorker
    {
        private static CompProperties_ROCALoadingDock PropsOf(BuildableDef def)
            => (def as ThingDef)?.GetCompProperties<CompProperties_ROCALoadingDock>()
               ?? ((def as ThingDef)?.entityDefToBuild as ThingDef)?.GetCompProperties<CompProperties_ROCALoadingDock>();

        public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null)
        {
            CompProperties_ROCALoadingDock p = PropsOf(def);
            if (p == null)
            {
                return;
            }
            CellRect pad = CompROCALoadingDock.PadRectFor(center, rot, p);
            CompROCALoadingDock.DrawAreas(pad, pad.ExpandedBy(p.apronWidth));
        }

        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            CompProperties_ROCALoadingDock p = PropsOf(checkingDef);
            if (p == null)
            {
                return true;
            }
            CellRect pad = CompROCALoadingDock.PadRectFor(loc, rot, p);
            if (!pad.Cells.All(c => c.InBounds(map)))
            {
                return "ROCA_Dock_PadOffMap".Translate();
            }
            return true;
        }
    }
}
