using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace ROCALogistic
{
    /// <summary>The liaison transport bringing people to a map and taking them away again. Needs no Royalty.</summary>
    public static class ROCATransports
    {
        public static TransportShipDef Def => ROCA_DMCMission_DefOf.ROCA_Ship_LiaisonTransport;

        /// <summary>Somewhere on the map everyone at home can walk to, or invalid.</summary>
        private static IntVec3 HomeCell(Map map) => map.mapPawns.FreeColonistsSpawned.FirstOrDefault(p => !p.IsQuestLodger())?.Position ?? IntVec3.Invalid;

        public static IntVec3 LandingSpot(Map map, out Rot4 facing) => ROCALandingSpots.Find(map, Def.shipThing.Size, HomeCell(map), out facing);

        /// <summary>Lands near the colony, lets everyone out and leaves again.</summary>
        /// <returns>Where it lands.</returns>
        public static TargetInfo Deliver(Map map, IEnumerable<Thing> passengers)
        {
            IntVec3 cell = LandingSpot(map, out Rot4 facing);
            return Deliver(map, passengers, cell, facing);
        }

        /// <summary>Lands on this very cell, lets everyone out and leaves again.</summary>
        public static TargetInfo Deliver(Map map, IEnumerable<Thing> passengers, IntVec3 cell, Rot4 facing)
        {
            List<Thing> aboard = passengers.Where(t => t != null && !t.Destroyed).ToList();
            foreach (Pawn p in aboard.OfType<Pawn>())
            {
                if (Find.WorldPawns.Contains(p))
                {
                    Find.WorldPawns.RemovePawn(p);
                }
            }
            Thing transport = ThingMaker.MakeThing(Def.shipThing);
            TransportShip ship = TransportShipMaker.MakeTransportShip(Def, aboard, transport);
            ship.AddJobs(ShipJobDefOf.Unload, ShipJobDefOf.FlyAway);
            transport.Rotation = facing;
            ship.ArriveAt(cell, map.Parent);
            return new TargetInfo(cell, map);
        }

        /// <summary>Lands where <paramref name="from"/> can walk to and waits for the passengers.</summary>
        public static Thing Collect(Map map, IEnumerable<Pawn> passengers, IntVec3 from, string questTag = null, int waitTicks = -1)
        {
            IntVec3 cell = ROCALandingSpots.Find(map, Def.shipThing.Size, from, out Rot4 facing);
            return Collect(map, passengers, cell, facing, questTag, waitTicks);
        }

        /// <summary>
        /// Lands and waits; takes off as soon as all passengers still alive are aboard, or after <paramref name="waitTicks"/>
        /// (if not negative) with those who made it. The transport sends the quest signals of <paramref name="questTag"/>.
        /// </summary>
        public static Thing Collect(Map map, IEnumerable<Pawn> passengers, IntVec3 cell, Rot4 facing, string questTag = null, int waitTicks = -1)
        {
            Thing transport = ThingMaker.MakeThing(Def.shipThing);
            transport.TryGetComp<CompShuttle>().requiredPawns.AddRange(passengers);
            if (questTag != null)
            {
                QuestUtility.AddQuestTag(transport, questTag);
            }
            TransportShip ship = TransportShipMaker.MakeTransportShip(Def, null, transport);
            ShipJob_Wait wait = (ShipJob_Wait)ShipJobMaker.MakeShipJob(waitTicks < 0 ? ShipJobDefOf.WaitForever : ShipJobDefOf.WaitTime);
            wait.leaveImmediatelyWhenSatisfied = true;
            wait.showGizmos = false;
            ship.AddJob(wait);
            if (wait is ShipJob_WaitTime timed)
            {
                timed.duration = waitTicks;
                // Otherwise it would put everyone back on the ground because somebody is missing.
                ShipJob_FlyAway leave = (ShipJob_FlyAway)ShipJobMaker.MakeShipJob(ShipJobDefOf.FlyAway);
                leave.dropMode = TransportShipDropMode.None;
                ship.AddJob(leave);
            }
            transport.Rotation = facing;
            ship.ArriveAt(cell, map.Parent);
            ship.Start();
            return transport;
        }

        /// <summary>Lands near the colony, stays for a while and leaves again. Takes nobody along.</summary>
        /// <returns>false if there is no spot people can walk to.</returns>
        public static bool TryVisit(Map map, TransportShipDef def, int stayTicks, out TargetInfo spot)
        {
            IntVec3 home = HomeCell(map);
            IntVec3 cell = ROCALandingSpots.Find(map, def.shipThing.Size, home, out Rot4 facing);
            spot = new TargetInfo(cell, map);
            if (!cell.IsValid || (home.IsValid && !map.reachability.CanReach(home, cell, PathEndMode.Touch, TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly))))
            {
                return false;
            }
            Thing transport = ThingMaker.MakeThing(def.shipThing);
            TransportShip ship = TransportShipMaker.MakeTransportShip(def, null, transport);
            ShipJob_WaitTime wait = (ShipJob_WaitTime)ShipJobMaker.MakeShipJob(ShipJobDefOf.WaitTime);
            wait.duration = stayTicks;
            wait.showGizmos = false;
            ShipJob_FlyAway leave = (ShipJob_FlyAway)ShipJobMaker.MakeShipJob(ShipJobDefOf.FlyAway);
            leave.dropMode = TransportShipDropMode.None;
            ship.AddJob(wait);
            ship.AddJob(leave);
            transport.Rotation = facing;
            ship.ArriveAt(cell, map.Parent);
            return true;
        }

        /// <summary>
        /// Lands for one pawn or item and takes along any of our people, animals, machines, prisoners and goods; see
        /// <see cref="ShipJob_ROCAWaitForRideHome"/>.
        /// </summary>
        public static Thing OfferRide(Map map, Thing cargo, IntVec3 cell, Rot4 facing, string questTag)
        {
            Thing transport = ThingMaker.MakeThing(Def.shipThing);
            CompShuttle shuttle = transport.TryGetComp<CompShuttle>();
            if (cargo is Pawn pawn)
            {
                shuttle.requiredPawns.Add(pawn);
            }
            else
            {
                shuttle.requiredItems.Add(new ThingDefCount(cargo.def, cargo.stackCount));
            }
            shuttle.acceptColonists = shuttle.acceptChildren = shuttle.allowSlaves = shuttle.acceptColonyPrisoners = shuttle.permitShuttle = true;
            QuestUtility.AddQuestTag(transport, questTag);
            TransportShip ship = TransportShipMaker.MakeTransportShip(Def, null, transport);
            ship.AddJob(ROCA_RideHome_DefOf.ROCA_WaitForRideHome);
            transport.Rotation = facing;
            ship.ArriveAt(cell, map.Parent);
            ship.Start();
            return transport;
        }

        /// <summary>
        /// Lands and is at the player's disposal for one flight, like the shuttle of vanilla's transport permit: it waits as long as it
        /// takes, flies whatever is loaded to a tile or map of the player's choosing, unloads there and leaves for good.
        /// </summary>
        public static Thing StandBy(Map map, IntVec3 cell, Rot4 facing)
        {
            Thing transport = ThingMaker.MakeThing(Def.shipThing);
            CompShuttle shuttle = transport.TryGetComp<CompShuttle>();
            shuttle.permitShuttle = shuttle.acceptChildren = true;
            TransportShip ship = TransportShipMaker.MakeTransportShip(Def, null, transport);
            transport.Rotation = facing;
            ship.ArriveAt(cell, map.Parent);
            ship.AddJobs(ShipJobDefOf.WaitForever, ShipJobDefOf.Unload_Destination, ShipJobDefOf.FlyAway);
            return transport;
        }

        /// <summary>Shows a transport taking off from here, with nothing aboard. For one that is no <see cref="TransportShip"/>.</summary>
        public static void FlyOff(Map map, IntVec3 cell, Rot4 facing)
        {
            ActiveTransporter hold = (ActiveTransporter)ThingMaker.MakeThing(ThingDefOf.ActiveDropPod);
            hold.Contents = new ActiveTransporterInfo();
            hold.Rotation = facing;
            FlyShipLeaving leaving = (FlyShipLeaving)SkyfallerMaker.MakeSkyfaller(Def.leavingSkyfaller, hold);
            leaving.createWorldObject = false;
            GenSpawn.Spawn(leaving, cell, map);
        }

        /// <summary>So that vanilla lets people board or be carried aboard.</summary>
        public static void OpenForBoarding(Thing transport)
        {
            CompTransporter transporter = transport.TryGetComp<CompTransporter>();
            if (!transporter.LoadingInProgressOrReadyToLaunch)
            {
                TransporterUtility.InitiateLoading(Gen.YieldSingle(transporter));
            }
        }
    }

    /// <summary>Waits for the transport to land, then boards it. Without one (shot down, out of reach) they leave the map on foot.</summary>
    public class LordJob_ROCABoardTransport : LordJob
    {
        private Thing transport;

        public LordJob_ROCABoardTransport()
        {
        }

        public LordJob_ROCABoardTransport(Thing transport)
        {
            this.transport = transport;
        }

        public Thing Transport => transport;

        public override bool AddFleeToil => false;

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_Wait wait = new LordToil_Wait();
            graph.StartingToil = wait;
            LordToil_EnterShuttleOrLeave board = new LordToil_EnterShuttleOrLeave(transport, LocomotionUrgency.Jog, canDig: true, interruptCurrentJob: true);
            graph.AddToil(board);
            Transition landed = new Transition(wait, board);
            landed.AddTrigger(new Trigger_Custom(signal => signal.type == TriggerSignalType.Tick && (transport == null || transport.Spawned || transport.Destroyed)));
            landed.AddPreAction(new TransitionAction_Custom(() =>
            {
                if (transport != null && transport.Spawned)
                {
                    ROCATransports.OpenForBoarding(transport);
                }
            }));
            graph.AddTransition(landed);
            return graph;
        }

        public override void ExposeData()
        {
            Scribe_References.Look(ref transport, "transport");
        }
    }

    /// <summary>
    /// "Load … onto the transport", for passengers who cannot walk and the item it came for: on them and on the liaison transport that takes them.
    /// Vanilla's own option only knows the Royalty shuttle. Whoever is on their feet boards by the transport's own "enter" option.
    /// </summary>
    public class FloatMenuOptionProvider_LoadTransportPassenger : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        private static IEnumerable<Pawn> WaitingFor(Thing transport)
        {
            CompTransporter transporter = transport.TryGetComp<CompTransporter>();
            CompShuttle shuttle = transport.TryGetComp<CompShuttle>();
            return shuttle.requiredPawns.Concat(transport.Map.mapPawns.AllPawnsSpawned.Where(shuttle.IsAllowed)).Distinct()
                .Where(p => p != null && !p.Dead && p.Downed && p.MapHeld == transport.Map && !transporter.innerContainer.Contains(p));
        }

        private static IEnumerable<Thing> CargoFor(Thing transport) =>
            transport.TryGetComp<CompShuttle>().requiredItems.SelectMany(r => transport.Map.listerThings.ThingsOfDef(r.ThingDef));

        public override IEnumerable<FloatMenuOption> GetOptionsFor(Pawn clickedPawn, FloatMenuContext context)
        {
            foreach (Thing transport in context.map.listerThings.ThingsOfDef(ROCATransports.Def.shipThing))
            {
                if (WaitingFor(transport).Contains(clickedPawn) && Option(clickedPawn, transport, context.FirstSelectedPawn) is { } option)
                {
                    yield return option;
                }
            }
        }

        public override IEnumerable<FloatMenuOption> GetOptionsFor(Thing clickedThing, FloatMenuContext context)
        {
            if (clickedThing.def != ROCATransports.Def.shipThing)
            {
                foreach (Thing transport in context.map.listerThings.ThingsOfDef(ROCATransports.Def.shipThing))
                {
                    if (CargoFor(transport).Contains(clickedThing) && Option(clickedThing, transport, context.FirstSelectedPawn) is { } option)
                    {
                        yield return option;
                    }
                }
                yield break;
            }
            foreach (Thing passenger in WaitingFor(clickedThing).Concat(CargoFor(clickedThing)))
            {
                if (Option(passenger, clickedThing, context.FirstSelectedPawn) is { } option)
                {
                    yield return option;
                }
            }
        }

        public static FloatMenuOption Option(Thing passenger, Thing transport, Pawn carrier)
        {
            if (carrier == null || carrier == passenger || !carrier.IsColonistPlayerControlled
                || !passenger.Spawned && carrier.carryTracker?.CarriedThing != passenger)
            {
                return null;
            }
            string label = passenger is Pawn ? "ROCA_LoadPassenger".Translate(passenger.Named("PAWN"), transport.Named("TRANSPORT"))
                : "ROCA_LoadCargo".Translate(passenger.LabelNoCount, transport.Label);
            if (passenger.Spawned && !carrier.CanReach(passenger, PathEndMode.ClosestTouch, Danger.Deadly) || !carrier.CanReach(transport, PathEndMode.Touch, Danger.Deadly))
            {
                return new FloatMenuOption(label + ": " + "NoPath".Translate().CapitalizeFirst(), null);
            }
            return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
            {
                ROCATransports.OpenForBoarding(transport);
                Job job = JobMaker.MakeJob(JobDefOf.HaulToTransporter, passenger, transport);
                job.ignoreForbidden = true;
                job.count = 1;
                carrier.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }, MenuOptionPriority.High), carrier, passenger);
        }
    }
}
