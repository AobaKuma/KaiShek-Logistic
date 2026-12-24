using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Marks a QuestScriptDef as a Defense Mobilization Command mission (DESIGN §6.2–6.3): which
    /// cooperation tier unlocks it, what it pays, and how likely it is to be issued.
    /// </summary>
    public class DefModExtension_DMCMission : DefModExtension
    {
        /// <summary>Short name shown on the comms "Orders" board.</summary>
        [MustTranslate] public string label;

        public int tier = 1;
        public float frontReward;
        public int meritReward;
        public float frontPenaltyOnFail;
        public float commonality = 1f;

        /// <summary>Only issued while the front is critical; expiring unanswered counts as a failure.</summary>
        public bool emergency;

        /// <summary>The quest credits the DMC itself (e.g. the PLAN outpost raid); only the failure penalty applies here.</summary>
        public bool paysOwnReward;

        /// <summary>Only issued by front events (E2), never by the board or passive orders.</summary>
        public bool eventOnly;

        /// <summary>Multiplier on the threat points handed to the quest (bigger set pieces like M8/M10).</summary>
        public float pointsFactor = 1f;

        /// <summary>Issue weight by front band; missing bands use 1.</summary>
        public Dictionary<DMCFrontBand, float> bandWeights;

        public float BandWeight(DMCFrontBand band) => bandWeights != null && bandWeights.TryGetValue(band, out float w) ? w : 1f;
    }

    /// <summary>A quest issued by the DMC that is still awaiting its outcome.</summary>
    public class DMCMissionRecord : IExposable
    {
        public int questId;
        public QuestScriptDef def;
        public bool fromBoard;

        /// <summary>Front reward fixed at issue time (E2 offsets half of an offensive); negative = use the extension.</summary>
        public float frontOverride = -1f;

        /// <summary>Colonist soldiers killed on this mission's map while it was accepted.</summary>
        public int soldierDeaths;

        public void ExposeData()
        {
            Scribe_Values.Look(ref questId, "questId");
            Scribe_Defs.Look(ref def, "def");
            Scribe_Values.Look(ref fromBoard, "fromBoard");
            Scribe_Values.Look(ref frontOverride, "frontOverride", -1f);
            Scribe_Values.Look(ref soldierDeaths, "soldierDeaths");
        }
    }

    /// <summary>A mission waiting on the comms "Orders" board.</summary>
    public class DMCBoardOffer : IExposable
    {
        public QuestScriptDef def;
        public int expiresTick;

        public void ExposeData()
        {
            Scribe_Defs.Look(ref def, "def");
            Scribe_Values.Look(ref expiresTick, "expiresTick");
        }
    }

    /// <summary>
    /// Issues DMC missions (DESIGN §6.1): passive orders sent as quest letters every few days, and a
    /// standby board of 2–3 missions on the comms console refreshed every 10 days. Settles each issued
    /// quest's outcome on the front and merit.
    /// </summary>
    public class WorldComponent_DMCMissions : WorldComponent
    {
        private const float BoardRefreshDays = 10f;
        private const float BoardRewardFactor = 0.9f;

        private List<DMCBoardOffer> board = new List<DMCBoardOffer>();
        private List<DMCMissionRecord> records = new List<DMCMissionRecord>();
        private int nextBoardTick = -1;
        private int nextOrderTick = -1;

        public WorldComponent_DMCMissions(World world) : base(world)
        {
        }

        public static WorldComponent_DMCMissions Get => Find.World?.GetComponent<WorldComponent_DMCMissions>();

        private static ROCA_DMCSettingsDef S => ROCA_DMCSettingsDef.Settings;

        public IReadOnlyList<DMCBoardOffer> Board => board;

        public IReadOnlyList<DMCMissionRecord> Records => records;

        public float DaysUntilOrder => DaysUntil(nextOrderTick);

        public float DaysUntilBoardRefresh => DaysUntil(nextBoardTick);

        private static float DaysUntil(int tick) =>
            tick < 0 ? -1f : Mathf.Max(0f, (tick - Find.TickManager.TicksGame) / (float)GenDate.TicksPerDay);

        private static int DaysToTicks(float days) => Mathf.RoundToInt(days * GenDate.TicksPerDay);

        // ================================================================== rewards

        /// <summary>Reward multiplier from the front band (DESIGN §4.2): worse fronts pay more.</summary>
        public static float BandRewardFactor(DMCFrontBand band)
        {
            switch (band)
            {
                case DMCFrontBand.Disadvantage:
                    return S.missionRewardDisadvantage;
                case DMCFrontBand.Critical:
                    return S.missionRewardCritical;
                default:
                    return 1f;
            }
        }

        public static float RewardFactor(bool fromBoard)
        {
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            return (c != null ? BandRewardFactor(c.Band) : 1f) * (fromBoard ? BoardRewardFactor : 1f);
        }

        // ================================================================== picking

        public static Map TargetMap()
        {
            return Find.Maps.Where(m => m.IsPlayerHome && m.mapPawns.FreeColonistsSpawnedCount > 0)
                .OrderByDescending(m => m.mapPawns.FreeColonistsSpawnedCount)
                .FirstOrDefault();
        }

        private static Slate MakeSlate(Map map, QuestScriptDef def = null, float frontOverride = -1f, bool fromBoard = false)
        {
            Slate slate = new Slate();
            float factor = def?.GetModExtension<DefModExtension_DMCMission>()?.pointsFactor ?? 1f;
            slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map) * factor);
            slate.Set("map", map);
            slate.Set("dmcMission", true);
            slate.Set("dmcFromBoard", fromBoard);
            if (frontOverride >= 0f)
            {
                slate.Set("dmcFrontOverride", frontOverride);
            }
            return slate;
        }

        private static IEnumerable<QuestScriptDef> Eligible(WorldComponent_DMC c, Map map)
        {
            if (c?.level == null || map == null)
            {
                yield break;
            }
            DMCFrontBand band = c.Band;
            foreach (QuestScriptDef def in DefDatabase<QuestScriptDef>.AllDefsListForReading)
            {
                DefModExtension_DMCMission ext = def.GetModExtension<DefModExtension_DMCMission>();
                if (ext == null || ext.eventOnly || ext.tier > c.level.missionTier || ext.emergency && band != DMCFrontBand.Critical)
                {
                    continue;
                }
                if (ext.commonality * ext.BandWeight(band) <= 0f || !def.CanRun(MakeSlate(map, def), map))
                {
                    continue;
                }
                yield return def;
            }
        }

        private static float Weight(QuestScriptDef def, WorldComponent_DMC c)
        {
            DefModExtension_DMCMission ext = def.GetModExtension<DefModExtension_DMCMission>();
            // Low-tier missions keep coming at high cooperation levels, just less often.
            float tierFactor = ext.tier < c.level.missionTier - 1 ? 0.5f : 1f;
            return ext.commonality * ext.BandWeight(c.Band) * tierFactor;
        }

        // ================================================================== tick

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            int now = Find.TickManager.TicksGame;
            if (now % GenDate.TicksPerHour != 0)
            {
                return;
            }
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            if (c == null || !c.Active)
            {
                return;
            }
            board.RemoveAll(o => o.def == null || o.expiresTick <= now);
            if (nextBoardTick < 0 || now >= nextBoardTick)
            {
                RefreshBoard(c);
            }
            if (nextOrderTick < 0)
            {
                ScheduleOrder(c);
            }
            else if (now >= nextOrderTick)
            {
                IssuePassiveOrder(c);
                ScheduleOrder(c);
            }
        }

        private void ScheduleOrder(WorldComponent_DMC c)
        {
            FloatRange days = c.Band == DMCFrontBand.Critical ? new FloatRange(3f, 5f) : new FloatRange(5f, 9f);
            nextOrderTick = Find.TickManager.TicksGame + DaysToTicks(days.RandomInRange);
        }

        public void RefreshBoard(WorldComponent_DMC c)
        {
            int now = Find.TickManager.TicksGame;
            nextBoardTick = now + DaysToTicks(BoardRefreshDays);
            board.Clear();
            Map map = TargetMap();
            List<QuestScriptDef> pool = Eligible(c, map).Where(d => !d.GetModExtension<DefModExtension_DMCMission>().emergency).ToList();
            int count = Rand.RangeInclusive(2, 3);
            for (int i = 0; i < count && pool.Count > 0; i++)
            {
                QuestScriptDef pick = pool.RandomElementByWeight(d => Weight(d, c));
                pool.Remove(pick);
                board.Add(new DMCBoardOffer { def = pick, expiresTick = nextBoardTick });
            }
        }

        private void IssuePassiveOrder(WorldComponent_DMC c)
        {
            Map map = TargetMap();
            if (Eligible(c, map).TryRandomElementByWeight(d => Weight(d, c), out QuestScriptDef def))
            {
                Issue(def, map, fromBoard: false);
            }
        }

        private Quest Issue(QuestScriptDef def, Map map, bool fromBoard, float frontOverride = -1f)
        {
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, MakeSlate(map, def, frontOverride, fromBoard));
            if (quest == null)
            {
                return null;
            }
            records.Add(new DMCMissionRecord { questId = quest.id, def = def, fromBoard = fromBoard, frontOverride = frontOverride });
            if (!quest.hidden)
            {
                QuestUtility.SendLetterQuestAvailable(quest);
            }
            return quest;
        }

        /// <summary>Issues an event mission (E2) with a fixed front reward. Returns null if it cannot run.</summary>
        public Quest IssueEvent(QuestScriptDef def, float frontReward)
        {
            Map map = TargetMap();
            if (def == null || map == null || !def.CanRun(MakeSlate(map, def, frontReward), map))
            {
                return null;
            }
            return Issue(def, map, fromBoard: false, frontOverride: frontReward);
        }

        /// <summary>Takes a mission from the board: the quest becomes available to accept in the Quests tab.</summary>
        public AcceptanceReport TakeFromBoard(DMCBoardOffer offer)
        {
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            Map map = TargetMap();
            if (c == null || !c.Active || offer?.def == null || !board.Contains(offer))
            {
                return false;
            }
            if (map == null || !offer.def.CanRun(MakeSlate(map, offer.def), map))
            {
                return "ROCA_DMC_OrderCannotRun".Translate();
            }
            Quest q = Issue(offer.def, map, fromBoard: true);
            if (q == null)
            {
                return "ROCA_DMC_OrderCannotRun".Translate();
            }
            board.Remove(offer);
            return true;
        }

        /// <summary>Board name: Keyed "ROCA_DMC_Mission_&lt;defName&gt;" if translated, else the extension's label.</summary>
        public static string MissionLabel(QuestScriptDef def)
        {
            string key = "ROCA_DMC_Mission_" + def.defName;
            if (key.CanTranslate())
            {
                return key.Translate().CapitalizeFirst();
            }
            return (def.GetModExtension<DefModExtension_DMCMission>()?.label ?? def.defName).CapitalizeFirst();
        }

        public static Quest QuestById(int id) => Find.QuestManager.QuestsListForReading.FirstOrDefault(q => q.id == id);

        // ================================================================== outcome

        /// <summary>Called right before a quest ends in success: lets a DMC mission's chosen supplies drop while its parts still listen.</summary>
        public void Notify_QuestSucceeding(Quest quest)
        {
            if (records.Any(r => r.questId == quest.id))
            {
                Find.SignalManager.SendSignal(new Signal(DMCRewardChoice.SuccessSignal(quest)));
            }
        }

        public void Notify_QuestEnded(Quest quest, QuestEndOutcome outcome)
        {
            DMCMissionRecord rec = records.FirstOrDefault(r => r.questId == quest.id);
            if (rec == null)
            {
                return;
            }
            records.Remove(rec);
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            DefModExtension_DMCMission ext = rec.def?.GetModExtension<DefModExtension_DMCMission>();
            if (c == null || !c.Active || ext == null)
            {
                return;
            }
            string name = quest.name;
            if (outcome == QuestEndOutcome.Success)
            {
                float casualty = rec.soldierDeaths > 0 ? ROCA_DMCSettingsDef.Settings.meritCasualtyFactor : 1f;
                Reward_ROCADMC chosen = DMCRewardChoice.Chosen(quest);
                if (ext.paysOwnReward)
                {
                    // The quest already paid its merit; take back the casualty share of it.
                    int lost = Mathf.RoundToInt((chosen?.merit ?? ext.meritReward) * (1f - casualty));
                    if (lost > 0)
                    {
                        c.RemoveMerit(lost, name);
                        Messages.Message("ROCA_DMC_MissionCasualtyMerit".Translate(name, lost), MessageTypeDefOf.NeutralEvent);
                    }
                    return;
                }
                // Pay exactly what the accepted option showed. Orders from older saves have none: use the current rates.
                float f = RewardFactor(rec.fromBoard);
                float front = chosen?.front ?? (rec.frontOverride >= 0f ? rec.frontOverride : ext.frontReward * f);
                int fullMerit = chosen?.merit ?? Mathf.RoundToInt(ext.meritReward * f);
                int merit = Mathf.RoundToInt(fullMerit * casualty);
                c.AddFront(front, "ROCA_DMC_Log_MissionDone".Translate(name));
                c.AddMerit(merit, name);
                Messages.Message("ROCA_DMC_MissionCredited".Translate(name, ROCA_DMCSettingsDef.FrontDegree(front), merit), MessageTypeDefOf.PositiveEvent);
                if (casualty < 1f)
                {
                    Messages.Message("ROCA_DMC_MissionCasualtyMerit".Translate(name, fullMerit - merit), MessageTypeDefOf.NeutralEvent);
                }
                return;
            }
            // Declining or letting an offer lapse costs nothing, except unanswered emergency calls.
            bool failed = quest.EverAccepted ? outcome == QuestEndOutcome.Fail : ext.emergency;
            if (failed && ext.frontPenaltyOnFail > 0f)
            {
                c.AddFront(-ext.frontPenaltyOnFail, "ROCA_DMC_Log_MissionFailed".Translate(name));
                Messages.Message("ROCA_DMC_MissionFailed".Translate(name, ROCA_DMCSettingsDef.FrontDegree(ext.frontPenaltyOnFail)), MessageTypeDefOf.NegativeEvent);
            }
        }

        /// <summary>A colonist soldier died: count it against every accepted, ongoing mission that involves that map.</summary>
        public void Notify_SoldierKilled(Pawn pawn)
        {
            Map map = pawn.MapHeld;
            if (map == null)
            {
                return;
            }
            foreach (DMCMissionRecord rec in records)
            {
                Quest q = Find.QuestManager.QuestsListForReading.FirstOrDefault(x => x.id == rec.questId);
                if (q == null || q.State != QuestState.Ongoing)
                {
                    continue;
                }
                if (q.QuestLookTargets.Any(t => t.Map == map || (t.WorldObject is MapParent mp && mp.Map == map)))
                {
                    rec.soldierDeaths++;
                }
            }
        }

        /// <summary>DESIGN §4.4: the DMC is gone. Its orders end as "client gone", not as the player's failure.</summary>
        public void Notify_Collapsed()
        {
            board.Clear();
            int ended = 0;
            foreach (DMCMissionRecord rec in records.ToList())
            {
                Quest q = Find.QuestManager.QuestsListForReading.FirstOrDefault(x => x.id == rec.questId);
                if (q != null && (q.State == QuestState.NotYetAccepted || q.State == QuestState.Ongoing))
                {
                    q.End(QuestEndOutcome.Unknown, false, false);
                    ended++;
                }
            }
            records.Clear();
            if (ended > 0)
            {
                Messages.Message("ROCA_DMC_OrdersCancelled".Translate(ended), MessageTypeDefOf.NeutralEvent, false);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref board, "board", LookMode.Deep);
            Scribe_Collections.Look(ref records, "records", LookMode.Deep);
            Scribe_Values.Look(ref nextBoardTick, "nextBoardTick", -1);
            Scribe_Values.Look(ref nextOrderTick, "nextOrderTick", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                board ??= new List<DMCBoardOffer>();
                records ??= new List<DMCMissionRecord>();
                board.RemoveAll(o => o?.def == null);
                records.RemoveAll(r => r?.def == null);
            }
        }

        // ================================================================== dev

        [LudeonTK.DebugAction("ROCA DMC", "Issue passive order now", allowedGameStates = LudeonTK.AllowedGameStates.PlayingOnMap)]
        private static void DebugOrder()
        {
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            if (c != null && c.Active)
            {
                Get?.IssuePassiveOrder(c);
            }
        }

        [LudeonTK.DebugAction("ROCA DMC", "Refresh orders board", allowedGameStates = LudeonTK.AllowedGameStates.PlayingOnMap)]
        private static void DebugBoard()
        {
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            if (c != null && c.Active)
            {
                Get?.RefreshBoard(c);
            }
        }
    }

    [HarmonyPatch(typeof(Quest), nameof(Quest.End))]
    public static class Patch_Quest_End_DMCMission
    {
        public static void Prefix(Quest __instance, QuestEndOutcome outcome)
        {
            if (outcome == QuestEndOutcome.Success && !__instance.Historical)
            {
                WorldComponent_DMCMissions.Get?.Notify_QuestSucceeding(__instance);
            }
        }

        public static void Postfix(Quest __instance, QuestEndOutcome outcome)
        {
            WorldComponent_DMCMissions.Get?.Notify_QuestEnded(__instance, outcome);
        }
    }

    // ====================================================================== shared quest helpers

    public static class DMCQuestGen
    {
        public static Map MapFromSlate(Slate slate) => slate.Get<Map>("map") ?? WorldComponent_DMCMissions.TargetMap();

        public static string InSignal(Slate slate) => slate.Get<string>("inSignal") ?? QuestGen.quest.InitiateSignal;

        /// <summary>The front and merit the root's mission extension pays at the current front status.</summary>
        private static void StandardReward(DefModExtension_DMCMission ext, out float front, out int merit)
        {
            float f = WorldComponent_DMCMissions.RewardFactor(QuestGen.slate.Get("dmcFromBoard", false));
            front = QuestGen.slate.Get("dmcFrontOverride", -1f);
            if (front < 0f)
            {
                front = (ext?.frontReward ?? 0f) * f;
            }
            merit = Mathf.RoundToInt((ext?.meritReward ?? 0) * f);
        }

        /// <summary>For a mission that has item rewards of its own (M2): shows the DMC's front and merit on each of them, if the DMC issued it.</summary>
        public static void AttachRewardIfIssued()
        {
            DefModExtension_DMCMission ext = QuestGen.Root?.GetModExtension<DefModExtension_DMCMission>();
            if (ext != null && QuestGen.slate.Get("dmcMission", false))
            {
                StandardReward(ext, out float front, out int merit);
                Reward_ROCADMC.AttachTo(QuestGen.quest, Mathf.Round(front), merit, 1f);
            }
        }

        /// <summary>Adds the mission's reward choice and the [frontLoss] description rule from the root's mission extension.</summary>
        public static void AddRewards()
        {
            DefModExtension_DMCMission ext = QuestGen.Root?.GetModExtension<DefModExtension_DMCMission>();
            StandardReward(ext, out float front, out int merit);
            DMCRewardChoice.Add(QuestGen.quest, MapFromSlate(QuestGen.slate), front, merit, DMCRewardChoice.SuccessSignal(QuestGen.quest));
            QuestGen.AddQuestDescriptionRules(new List<Verse.Grammar.Rule>
            {
                new Verse.Grammar.Rule_String("frontLoss", ROCA_DMCSettingsDef.FrontDegree(ext?.frontPenaltyOnFail ?? 0f)),
            });
        }
    }

    // ====================================================================== M1 delaying action

    /// <summary>
    /// M1 阻滯作戰: once accepted, a PLAN force diverted from the front hits the colony within 1–3 days.
    /// Beat it off to complete the mission. Losing the map fails it.
    /// </summary>
    public class QuestNode_Root_DMCDelayingAction : QuestNode
    {
        public float pointsFactor = 0.9f;
        public FloatRange delayDays = new FloatRange(1f, 3f);

        protected override bool TestRunInt(Slate slate)
        {
            return DMCQuestGen.MapFromSlate(slate) != null && Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN) != null;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            Map map = DMCQuestGen.MapFromSlate(slate);
            float points = slate.Get("points", StorytellerUtility.DefaultThreatPointsNow(map)) * pointsFactor;
            QuestGen.quest.AddPart(new QuestPart_DMCDelayingRaid
            {
                inSignalEnable = DMCQuestGen.InSignal(slate),
                mapParent = map.Parent,
                points = points,
                delayTicks = Mathf.RoundToInt(delayDays.RandomInRange * GenDate.TicksPerDay),
            });
            DMCQuestGen.AddRewards();
            QuestGen.AddQuestDescriptionRules(new List<Verse.Grammar.Rule>
            {
                new Verse.Grammar.Rule_String("delayMin", delayDays.min.ToString("0")),
                new Verse.Grammar.Rule_String("delayMax", delayDays.max.ToString("0")),
            });
        }
    }

    public class QuestPart_DMCDelayingRaid : QuestPartActivable
    {
        private const int CheckInterval = 250;
        private const int SettleTicks = 2500;

        public MapParent mapParent;
        public float points;
        public int delayTicks;
        private int enabledTick = -1;
        private int raidTick = -1;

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
            enabledTick = Find.TickManager.TicksGame;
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
            if (raidTick < 0)
            {
                if (now - enabledTick >= delayTicks && TryRaid(map, plan))
                {
                    raidTick = now;
                }
                return;
            }
            if (now - raidTick >= SettleTicks && !map.mapPawns.SpawnedPawnsInFaction(plan).Any(p => !p.Dead && !p.Downed))
            {
                quest.End(QuestEndOutcome.Success);
            }
        }

        private bool TryRaid(Map map, Faction plan)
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

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_Values.Look(ref points, "points");
            Scribe_Values.Look(ref delayTicks, "delayTicks");
            Scribe_Values.Look(ref enabledTick, "enabledTick", -1);
            Scribe_Values.Look(ref raidTick, "raidTick", -1);
        }
    }

    // ====================================================================== M3 wounded soldiers

    /// <summary>
    /// M3 傷兵收容: once accepted, 2–4 wounded, unarmed DMC soldiers are dropped at the colony and join it temporarily.
    /// Keep enough of them alive for the stay and a medevac takes the survivors back.
    /// </summary>
    public class QuestNode_Root_DMCCasualties : QuestNode
    {
        public IntRange count = new IntRange(2, 4);
        public FloatRange stayDays = new FloatRange(5f, 8f);

        protected override bool TestRunInt(Slate slate)
        {
            return DMCQuestGen.MapFromSlate(slate) != null && WorldComponent_DMC.Get?.Faction != null;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            Map map = DMCQuestGen.MapFromSlate(slate);
            int n = count.RandomInRange;
            int required = Mathf.Max(1, n - 1);
            int stay = Mathf.RoundToInt(stayDays.RandomInRange * GenDate.TicksPerDay);
            QuestGen.quest.AddPart(new QuestPart_DMCCasualties
            {
                inSignalEnable = DMCQuestGen.InSignal(slate),
                mapParent = map.Parent,
                count = n,
                required = required,
                stayTicks = stay,
            });
            DMCQuestGen.AddRewards();
            QuestGen.AddQuestDescriptionRules(new List<Verse.Grammar.Rule>
            {
                new Verse.Grammar.Rule_String("woundedCount", n.ToString()),
                new Verse.Grammar.Rule_String("requiredCount", required.ToString()),
                new Verse.Grammar.Rule_String("stayDays", (stay / (float)GenDate.TicksPerDay).ToString("0.#")),
            });
        }
    }

    /// <summary>
    /// DMC soldiers who join the colony as quest lodgers: player-controlled, with the DMC kept as their home faction
    /// through the vanilla extra-faction part this derives from.
    /// </summary>
    public abstract class QuestPart_DMCLodgers : QuestPart_ExtraFaction
    {
        protected QuestPart_DMCLodgers()
        {
            extraFaction = new ExtraFaction(null, ExtraFactionType.HomeFaction);
        }

        /// <summary>No weapons for the colony to keep, uniform locked on, and a service record matching the pawn kind.</summary>
        protected static void PrepareLodger(Pawn p)
        {
            p.equipment?.DestroyAllEquipment();
            if (p.inventory != null)
            {
                foreach (Thing t in p.inventory.innerContainer.Where(t => t.def.IsWeapon).ToList())
                {
                    t.Destroy();
                }
            }
            p.apparel?.LockAll();
            if (!ROCARankUtil.IsSoldier(p))
            {
                ROCARankUtil.SetRank(p, DMCRemnants.RankFor(p.kindDef), null);
            }
        }

        protected void Join(Pawn p, Faction dmc)
        {
            if (p.Dead)
            {
                return;
            }
            // Registered first, so the pawn is already a lodger when it turns into a colonist.
            extraFaction.faction = dmc;
            if (!affectedPawns.Contains(p))
            {
                affectedPawns.Add(p);
            }
            p.guest?.SetGuestStatus(null);
            p.SetFaction(Faction.OfPlayer);
        }

        protected bool InOurCare(Pawn p) =>
            p != null && !p.Dead && !p.Destroyed && affectedPawns.Contains(p) && p.Faction == Faction.OfPlayer
            && !p.IsPrisoner && !p.IsSlave && !PawnUtility.IsKidnappedPawn(p);

        /// <summary>A medevac takes them off the map, back to the DMC.</summary>
        protected void Evacuate(Pawn p)
        {
            // Being carried, or inside a casket or pod on the map.
            if (!p.Spawned && p.MapHeld != null)
            {
                p.holdingOwner?.TryDrop(p, p.PositionHeld, p.MapHeld, ThingPlaceMode.Near, out Thing _);
            }
            ReturnColonyWeapons(p);
            LeaveQuestPartUtility.MakePawnLeave(p, quest);
            if (p.Spawned)
            {
                p.ExitMap(false, Rot4.Invalid);
            }
        }

        /// <summary>They arrive unarmed, so whatever they hold belongs to the colony.</summary>
        protected static void ReturnColonyWeapons(Pawn p)
        {
            if (p.Spawned)
            {
                p.equipment?.DropAllEquipment(p.Position, forbid: false);
            }
        }
    }

    /// <summary>M3: the wounded are dropped at the colony and stay until the medevac comes.</summary>
    public class QuestPart_DMCCasualties : QuestPart_DMCLodgers
    {
        private const int CheckInterval = 250;

        public MapParent mapParent;
        public int count;
        public int required;
        public int stayTicks;
        private int arrivalTick = -1;
        private bool joined;
        private List<Pawn> pawns = new List<Pawn>();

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

        public override bool QuestPartReserves(Pawn p) => pawns.Contains(p);

        protected override void Enable(SignalArgs receivedArgs)
        {
            base.Enable(receivedArgs);
            Map map = mapParent?.Map;
            Faction dmc = WorldComponent_DMC.Get?.Faction;
            if (map == null || dmc == null)
            {
                quest.End(QuestEndOutcome.Unknown);
                return;
            }
            PawnKindDef kind = PawnKindDef.Named("ROCA_Gar_Reservist");
            for (int i = 0; i < count; i++)
            {
                Pawn p = PawnGenerator.GeneratePawn(kind, dmc, map.Tile);
                PrepareLodger(p);
                HealthUtility.DamageUntilDowned(p, allowBleedingWounds: true);
                pawns.Add(p);
                Join(p, dmc);
            }
            joined = true;
            IntVec3 spot = DropCellFinder.TradeDropSpot(map);
            DropPodUtility.DropThingsNear(spot, map, pawns.Cast<Thing>(), 110, false, false, true, false, true, dmc);
            arrivalTick = Find.TickManager.TicksGame;
            Find.LetterStack.ReceiveLetter("ROCA_DMC_M3_ArrivedLabel".Translate(),
                "ROCA_DMC_M3_ArrivedText".Translate(count, required, (stayTicks / (float)GenDate.TicksPerDay).ToString("0.#")),
                LetterDefOf.NeutralEvent, new LookTargets(new TargetInfo(spot, map)), null, quest);
        }

        /// <summary>Orders accepted before the wounded joined the colony: turn the armed guests into lodgers.</summary>
        private void UpgradeOldGuests()
        {
            joined = true;
            Faction dmc = WorldComponent_DMC.Get?.Faction;
            if (dmc == null)
            {
                return;
            }
            foreach (Pawn p in pawns)
            {
                if (p != null && !p.Dead && !p.Destroyed && p.MapHeld != null && p.Faction == dmc && !p.IsPrisoner)
                {
                    PrepareLodger(p);
                    Join(p, dmc);
                }
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            int now = Find.TickManager.TicksGame;
            if (now % CheckInterval != 0 || arrivalTick < 0)
            {
                return;
            }
            if (!joined)
            {
                UpgradeOldGuests();
            }
            // Arrested, enslaved or banished: no longer ours to hand back, even if recruited later.
            affectedPawns.RemoveAll(p => p == null || !p.Dead && (p.IsPrisoner || p.IsSlave || p.Faction != Faction.OfPlayer));
            if (pawns.Count(InOurCare) < required)
            {
                quest.End(QuestEndOutcome.Fail);
                return;
            }
            if (now - arrivalTick < stayTicks)
            {
                return;
            }
            int evacuated = 0;
            foreach (Pawn p in pawns.Where(InOurCare).ToList())
            {
                Evacuate(p);
                evacuated++;
            }
            Messages.Message("ROCA_DMC_M3_Evacuated".Translate(evacuated), MessageTypeDefOf.PositiveEvent);
            quest.End(QuestEndOutcome.Success);
        }

        public override void Cleanup()
        {
            base.Cleanup();
            // Failed or cancelled: they go back to the DMC, and whoever can still walk leaves on their own.
            List<Pawn> left = pawns.Where(InOurCare).ToList();
            if (left.Count > 0)
            {
                left.ForEach(ReturnColonyWeapons);
                LeaveQuestPartUtility.MakePawnsLeave(left, false, quest);
            }
        }

        public override void ReplacePawnReferences(Pawn replace, Pawn with)
        {
            base.ReplacePawnReferences(replace, with);
            pawns.Replace(replace, with);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_Values.Look(ref count, "count");
            Scribe_Values.Look(ref required, "required");
            Scribe_Values.Look(ref stayTicks, "stayTicks");
            Scribe_Values.Look(ref arrivalTick, "arrivalTick", -1);
            Scribe_Values.Look(ref joined, "joined");
            Scribe_Collections.Look(ref pawns, "pawns", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                // Saves from before this was an extra-faction part have neither of these.
                extraFaction ??= new ExtraFaction(null, ExtraFactionType.HomeFaction);
                affectedPawns ??= new List<Pawn>();
                pawns ??= new List<Pawn>();
                pawns.RemoveAll(p => p == null);
            }
        }
    }

    [DefOf]
    public static class ROCA_DMCMission_DefOf
    {
        public static FactionDef ROCA_PLAN;

        static ROCA_DMCMission_DefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(ROCA_DMCMission_DefOf));
    }
}
