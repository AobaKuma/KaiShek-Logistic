using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Grammar;

namespace ROCALogistic
{
    [DefOf]
    public static class ROCA_Crash_DefOf
    {
        public static ThingDef ROCA_CrashedTransport_A;
        public static ThingDef ROCA_CrashedTransport_B;
        public static ThingDef ROCA_DMC_FlightRecorder;
        public static JobDef ROCA_RemoveFlightRecorder;

        static ROCA_Crash_DefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(ROCA_Crash_DefOf));
    }

    // ====================================================================== the wreck

    /// <summary>Wrecks of the liaison transport on mission maps (M11, M12).</summary>
    public static class CrashedTransports
    {
        /// <summary>A crashed transport of either kind, facing anywhere, on open ground between the two distances from the cell, with debris around it.</summary>
        public static bool TrySpawnNear(IntVec3 center, Map map, float minDist, float maxDist, out Building wreck)
        {
            wreck = null;
            ThingDef def = Rand.Bool ? ROCA_Crash_DefOf.ROCA_CrashedTransport_A : ROCA_Crash_DefOf.ROCA_CrashedTransport_B;
            Rot4 rot = Rot4.Random;
            bool Open(IntVec3 c) => c.InBounds(map) && !c.Fogged(map) && !c.Roofed(map) && c.GetEdifice(map) == null && c.GetFirstPawn(map) == null
                && c.SupportsStructureType(map, def.terrainAffordanceNeeded) && !c.GetTerrain(map).IsWater;
            // With a cell to spare all round, so it never closes a passage and somebody can always get at it.
            IntVec3 cell = GenRadial.RadialCellsAround(center, minDist, maxDist).InRandomOrder()
                .FirstOrFallback(c => c.InBounds(map) && GenAdj.OccupiedRect(c, rot, def.Size).ExpandedBy(1).Cells.All(Open)
                    && map.reachability.CanReachMapEdge(c, TraverseParms.For(TraverseMode.PassDoors)), IntVec3.Invalid);
            if (!cell.IsValid)
            {
                return false;
            }
            wreck = (Building)GenSpawn.Spawn(def, cell, map, rot, WipeMode.VanishOrMoveAside);
            CellRect hull = wreck.OccupiedRect();
            // Nothing grows through it: the picture is a cell wider than the building on every side.
            foreach (Plant plant in hull.ExpandedBy(1).ClipInsideMap(map).Cells.SelectMany(c => c.GetThingList(map).OfType<Plant>()).ToList())
            {
                plant.Destroy();
            }
            foreach (IntVec3 c in hull.ExpandedBy(3).Cells.Where(c => c.InBounds(map) && !hull.Contains(c)))
            {
                if (Rand.Chance(0.3f))
                {
                    FilthMaker.TryMakeFilth(c, map, Rand.Chance(0.6f) ? ThingDefOf.Filth_MachineBits : ThingDefOf.Filth_Fuel);
                }
            }
            for (int i = 0; i < 4; i++)
            {
                if (hull.ExpandedBy(4).Cells.Where(c => !hull.ExpandedBy(1).Contains(c) && Open(c) && c.GetFirstItem(map) == null).TryRandomElement(out IntVec3 slag))
                {
                    GenSpawn.Spawn(ThingDefOf.ChunkSlagSteel, slag, map);
                }
            }
            return true;
        }
    }

    public class CompProperties_FlightRecorder : CompProperties
    {
        /// <summary>At a general labor speed of 100%.</summary>
        public int removeTicks = 1500;

        public CompProperties_FlightRecorder() => compClass = typeof(CompFlightRecorder);
    }

    /// <summary>The flight recorder of a crashed transport. Only the wreck M12 is about still has it; on any other this does nothing.</summary>
    public class CompFlightRecorder : ThingComp
    {
        public bool hasRecorder;

        public CompProperties_FlightRecorder Props => (CompProperties_FlightRecorder)props;

        public override string CompInspectStringExtra() => hasRecorder ? "ROCA_FlightRecorder_Inside".Translate().ToString() : null;

        private string CannotRemove(Pawn p)
        {
            if (!p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))
            {
                return "Incapable".Translate().CapitalizeFirst();
            }
            if (!p.CanReach(parent, PathEndMode.Touch, Danger.Deadly))
            {
                return "NoPath".Translate().CapitalizeFirst();
            }
            return p.CanReserve(parent) ? null : "Reserved".Translate().CapitalizeFirst();
        }

        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn selPawn)
        {
            if (!hasRecorder || !selPawn.RaceProps.Humanlike)
            {
                yield break;
            }
            string label = "ROCA_FlightRecorder_Remove".Translate();
            string reason = CannotRemove(selPawn);
            yield return reason != null
                ? new FloatMenuOption(label + ": " + reason, null)
                : FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label,
                    () => selPawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(ROCA_Crash_DefOf.ROCA_RemoveFlightRecorder, parent), JobTag.Misc)), selPawn, parent);
        }

        public void Remove() => Release(parent.Map);

        private void Release(Map map)
        {
            if (!hasRecorder || map == null)
            {
                return;
            }
            hasRecorder = false;
            Thing recorder = GenSpawn.Spawn(ROCA_Crash_DefOf.ROCA_DMC_FlightRecorder, CellFinder.RandomClosewalkCellNear(parent.Position, map, 4), map);
            foreach (QuestPart_DMCBlackBox part in Find.QuestManager.QuestsListForReading.Where(q => q.State == QuestState.Ongoing)
                         .SelectMany(q => q.PartsListForReading.OfType<QuestPart_DMCBlackBox>()).ToList())
            {
                part.Notify_RecorderRemoved(parent, recorder);
            }
        }

        /// <summary>Built to survive worse: blowing up the wreck throws the recorder clear.</summary>
        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            base.PostDestroy(mode, previousMap);
            if (mode != DestroyMode.Vanish && mode != DestroyMode.WillReplace)
            {
                Release(previousMap);
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref hasRecorder, "hasRecorder");
        }
    }

    public class JobDriver_RemoveFlightRecorder : JobDriver
    {
        private CompFlightRecorder Comp => TargetThingA?.TryGetComp<CompFlightRecorder>();

        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => Comp?.hasRecorder != true);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            int ticks = Mathf.RoundToInt((Comp?.Props.removeTicks ?? 1500) / Mathf.Max(0.2f, pawn.GetStatValue(StatDefOf.GeneralLaborSpeed)));
            Toil work = Toils_General.WaitWith(TargetIndex.A, ticks, useProgressBar: true, face: TargetIndex.A);
            work.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
            work.WithEffect(EffecterDefOf.ConstructMetal, TargetIndex.A);
            yield return work;
            yield return Toils_General.Do(() => Comp?.Remove());
        }
    }

    // ====================================================================== M12

    /// <summary>M12, before the vanilla site nodes: the crash site, held by a NORIMCO search team.</summary>
    public class QuestNode_DMCBlackBoxSetup : QuestNode
    {
        public SitePartDef sitePart;

        protected override bool TestRunInt(Slate slate)
        {
            Faction plan = Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);
            slate.Set("siteFaction", plan);
            slate.Set("sitePartDefs", new List<SitePartDef> { sitePart });
            return plan != null && sitePart != null;
        }

        protected override void RunInt()
        {
            TestRunInt(QuestGen.slate);
            DMCQuestGen.AddRewards();
        }
    }

    /// <summary>M12, after the site exists.</summary>
    public class QuestNode_DMCBlackBox : QuestNode
    {
        /// <summary>The second search team's share of the site's threat points, and how long after the recorder came out it arrives.</summary>
        public float secondTeamPointsFactor = 0.5f;
        public int secondTeamDelayTicks = 1800;

        /// <summary>From taking the recorder out to the transport landing.</summary>
        public int transportDelayTicks = QuestPart_DMCBlackBox.DefaultTransportDelay;

        protected override bool TestRunInt(Slate slate) => true;

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            QuestGen.AddQuestDescriptionRules(new List<Rule> { new Rule_String("transportTime", transportDelayTicks.ToStringTicksToPeriod()) });
            QuestGen.quest.AddPart(new QuestPart_DMCBlackBox
            {
                inSignalEnable = DMCQuestGen.InSignal(slate),
                site = slate.Get<Site>("site"),
                secondTeamPoints = slate.Get("points", 300f) * secondTeamPointsFactor,
                secondTeamDelayTicks = secondTeamDelayTicks,
                pickup = new PickupTransport(transportDelayTicks),
            });
        }
    }

    /// <summary>
    /// M12 回收黑盒子: the recorder has to be cut out of the wreck first (or thrown clear by destroying it), which brings a second
    /// search team. Some time later a transport lands near it that takes our people home as well: done once it takes off with the
    /// recorder aboard, or the recorder is on one of our home maps; failed when it is destroyed or left behind.
    /// </summary>
    public class QuestPart_DMCBlackBox : QuestPartActivable
    {
        private const int CheckInterval = 60;
        public const int DefaultTransportDelay = 5000;

        public Site site;
        public PickupTransport pickup = new PickupTransport(DefaultTransportDelay);
        public float secondTeamPoints;
        public int secondTeamDelayTicks;
        private Thing wreck;
        private Thing recorder;
        private int secondTeamTick = -1;
        private bool aboard;

        private string TransportTag => "Quest" + quest.id + ".ROCA_RecorderTransport";
        public Thing Transport => pickup.transport;
        public Thing Wreck => wreck;
        public Thing Recorder => recorder;

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                if (recorder != null && recorder.SpawnedOrAnyParentSpawned)
                {
                    yield return recorder;
                }
                else if (recorder == null && wreck != null && wreck.Spawned)
                {
                    yield return wreck;
                }
                if (pickup.Waiting)
                {
                    yield return pickup.transport;
                }
                if (site != null && !site.Destroyed)
                {
                    yield return site;
                }
            }
        }

        private bool SiteGone => site == null || site.Destroyed || !Find.WorldObjects.Contains(site);

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            int now = Find.TickManager.TicksGame;
            if (now % CheckInterval != 0)
            {
                return;
            }
            Map siteMap = site?.Map;
            if (secondTeamTick >= 0 && now >= secondTeamTick)
            {
                secondTeamTick = -1;
                Faction plan = Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);
                if (siteMap != null && plan != null)
                {
                    DMCRaids.TryRaid(siteMap, plan, secondTeamPoints, quest);
                }
            }
            if (recorder == null)
            {
                if (wreck == null && siteMap != null)
                {
                    wreck = FindWreck(siteMap);
                    if (wreck == null)
                    {
                        Log.Error("[ROCA] M12: the site has no wreck with a flight recorder.");
                        quest.End(QuestEndOutcome.Unknown);
                    }
                }
                else if (SiteGone)
                {
                    Fail();
                }
                return;
            }
            if (siteMap != null)
            {
                aboard = pickup.Waiting && pickup.Holds(recorder);
                if (recorder.MapHeld == siteMap && pickup.Tick(siteMap, recorder, TransportTag) is { } spot)
                {
                    Find.LetterStack.ReceiveLetter("ROCA_DMC_M12_TransportLabel".Translate(), "ROCA_DMC_M12_TransportText".Translate(), LetterDefOf.PositiveEvent, spot, null, quest);
                }
            }
            else if (aboard)
            {
                // Everyone went home on foot and left the recorder with the crew.
                Collected(null);
                return;
            }
            if (recorder.Destroyed || recorder.Discarded || SiteGone && QuestPart_DMCCoreRetrieval.LeftBehind(recorder))
            {
                Fail();
                return;
            }
            if (recorder.MapHeld is { IsPlayerHome: true } home)
            {
                Collected(new TargetInfo(recorder.PositionHeld, home));
            }
        }

        private void Collected(LookTargets where)
        {
            pickup.transport = null; // on its own from here: it may still take our people home
            Messages.Message("ROCA_DMC_M12_Delivered".Translate(), where, MessageTypeDefOf.PositiveEvent);
            if (!recorder.Destroyed)
            {
                recorder.Destroy();
            }
            quest.End(QuestEndOutcome.Success);
        }

        /// <summary>Taking off with the recorder aboard.</summary>
        protected override void ProcessQuestSignal(Signal signal)
        {
            base.ProcessQuestSignal(signal);
            if (signal.tag == TransportTag + ".SentSatisfied" && pickup.Holds(recorder))
            {
                Collected(new TargetInfo(pickup.transport.Position, pickup.transport.Map));
            }
        }

        public override string ExpiryInfoPart => recorder != null ? pickup.ArrivalInfo : null;

        public override AlertReport AlertReport => State == QuestPartState.Enabled && pickup.Waiting && recorder?.MapHeld == pickup.transport.Map
            ? AlertReport.CulpritIs(pickup.transport) : AlertReport.Inactive;

        public override string AlertLabel => "ROCA_DMC_M12_TransportAlert".Translate();

        public override string AlertExplanation => "ROCA_DMC_M12_TransportText".Translate();

        public override void Cleanup()
        {
            base.Cleanup();
            pickup.Release();
        }

        private static Thing FindWreck(Map map) =>
            map.listerThings.ThingsOfDef(ROCA_Crash_DefOf.ROCA_CrashedTransport_A).Concat(map.listerThings.ThingsOfDef(ROCA_Crash_DefOf.ROCA_CrashedTransport_B))
                .FirstOrDefault(t => t.TryGetComp<CompFlightRecorder>()?.hasRecorder == true);

        private void Fail()
        {
            Messages.Message("ROCA_DMC_M12_Lost".Translate(), MessageTypeDefOf.NegativeEvent);
            quest.End(QuestEndOutcome.Fail);
        }

        public void Notify_RecorderRemoved(Thing from, Thing item)
        {
            if (State != QuestPartState.Enabled || recorder != null || from.def != ROCA_Crash_DefOf.ROCA_CrashedTransport_A && from.def != ROCA_Crash_DefOf.ROCA_CrashedTransport_B
                || item.Map == null || item.Map != site?.Map)
            {
                return;
            }
            recorder = item;
            secondTeamTick = Find.TickManager.TicksGame + secondTeamDelayTicks;
            pickup.Call();
            Find.LetterStack.ReceiveLetter("ROCA_DMC_M12_RemovedLabel".Translate(), "ROCA_DMC_M12_RemovedText".Translate(secondTeamDelayTicks.ToStringTicksToPeriod(), pickup.TimeLeft),
                LetterDefOf.ThreatSmall, item, null, quest);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref site, "site");
            Scribe_References.Look(ref wreck, "wreck");
            Scribe_References.Look(ref recorder, "recorder");
            Scribe_Values.Look(ref secondTeamPoints, "secondTeamPoints");
            Scribe_Values.Look(ref secondTeamDelayTicks, "secondTeamDelayTicks");
            Scribe_Values.Look(ref secondTeamTick, "secondTeamTick", -1);
            Scribe_Values.Look(ref aboard, "aboard");
            pickup.ExposeData(DefaultTransportDelay);
        }
    }

    /// <summary>Map gen for M12: the crashed transport near the middle of the map, with its recorder, and the search team around it.</summary>
    public class GenStep_DMCTransportCrash : GenStep_DMCCrashGuards
    {
        public override int SeedPart => 520774161;

        protected override IntVec3 PlaceWreckage(Map map)
        {
            if (!CrashedTransports.TrySpawnNear(map.Center, map, 0f, 25f, out Building wreck) && !CrashedTransports.TrySpawnNear(map.Center, map, 25f, 56f, out wreck))
            {
                // Solid rock all over: it came down hard enough to make its own clearing.
                IntVec3 cell = CellFinder.RandomClosewalkCellNear(map.Center, map, 10);
                foreach (IntVec3 c in GenAdj.OccupiedRect(cell, Rot4.East, ROCA_Crash_DefOf.ROCA_CrashedTransport_A.Size).ExpandedBy(1).ClipInsideMap(map))
                {
                    c.GetEdifice(map)?.Destroy();
                }
                wreck = (Building)GenSpawn.Spawn(ROCA_Crash_DefOf.ROCA_CrashedTransport_A, cell, map, Rot4.East);
            }
            wreck.GetComp<CompFlightRecorder>().hasRecorder = true;
            return wreck.Position;
        }
    }
}
