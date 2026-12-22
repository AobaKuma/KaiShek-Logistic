using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace ROCALogistic
{
    [DefOf]
    public static class ROCA_DMCRecruit_DefOf
    {
        public static PawnKindDef ROCA_DMC_Recruiter;
        public static JobDef ROCA_TalkToRecruiter;

        static ROCA_DMCRecruit_DefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(ROCA_DMCRecruit_DefOf));
    }

    /// <summary>
    /// First contact through the Talent Recruitment Center (DESIGN §3.1–3.2): a recruiter visits the
    /// colony in person, either on a natural schedule or because the colony answered the recruitment
    /// broadcast. Talking to the recruiter is the only way to join. Kept apart from
    /// <see cref="WorldComponent_DMC"/>, which only cares about the time after contact.
    /// </summary>
    public class WorldComponent_DMCRecruitment : WorldComponent
    {
        private const int CheckInterval = 250;
        private const float FirstVisitMinDays = 5f;
        private const float FirstVisitMaxDays = 10f;
        private const float RevisitMinDays = 15f;
        private const float RevisitMaxDays = 30f;
        private const float RequestMinDays = 1f;
        private const float RequestMaxDays = 3f;
        private const float RefuseDelayDays = 30f;
        private const float AttackBanDays = 60f;
        private const float RetryDays = 1f;
        public const float AttackFrontPenalty = 50f;

        private int nextVisitTick = -1;
        public bool requested;
        private int bannedUntilTick = -1;

        /// <summary>The colony once attacked a recruiter's party: joining later costs front and an extra screening.</summary>
        public bool attackedBefore;

        private Pawn recruiter;
        private List<Pawn> party = new List<Pawn>();
        /// <summary>No more talks this visit (refused, attacked or joined); the party is on its way out.</summary>
        private bool visitClosed;
        private bool attackPenalized;

        public WorldComponent_DMCRecruitment(World world) : base(world)
        {
        }

        public static WorldComponent_DMCRecruitment Get => Find.World?.GetComponent<WorldComponent_DMCRecruitment>();

        private static bool Contacted => WorldComponent_DMC.Get?.contacted ?? true;

        // ================================================================== queries

        public Pawn Recruiter => recruiter;

        public bool VisitActive => recruiter != null && party.Count > 0;

        public bool Banned => bannedUntilTick > 0 && Find.TickManager.TicksGame < bannedUntilTick;

        public float BanDaysLeft => Banned ? (bannedUntilTick - Find.TickManager.TicksGame) / (float)GenDate.TicksPerDay : 0f;

        public float DaysUntilVisit => nextVisitTick < 0 ? -1f : Mathf.Max(0f, (nextVisitTick - Find.TickManager.TicksGame) / (float)GenDate.TicksPerDay);

        /// <summary>Whether this pawn is the recruiter of the current visit and can be talked to.</summary>
        public bool IsTalkableRecruiter(Pawn p)
        {
            return p != null && p == recruiter && VisitActive && !Contacted && p.Spawned && !p.Downed && !p.Dead
                   && !p.IsPrisoner && p.Faction == WorldComponent_DMC.Get?.Faction && !visitClosed;
        }

        // ================================================================== tick

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            int now = Find.TickManager.TicksGame;
            if (now % CheckInterval != 0)
            {
                return;
            }
            if (VisitActive)
            {
                MonitorVisit();
                return;
            }
            if (Contacted)
            {
                return;
            }
            if (nextVisitTick < 0)
            {
                nextVisitTick = now + DaysToTicks(Rand.Range(FirstVisitMinDays, FirstVisitMaxDays));
            }
            if (now >= nextVisitTick && !Banned)
            {
                if (!TryStartVisit())
                {
                    nextVisitTick = now + DaysToTicks(RetryDays);
                }
            }
        }

        private static int DaysToTicks(float days) => Mathf.RoundToInt(days * GenDate.TicksPerDay);

        // ================================================================== scheduling

        /// <summary>The colony answered the broadcast: a recruiter arrives within 1–3 days.</summary>
        public float RequestVisit()
        {
            int now = Find.TickManager.TicksGame;
            int at = now + DaysToTicks(Rand.Range(RequestMinDays, RequestMaxDays));
            if (nextVisitTick < 0 || at < nextVisitTick)
            {
                nextVisitTick = at;
            }
            requested = true;
            return DaysUntilVisit;
        }

        private void ScheduleNext(float extraDays = 0f)
        {
            nextVisitTick = Find.TickManager.TicksGame + DaysToTicks(Rand.Range(RevisitMinDays, RevisitMaxDays) + extraDays);
            requested = false;
        }

        // ================================================================== visit

        private static Map TargetMap()
        {
            return Find.Maps.Where(m => m.IsPlayerHome && m.mapPawns.FreeColonistsSpawnedCount > 0)
                .OrderByDescending(m => m.mapPawns.FreeColonistsSpawnedCount)
                .FirstOrDefault();
        }

        private bool TryStartVisit()
        {
            Faction dmc = WorldComponent_DMC.Get?.Faction;
            Map map = TargetMap();
            if (dmc == null || map == null || GenHostility.AnyHostileActiveThreatToPlayer(map))
            {
                return false;
            }
            if (dmc.HostileTo(Faction.OfPlayer))
            {
                // Hidden factions have no goodwill, so this only happens through other mods; keep the recruiters peaceful.
                dmc.SetRelationDirect(Faction.OfPlayer, FactionRelationKind.Neutral, canSendHostilityLetter: false);
            }
            if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entry, map, CellFinder.EdgeRoadChance_Friendly))
            {
                return false;
            }
            if (!RCellFinder.TryFindRandomSpotJustOutsideColony(entry, map, out IntVec3 chill))
            {
                chill = CellFinder.RandomClosewalkCellNear(map.Center, map, 10);
            }

            List<Pawn> pawns = new List<Pawn>();
            Pawn r = PawnGenerator.GeneratePawn(ROCA_DMCRecruit_DefOf.ROCA_DMC_Recruiter, dmc, map.Tile);
            pawns.Add(r);
            PawnKindDef escortKind = PawnKindDef.Named("ROCA_Gar_Reservist");
            int escorts = Rand.RangeInclusive(1, 2);
            for (int i = 0; i < escorts && escortKind != null; i++)
            {
                pawns.Add(PawnGenerator.GeneratePawn(escortKind, dmc, map.Tile));
            }
            foreach (Pawn p in pawns)
            {
                GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(entry, map, 5), map);
            }

            int stay = DaysToTicks(Rand.Range(1.25f, 1.75f));
            LordMaker.MakeNewLord(dmc, new LordJob_VisitColony(dmc, chill, stay) { gifts = new List<Thing>() }, map, pawns);

            recruiter = r;
            party = pawns;
            visitClosed = false;
            attackPenalized = false;
            nextVisitTick = -1;

            string text = requested ? "ROCA_DMC_RecruiterArrivedRequested" : "ROCA_DMC_RecruiterArrived";
            Find.LetterStack.ReceiveLetter("ROCA_DMC_RecruiterArrivedLabel".Translate(),
                text.Translate(r.Named("RECRUITER"), dmc.Name, attackedBefore ? "ROCA_DMC_RecruiterArrivedScreening".Translate().ToString() : ""),
                LetterDefOf.PositiveEvent, r);
            requested = false;
            return true;
        }

        private void MonitorVisit()
        {
            party.RemoveAll(p => p == null || p.Destroyed && !p.Dead);
            if (party.Any(p => p.IsPrisonerOfColony))
            {
                OnAttacked();
            }
            bool recruiterGone = recruiter == null || recruiter.Dead || !recruiter.Spawned || recruiter.Downed || recruiter.IsPrisoner;
            if (!recruiterGone)
            {
                return;
            }
            if (recruiter != null && !recruiter.Dead && !recruiter.Spawned && !recruiter.IsPrisoner)
            {
                // Walked off the map after the stay: an ordinary end of visit.
                if (!Contacted && !visitClosed)
                {
                    ScheduleNext();
                }
                ClearVisit();
                return;
            }
            // Recruiter down, dead or captured.
            if (!visitClosed && !Contacted)
            {
                Messages.Message("ROCA_DMC_RecruiterLost".Translate(), new LookTargets(recruiter), MessageTypeDefOf.NegativeEvent);
                ScheduleNext();
            }
            SendPartyAway(sendMessage: false);
            ClearVisit();
        }

        private void ClearVisit()
        {
            recruiter = null;
            party.Clear();
            visitClosed = false;
            attackPenalized = false;
        }

        private void SendPartyAway(bool sendMessage)
        {
            List<Pawn> leaving = party.Where(p => p != null && p.Spawned && !p.Dead && !p.IsPrisoner).ToList();
            if (leaving.Count > 0)
            {
                LeaveQuestPartUtility.MakePawnsLeave(leaving, sendMessage, null);
            }
        }

        /// <summary>Called from the damage hook and the prisoner check: the colony turned on the recruiters.</summary>
        public void Notify_PartyMemberAttacked(Pawn victim, Pawn attacker)
        {
            if (VisitActive && party.Contains(victim))
            {
                OnAttacked();
            }
        }

        private void OnAttacked()
        {
            if (attackPenalized || Contacted)
            {
                return;
            }
            attackPenalized = true;
            visitClosed = true;
            attackedBefore = true;
            bannedUntilTick = Find.TickManager.TicksGame + DaysToTicks(AttackBanDays);
            ScheduleNext();
            nextVisitTick = Mathf.Max(nextVisitTick, bannedUntilTick);
            Find.LetterStack.ReceiveLetter("ROCA_DMC_RecruiterAttackedLabel".Translate(),
                "ROCA_DMC_RecruiterAttackedText".Translate(AttackBanDays.ToString("0"), ROCA_DMCSettingsDef.FrontDegree(AttackFrontPenalty)),
                LetterDefOf.NegativeEvent, new LookTargets(party.Where(p => p != null && p.Spawned)));
            SendPartyAway(sendMessage: false);
        }

        // ================================================================== outcomes of the talk

        public void Join(Pawn negotiator)
        {
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            if (c == null || c.contacted)
            {
                return;
            }
            c.StartContact();
            if (attackedBefore)
            {
                c.AddFront(-AttackFrontPenalty, "ROCA_DMC_Log_ScreeningPenalty".Translate());
            }
            requested = false;
            nextVisitTick = -1;
            SendPartyAway(sendMessage: true);
            ClearVisit();
            DMCComms.OpenEnlistWindow();
        }

        public void Refuse()
        {
            ScheduleNext(RefuseDelayDays);
            Messages.Message("ROCA_DMC_RecruiterRefused".Translate(), MessageTypeDefOf.NeutralEvent, historical: false);
            SendPartyAway(sendMessage: false);
            visitClosed = true;
        }

        // ================================================================== save

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref nextVisitTick, "nextVisitTick", -1);
            Scribe_Values.Look(ref requested, "requested");
            Scribe_Values.Look(ref bannedUntilTick, "bannedUntilTick", -1);
            Scribe_Values.Look(ref attackedBefore, "attackedBefore");
            Scribe_Values.Look(ref visitClosed, "visitClosed");
            Scribe_Values.Look(ref attackPenalized, "attackPenalized");
            Scribe_References.Look(ref recruiter, "recruiter");
            Scribe_Collections.Look(ref party, "party", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                party ??= new List<Pawn>();
                party.RemoveAll(p => p == null);
            }
        }

        // ================================================================== dev

        [LudeonTK.DebugAction("ROCA DMC", "Recruiter visit now", allowedGameStates = LudeonTK.AllowedGameStates.PlayingOnMap)]
        private static void DebugVisit()
        {
            WorldComponent_DMCRecruitment r = Get;
            if (r != null && !r.VisitActive && !r.TryStartVisit())
            {
                Messages.Message("Recruiter visit failed (no home map, entry cell, or active threat).", MessageTypeDefOf.RejectInput, false);
            }
        }

        [LudeonTK.DebugAction("ROCA DMC", "Clear recruiter ban", allowedGameStates = LudeonTK.AllowedGameStates.Playing)]
        private static void DebugClearBan()
        {
            WorldComponent_DMCRecruitment r = Get;
            if (r != null)
            {
                r.bannedUntilTick = -1;
                r.attackedBefore = false;
            }
        }
    }

    // ====================================================================== talk

    /// <summary>Right-click the visiting recruiter with a colonist: "Talk to the recruiter".</summary>
    public class FloatMenuOptionProvider_TalkToRecruiter : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;

        protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
        {
            WorldComponent_DMCRecruitment r = WorldComponent_DMCRecruitment.Get;
            if (r == null || !r.IsTalkableRecruiter(clickedPawn))
            {
                return null;
            }
            Pawn talker = context.FirstSelectedPawn;
            if (talker == null || !talker.IsColonistPlayerControlled || !talker.RaceProps.Humanlike)
            {
                return null;
            }
            string label = "ROCA_DMC_TalkToRecruiter".Translate(clickedPawn.LabelShort);
            if (!talker.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            {
                return new FloatMenuOption(label + ": " + "NoPath".Translate().CapitalizeFirst(), null);
            }
            return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
            {
                Job job = JobMaker.MakeJob(ROCA_DMCRecruit_DefOf.ROCA_TalkToRecruiter, clickedPawn);
                talker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }, MenuOptionPriority.InitiateSocial), talker, clickedPawn);
        }
    }

    /// <summary>Walk up to the recruiter, then open the recruitment talk.</summary>
    public class JobDriver_TalkToRecruiter : JobDriver
    {
        private Pawn Recruiter => (Pawn)job.GetTarget(TargetIndex.A).Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => !(WorldComponent_DMCRecruitment.Get?.IsTalkableRecruiter(Recruiter) ?? false));
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil talk = ToilMaker.MakeToil("TalkToRecruiter");
            talk.initAction = () =>
            {
                Pawn r = Recruiter;
                r.pather?.StopDead();
                pawn.rotationTracker.FaceTarget(r);
                r.rotationTracker.FaceTarget(pawn);
                DMCRecruitDialog.Open(pawn, r);
            };
            talk.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return talk;
        }
    }

    public static class DMCRecruitDialog
    {
        public static void Open(Pawn negotiator, Pawn recruiter)
        {
            WorldComponent_DMCRecruitment r = WorldComponent_DMCRecruitment.Get;
            Faction dmc = WorldComponent_DMC.Get?.Faction;
            if (r == null || dmc == null)
            {
                return;
            }
            ROCA_DMCSettingsDef s = ROCA_DMCSettingsDef.Settings;
            float front = s.frontInitial - (r.attackedBefore ? WorldComponent_DMCRecruitment.AttackFrontPenalty : 0f);

            DiaNode intro = new DiaNode("ROCA_DMC_RecruiterIntro".Translate(negotiator.Named("PAWN"), recruiter.Named("RECRUITER"), dmc.Name)
                + (r.attackedBefore ? "\n\n" + "ROCA_DMC_RecruiterScreening".Translate(recruiter.Named("RECRUITER")).ToString() : ""));
            DiaNode briefing = new DiaNode("ROCA_DMC_Contact2".Translate(Mathf.RoundToInt(front), Mathf.RoundToInt(s.frontMax),
                ((ROCA_CooperationLevelDef.Lowest?.monthlyDecay ?? s.monthlyDecay) * s.DifficultyFactor).ToString("0"),
                s.decayPeriodDays.ToString("0")));

            intro.options.Add(new DiaOption("ROCA_DMC_Contact1_Reply".Translate()) { link = briefing });
            intro.options.Add(Think());

            briefing.options.Add(new DiaOption("ROCA_DMC_AcceptMobilization".Translate())
            {
                action = () => r.Join(negotiator),
                resolveTree = true,
            });
            briefing.options.Add(Think());
            briefing.options.Add(new DiaOption("ROCA_DMC_RecruiterRefuse".Translate())
            {
                action = r.Refuse,
                resolveTree = true,
            });

            Find.WindowStack.Add(new Dialog_Negotiation(negotiator, dmc, intro, radioMode: false));
        }

        private static DiaOption Think() => new DiaOption("ROCA_DMC_RecruiterThink".Translate()) { resolveTree = true };
    }

    // ====================================================================== attack hook

    /// <summary>
    /// The DMC is hidden, so vanilla tracks no goodwill with it and hurting its people changes nothing
    /// by itself. Watch for the player harming the recruiter's party instead (DESIGN §3.1).
    /// </summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.PostApplyDamage))]
    public static class Patch_Pawn_PostApplyDamage_DMCRecruiter
    {
        public static void Postfix(Pawn __instance, DamageInfo dinfo)
        {
            if (__instance.Faction == null || __instance.Faction.def != ROCA_DMC_DefOf.ROCA_DefenseMobilization)
            {
                return;
            }
            if (dinfo.Instigator is Thing t && t.Faction != null && t.Faction.IsPlayer)
            {
                WorldComponent_DMCRecruitment.Get?.Notify_PartyMemberAttacked(__instance, t as Pawn);
                foreach (QuestPart_ROCAConferral conferral in ROCAConferralUtil.Ongoing())
                {
                    if (conferral.party.Contains(__instance))
                    {
                        conferral.Notify_PartyMemberAttacked();
                    }
                }
            }
        }
    }
}
