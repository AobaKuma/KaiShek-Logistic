using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace ROCALogistic
{
    /// <summary>
    /// A promotion ceremony (晉升典禮) in progress: a superior officer presides, the candidate stands before them,
    /// and off-duty soldiers fall in behind. The rank is conferred when the presider finishes.
    /// </summary>
    public class PromotionCeremony : IExposable
    {
        public Pawn presider;
        public Pawn candidate;
        public ROCA_RankDef rank;
        public ROCA_BranchDef branch;
        public IntVec3 spot;
        public IntVec3 candidateCell;
        public List<Pawn> attendees = new List<Pawn>();
        public int startTick;

        public void ExposeData()
        {
            Scribe_References.Look(ref presider, "presider");
            Scribe_References.Look(ref candidate, "candidate");
            Scribe_Defs.Look(ref rank, "rank");
            Scribe_Defs.Look(ref branch, "branch");
            Scribe_Values.Look(ref spot, "spot");
            Scribe_Values.Look(ref candidateCell, "candidateCell");
            Scribe_Collections.Look(ref attendees, "attendees", LookMode.Reference);
            Scribe_Values.Look(ref startTick, "startTick");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                attendees ??= new List<Pawn>();
                attendees.RemoveAll(p => p == null);
            }
        }
    }

    /// <summary>Tracks ceremonies on a map and cancels any whose participants drop out.</summary>
    public class MapComponent_ROCACeremony : MapComponent
    {
        private List<PromotionCeremony> ceremonies = new List<PromotionCeremony>();

        public MapComponent_ROCACeremony(Map map) : base(map)
        {
        }

        public IEnumerable<PromotionCeremony> Active => ceremonies;

        public PromotionCeremony ForPawn(Pawn p) =>
            ceremonies.FirstOrDefault(c => c.presider == p || c.candidate == p || c.attendees.Contains(p));

        public void Add(PromotionCeremony c) => ceremonies.Add(c);

        public override void MapComponentTick()
        {
            if (ceremonies.Count == 0 || Find.TickManager.TicksGame % 250 != 0)
            {
                return;
            }
            for (int i = ceremonies.Count - 1; i >= 0; i--)
            {
                PromotionCeremony c = ceremonies[i];
                // short grace period so freshly ordered jobs have started
                if (Find.TickManager.TicksGame - c.startTick < 120)
                {
                    continue;
                }
                if (!ROCACeremonyUtil.StillValid(c.presider, ROCA_JobDefOf.ROCA_Job_PresidePromotion)
                    || !ROCACeremonyUtil.StillValid(c.candidate, ROCA_JobDefOf.ROCA_Job_ReceivePromotion))
                {
                    Cancel(c, "ROCA_Ceremony_Interrupted".Translate());
                    continue;
                }
                c.attendees.RemoveAll(a => !ROCACeremonyUtil.StillValid(a, ROCA_JobDefOf.ROCA_Job_AttendPromotion));
            }
        }

        public void Complete(PromotionCeremony c)
        {
            if (!ceremonies.Remove(c))
            {
                return;
            }
            List<string> blockers = ROCARankUtil.PromotionBlockers(c.candidate, c.rank, c.branch);
            if (blockers.Count > 0)
            {
                Messages.Message("ROCA_Ceremony_Failed".Translate(c.candidate.LabelShort, blockers[0]), c.candidate,
                    MessageTypeDefOf.NegativeEvent);
                EndJobs(c, JobCondition.Incompletable);
                return;
            }

            ROCARankUtil.Promote(c.candidate, c.rank, c.branch);

            MemoryThoughtHandler mem = c.candidate.needs?.mood?.thoughts?.memories;
            if (mem != null)
            {
                mem.TryGainMemory(ROCA_DefOf.ROCA_Thought_PromotionCeremony);
                mem.TryGainMemory(ROCA_DefOf.ROCA_Thought_PromotedBy, c.presider);
            }
            ROCACeremonyUtil.AddMentorRelation(c.candidate, c.presider);
            c.presider.needs?.mood?.thoughts?.memories?.TryGainMemory(ROCA_DefOf.ROCA_Thought_AttendedPromotion);
            foreach (Pawn a in c.attendees)
            {
                a.needs?.mood?.thoughts?.memories?.TryGainMemory(ROCA_DefOf.ROCA_Thought_AttendedPromotion);
            }

            Find.LetterStack.ReceiveLetter(
                "ROCA_Ceremony_LetterLabel".Translate(c.candidate.LabelShort),
                "ROCA_Ceremony_LetterText".Translate(c.presider.LabelShort, c.candidate.LabelShort,
                    ROCARankUtil.RankHediff(c.candidate).Label, c.attendees.Count,
                    c.presider.Named("PRESIDER"), c.candidate.Named("CANDIDATE")),
                LetterDefOf.PositiveEvent, c.candidate);

            EndJobs(c, JobCondition.Succeeded);
        }

        public void Cancel(PromotionCeremony c, string reason)
        {
            if (!ceremonies.Remove(c))
            {
                return;
            }
            Messages.Message("ROCA_Ceremony_Cancelled".Translate(c.candidate?.LabelShort ?? "?", reason),
                new TargetInfo(c.spot, map), MessageTypeDefOf.NegativeEvent, historical: false);
            EndJobs(c, JobCondition.InterruptForced);
        }

        private static void EndJobs(PromotionCeremony c, JobCondition cond)
        {
            void End(Pawn p, JobDef def)
            {
                if (p?.jobs?.curJob != null && p.jobs.curJob.def == def)
                {
                    p.jobs.EndCurrentJob(cond);
                }
            }
            End(c.presider, ROCA_JobDefOf.ROCA_Job_PresidePromotion);
            End(c.candidate, ROCA_JobDefOf.ROCA_Job_ReceivePromotion);
            foreach (Pawn a in c.attendees.ToList())
            {
                End(a, ROCA_JobDefOf.ROCA_Job_AttendPromotion);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref ceremonies, "rocaCeremonies", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                ceremonies ??= new List<PromotionCeremony>();
                ceremonies.RemoveAll(c => c == null || c.presider == null || c.candidate == null || c.rank == null);
            }
        }
    }

    [DefOf]
    public static class ROCA_JobDefOf
    {
        public static JobDef ROCA_Job_PresidePromotion;
        public static JobDef ROCA_Job_ReceivePromotion;
        public static JobDef ROCA_Job_AttendPromotion;

        static ROCA_JobDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(ROCA_JobDefOf));
        }
    }

    /// <summary>Who may preside, who may stand for promotion, and starting a ceremony.</summary>
    public static class ROCACeremonyUtil
    {
        public const int MaxAttendees = 16;

        /// <summary>
        /// Permanent one-way pair: the candidate calls the presider their superior (上級),
        /// the presider calls the candidate their subordinate (下級). Not duplicated on later promotions.
        /// </summary>
        public static void AddMentorRelation(Pawn candidate, Pawn presider)
        {
            if (candidate?.relations == null || presider?.relations == null || candidate == presider)
            {
                return;
            }
            if (!candidate.relations.DirectRelationExists(ROCA_DefOf.ROCA_Relation_Mentor, presider))
            {
                candidate.relations.AddDirectRelation(ROCA_DefOf.ROCA_Relation_Mentor, presider);
            }
            if (!presider.relations.DirectRelationExists(ROCA_DefOf.ROCA_Relation_Protege, candidate))
            {
                presider.relations.AddDirectRelation(ROCA_DefOf.ROCA_Relation_Protege, candidate);
            }
        }

        public static MapComponent_ROCACeremony Comp(Map map) => map?.GetComponent<MapComponent_ROCACeremony>();

        public static PromotionCeremony CeremonyOf(Pawn p) => p?.MapHeld == null ? null : Comp(p.MapHeld)?.ForPawn(p);

        internal static bool StillValid(Pawn p, JobDef job) =>
            p != null && p.Spawned && !p.Dead && !p.Downed && !p.InMentalState && p.CurJobDef == job;

        /// <summary>
        /// Officer promotions are conferred by a superior: if anyone in the unit outranks the target rank,
        /// the promotion goes through a ceremony. Otherwise headquarters sends an officer (<see cref="ROCAConferralUtil"/>).
        /// Ranks conferred through officer training are excluded (they graduate into the rank).
        /// </summary>
        public static bool RequiresCeremony(Pawn candidate, ROCA_RankDef target)
        {
            if (target == null || target.track != ROCARankTrack.Officer || ROCAOfficerTrainingUtil.RequiresTraining(target))
            {
                return false;
            }
            return ROCARankUtil.AllSoldiers().Any(p => p != candidate && IsSuperiorTo(p, target));
        }

        public static bool IsSuperiorTo(Pawn p, ROCA_RankDef target)
        {
            ROCA_RankDef r = ROCARankUtil.GetRank(p);
            return r != null && r.track == ROCARankTrack.Officer && r.rankOrder > target.rankOrder;
        }

        public static AcceptanceReport CanPreside(Pawn presider, Pawn candidate, ROCA_RankDef target)
        {
            if (presider == candidate || (!IsSuperiorTo(presider, target) && !ROCAConferralUtil.IsConferring(presider, candidate)))
            {
                return false;
            }
            if (!presider.Spawned || presider.Map != candidate.MapHeld)
            {
                return "ROCA_Ceremony_PresiderAbsent".Translate();
            }
            AcceptanceReport fit = Fit(presider);
            if (!fit.Accepted)
            {
                return fit;
            }
            if (!presider.health.capacities.CapableOf(PawnCapacityDefOf.Talking))
            {
                return "ROCA_Ceremony_CannotTalk".Translate(presider.LabelShort);
            }
            return true;
        }

        /// <summary>Physical readiness for any ceremony role.</summary>
        public static AcceptanceReport Fit(Pawn p)
        {
            if (!p.Spawned || p.Downed || p.InMentalState || !p.Awake())
            {
                return "ROCA_Ceremony_Unfit".Translate(p.LabelShort);
            }
            if (p.Drafted)
            {
                return "ROCA_Ceremony_Drafted".Translate(p.LabelShort);
            }
            if (CeremonyOf(p) != null)
            {
                return "ROCA_Ceremony_Busy".Translate(p.LabelShort);
            }
            return true;
        }

        /// <summary>Fit, awake out of bed and not taken up by a ritual, caravan or the like.</summary>
        public static AcceptanceReport CanAttend(Pawn p)
        {
            AcceptanceReport fit = Fit(p);
            if (!fit.Accepted)
            {
                return fit;
            }
            return p.InBed() || p.GetLord() != null ? "ROCA_Ceremony_Occupied".Translate(p.LabelShort) : AcceptanceReport.WasAccepted;
        }

        /// <summary>Presiders able to confer this rank right now, most senior first.</summary>
        public static List<Pawn> AvailablePresiders(Pawn candidate, ROCA_RankDef target)
        {
            Map map = candidate.MapHeld;
            if (map == null)
            {
                return new List<Pawn>();
            }
            return map.mapPawns.FreeColonistsSpawned
                .Where(p => CanPreside(p, candidate, target).Accepted)
                .OrderByDescending(p => ROCARankUtil.GetRank(p).rankOrder)
                .ToList();
        }

        /// <summary>Extra blockers that apply only when this promotion must be done by ceremony.</summary>
        public static List<string> CeremonyBlockers(Pawn candidate, ROCA_RankDef target)
        {
            List<string> list = new List<string>();
            AcceptanceReport fit = Fit(candidate);
            if (!fit.Accepted)
            {
                list.Add(fit.Reason);
            }
            if (AvailablePresiders(candidate, target).Count == 0)
            {
                // say why the nearest superior can't do it, if there is one on the map
                Pawn anySuperior = candidate.MapHeld?.mapPawns.FreeColonistsSpawned.FirstOrDefault(p => p != candidate && IsSuperiorTo(p, target));
                string why = anySuperior != null ? CanPreside(anySuperior, candidate, target).Reason : null;
                list.Add(why.NullOrEmpty() ? "ROCA_Ceremony_PresiderAbsent".Translate().ToString() : why);
            }
            return list;
        }

        // ---------------------------------------------------------------- starting

        /// <summary>Plans the ceremony in <see cref="Dialog_PromotionCeremony"/>, or with float menus if no expansion is installed.</summary>
        public static void OpenPlanner(Pawn candidate, ROCARankUtil.PromotionOption option, Thing ground)
        {
            if (Dialog_PromotionCeremony.Available)
            {
                Find.WindowStack.Add(new Dialog_PromotionCeremony(ground, candidate, option));
            }
            else
            {
                BeginFlow(candidate, option.rank, option.branch, ground);
            }
        }

        /// <summary>Choose a presider (if several), then start on the assembly ground.</summary>
        public static void BeginFlow(Pawn candidate, ROCA_RankDef rank, ROCA_BranchDef branch, Thing ground, Pawn presider = null)
        {
            if (presider == null)
            {
                List<Pawn> presiders = AvailablePresiders(candidate, rank);
                if (presiders.Count == 0)
                {
                    return;
                }
                if (presiders.Count > 1)
                {
                    List<FloatMenuOption> opts = presiders.Select(p => new FloatMenuOption(
                        "ROCA_Ceremony_PresidedBy".Translate(p.LabelShort, ROCARankUtil.RankHediff(p).Label),
                        () => BeginFlow(candidate, rank, branch, ground, p))).ToList();
                    Find.WindowStack.Add(new FloatMenu(opts));
                    return;
                }
                presider = presiders[0];
            }

            AcceptanceReport found = TryFindSpot(ground, presider, candidate, out IntVec3 spot);
            if (!found.Accepted)
            {
                Messages.Message(found.Reason, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            Begin(presider, candidate, rank, branch, spot, ground.OccupiedRect());
        }

        /// <summary>
        /// Where the presider stands: as near the front edge as possible, so candidate and formation line up on the ground below.
        /// The ground may be gone, or the candidate off the map, by the time a menu choice is made.
        /// </summary>
        public static AcceptanceReport TryFindSpot(Thing ground, Pawn presider, Pawn candidate, out IntVec3 spot)
        {
            spot = IntVec3.Invalid;
            if (!ground.Spawned || candidate.Map != ground.Map)
            {
                return "ROCA_Ceremony_BadSpot".Translate();
            }
            CellRect rect = ground.OccupiedRect();
            IntVec3 front = new IntVec3(rect.CenterCell.x, 0, rect.maxZ);
            AcceptanceReport firstFailure = true;
            foreach (IntVec3 cell in rect.Cells.OrderBy(c => c.DistanceToSquared(front)))
            {
                AcceptanceReport ok = Validate(ground.Map, cell, presider, candidate);
                if (ok.Accepted)
                {
                    spot = cell;
                    return true;
                }
                if (firstFailure.Accepted)
                {
                    firstFailure = ok;
                }
            }
            return firstFailure;
        }

        private static AcceptanceReport Validate(Map map, IntVec3 spot, Pawn presider, Pawn candidate)
        {
            if (!spot.InBounds(map) || spot.Fogged(map) || !spot.Standable(map))
            {
                return "ROCA_Ceremony_BadSpot".Translate();
            }
            if (!presider.CanReach(spot, PathEndMode.OnCell, Danger.Some))
            {
                return "ROCA_Ceremony_Unreachable".Translate(presider.LabelShort);
            }
            if (!TryFindCandidateCell(map, spot, candidate, out _))
            {
                return "ROCA_Ceremony_BadSpot".Translate();
            }
            return true;
        }

        private static bool TryFindCandidateCell(Map map, IntVec3 spot, Pawn candidate, out IntVec3 cell)
        {
            foreach (IntVec3 off in new[] { new IntVec3(0, 0, -2), new IntVec3(0, 0, -1), new IntVec3(1, 0, -2), new IntVec3(-1, 0, -2), new IntVec3(0, 0, 2) })
            {
                IntVec3 c = spot + off;
                if (c.InBounds(map) && c.Standable(map) && candidate.CanReach(c, PathEndMode.OnCell, Danger.Some))
                {
                    cell = c;
                    return true;
                }
            }
            cell = IntVec3.Invalid;
            return false;
        }

        /// <summary>Formation cells behind the candidate: rows facing the presider, filling the ground first.</summary>
        private static IEnumerable<IntVec3> FormationCells(Map map, IntVec3 spot, IntVec3 candidateCell, CellRect ground)
        {
            int[] xs = { 0, 1, -1, 2, -2, 3, -3 };
            int dir = candidateCell.z <= spot.z ? -1 : 1;
            return Enumerable.Range(3, 5)
                .SelectMany(row => xs.Select(x => spot + new IntVec3(x, 0, row * dir)))
                .Where(c => c.InBounds(map) && c.Standable(map) && c != candidateCell)
                .OrderBy(c => ground.Contains(c) ? 0 : 1);
        }

        /// <param name="attendees">Who falls in; null for every off-duty soldier.</param>
        public static void Begin(Pawn presider, Pawn candidate, ROCA_RankDef rank, ROCA_BranchDef branch, IntVec3 spot, CellRect ground,
            List<Pawn> attendees = null)
        {
            Map map = candidate.Map;
            MapComponent_ROCACeremony comp = Comp(map);
            if (comp == null || !TryFindCandidateCell(map, spot, candidate, out IntVec3 candCell))
            {
                return;
            }
            PromotionCeremony c = new PromotionCeremony
            {
                presider = presider,
                candidate = candidate,
                rank = rank,
                branch = branch,
                spot = spot,
                candidateCell = candCell,
                startTick = Find.TickManager.TicksGame,
            };
            comp.Add(c);

            presider.jobs.TryTakeOrderedJob(JobMaker.MakeJob(ROCA_JobDefOf.ROCA_Job_PresidePromotion, candidate, spot), JobTag.Misc);
            candidate.jobs.TryTakeOrderedJob(JobMaker.MakeJob(ROCA_JobDefOf.ROCA_Job_ReceivePromotion, presider, candCell), JobTag.Misc);

            using (IEnumerator<IntVec3> cells = FormationCells(map, spot, candCell, ground).GetEnumerator())
            {
                foreach (Pawn p in attendees ?? ROCARankUtil.SoldiersOn(map).ToList())
                {
                    if (c.attendees.Count >= MaxAttendees)
                    {
                        break;
                    }
                    if (p == presider || p == candidate || !CanAttend(p).Accepted)
                    {
                        continue;
                    }
                    IntVec3 cell = IntVec3.Invalid;
                    while (cells.MoveNext())
                    {
                        if (p.CanReach(cells.Current, PathEndMode.OnCell, Danger.Some))
                        {
                            cell = cells.Current;
                            break;
                        }
                    }
                    if (!cell.IsValid)
                    {
                        break;
                    }
                    c.attendees.Add(p);
                    p.jobs.TryTakeOrderedJob(JobMaker.MakeJob(ROCA_JobDefOf.ROCA_Job_AttendPromotion, presider, cell), JobTag.Misc);
                }
            }

            Messages.Message("ROCA_Ceremony_Started".Translate(presider.LabelShort, candidate.LabelShort,
                    ROCAOfficerTrainingUtil.RankLabel(rank, branch)),
                new TargetInfo(spot, map), MessageTypeDefOf.NeutralEvent, historical: false);
        }
    }

    // ==================================================================== job drivers

    /// <summary>Presider: walk to the spot, wait for the candidate, read the order and pin the rank, then confer it.</summary>
    public class JobDriver_PresidePromotion : JobDriver
    {
        public const int CeremonyTicks = 1500;
        private const int MaxWaitTicks = 7500;

        private Pawn Candidate => (Pawn)job.GetTarget(TargetIndex.A).Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        private PromotionCeremony Ceremony => ROCACeremonyUtil.Comp(pawn.Map)?.ForPawn(pawn);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => Ceremony == null);
            this.FailOnDespawnedOrNull(TargetIndex.A);

            yield return Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.OnCell);

            Toil wait = ToilMaker.MakeToil("ROCA_WaitCandidate");
            wait.defaultCompleteMode = ToilCompleteMode.Never;
            wait.tickAction = () =>
            {
                pawn.rotationTracker.FaceTarget(Candidate);
                PromotionCeremony c = Ceremony;
                if (c != null && Candidate.Position == c.candidateCell && !Candidate.pather.Moving)
                {
                    ReadyForNextToil();
                }
                else if (c == null || Find.TickManager.TicksGame - c.startTick > MaxWaitTicks)
                {
                    EndJobWith(JobCondition.Incompletable);
                }
            };
            wait.handlingFacing = true;
            yield return wait;

            Toil ceremony = ToilMaker.MakeToil("ROCA_Ceremony");
            ceremony.defaultCompleteMode = ToilCompleteMode.Delay;
            ceremony.defaultDuration = CeremonyTicks;
            ceremony.handlingFacing = true;
            ceremony.initAction = () => Say("ROCA_Ceremony_Say_Order");
            ceremony.tickAction = () =>
            {
                pawn.rotationTracker.FaceTarget(Candidate);
                if (ticksLeftThisToil == CeremonyTicks / 2)
                {
                    Say("ROCA_Ceremony_Say_Pin");
                }
            };
            ceremony.WithProgressBarToilDelay(TargetIndex.A);
            yield return ceremony;

            Toil finish = ToilMaker.MakeToil("ROCA_CeremonyFinish");
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            finish.initAction = () =>
            {
                Say("ROCA_Ceremony_Say_Done");
                PromotionCeremony c = Ceremony;
                if (c != null)
                {
                    ROCACeremonyUtil.Comp(pawn.Map).Complete(c);
                }
            };
            yield return finish;
        }

        private void Say(string key)
        {
            MoteMaker.ThrowText(pawn.DrawPos + new Vector3(0f, 0f, 0.6f), pawn.Map, key.Translate(), 3.5f);
        }
    }

    /// <summary>Candidate and attendees: go to the assigned cell and stand at attention facing the presider.</summary>
    public class JobDriver_StandForPromotion : JobDriver
    {
        private Pawn Presider => (Pawn)job.GetTarget(TargetIndex.A).Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => ROCACeremonyUtil.Comp(pawn.Map)?.ForPawn(pawn) == null);
            this.FailOnDespawnedOrNull(TargetIndex.A);

            yield return Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.OnCell);

            Toil stand = ToilMaker.MakeToil("ROCA_StandAtAttention");
            stand.defaultCompleteMode = ToilCompleteMode.Never;
            stand.handlingFacing = true;
            stand.tickAction = () => pawn.rotationTracker.FaceTarget(Presider);
            stand.socialMode = RandomSocialMode.Off;
            yield return stand;
        }
    }
}
