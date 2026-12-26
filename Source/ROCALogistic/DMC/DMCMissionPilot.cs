using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Grammar;

namespace ROCALogistic
{
    /// <summary>M11, before the vanilla site nodes: an unguarded site that belongs to nobody.</summary>
    public class QuestNode_DMCPilotSetup : QuestNode
    {
        public SitePartDef sitePart;

        protected override bool TestRunInt(Slate slate)
        {
            slate.Set("sitePartDefs", new List<SitePartDef> { sitePart });
            slate.Set<Faction>("siteFaction", null);
            return sitePart != null;
        }

        protected override void RunInt() => TestRunInt(QuestGen.slate);
    }

    /// <summary>
    /// M11 飛行員搜救, after the site exists: puts a downed pilot on it and sends NORIMCO pursuers once we get close.
    /// The threat points decide how many map edges they come from, and with it the quest's challenge rating.
    /// </summary>
    public class QuestNode_DMCPilotRescue : QuestNode
    {
        public PawnKindDef pilotKind;

        /// <summary>One more map edge for each of these the threat points reach (at most four edges in all).</summary>
        public List<float> extraDirectionPoints = new List<float>();

        public float pointsFactor = 1f;
        public float triggerRadius = 12f;

        /// <summary>From being spotted to the first group, and between one group and the next.</summary>
        public int firstGroupDelayTicks = 240;
        public int groupIntervalTicks = 600;

        /// <summary>From being spotted to the transport landing.</summary>
        public int transportDelayTicks = QuestPart_DMCPilotRescue.DefaultTransportDelay;

        protected override bool TestRunInt(Slate slate) =>
            pilotKind != null && WorldComponent_DMC.Get?.Faction != null && Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN) != null;

