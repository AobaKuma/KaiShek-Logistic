using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    [DefOf]
    public static class ROCA_DMCEvent_DefOf
    {
        public static QuestScriptDef ROCA_DMC_E2_StabilizeLine;

        static ROCA_DMCEvent_DefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(ROCA_DMCEvent_DefOf));
    }

    // ====================================================================== M9 hold the line

    /// <summary>
    /// M9 防線支撐: the colony holds a sector of the line for several days. PLAN attacks it at intervals;
    /// once the period is over and the last attack is beaten off, the mission is done. Losing the map fails it.
    /// </summary>
    public class QuestNode_Root_DMCHoldLine : QuestNode
    {
        public FloatRange holdDays = new FloatRange(3f, 5f);
        public FloatRange waveIntervalDays = new FloatRange(0.8f, 1.3f);
        public float wavePointsFactor = 0.6f;

        protected override bool TestRunInt(Slate slate)
        {
            return DMCQuestGen.MapFromSlate(slate) != null && Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN) != null;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            Map map = DMCQuestGen.MapFromSlate(slate);
            float points = slate.Get("points", StorytellerUtility.DefaultThreatPointsNow(map)) * wavePointsFactor;
            float days = holdDays.RandomInRange;
            QuestGen.quest.AddPart(new QuestPart_DMCHoldLine
            {
                inSignalEnable = DMCQuestGen.InSignal(slate),
                mapParent = map.Parent,
                points = points,
                holdTicks = Mathf.RoundToInt(days * GenDate.TicksPerDay),
                intervalMin = Mathf.RoundToInt(waveIntervalDays.min * GenDate.TicksPerDay),
                intervalMax = Mathf.RoundToInt(waveIntervalDays.max * GenDate.TicksPerDay),
            });
            DMCQuestGen.AddRewards();
            QuestGen.AddQuestDescriptionRules(new List<Verse.Grammar.Rule>
            {
                new Verse.Grammar.Rule_String("holdDays", days.ToString("0.#")),
            });
        }
    }

    public class QuestPart_DMCHoldLine : QuestPartActivable
    {
        private const int CheckInterval = 250;

        public MapParent mapParent;
        public float points;
        public int holdTicks;
        public int intervalMin;
        public int intervalMax;
        private int startTick = -1;
        private int nextWaveTick = -1;
        private int waves;

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                if (mapParent != null)
                {
                    yield return mapParent;
                }
            }
        }

        protected override void Enable(SignalArgs receivedArgs)
        {
            base.Enable(receivedArgs);
            startTick = Find.TickManager.TicksGame;
            // First attack comes quickly: the sector was handed over under fire.
            nextWaveTick = startTick + GenDate.TicksPerHour * 6;
        }

        public override string DescriptionPart
        {
            get
            {
                if (State != QuestPartState.Enabled || startTick < 0)
                {
                    return null;
                }
                int left = Mathf.Max(0, startTick + holdTicks - Find.TickManager.TicksGame);
                return "ROCA_DMC_M9_Progress".Translate(left.ToStringTicksToPeriod(), waves);
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            int now = Find.TickManager.TicksGame;
            if (now % CheckInterval != 0)
            {
                return;
            }
            Map map = mapParent?.Map;
            if (map == null)
            {
                quest.End(QuestEndOutcome.Fail);
                return;
            }
            Faction plan = Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);
            if (plan == null)
            {
                quest.End(QuestEndOutcome.Unknown);
                return;
            }
            bool over = now - startTick >= holdTicks;
            if (!over && now >= nextWaveTick)
            {
                if (DMCRaids.TryRaid(map, plan, points * (1f + 0.15f * waves), quest))
                {
                    waves++;
                    nextWaveTick = now + Rand.Range(intervalMin, intervalMax);
                }
                else
                {
                    nextWaveTick = now + GenDate.TicksPerHour;
                }
                return;
            }
            if (over && !map.mapPawns.SpawnedPawnsInFaction(plan).Any(p => !p.Dead && !p.Downed))
            {
                quest.End(QuestEndOutcome.Success);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_Values.Look(ref points, "points");
            Scribe_Values.Look(ref holdTicks, "holdTicks");
            Scribe_Values.Look(ref intervalMin, "intervalMin");
            Scribe_Values.Look(ref intervalMax, "intervalMax");
            Scribe_Values.Look(ref startTick, "startTick", -1);
            Scribe_Values.Look(ref nextWaveTick, "nextWaveTick", -1);
            Scribe_Values.Look(ref waves, "waves");
        }
    }

    public static class DMCRaids
    {
        public static bool TryRaid(Map map, Faction plan, float points, Quest quest)
        {
            IncidentParms parms = new IncidentParms
            {
                target = map,
                faction = plan,
                points = Mathf.Max(points, plan.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, null)),
                raidStrategy = RaidStrategyDefOf.ImmediateAttack,
                raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn,
                forced = true,
                quest = quest,
            };
            return IncidentDefOf.RaidEnemy.Worker.TryExecute(parms);
        }
    }

    // ====================================================================== M6 personnel loan

    /// <summary>
    /// M6 人員派遣: the DMC borrows 1–3 soldiers of at least a given rank for some days. They are picked
    /// when the order is issued and named in it. On acceptance a transport lands and waits for them to board; another one
    /// brings them back, often wounded. Not boarding in time, or anyone killed on loan, fails the order.
    /// </summary>
    public class QuestNode_Root_DMCPersonnelLoan : QuestNode
    {
        public IntRange count = new IntRange(1, 3);
        public int minEnlistedRankOrder = 3;
        public FloatRange loanDays = new FloatRange(6f, 10f);
        public float boardingDays = 1f;
        public float deathChance = 0.08f;
        public float injuryChance = 0.45f;

        private List<Pawn> Candidates(Map map)
        {
            if (map == null)
            {
                return new List<Pawn>();
            }
            return map.mapPawns.FreeColonistsSpawned
                .Where(p => !p.Downed && !p.InMentalState && !p.IsQuestLodger() && ROCARankUtil.GetRank(p) is ROCA_RankDef r
                            && (r.track == ROCARankTrack.Officer || r.rankOrder >= minEnlistedRankOrder))
                .ToList();
        }

        protected override bool TestRunInt(Slate slate)
        {
            Map map = DMCQuestGen.MapFromSlate(slate);
            // Never strip the colony bare: keep at least two colonists home.
            return map != null && Candidates(map).Count >= count.min && map.mapPawns.FreeColonistsSpawnedCount >= count.min + 2;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            Map map = DMCQuestGen.MapFromSlate(slate);
            List<Pawn> pool = Candidates(map);
            int n = Mathf.Min(count.RandomInRange, pool.Count, map.mapPawns.FreeColonistsSpawnedCount - 2);
            List<Pawn> picked = pool.InRandomOrder().Take(Mathf.Max(1, n)).ToList();
            float days = loanDays.RandomInRange;
            QuestGen.quest.AddPart(new QuestPart_DMCPersonnelLoan
            {
                inSignalEnable = DMCQuestGen.InSignal(slate),
                mapParent = map.Parent,
                pawns = picked,
                loanTicks = Mathf.RoundToInt(days * GenDate.TicksPerDay),
                boardingTicks = Mathf.RoundToInt(boardingDays * GenDate.TicksPerDay),
                deathChance = deathChance,
                injuryChance = injuryChance,
            });
            DMCQuestGen.AddRewards();
            QuestGen.AddQuestDescriptionRules(new List<Verse.Grammar.Rule>
            {
                new Verse.Grammar.Rule_String("loanedPawns", picked.Select(p => p.LabelShort).ToCommaList(true)),
                new Verse.Grammar.Rule_String("loanDays", days.ToString("0.#")),
                new Verse.Grammar.Rule_String("boardingTime", Mathf.RoundToInt(boardingDays * GenDate.TicksPerDay).ToStringTicksToPeriod()),
            });
        }
    }

    public class QuestPart_DMCPersonnelLoan : QuestPartActivable
    {
        private const int CheckInterval = 250;

        public MapParent mapParent;
        public List<Pawn> pawns = new List<Pawn>();
        public int loanTicks;
        public int boardingTicks = GenDate.TicksPerDay;
        public float deathChance;
        public float injuryChance;
        private int leftTick = -1;
        private List<Pawn> away = new List<Pawn>();
        private Thing transport;
        private int boardByTick = -1;

        public Thing Transport => transport;
        private string TransportTag => "Quest" + quest.id + ".ROCA_LoanTransport";
        private string Names => pawns.Select(p => p.LabelShort).ToCommaList(true);

        public override bool QuestPartReserves(Pawn p) => pawns.Contains(p);

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                foreach (Pawn p in pawns)
                {
                    if (p != null && p.Spawned)
                    {
                        yield return p;
                    }
                }
            }
        }

        protected override void Enable(SignalArgs receivedArgs)
        {
            base.Enable(receivedArgs);
            Map map = mapParent?.Map;
            if (map == null || pawns.Any(p => !Available(p) || !p.Spawned || p.Downed || p.Map != map))
            {
                Messages.Message("ROCA_DMC_M6_Unavailable".Translate(), MessageTypeDefOf.RejectInput, false);
                quest.End(QuestEndOutcome.Unknown);
                return;
            }
            SendTransport(map);
            Find.LetterStack.ReceiveLetter("ROCA_DMC_M6_BoardLabel".Translate(), "ROCA_DMC_M6_BoardText".Translate(Names, boardingTicks.ToStringTicksToPeriod()),
                LetterDefOf.NeutralEvent, new LookTargets(pawns), null, quest);
        }

        private static bool Available(Pawn p) => p != null && !p.Dead && !p.Destroyed && p.Faction == Faction.OfPlayer;

        private void SendTransport(Map map)
        {
            transport = ROCATransports.Collect(map, pawns, pawns[0].PositionHeld, TransportTag);
            boardByTick = Find.TickManager.TicksGame + boardingTicks;
        }

        private void BoardingTick(int now)
        {
            if (now >= boardByTick || pawns.Any(p => !Available(p)))
            {
                Messages.Message("ROCA_DMC_M6_Missed".Translate(Names), MessageTypeDefOf.NegativeEvent);
                quest.End(QuestEndOutcome.Fail);
            }
            else if ((transport == null || transport.Destroyed) && mapParent?.Map is { } map)
            {
                SendTransport(map);
                Messages.Message("ROCA_DMC_M6_TransportLost".Translate(), new LookTargets(pawns), MessageTypeDefOf.NegativeEvent);
            }
        }

        /// <summary>Taking off with everyone aboard.</summary>
        protected override void ProcessQuestSignal(Signal signal)
        {
            base.ProcessQuestSignal(signal);
            if (signal.tag != TransportTag + ".SentSatisfied" || leftTick >= 0)
            {
                return;
            }
            transport = null;
            away.AddRange(pawns.Where(Available));
            leftTick = Find.TickManager.TicksGame;
            Find.LetterStack.ReceiveLetter("ROCA_DMC_M6_LeftLabel".Translate(),
                "ROCA_DMC_M6_LeftText".Translate(Names, (loanTicks / (float)GenDate.TicksPerDay).ToString("0.#")),
                LetterDefOf.NeutralEvent, null, null, quest);
        }

        private bool Boarding => State == QuestPartState.Enabled && leftTick < 0 && boardByTick >= 0;
        private string BoardingTimeLeft => Mathf.Max(0, boardByTick - Find.TickManager.TicksGame).ToStringTicksToPeriod();

        public override AlertReport AlertReport => Boarding && transport != null && transport.Spawned ? AlertReport.CulpritIs(transport) : AlertReport.Inactive;

        public override string AlertLabel => "ROCA_DMC_M6_BoardAlert".Translate();

        public override string AlertExplanation => "ROCA_DMC_M6_BoardText".Translate(Names, BoardingTimeLeft);

        public override string DescriptionPart
        {
            get
            {
                if (Boarding)
                {
                    return "ROCA_DMC_M6_BoardProgress".Translate(BoardingTimeLeft);
                }
                if (State != QuestPartState.Enabled || leftTick < 0)
                {
                    return null;
                }
                int left = Mathf.Max(0, leftTick + loanTicks - Find.TickManager.TicksGame);
                return "ROCA_DMC_M6_Progress".Translate(left.ToStringTicksToPeriod());
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            int now = Find.TickManager.TicksGame;
            if (now % CheckInterval != 0)
            {
                return;
            }
            if (leftTick < 0)
            {
                BoardingTick(now);
                return;
            }
            if (now - leftTick < loanTicks)
            {
                return;
            }
            ReturnAll(sendLetter: true);
        }

        private void ReturnAll(bool sendLetter)
        {
            Map map = mapParent?.Map ?? Find.AnyPlayerHomeMap;
            List<Pawn> back = new List<Pawn>();
            List<Pawn> lost = new List<Pawn>();
            foreach (Pawn p in away)
            {
                if (p == null || p.Dead || p.Discarded)
                {
                    continue;
                }
                if (Rand.Chance(deathChance))
                {
                    lost.Add(p);
                    continue;
                }
                if (Rand.Chance(injuryChance))
                {
                    int hits = Rand.RangeInclusive(1, 3);
                    for (int i = 0; i < hits && !p.Dead; i++)
                    {
                        p.TakeDamage(new DamageInfo(DamageDefOf.Bullet, Rand.Range(4f, 10f)));
                    }
                    if (p.Dead)
                    {
                        lost.Add(p);
                        continue;
                    }
                }
                back.Add(p);
            }
            foreach (Pawn p in lost)
            {
                if (!p.Dead)
                {
                    p.Kill(null);
                }
            }
            away.Clear();
            if (map != null && back.Count > 0)
            {
                ROCATransports.Deliver(map, back);
            }
            if (sendLetter)
            {
                string text = "ROCA_DMC_M6_BackText".Translate(back.Count > 0 ? back.Select(p => p.LabelShort).ToCommaList(true) : "-");
                if (lost.Count > 0)
                {
                    text += "\n\n" + "ROCA_DMC_M6_LostText".Translate(lost.Select(p => p.LabelShort).ToCommaList(true));
                }
                Find.LetterStack.ReceiveLetter("ROCA_DMC_M6_BackLabel".Translate(), text,
                    lost.Count > 0 ? LetterDefOf.Death : LetterDefOf.PositiveEvent, new LookTargets(back), null, quest);
            }
            // The days away count twice, on top of what the mission itself is worth.
            ROCATimeInRank.Give(back, loanTicks / (float)GenDate.TicksPerDay, "ROCA_Credit_Loan".Translate());
            WorldComponent_DMCMissions.Get?.Notify_Participants(quest, back);
            quest.End(lost.Count > 0 ? QuestEndOutcome.Fail : QuestEndOutcome.Success);
        }

        public override void Cleanup()
        {
            base.Cleanup();
            if (transport != null && !transport.Destroyed)
            {
                SendShuttleAwayQuestPartUtility.SendAway(transport, dropEverything: true);
            }
            // Quest cancelled or the DMC gone while they were away: send everyone home unharmed.
            if (away.Count > 0)
            {
                Map map = mapParent?.Map ?? Find.AnyPlayerHomeMap;
                List<Pawn> back = away.Where(p => p != null && !p.Dead && !p.Discarded).ToList();
                away.Clear();
                if (map != null && back.Count > 0)
                {
                    ROCATransports.Deliver(map, back);
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_Collections.Look(ref pawns, "pawns", LookMode.Reference);
            Scribe_Collections.Look(ref away, "away", LookMode.Reference);
            Scribe_Values.Look(ref loanTicks, "loanTicks");
            Scribe_Values.Look(ref deathChance, "deathChance");
            Scribe_Values.Look(ref injuryChance, "injuryChance");
            Scribe_Values.Look(ref leftTick, "leftTick", -1);
            Scribe_Values.Look(ref boardingTicks, "boardingTicks", GenDate.TicksPerDay);
            Scribe_Values.Look(ref boardByTick, "boardByTick", -1);
            Scribe_References.Look(ref transport, "transport");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                pawns ??= new List<Pawn>();
                away ??= new List<Pawn>();
                pawns.RemoveAll(p => p == null);
                away.RemoveAll(p => p == null);
            }
        }
    }
}
