using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ROCALogistic
{
    [DefOf]
    public static class ROCA_RideHome_DefOf
    {
        public static ShipJobDef ROCA_WaitForRideHome;

        static ROCA_RideHome_DefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(ROCA_RideHome_DefOf));
    }

    /// <summary>
    /// The transport a mission site waits for (M11, M12): it comes for a pilot or an item, and takes whoever of ours wants to
    /// come along back to a colony. Shot down, it is followed by another.
    /// </summary>
    public class PickupTransport
    {
        private const float MinDistance = 6f;
        private const float MaxDistance = 40f;

        public Thing transport;
        /// <summary>From being called to landing.</summary>
        public int delayTicks;
        /// <summary>When the next one lands, or -1 if none is on its way.</summary>
        public int landTick = -1;

        public PickupTransport(int delayTicks) => this.delayTicks = delayTicks;

        public bool Waiting => transport != null && transport.Spawned;
        public bool Holds(Thing t) => t != null && transport?.TryGetComp<CompTransporter>()?.innerContainer.Contains(t) == true;

        public string TimeLeft => Mathf.Max(0, landTick - Find.TickManager.TicksGame).ToStringTicksToPeriod();
        public string ArrivalInfo => landTick >= 0 ? "ROCA_DMC_M11_TransportETA".Translate(TimeLeft.Named("TIME")).ToString() : null;

        public void Call() => landTick = Find.TickManager.TicksGame + delayTicks;

        /// <summary>Lands near the cargo when it is time.</summary>
        /// <returns>Where, or null if none lands now.</returns>
        public TargetInfo? Tick(Map map, Thing cargo, string questTag)
        {
            if (transport != null && !transport.Destroyed)
            {
                return null;
            }
            bool lost = transport != null;
            transport = null;
            if (landTick < 0)
            {
                // Shot down, or an order from before transports were sent.
                Call();
                Messages.Message((lost ? "ROCA_DMC_M11_TransportLost" : "ROCA_DMC_M11_TransportSent").Translate(TimeLeft.Named("TIME")),
                    cargo, lost ? MessageTypeDefOf.NegativeEvent : MessageTypeDefOf.NeutralEvent);
            }
            if (Find.TickManager.TicksGame < landTick || cargo.MapHeld != map)
            {
                return null;
            }
            landTick = -1;
            IntVec3 cell = NearestSpot(map, cargo.PositionHeld, out Rot4 facing);
            transport = ROCATransports.OfferRide(map, cargo, cell, facing, questTag);
            return new TargetInfo(cell, map);
        }

        /// <summary>The nearest free ground, so nobody has to carry anything across the map under fire.</summary>
        private static IntVec3 NearestSpot(Map map, IntVec3 from, out Rot4 facing)
        {
            IntVec2 size = ROCATransports.Def.shipThing.Size;
            int first = Rand.Range(0, 4);
            foreach (IntVec3 c in GenRadial.RadialCellsAround(from, MinDistance, MaxDistance))
            {
                if (!c.InBounds(map) || c.Fogged(map))
                {
                    continue;
                }
                for (int i = 0; i < 2; i++) // lengthwise and across
                {
                    facing = ROCALandingSpots.Facing(first + i);
                    if (DropCellFinder.SkyfallerCanLandAt(c, map, ROCALandingSpots.SizeFacing(size, facing), Faction.OfPlayer)
                        && GenAdj.OccupiedRect(c, facing, size).Cells.All(x => !x.Roofed(map) && x.GetFirstPawn(map) == null)
                        && map.reachability.CanReach(from, c, PathEndMode.Touch, TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly)))
                    {
                        return c;
                    }
                }
            }
            return ROCALandingSpots.Find(map, size, from, out facing);
        }

        /// <summary>The order is over without a take-off: it no longer waits for the cargo, but still takes our people home.</summary>
        public void Release()
        {
            if (transport != null && !transport.Destroyed && transport.TryGetComp<CompShuttle>() is { } shuttle)
            {
                shuttle.requiredPawns.Clear();
                shuttle.requiredItems.Clear();
            }
        }

        /// <summary>Written straight into the quest part, under the names M11 has always used.</summary>
        public void ExposeData(int defaultDelay)
        {
            Scribe_Values.Look(ref delayTicks, "transportDelayTicks", defaultDelay);
            Scribe_Values.Look(ref landTick, "transportTick", -1);
            Scribe_References.Look(ref transport, "transport");
        }
    }

    /// <summary>
    /// Waits until the player sends it off, which needs what it came for aboard; with nobody of ours left on the ground it goes by
    /// itself. Whoever and whatever else is aboard is set down at a colony on the way.
    /// </summary>
    public class ShipJob_ROCAWaitForRideHome : ShipJob_Wait
    {
        private const int CheckInterval = 60;

        private Map Map => transportShip.shipThing.Map;
        private ThingOwner Aboard => transportShip.TransporterComp.innerContainer;

        protected override bool ShouldEnd => transportShip.shipThing == null || transportShip.shipThing.Destroyed;

        /// <summary>Our colonies, nearest first.</summary>
        public static List<MapParent> Homes(PlanetTile from) =>
            Find.Maps.Where(m => m.IsPlayerHome && !m.IsPocketMap && m.Tile != from).Select(m => m.Parent)
                .OrderBy(p => p.Tile.Layer == from.Layer ? Find.WorldGrid.ApproxDistanceInTiles(from, p.Tile) : float.MaxValue).ToList();

        public override IEnumerable<Gizmo> GetJobGizmos()
        {
            if (!transportShip.ShipExistsAndIsSpawned)
            {
                yield break;
            }
            Command_Action send = new Command_Action
            {
                defaultLabel = "ROCA_RideHome_Send".Translate(),
                defaultDesc = "ROCA_RideHome_SendDesc".Translate(),
                icon = SendCommandTex,
                alsoClickIfOtherInGroupClicked = false,
                action = ChooseHome,
            };
            if (!transportShip.ShuttleComp.AllRequiredThingsLoaded)
            {
                send.Disable("ROCA_RideHome_Missing".Translate(transportShip.ShuttleComp.RequiredThingsLabel));
            }
            yield return send;
        }

        private void ChooseHome()
        {
            List<MapParent> homes = Homes(Map.Tile);
            if (homes.Count < 2 || !OursAboard)
            {
                TakeOff(homes.FirstOrDefault());
                return;
            }
            Find.WindowStack.Add(new FloatMenu(homes.Select(h => new FloatMenuOption("ROCA_RideHome_To".Translate(h.LabelCap), () => TakeOff(h))).ToList()));
        }

        private bool OursAboard => Aboard.Any(t => !transportShip.ShuttleComp.IsRequired(t));

        public void TakeOff(MapParent home)
        {
            if (!transportShip.ShipExistsAndIsSpawned)
            {
                return;
            }
            ShipJob_FlyAway leave = (ShipJob_FlyAway)ShipJobMaker.MakeShipJob(ShipJobDefOf.FlyAway);
            leave.dropMode = TransportShipDropMode.None;
            if (!OursAboard)
            {
                transportShip.ForceJob(leave);
                return;
            }
            ShipJob_Unload unload = (ShipJob_Unload)ShipJobMaker.MakeShipJob(ShipJobDefOf.Unload);
            unload.dropMode = TransportShipDropMode.NonRequired;
            TransportShip ship = transportShip;
            if (home == null)
            {
                // No colony left to go to.
                ship.ForceJob(unload);
            }
            else
            {
                ShipJob_FlyAway fly = (ShipJob_FlyAway)ShipJobMaker.MakeShipJob(ShipJobDefOf.FlyAway);
                fly.dropMode = TransportShipDropMode.None;
                fly.destinationTile = home.Tile;
                fly.arrivalAction = new TransportersArrivalAction_ROCARideHome(home, ship);
                ship.ForceJob(fly);
                ship.AddJob(unload);
            }
            ship.AddJob(leave);
        }

        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (!transportShip.ShipExistsAndIsSpawned || !transportShip.shipThing.IsHashIntervalTick(CheckInterval, delta))
            {
                return;
            }
            StowCargo();
            if (transportShip.ShuttleComp.AllRequiredThingsLoaded && !Map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).Any(p => !p.IsAnimal))
            {
                TakeOff(Homes(Map.Tile).FirstOrDefault());
            }
        }

        /// <summary>What it came for may have walked aboard in somebody's pack.</summary>
        private void StowCargo()
        {
            CompShuttle shuttle = transportShip.ShuttleComp;
            foreach (Pawn p in Aboard.OfType<Pawn>().ToList())
            {
                foreach (Thing t in p.inventory?.innerContainer.Where(t => shuttle.requiredItems.Any(r => r.ThingDef == t.def)).ToList() ?? new List<Thing>())
                {
                    p.inventory.innerContainer.TryTransferToContainer(t, Aboard, t.stackCount);
                }
            }
        }
    }

    /// <summary>Lands as every other liaison transport does: on a landing area or near the colony, in any direction.</summary>
    public class TransportersArrivalAction_ROCARideHome : TransportersArrivalAction_TransportShip
    {
        public TransportersArrivalAction_ROCARideHome()
        {
        }

        public TransportersArrivalAction_ROCARideHome(MapParent mapParent, TransportShip transportShip) : base(mapParent, transportShip)
        {
        }

        public override void Arrived(List<ActiveTransporterInfo> transporters, PlanetTile tile)
        {
            if (mapParent == null || mapParent.Destroyed || !mapParent.HasMap)
            {
                // The colony was abandoned in the meantime.
                if (ShipJob_ROCAWaitForRideHome.Homes(PlanetTile.Invalid).FirstOrDefault() is { } other)
                {
                    mapParent = other;
                    tile = other.Tile;
                }
            }
            if (mapParent?.Map is { } map && transportShip?.shipThing != null)
            {
                cell = ROCATransports.LandingSpot(map, out Rot4 facing);
                transportShip.shipThing.Rotation = facing;
            }
            base.Arrived(transporters, tile);
        }
    }
}
