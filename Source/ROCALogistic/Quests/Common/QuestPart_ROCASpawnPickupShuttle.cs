using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace ROCALogistic
{
    /// <summary>
    /// "Command sends a transport to collect one person." On inSignal (normally quest acceptance) the shuttle
    /// built at generation time lands as a TransportShip, waits for the passenger (boarding = leaving),
    /// and sends an arrival letter. Ported from DMS QuestPart_SpawnPickupShuttle.
    /// QuestParts are saved by class name: do not rename subclasses once released.
    /// </summary>
    public abstract class QuestPart_ROCASpawnPickupShuttle : QuestPart
    {
        public string inSignal;
        public MapParent mapParent;
        public TransportShipDef transportShipDef;
        /// <summary>Made with ThingMaker at generation time, with requiredPawns and quest tags already set.</summary>
        public Thing shuttle;
        public Pawn passenger;
        public string issuerFactionName;
        public string askerName;

        protected bool arrived;

        protected abstract RulePackDef LetterPack { get; }

        protected virtual string ArrivedLabelKeyword => "arrivedLetterLabel";
        protected virtual string ArrivedTextKeyword => "arrivedLetterText";

        protected virtual string[] LetterVars()
        {
            return new[]
            {
                "passengerName", passenger?.LabelShort ?? "?",
                "issuerFactionName", issuerFactionName ?? "?",
                "askerName", askerName ?? "?",
            };
        }

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                foreach (GlobalTargetInfo t in base.QuestLookTargets)
                {
                    yield return t;
                }
                if (shuttle != null && shuttle.Spawned)
                {
                    yield return shuttle;
                }
            }
        }

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag != inSignal || arrived)
            {
                return;
            }

            Map map = mapParent?.Map;
            // Only flag "arrived" once the ship really lands: the flag also decides deep-save vs reference in ExposeData.
            if (map == null || shuttle == null)
            {
                return;
            }
            arrived = true;

            TransportShip ship = TransportShipMaker.MakeTransportShip(transportShipDef, null, shuttle);
            ShipJob_Wait wait = (ShipJob_Wait)ShipJobMaker.MakeShipJob(ShipJobDefOf.WaitForever);
            wait.leaveImmediatelyWhenSatisfied = true;
            wait.showGizmos = false;
            ship.AddJob(wait);

            IntVec3 cell = FindLandingSpot(map, out Rot4 facing);
            shuttle.Rotation = facing;
            ship.ArriveAt(cell, map.Parent);
            ship.Start();

            string[] vars = LetterVars();
            Find.LetterStack.ReceiveLetter(
                ROCAQuestText.Resolve(LetterPack, ArrivedLabelKeyword, vars),
                ROCAQuestText.Resolve(LetterPack, ArrivedTextKeyword, vars),
                LetterDefOf.NeutralEvent, new TargetInfo(cell, map), null, quest);
        }

        /// <summary>Somewhere the passenger can walk to: one who can't board fails the quest.</summary>
        protected virtual IntVec3 FindLandingSpot(Map map, out Rot4 facing) =>
            ROCALandingSpots.Find(map, shuttle.def.Size, passenger != null && passenger.Spawned && passenger.Map == map ? passenger.Position : IntVec3.Invalid, out facing);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignal, "inSignal");
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_Defs.Look(ref transportShipDef, "transportShipDef");
            Scribe_Values.Look(ref arrived, "arrived");
            // Like QuestPart_SpawnThing: deep-held until landed, then referenced from the world.
            if (!arrived)
            {
                Scribe_Deep.Look(ref shuttle, "shuttle");
            }
            else
            {
                Scribe_References.Look(ref shuttle, "shuttle");
            }
            Scribe_References.Look(ref passenger, "passenger");
            Scribe_Values.Look(ref issuerFactionName, "issuerFactionName");
            Scribe_Values.Look(ref askerName, "askerName");
        }
    }

    public static class ROCALandingSpots
    {
        /// <summary>
        /// Where a transport lands, each tier requiring that people can walk between there and <paramref name="reachFrom"/>
        /// (if valid): safe landing-beacon zone, safe spot near the colony, safe random spot, relaxed safe spot,
        /// unsafe beacon zone, then vanilla's pick. Sized by the actual ship.
        /// Every tier tries the ship in all four directions, starting with a random one; give it <paramref name="facing"/> before it lands.
        /// </summary>
        /// <param name="size">Of the ship when facing north, as in its def.</param>
        public static IntVec3 Find(Map map, IntVec2 size, IntVec3 reachFrom, out Rot4 facing)
        {
            const int Attempts = 4; // one for each direction
            Faction player = Faction.OfPlayer;
            IntVec2 border = new IntVec2(2, 2);
            int first = Rand.Range(0, 4);
            bool Reachable(IntVec3 cell) => !reachFrom.IsValid || map.reachability.CanReach(reachFrom, cell, PathEndMode.Touch,
                TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly));

            bool hasBeacon = DropCellFinder.TryFindShipLandingArea(map, out IntVec3 beacon, out _);
            for (int i = 0; i < Attempts && hasBeacon; i++)
            {
                facing = Facing(first + i);
                if (DropCellFinder.SkyfallerCanLandAt(beacon, map, SizeFacing(size, facing), player) && Reachable(beacon))
                {
                    return beacon;
                }
            }
            for (int i = 0; i < Attempts; i++)
            {
                facing = Facing(first + i);
                IntVec3 cell = DropCellFinder.TryFindSafeLandingSpotCloseToColony(map, SizeFacing(size, facing), player);
                if (cell.IsValid && Reachable(cell))
                {
                    return cell;
                }
            }
            for (int i = 0; i < Attempts; i++)
            {
                facing = Facing(first + i);
                if (DropCellFinder.FindSafeLandingSpot(out IntVec3 cell, player, map, 35, 15, 25, SizeFacing(size, facing) + border) && Reachable(cell))
                {
                    return cell;
                }
            }
            for (int i = 0; i < Attempts; i++)
            {
                facing = Facing(first + i);
                if (DropCellFinder.FindSafeLandingSpot(out IntVec3 cell, player, map, 15, 8, 10, SizeFacing(size, facing) + border) && Reachable(cell))
                {
                    return cell;
                }
            }
            facing = Rot4.East; // the way vanilla's own shuttle stands
            if (hasBeacon)
            {
                return beacon;
            }
            Log.Warning($"[ROCA] No safe and reachable landing spot on {map}; using vanilla's pick.");
            return DropCellFinder.GetBestShuttleLandingSpot(map, player);
        }

        public static Rot4 Facing(int index) => new Rot4(index % 4);

        /// <summary>The ground a ship of this size covers when turned; vanilla's landing checks know no rotation.</summary>
        public static IntVec2 SizeFacing(IntVec2 size, Rot4 facing) => facing.IsHorizontal ? size.Rotated() : size;
    }
}