        public int DirectionsFor(float points) => Mathf.Clamp(1 + extraDirectionPoints.Count(p => points >= p), 1, 4);

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            float points = slate.Get("points", 300f) * pointsFactor;
            int directions = DirectionsFor(points);
            QuestGen.quest.AddPart(new QuestPart_DMCPilotRescue
            {
                inSignalEnable = DMCQuestGen.InSignal(slate),
                site = slate.Get<Site>("site"),
                pilotKind = pilotKind,
                points = points,
                directions = directions,
                triggerRadius = triggerRadius,
                firstGroupDelayTicks = firstGroupDelayTicks,
                groupIntervalTicks = groupIntervalTicks,
                transportDelayTicks = transportDelayTicks,
            });
            QuestGen.quest.challengeRating = Mathf.Min(directions, 3);
            QuestGen.AddQuestDescriptionConstants(new Dictionary<string, string> { { "directions", directions.ToString() } });
            QuestGen.AddQuestDescriptionRules(new List<Rule> { new Rule_String("transportTime", transportDelayTicks.ToStringTicksToPeriod()) });
            DMCQuestGen.AddRewards();
        }
    }

    /// <summary>
    /// The pilot lies on the site as a DMC soldier until somebody of ours comes near. That gives the position away: the pilot
    /// joins us as a lodger, and pursuers walk in from one or more edges. Some time later a transport lands near the pilot; done
    /// once it takes off with the pilot aboard, or the pilot is alive on one of our home maps.
    /// The transport is needed because vanilla never lists lodgers when reforming a caravan, and switches the exit grid off
    /// as soon as reforming is possible: with the pursuers beaten there is no other way out.
    /// </summary>
    public class QuestPart_DMCPilotRescue : QuestPart_DMCLodgers
    {
        private const int CheckInterval = 30;
        private const float KeepAwayFromPlayer = 20f;
        private const float TransportMinDistance = 6f;
        private const float TransportMaxDistance = 40f;
        public const int DefaultTransportDelay = 5000;

        public Site site;
        public PawnKindDef pilotKind;
        public float points;
        public int directions = 1;
        public float triggerRadius = 12f;
        public int firstGroupDelayTicks;
        public int groupIntervalTicks;
        public int transportDelayTicks = DefaultTransportDelay;

        private Pawn pilot;
        private bool triggered;
        private int nextGroupTick;
        private List<Rot4> pendingEdges = new List<Rot4>();
        private float pointsPerGroup;
        private Thing transport;
        /// <summary>When the next transport lands, or -1 if none is on its way.</summary>
        private int transportTick = -1;

        public Pawn Pilot => pilot;
        public Thing Transport => transport;
        private bool TransportWaiting => transport != null && transport.Spawned;
        private string TransportTag => "Quest" + quest.id + ".ROCA_PilotTransport";
        public bool Triggered => triggered;
        public IReadOnlyList<Rot4> PendingEdges => pendingEdges;

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                if (pilot != null && pilot.SpawnedOrAnyParentSpawned)
                {
                    yield return pilot;
                }
                if (TransportWaiting)
                {
                    yield return transport;
                }
                if (site != null && !site.Destroyed)
                {
                    yield return site;
                }
            }
        }

        public override bool QuestPartReserves(Pawn p) => p != null && p == pilot;

        private static Faction PLAN => Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            int now = Find.TickManager.TicksGame;
            if (now % CheckInterval != 0)
            {
                return;
            }
            Map siteMap = site?.Map;
            if (pilot == null)
            {
                if (siteMap != null)
                {
                    PlacePilot(siteMap);
                }
                return;
            }
            if (pilot.Dead || pilot.Destroyed)
            {
                Fail("ROCA_DMC_M11_PilotDied");
                return;
            }
            if (triggered && !InOurCare(pilot) || IsLost())
            {
                Fail("ROCA_DMC_M11_PilotLost");
                return;
            }
            if (siteMap != null)
            {
                if (!triggered && SomeoneClose(siteMap))
                {
                    Trigger(siteMap);
                }
                if (pendingEdges.Count > 0 && now >= nextGroupTick)
                {
                    SpawnGroup(siteMap, pendingEdges[0]);
                    pendingEdges.RemoveAt(0);
                    nextGroupTick = now + groupIntervalTicks;
                }
                if (triggered)
                {
                    TransportTick(siteMap, now);
                }
            }
            if (triggered && pilot.MapHeld is { IsPlayerHome: true })
            {
                Messages.Message("ROCA_DMC_M11_Delivered".Translate(pilot.Named("PAWN")), new LookTargets(pilot.PositionHeld, pilot.MapHeld), MessageTypeDefOf.PositiveEvent);
                Evacuate(pilot);
                quest.End(QuestEndOutcome.Success);
            }
        }

        // ------------------------------------------------------------ transport

        private void TransportTick(Map map, int now)
        {
            if (transport != null && !transport.Destroyed)
            {
                return;
            }
            bool lost = transport != null;
            transport = null;
            if (transportTick < 0)
            {
                // Shot down, or an order from before transports were sent.
                transportTick = now + transportDelayTicks;
                Messages.Message((lost ? "ROCA_DMC_M11_TransportLost" : "ROCA_DMC_M11_TransportSent").Translate(transportDelayTicks.ToStringTicksToPeriod().Named("TIME")),
                    pilot, lost ? MessageTypeDefOf.NegativeEvent : MessageTypeDefOf.NeutralEvent);
            }
            if (now >= transportTick && pilot.MapHeld == map)
            {
                LandTransport(map);
            }
        }

        private void LandTransport(Map map)
        {
            TransportShipDef shipDef = ROCA_DMCMission_DefOf.ROCA_Ship_LiaisonTransport;
            transportTick = -1;
            transport = ThingMaker.MakeThing(shipDef.shipThing);
            transport.TryGetComp<CompShuttle>().requiredPawns.Add(pilot);
            QuestUtility.AddQuestTag(transport, TransportTag);
            TransportShip ship = TransportShipMaker.MakeTransportShip(shipDef, null, transport);
            ShipJob_Wait wait = (ShipJob_Wait)ShipJobMaker.MakeShipJob(ShipJobDefOf.WaitForever);
            wait.leaveImmediatelyWhenSatisfied = true;
            wait.showGizmos = false;
            ship.AddJob(wait);
            IntVec3 cell = FindLandingSpot(map, shipDef.shipThing.Size);
            ship.ArriveAt(cell, map.Parent);
            ship.Start();
            Find.LetterStack.ReceiveLetter("ROCA_DMC_M11_TransportLabel".Translate(), "ROCA_DMC_M11_TransportText".Translate(pilot.Named("PAWN")),
                LetterDefOf.PositiveEvent, new TargetInfo(cell, map), null, quest);
        }

        /// <summary>The nearest free ground to the pilot, so nobody has to carry them across the map under fire.</summary>
        private IntVec3 FindLandingSpot(Map map, IntVec2 size)
        {
            IntVec3 from = pilot.PositionHeld;
            foreach (IntVec3 c in GenRadial.RadialCellsAround(from, TransportMinDistance, TransportMaxDistance))
            {
                if (c.InBounds(map) && !c.Fogged(map) && DropCellFinder.SkyfallerCanLandAt(c, map, size, Faction.OfPlayer)
                    && GenAdj.OccupiedRect(c, Rot4.North, size).Cells.All(x => !x.Roofed(map) && x.GetFirstPawn(map) == null)
                    && map.reachability.CanReach(from, c, PathEndMode.Touch, TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly)))
                {
                    return c;
                }
            }
            return ROCALandingSpots.Find(map, size, from);
        }

        /// <summary>Taking off with the pilot aboard: from here on they are the DMC's again.</summary>
        protected override void ProcessQuestSignal(Signal signal)
        {
            base.ProcessQuestSignal(signal);
            if (signal.tag != TransportTag + ".SentSatisfied" || transport?.TryGetComp<CompTransporter>()?.innerContainer.Contains(pilot) != true)
            {
                return;
            }
            pilot.equipment?.DropAllEquipment(transport.Position, forbid: false);
            Messages.Message("ROCA_DMC_M11_Delivered".Translate(pilot.Named("PAWN")), new TargetInfo(transport.Position, transport.Map), MessageTypeDefOf.PositiveEvent);
            LeaveQuestPartUtility.MakePawnLeave(pilot, quest);
            quest.End(QuestEndOutcome.Success);
        }

        public override string ExpiryInfoPart => triggered && transportTick >= 0
            ? "ROCA_DMC_M11_TransportETA".Translate(Mathf.Max(0, transportTick - Find.TickManager.TicksGame).ToStringTicksToPeriod().Named("TIME")).ToString() : null;

        public override AlertReport AlertReport => State == QuestPartState.Enabled && TransportWaiting && pilot != null && pilot.MapHeld == transport.Map
            ? AlertReport.CulpritIs(transport) : AlertReport.Inactive;

        public override string AlertLabel => "ROCA_DMC_M11_TransportAlert".Translate();

        public override string AlertExplanation => "ROCA_DMC_M11_TransportText".Translate(pilot.Named("PAWN"));

        private void Fail(string messageKey)
        {
            Messages.Message(messageKey.Translate(pilot.Named("PAWN")), MessageTypeDefOf.NegativeEvent);
            quest.End(QuestEndOutcome.Fail);
        }

        /// <summary>Left behind: the site is closed, and the pilot is in no caravan, pod or shuttle.</summary>
        private bool IsLost() =>
            pilot.Discarded || pilot.MapHeld == null && pilot.IsWorldPawn() && !pilot.IsCaravanMember() && !PawnUtility.IsTravelingInTransportPodWorldObject(pilot);

        private void PlacePilot(Map map)
        {
            Faction dmc = WorldComponent_DMC.Get?.Faction;
            if (dmc == null)
            {
                quest.End(QuestEndOutcome.Unknown);
                return;
            }
            bool Good(IntVec3 c) => c.Standable(map) && !c.Fogged(map) && !c.Roofed(map) && !c.GetTerrain(map).IsWater && map.reachability.CanReachMapEdge(c, TraverseParms.For(TraverseMode.PassDoors));
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 20, Good, out IntVec3 cell) && !CellFinderLoose.TryFindRandomNotEdgeCellWith(20, Good, map, out cell))
            {
                cell = CellFinder.RandomClosewalkCellNear(map.Center, map, 20);
            }
            pilot = PawnGenerator.GeneratePawn(new PawnGenerationRequest(pilotKind, dmc, PawnGenerationContext.NonPlayer, map.Tile, forceGenerateNewPawn: true));
            PrepareLodger(pilot);
            // A hard landing: the legs are gone, but nothing that bleeds, so the pilot is still alive however long we take.
            BreakLegs(pilot);
            GenSpawn.Spawn(pilot, cell, map);
            // What is left of the ejection seat.
            for (int i = 0; i < 3; i++)
            {
                if (CellFinder.TryFindRandomCellNear(cell, map, 5, c => c.Standable(map) && c != cell && c.GetFirstItem(map) == null, out IntVec3 slag))
                {
                    GenSpawn.Spawn(ThingDefOf.ChunkSlagSteel, slag, map);
                }
            }
        }

        /// <summary>
        /// Vanilla's DamageLegsUntilIncapableOfMoving stops as soon as the pawn cannot walk, so a little natural healing puts
        /// them back on their feet. This leaves one hit point per leg instead.
        /// </summary>
        public static void BreakLegs(Pawn p)
        {
            foreach (BodyPartRecord leg in p.health.hediffSet.GetNotMissingParts().Where(x => x.def.tags.Contains(BodyPartTagDefOf.MovingLimbCore)).ToList())
            {
                float health = p.health.hediffSet.GetPartHealth(leg);
                if (health <= 1f)
                {
                    continue;
                }
                Hediff injury = HediffMaker.MakeHediff(HealthUtility.GetHediffDefFromDamage(DamageDefOf.Blunt, p, leg), p, leg);
                injury.Severity = health - 1f;
                p.health.AddHediff(injury, leg);
            }
        }

        /// <summary>Any of our people or machines (not pack animals), or somebody has already picked the pilot up.</summary>
        private bool SomeoneClose(Map map) =>
            !pilot.Spawned || map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).Any(p => !p.IsAnimal && p.Position.InHorDistOf(pilot.Position, triggerRadius));

        private void Trigger(Map map)
        {
            triggered = true;
            Join(pilot, WorldComponent_DMC.Get?.Faction);

            Faction plan = PLAN;
            // Every group needs enough points for at least one machine.
            float min = Mathf.Max(1f, plan.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, null));
            int count = Mathf.Clamp(Mathf.FloorToInt(points / min), 1, directions);
            pendingEdges = Rot4.AllRotations.InRandomOrder().Where(r => TryFindEntry(map, r, out _)).Take(count).ToList();
            if (pendingEdges.Count == 0)
            {
                pendingEdges.Add(Rot4.Random);
            }
            pointsPerGroup = Mathf.Max(min, points / pendingEdges.Count);
            nextGroupTick = Find.TickManager.TicksGame + firstGroupDelayTicks;
            transportTick = Find.TickManager.TicksGame + transportDelayTicks;

            string edges = pendingEdges.Select(r => r.ToStringHuman()).ToCommaList(true);
            Find.LetterStack.ReceiveLetter("ROCA_DMC_M11_PursuitLabel".Translate(), "ROCA_DMC_M11_PursuitText".Translate(pilot.Named("PAWN"), edges.Named("EDGES"), transportDelayTicks.ToStringTicksToPeriod().Named("TIME")),
                LetterDefOf.ThreatBig, new LookTargets(pilot), plan, quest);
            Find.TickManager.slower.SignalForceNormalSpeedShort();
        }

        private bool TryFindEntry(Map map, Rot4 edge, out IntVec3 cell)
        {
            IntVec3 goal = pilot.PositionHeld.IsValid && pilot.MapHeld == map ? pilot.PositionHeld : map.Center;
            List<Pawn> ours = map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer);
            bool Reachable(IntVec3 c) => c.Standable(map) && !c.Fogged(map) && map.reachability.CanReach(c, goal, PathEndMode.Touch, TraverseParms.For(TraverseMode.PassDoors));
            return CellFinder.TryFindRandomEdgeCellWith(c => Reachable(c) && !ours.Any(p => p.Position.InHorDistOf(c, KeepAwayFromPlayer)), map, edge, CellFinder.EdgeRoadChance_Hostile, out cell)
                || CellFinder.TryFindRandomEdgeCellWith(Reachable, map, edge, CellFinder.EdgeRoadChance_Hostile, out cell);
        }

        private void SpawnGroup(Map map, Rot4 edge)
        {
            Faction plan = PLAN;
            if (plan == null || !TryFindEntry(map, edge, out IntVec3 entry) && !RCellFinder.TryFindRandomPawnEntryCell(out entry, map, CellFinder.EdgeRoadChance_Hostile))
            {
                return;
            }
            List<Pawn> group = PawnGroupMakerUtility.GeneratePawns(new PawnGroupMakerParms
            {
                groupKind = PawnGroupKindDefOf.Combat,
                tile = map.Tile,
                faction = plan,
                points = pointsPerGroup,
            }).ToList();
            foreach (Pawn p in group)
            {
                GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(entry, map, 8), map, edge.Opposite);
            }
            if (group.Count > 0)
            {
                LordMaker.MakeNewLord(plan, new LordJob_AssaultColony(plan, canKidnap: false, canTimeoutOrFlee: false, canSteal: false), map, group);
                Messages.Message("ROCA_DMC_M11_GroupArrived".Translate(edge.ToStringHuman().Named("EDGE")), new LookTargets(group), MessageTypeDefOf.ThreatBig);
            }
        }

        public override void Cleanup()
        {
            base.Cleanup();
            // With nobody left to wait for, a transport on the ground or still landing leaves by itself.
            if (transport != null && !transport.Destroyed)
            {
                transport.TryGetComp<CompShuttle>()?.requiredPawns.Clear();
            }
            if (pilot != null && triggered && InOurCare(pilot))
            {
                LeaveQuestPartUtility.MakePawnsLeave(new[] { pilot }, false, quest);
            }
        }

        public override void ReplacePawnReferences(Pawn replace, Pawn with)
        {
            base.ReplacePawnReferences(replace, with);
            if (pilot == replace)
            {
                pilot = with;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref site, "site");
            Scribe_Defs.Look(ref pilotKind, "pilotKind");
            Scribe_Values.Look(ref points, "points");
            Scribe_Values.Look(ref directions, "directions", 1);
            Scribe_Values.Look(ref triggerRadius, "triggerRadius", 12f);
            Scribe_Values.Look(ref firstGroupDelayTicks, "firstGroupDelayTicks");
            Scribe_Values.Look(ref groupIntervalTicks, "groupIntervalTicks");
            Scribe_References.Look(ref pilot, "pilot");
            Scribe_Values.Look(ref triggered, "triggered");
            Scribe_Values.Look(ref nextGroupTick, "nextGroupTick");
            Scribe_Values.Look(ref pointsPerGroup, "pointsPerGroup");
            Scribe_Values.Look(ref transportDelayTicks, "transportDelayTicks", DefaultTransportDelay);
            Scribe_Values.Look(ref transportTick, "transportTick", -1);
            Scribe_References.Look(ref transport, "transport");
            Scribe_Collections.Look(ref pendingEdges, "pendingEdges", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                pendingEdges ??= new List<Rot4>();
            }
        }
    }

    /// <summary>
    /// "Load the pilot onto the transport", on the pilot and on the transport. Vanilla's own option only knows the Royalty shuttle.
    /// </summary>
    public class FloatMenuOptionProvider_LoadRescuedPilot : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        private static QuestPart_DMCPilotRescue PartOn(Map map) => Find.QuestManager.QuestsListForReading.Where(q => q.State == QuestState.Ongoing)
            .SelectMany(q => q.PartsListForReading.OfType<QuestPart_DMCPilotRescue>()).FirstOrDefault(p => p.Transport != null && p.Transport.Spawned && p.Transport.Map == map);

        protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context) =>
            PartOn(context.map) is { } part && part.Pilot == clickedPawn ? Option(part, context) : null;

        protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context) =>
            PartOn(context.map) is { } part && part.Transport == clickedThing ? Option(part, context) : null;

        private static FloatMenuOption Option(QuestPart_DMCPilotRescue part, FloatMenuContext context)
        {
            Pawn carrier = context.FirstSelectedPawn;
            Pawn pilot = part.Pilot;
            Thing transport = part.Transport;
            // On their feet again, the pilot boards by the transport's own "enter" option.
            if (carrier == null || carrier == pilot || !carrier.IsColonistPlayerControlled || !pilot.Downed
                || !pilot.Spawned && carrier.carryTracker?.CarriedThing != pilot)
            {
                return null;
            }
            string label = "ROCA_DMC_M11_LoadPilot".Translate(pilot.Named("PAWN"), transport.Named("TRANSPORT"));
            if (pilot.Spawned && !carrier.CanReach(pilot, PathEndMode.ClosestTouch, Danger.Deadly) || !carrier.CanReach(transport, PathEndMode.Touch, Danger.Deadly))
            {
                return new FloatMenuOption(label + ": " + "NoPath".Translate().CapitalizeFirst(), null);
            }
            return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
            {
                CompTransporter transporter = transport.TryGetComp<CompTransporter>();
                if (!transporter.LoadingInProgressOrReadyToLaunch)
                {
                    TransporterUtility.InitiateLoading(Gen.YieldSingle(transporter));
                }
                Job job = JobMaker.MakeJob(JobDefOf.HaulToTransporter, pilot, transport);
                job.ignoreForbidden = true;
                job.count = 1;
                carrier.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }, MenuOptionPriority.High), carrier, pilot);
        }
    }
}
