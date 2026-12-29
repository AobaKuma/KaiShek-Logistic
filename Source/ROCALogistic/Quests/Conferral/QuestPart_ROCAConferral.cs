using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace ROCALogistic
{
    /// <summary>The candidate must still qualify and be home with an assembly ground; one conferral at a time.</summary>
    public class QuestPart_ROCAConferralRequirements : QuestPart_RequirementsToAccept
    {
        public Pawn candidate;
        public ROCA_RankDef rank;
        public ROCA_BranchDef branch;

        public override AcceptanceReport CanAccept()
        {
            if (candidate == null || !candidate.Spawned || !candidate.Map.IsPlayerHome)
            {
                return "ROCA_Training_NotAtHome".Translate();
            }
            if (ROCAConferralUtil.AssemblyGroundOn(candidate.Map) == null)
            {
                return "ROCA_Conferral_NoGround".Translate();
            }
            if (ROCAConferralUtil.Ongoing().Any(c => c.quest != quest))
            {
                return "ROCA_Conferral_OtherOngoing".Translate();
            }
            List<string> blockers = ROCARankUtil.PromotionBlockers(candidate, rank, branch);
            if (blockers.Count > 0)
            {
                return blockers[0];
            }
            return true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref candidate, "candidate");
            Scribe_Defs.Look(ref rank, "rank");
            Scribe_Defs.Look(ref branch, "branch");
        }
    }

    /// <summary>
    /// The whole visit: brings the officer in on acceptance, keeps the party at the assembly ground, starts the
    /// ceremony on the player's order and ends the quest. However it ends, <see cref="Cleanup"/> sends the party home.
    /// </summary>
    public class QuestPart_ROCAConferral : QuestPartActivable
    {
        private const int CheckInterval = 15;

        public Pawn candidate;
        public ROCA_RankDef rank;
        public ROCA_BranchDef branch;
        public Pawn officer;
        /// <summary>The officer and the escorts.</summary>
        public List<Pawn> party = new List<Pawn>();
        public TransportShipDef transportShipDef;
        public int stayTicks;

        private Thing shuttle;
        private bool sent;
        private int arrivedTick = -1;
        private bool attacked;

        public Thing Shuttle => shuttle;

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                if (candidate != null)
                {
                    yield return candidate;
                }
                if (officer != null && officer.Spawned)
                {
                    yield return officer;
                }
            }
        }

        public override bool QuestPartReserves(Pawn p) => p != null && (p == candidate || party.Contains(p));

        // ------------------------------------------------------------ arrival

        protected override void Enable(SignalArgs receivedArgs)
        {
            base.Enable(receivedArgs);
            Map map = candidate?.MapHeld;
            Thing ground = ROCAConferralUtil.AssemblyGroundOn(map);
            if (ground == null)
            {
                return; // the next tick fails the quest
            }
            Faction faction = officer.Faction;
            if (faction.HostileTo(Faction.OfPlayer))
            {
                // Hidden factions have no goodwill, so this only happens through other mods.
                faction.SetRelationDirect(Faction.OfPlayer, FactionRelationKind.Neutral, canSendHostilityLetter: false);
            }

            shuttle = ThingMaker.MakeThing(transportShipDef.shipThing);
            CompShuttle comp = shuttle.TryGetComp<CompShuttle>();
            comp.requiredPawns.AddRange(party);
            comp.pawnsToIgnoreIfDownedOfNotOnTheMap.AddRange(party);
            TransportShip ship = TransportShipMaker.MakeTransportShip(transportShipDef, party, shuttle);
            ship.AddJob(ShipJobDefOf.Unload);
            ShipJob_Wait wait = (ShipJob_Wait)ShipJobMaker.MakeShipJob(ShipJobDefOf.WaitForever);
            wait.leaveImmediatelyWhenSatisfied = true;
            wait.showGizmos = false;
            wait.sendAwayIfAnyDespawnedDownedOrDead = new List<Thing> { officer };
            ship.AddJob(wait);

            IntVec3 cell = ROCALandingSpots.Find(map, shuttle.def.Size, ground.Position, out Rot4 facing);
            shuttle.Rotation = facing;
            ship.ArriveAt(cell, map.Parent);
            sent = true;
            Find.LetterStack.ReceiveLetter("ROCA_Conferral_ArrivingLabel".Translate(),
                "ROCA_Conferral_ArrivingText".Translate(officer.LabelShort, ROCARankUtil.GetRank(officer).label, candidate.LabelShort,
                    stayTicks.ToStringTicksToPeriod()),
                LetterDefOf.NeutralEvent, new TargetInfo(cell, map), faction, quest);
        }

        // ------------------------------------------------------------ the visit

        public override void QuestPartTick()
        {
            if (Find.TickManager.TicksGame % CheckInterval != 0)
            {
                return;
            }
            if (candidate != null && !candidate.Dead && ROCARankUtil.GetRank(candidate)?.rankOrder >= rank.rankOrder)
            {
                quest.End(QuestEndOutcome.Success, sendLetter: false);
                return;
            }
            if (attacked || party.Any(p => p.IsPrisonerOfColony))
            {
                float penalty = WorldComponent_DMCRecruitment.AttackFrontPenalty;
                WorldComponent_DMC.Get?.AddFront(-penalty, "ROCA_Conferral_LogAttacked".Translate());
                Fail("ROCA_Conferral_FailAttacked".Translate(officer.LabelShort, ROCA_DMCSettingsDef.FrontDegree(penalty)));
                return;
            }
            if (candidate == null || candidate.Dead || candidate.Destroyed || !candidate.IsFreeColonist || !ROCARankUtil.IsSoldier(candidate))
            {
                Fail("ROCA_Conferral_FailCandidate".Translate(candidate?.LabelShort ?? "?"));
                return;
            }
            if (!sent || officer.Dead || officer.Destroyed || (arrivedTick >= 0 && (!officer.Spawned || officer.Downed)))
            {
                Fail("ROCA_Conferral_FailOfficer".Translate(officer.LabelShort));
                return;
            }
            if (!officer.Spawned)
            {
                return; // still aboard
            }
            if (arrivedTick < 0)
            {
                arrivedTick = Find.TickManager.TicksGame;
            }
            GatherParty();
            if (TicksLeft <= 0 && ROCACeremonyUtil.CeremonyOf(officer) == null)
            {
                Fail("ROCA_Conferral_FailExpired".Translate(officer.LabelShort, candidate.LabelShort));
            }
        }

        private int TicksLeft => arrivedTick + stayTicks - Find.TickManager.TicksGame;

        /// <summary>The transport lets its passengers out one by one; each joins the lord once on the ground.</summary>
        private void GatherParty()
        {
            Lord lord = officer.GetLord();
            if (lord == null)
            {
                IntVec3 point = ROCAConferralUtil.AssemblyGroundOn(officer.Map)?.Position ?? officer.Position;
                lord = LordMaker.MakeNewLord(officer.Faction, new LordJob_ROCAConferral(quest, officer, shuttle, point), officer.Map,
                    new[] { officer });
            }
            foreach (Pawn p in party)
            {
                if (p.Spawned && p.Map == lord.Map && !p.Downed && p.GetLord() == null)
                {
                    lord.AddPawn(p);
                }
                // Before the lord exists the vanilla think tree sends visitors off the map, and joining a lord
                // does not interrupt that walk: without this the whole party could simply leave.
                if (p.Spawned && p.GetLord() == lord && p.CurJob?.exitMapOnArrival == true)
                {
                    p.jobs.EndCurrentJob(JobCondition.InterruptForced);
                }
            }
        }

        /// <summary>Handled on the next tick: ending the quest in the middle of damage being applied is asking for trouble.</summary>
        public void Notify_PartyMemberAttacked() => attacked = true;

        private void Fail(string text)
        {
            Find.LetterStack.ReceiveLetter("ROCA_Conferral_FailLabel".Translate(candidate?.LabelShort ?? "?"), text,
                LetterDefOf.NegativeEvent, candidate, officer.Faction, quest);
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
        }

        public override void Cleanup()
        {
            base.Cleanup();
            PromotionCeremony ceremony = ROCACeremonyUtil.CeremonyOf(officer);
            if (ceremony != null)
            {
                ROCACeremonyUtil.Comp(officer.Map).Cancel(ceremony, "ROCA_Ceremony_Interrupted".Translate());
            }
            party.Select(p => p.GetLord()).FirstOrDefault(l => l != null)?.ReceiveMemo(LordJob_ROCAConferral.LeaveMemo);
        }

        // ------------------------------------------------------------ starting the ceremony

        /// <summary>The officer is on the ground and the ceremony can be ordered.</summary>
        public bool OfficerWaiting => State == QuestPartState.Enabled && arrivedTick >= 0 && officer.Spawned && !officer.Downed;

        /// <summary>Why the planning window cannot be opened now, or null. The window shows what else stands in the way.</summary>
        private string StartBlocker()
        {
            if (ROCAConferralUtil.AssemblyGroundOn(officer.Map) == null)
            {
                return "ROCA_Conferral_NoGround".Translate();
            }
            if (!candidate.Spawned || candidate.Map != officer.Map)
            {
                return "ROCA_Conferral_CandidateAway".Translate(candidate.LabelShort);
            }
            AcceptanceReport can = ROCACeremonyUtil.CanPreside(officer, candidate, rank);
            return can.Accepted ? null : can.Reason;
        }

        /// <summary>Why the candidate cannot be promoted now, or null.</summary>
        public string CandidateBlocker()
        {
            List<string> blockers = ROCARankUtil.PromotionBlockers(candidate, rank, branch);
            if (blockers.Count > 0)
            {
                return blockers[0];
            }
            AcceptanceReport fit = ROCACeremonyUtil.Fit(candidate);
            return fit.Accepted ? null : fit.Reason;
        }

        /// <summary>Shown on the officer and on the assembly ground.</summary>
        public Command BeginCommand()
        {
            Command_Action command = new Command_Action
            {
                defaultLabel = "ROCA_Conferral_Begin".Translate(candidate.LabelShort),
                defaultDesc = "ROCA_Conferral_BeginDesc".Translate(officer.LabelShort, candidate.LabelShort, rank.label),
                icon = ROCARankUtil.CeremonyIcon,
                action = OpenPlanner,
            };
            string blocker = StartBlocker();
            if (blocker != null)
            {
                command.Disable(blocker);
            }
            return command;
        }

        public FloatMenuOption BeginOption()
        {
            string label = "ROCA_Conferral_Begin".Translate(candidate.LabelShort);
            string blocker = StartBlocker();
            return blocker == null ? new FloatMenuOption(label, OpenPlanner) : new FloatMenuOption(label + " (" + blocker + ")", null);
        }

        private void OpenPlanner()
        {
            if (StartBlocker() != null)
            {
                return; // changed while the menu was open
            }
            Thing ground = ROCAConferralUtil.AssemblyGroundOn(officer.Map);
            if (Dialog_PromotionCeremony.Available)
            {
                Find.WindowStack.Add(new Dialog_PromotionCeremony(ground, this));
                return;
            }
            string blocker = CandidateBlocker();
            if (blocker != null)
            {
                Messages.Message(blocker, candidate, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            ROCACeremonyUtil.BeginFlow(candidate, rank, branch, ground, officer);
        }

        // ------------------------------------------------------------ alert

        public override AlertReport AlertReport => OfficerWaiting && ROCACeremonyUtil.CeremonyOf(officer) == null
            ? AlertReport.CulpritIs(officer) : AlertReport.Inactive;

        public override string AlertLabel => "ROCA_Conferral_AlertLabel".Translate();

        public override string AlertExplanation => "ROCA_Conferral_AlertDesc".Translate(officer.LabelShort, candidate.LabelShort,
            TicksLeft.ToStringTicksToPeriod());

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref candidate, "candidate");
            Scribe_Defs.Look(ref rank, "rank");
            Scribe_Defs.Look(ref branch, "branch");
            Scribe_References.Look(ref officer, "officer");
            Scribe_Collections.Look(ref party, "party", LookMode.Reference);
            Scribe_Defs.Look(ref transportShipDef, "transportShipDef");
            Scribe_Values.Look(ref stayTicks, "stayTicks");
            Scribe_References.Look(ref shuttle, "shuttle");
            Scribe_Values.Look(ref sent, "sent");
            Scribe_Values.Look(ref arrivedTick, "arrivedTick", -1);
            Scribe_Values.Look(ref attacked, "attacked");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                party ??= new List<Pawn>();
                party.RemoveAll(p => p == null);
            }
        }
    }

    /// <summary>Waits at the assembly ground until told to leave, then boards the transport (or walks off without one).</summary>
    public class LordJob_ROCAConferral : LordJob
    {
        public const string LeaveMemo = "ROCA_ConferralOver";

        private Quest quest;
        private Pawn officer;
        private Thing shuttle;
        private IntVec3 point;

        public LordJob_ROCAConferral()
        {
        }

        public LordJob_ROCAConferral(Quest quest, Pawn officer, Thing shuttle, IntVec3 point)
        {
            this.quest = quest;
            this.officer = officer;
            this.shuttle = shuttle;
            this.point = point;
        }

        public Pawn Officer => officer;

        public QuestPart_ROCAConferral Part => quest?.PartsListForReading.OfType<QuestPart_ROCAConferral>().FirstOrDefault();

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_ROCAConferralWait wait = new LordToil_ROCAConferralWait(point);
            graph.StartingToil = wait;
            LordToil exit = shuttle == null
                ? (LordToil)new LordToil_ExitMap(LocomotionUrgency.Jog)
                : new LordToil_EnterShuttleOrLeave(shuttle, LocomotionUrgency.Jog, canDig: true, interruptCurrentJob: true);
            graph.AddToil(exit);
            Transition leave = new Transition(wait, exit);
            leave.AddTrigger(new Trigger_Memo(LeaveMemo));
            graph.AddTransition(leave);
            return graph;
        }

        public override void ExposeData()
        {
            Scribe_References.Look(ref quest, "quest");
            Scribe_References.Look(ref officer, "officer");
            Scribe_References.Look(ref shuttle, "shuttle");
            Scribe_Values.Look(ref point, "point");
        }
    }

    public class LordToil_ROCAConferralWait : LordToil_DefendPoint
    {
        public LordToil_ROCAConferralWait(IntVec3 point) : base(point, 15f, 4f)
        {
        }

        /// <summary>A sleeping officer cannot preside.</summary>
        public override bool AllowSatisfyLongNeeds => false;

        private QuestPart_ROCAConferral WaitingPart(Pawn p)
        {
            LordJob_ROCAConferral job = (LordJob_ROCAConferral)lord.LordJob;
            QuestPart_ROCAConferral part = p == job.Officer ? job.Part : null;
            return part != null && part.OfficerWaiting ? part : null;
        }

        public override void DrawPawnGUIOverlay(Pawn pawn)
        {
            if (WaitingPart(pawn) != null && ROCACeremonyUtil.CeremonyOf(pawn) == null)
            {
                pawn.Map.overlayDrawer.DrawOverlay(pawn, OverlayTypes.QuestionMark);
            }
        }

        public override IEnumerable<Gizmo> GetPawnGizmos(Pawn p)
        {
            QuestPart_ROCAConferral part = WaitingPart(p);
            if (part != null)
            {
                yield return part.BeginCommand();
            }
        }

        public override IEnumerable<FloatMenuOption> ExtraFloatMenuOptions(Pawn target, Pawn forPawn)
        {
            QuestPart_ROCAConferral part = WaitingPart(target);
            if (part != null)
            {
                yield return part.BeginOption();
            }
        }
    }
}
