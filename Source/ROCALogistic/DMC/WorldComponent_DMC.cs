using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>One line of the front-line history shown on the comms screen.</summary>
    public class DMCLogEntry : IExposable
    {
        public int tick;
        public float delta;
        public string text;

        public DMCLogEntry()
        {
        }

        public DMCLogEntry(float delta, string text)
        {
            tick = Find.TickManager.TicksGame;
            this.delta = delta;
            this.text = text;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref tick, "tick");
            Scribe_Values.Look(ref delta, "delta");
            Scribe_Values.Look(ref text, "text");
        }
    }

    /// <summary>The only factions this one is hostile to, apart from the player. Factions that stand in for a listed one (replacesFaction) count too.</summary>
    public class DefModExtension_ROCAFixedEnemies : DefModExtension
    {
        public List<FactionDef> factions = new List<FactionDef>();

        public bool Includes(FactionDef def) => factions.Contains(def) || (def.replacesFaction != null && factions.Contains(def.replacesFaction));
    }

    /// <summary>
    /// State of the Defense Mobilization Command: first contact, the front-line bar, its daily
    /// attrition and the command's collapse. See DESIGN_DefenseMobilizationCommand.md §3–§4.
    /// </summary>
    public partial class WorldComponent_DMC : WorldComponent
    {
        private const int CheckInterval = GenDate.TicksPerHour;
        private const int MaxLog = 30;

        private bool initialized;
        private bool hintSent;
        public bool contacted;
        public bool collapsed;
        public float front;
        private int lastDecayTick = -1;
        private int monthStartTick = -1;
        private float decayThisMonth;
        private float monthStartFront = -1f;
        private DMCFrontBand lastBand = DMCFrontBand.Stalemate;
        private List<DMCLogEntry> log = new List<DMCLogEntry>();

        /// <summary>Current cooperation level; null until contact.</summary>
        public ROCA_CooperationLevelDef level;

        /// <summary>Total merit earned from missions. Never spent; levels only check thresholds.</summary>
        public int merit;

        /// <summary>
        /// Merit still to be spent, on replacements (<see cref="WorldComponent_DMCExchange"/>) and stored cargo (StoragePurchase.cs). Earned together with
        /// <see cref="merit"/>, but merit the colony was merely granted with a starting level does not count.
        /// </summary>
        private int spendableMerit;

        public int SpendableMerit => spendableMerit;

        /// <summary>Supply disruption (front event): attrition ×1.3 and donations count ×1.5 until this tick.</summary>
        public int supplyDisruptedUntilTick = -1;

        private ROCA_EchelonDef echelon;
        private ROCA_UnitTypeDef unitType;

        /// <summary>Thing ids of everyone who already drew their enlistment issue.</summary>
        private HashSet<int> firstIssueDrawn = new HashSet<int>();

        public bool HasDrawnFirstIssue(Pawn p) => firstIssueDrawn.Contains(p.thingIDNumber);

        public void Notify_DrewFirstIssue(Pawn p) => firstIssueDrawn.Add(p.thingIDNumber);

        public QualityCategory SupplyQuality => level?.supplyQuality ?? QualityCategory.Poor;

        /// <summary>Echelon the force has been promoted to. Never lowered; the lowest until promoted.</summary>
        public ROCA_EchelonDef Echelon => echelon ?? ROCA_EchelonDef.Lowest;

        /// <summary>What the colony is organised as; infantry until reorganised.</summary>
        public ROCA_UnitTypeDef UnitType => unitType ?? ROCA_UnitTypeDef.Default;

        public bool SupplyDisrupted => supplyDisruptedUntilTick > 0 && Find.TickManager.TicksGame < supplyDisruptedUntilTick;

        /// <summary>Raw donation points received this operational month (before diminishing returns).</summary>
        public float donatedThisMonth;

        /// <summary>Saves migrated onto a high level get reduced attrition until this tick.</summary>
        private int graceUntilTick = -1;
        private int remnantsTick = -1;

        private const float GraceDays = 30f;
        private const float GraceDecayFactor = 0.5f;

        public WorldComponent_DMC(World world) : base(world)
        {
        }

        public static WorldComponent_DMC Get => Find.World?.GetComponent<WorldComponent_DMC>();

        private static ROCA_DMCSettingsDef S => ROCA_DMCSettingsDef.Settings;

        // ================================================================== queries

        public Faction Faction => Find.FactionManager?.FirstFactionOfDef(ROCA_DMC_DefOf.ROCA_DefenseMobilization);

        public bool Active => contacted && !collapsed;

        public IReadOnlyList<DMCLogEntry> Log => log;

        public DMCFrontBand Band => collapsed ? DMCFrontBand.Collapsed : S.BandFor(front);

        public float MonthlyDecay => MonthlyDecayAt(level);

        /// <summary>Monthly attrition the front would suffer at a given level, with difficulty and grace applied.</summary>
        public float MonthlyDecayAt(ROCA_CooperationLevelDef lv)
        {
            float d = (lv?.monthlyDecay ?? S.monthlyDecay) * S.DifficultyFactor * ROCALogisticMod.Settings.dmcDecayMultiplier;
            if (SupplyDisrupted)
            {
                d *= S.eventSupplyDecayFactor;
            }
            if (InGrace)
            {
                d *= GraceDecayFactor;
            }
            return d;
        }

        /// <summary>PLAN raid point multiplier on player maps from the front situation (DESIGN §4.2, §4.4).</summary>
        public float PlanRaidFactor
        {
            get
            {
                switch (Band)
                {
                    case DMCFrontBand.Collapsed:
                        return S.planRaidFactorCollapsed;
                    case DMCFrontBand.Critical:
                        return S.planRaidFactorCritical;
                    case DMCFrontBand.Disadvantage:
                        return S.planRaidFactorDisadvantage;
                    default:
                        return 1f;
                }
            }
        }

        public bool InGrace => graceUntilTick > 0 && Find.TickManager.TicksGame < graceUntilTick;

        public float GraceDaysLeft => InGrace ? (graceUntilTick - Find.TickManager.TicksGame) / (float)GenDate.TicksPerDay : 0f;

        /// <summary>Days until the front would break at the given level.</summary>
        public float ForecastDaysAt(ROCA_CooperationLevelDef lv)
        {
            float daily = MonthlyDecayAt(lv) / Mathf.Max(1f, S.decayPeriodDays);
            return daily <= 0f ? float.PositiveInfinity : front / daily;
        }

        public ROCA_CooperationLevelDef NextLevel => level?.Next;

        /// <summary>Reinforcement points multiplier: the cooperation level's factor when the troops come from the DMC, else 1.</summary>
        public static float ReinforcementFactor(FactionDef source)
        {
            WorldComponent_DMC c = Get;
            if (source == null || source != ROCA_DMC_DefOf.ROCA_DefenseMobilization || c?.level == null)
            {
                return 1f;
            }
            return c.level.reinforcementPointsFactor;
        }

        /// <summary>Support-call cooldown multiplier from the front situation. 1 when the DMC is not active.</summary>
        public static float SupportCooldownFactor
        {
            get
            {
                WorldComponent_DMC c = Get;
                if (c == null || !c.Active)
                {
                    return 1f;
                }
                switch (c.Band)
                {
                    case DMCFrontBand.Advantage:
                        return S.supportCooldownAdvantage;
                    case DMCFrontBand.Critical:
                        return S.supportCooldownCritical;
                    default:
                        return 1f;
                }
            }
        }

        /// <summary>Whether the next cooperation level can be requested now.</summary>
        public AcceptanceReport CanRequestLevelUp()
        {
            if (!Active)
            {
                return false;
            }
            ROCA_CooperationLevelDef next = NextLevel;
            if (next == null)
            {
                return "ROCA_DMC_LevelMax".Translate();
            }
            if (merit < next.meritRequired)
            {
                return "ROCA_DMC_LevelNeedMerit".Translate(merit, next.meritRequired);
            }
            if (front < next.minFrontToRequest)
            {
                return "ROCA_DMC_LevelNeedFront".Translate(Mathf.RoundToInt(front), Mathf.RoundToInt(next.minFrontToRequest));
            }
            ROCA_RankDef req = next.requiredRankHeld;
            if (req != null && !ROCARankUtil.AllSoldiers().Any(p =>
                    ROCARankUtil.GetRank(p) is ROCA_RankDef r && r.track == req.track && r.rankOrder >= req.rankOrder))
            {
                return "ROCA_DMC_LevelNeedRank".Translate(req.LabelCap);
            }
            if (next.requiredIntel != null && !ROCABossgroups.Analyzed(next.requiredIntel))
            {
                return "ROCA_DMC_LevelNeedIntel".Translate(next.requiredIntel.label);
            }
            return true;
        }

        /// <summary>Whether the cooperation level lets anyone be promoted into this rank.</summary>
        public static AcceptanceReport CooperationAllows(ROCA_RankDef rank)
        {
            WorldComponent_DMC c = Get;
            if (c?.level == null || c.level.Allows(rank))
            {
                return true;
            }
            ROCA_CooperationLevelDef needed = ROCA_CooperationLevelDef.LowestAllowing(rank);
            return "ROCA_Block_Cooperation".Translate(needed != null ? LevelLabel(needed) : "-", LevelLabel(c.level));
        }

        public static string LevelLabel(ROCA_CooperationLevelDef lv) =>
            lv == null ? "-" : "ROCA_DMC_LevelLabel".Translate(lv.level, lv.LabelCap).ToString();

        public float DailyDecay => MonthlyDecay / Mathf.Max(1f, S.decayPeriodDays);

        /// <summary>Donations count in full up to this many raw points per operational month.</summary>
        public float DonationThreshold => MonthlyDecay * S.donationThresholdFactor * (SupplyDisrupted ? S.eventSupplyDonationFactor : 1f);

        /// <summary>Days until the front reaches zero at the current attrition, ignoring missions and donations.</summary>
        public float ForecastDays => DailyDecay <= 0f ? float.PositiveInfinity : front / DailyDecay;

        public float FrontPct => front / Mathf.Max(1f, S.frontMax);

        /// <summary>Why the colony cannot enlist or promote now; accepted when the DMC is active.</summary>
        public static AcceptanceReport CanEnlistOrPromote()
        {
            WorldComponent_DMC c = Get;
            if (c == null || !c.contacted)
            {
                return "ROCA_Block_DMCNotContacted".Translate();
            }
            if (c.collapsed)
            {
                return "ROCA_Block_DMCCollapsed".Translate();
            }
            return true;
        }

        // ================================================================== lifecycle

        public override void FinalizeInit(bool fromLoad)
        {
            base.FinalizeInit(fromLoad);
            EnsureFaction();
        }

        /// <summary>Saves made before this system existed have no DMC faction; add the hidden one.</summary>
        private static void EnsureFaction()
        {
            FactionDef def = ROCA_DMC_DefOf.ROCA_DefenseMobilization;
            if (def == null || Find.FactionManager == null || Find.FactionManager.FirstFactionOfDef(def) != null)
            {
                return;
            }
            Faction f = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(def));
            Find.FactionManager.Add(f);
            Verse.Log.Message("[ROCA] Added missing Defense Mobilization Command faction to this save.");
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            int now = Find.TickManager.TicksGame;
            if (now % CheckInterval != 0)
            {
                return;
            }
            if (!initialized)
            {
                MigrateExistingSoldiers();
                initialized = true;
            }
            EnsureNorimcoRelations();
            if (contacted && level == null)
            {
                // Contact made before cooperation levels existed, or by the migration above.
                AssignLevelForExistingRanks();
            }
            if (!contacted)
            {
                TrySendContactHint();
                return;
            }
            if (collapsed)
            {
                if (remnantsTick > 0 && now >= remnantsTick)
                {
                    // Retry hourly until a home map and an entry cell are available.
                    if (!ROCALogisticMod.Settings.dmcRemnants || DMCRemnants.TryArrive())
                    {
                        remnantsTick = -1;
                    }
                }
                return;
            }
            EnsureAllied();
            DMCServiceAge.Check();
            CheckPosts();
            ProcessAttrition(now);
        }

        /// <summary>
        /// Once joined, the DMC is the colony's ally, so its reinforcements arrive as friendly troops.
        /// Re-applied hourly: saves from before this rule, and any goodwill drift.
        /// </summary>
        private void EnsureAllied()
        {
            Faction dmc = Faction;
            Faction player = Faction.OfPlayerSilentFail;
            if (dmc == null || player == null || dmc.RelationKindWith(player) == FactionRelationKind.Ally)
            {
                return;
            }
            dmc.RelationWith(player).baseGoodwill = 100;
            player.RelationWith(dmc).baseGoodwill = 100;
            dmc.SetRelationDirect(player, FactionRelationKind.Ally, canSendHostilityLetter: false);
        }

        /// <summary>Whether NORIMCO fights the player: only once the colony has joined the command.</summary>
        public static bool NorimcoHostile => ROCABossgroups.EnemyFaction?.HostileTo(Faction.OfPlayer) == true;

        /// <summary>
        /// NORIMCO fights the factions listed on its Def and nobody else. It leaves the colony alone until it joins the
        /// command, then fights it for good, also after the collapse.
        /// Re-applied hourly: vanilla makes pirates, cults and the like everyone's enemy, new factions turn up during the
        /// game, and in older saves NORIMCO was everyone's permanent enemy.
        /// </summary>
        public void EnsureNorimcoRelations()
        {
            Faction norimco = ROCABossgroups.EnemyFaction;
            if (norimco == null || Faction.OfPlayerSilentFail == null)
            {
                return;
            }
            DefModExtension_ROCAFixedEnemies enemies = norimco.def.GetModExtension<DefModExtension_ROCAFixedEnemies>();
            List<Faction> all = Find.FactionManager.AllFactionsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                Faction other = all[i];
                FactionRelation relation = other == norimco ? null : norimco.RelationWith(other, allowNull: true);
                if (relation == null)
                {
                    continue;
                }
                bool hostile = other.IsPlayer ? contacted : enemies?.Includes(other.def) == true;
                FactionRelationKind wanted = hostile ? FactionRelationKind.Hostile : FactionRelationKind.Neutral;
                // In an older save it only stands down once the fights with the player already under way are over.
                if (relation.kind == wanted || (other.IsPlayer && !hostile && NorimcoEngaged(norimco)))
                {
                    continue;
                }
                relation.baseGoodwill = hostile ? -100 : 0;
                other.RelationWith(norimco).baseGoodwill = relation.baseGoodwill;
                // Vanilla's letter would give the generated name of the faction, which tells the player nothing. Joining has its own letter.
                norimco.SetRelationDirect(other, wanted, canSendHostilityLetter: false);
                if (other.IsPlayer && !hostile)
                {
                    Find.LetterStack.ReceiveLetter("ROCA_Factions_NorimcoNeutralLabel".Translate(norimco.def.LabelCap),
                        "ROCA_Factions_NorimcoNeutralText".Translate(norimco.def.LabelCap), LetterDefOf.PositiveEvent);
                }
            }
        }

        /// <summary>Its units are on a map, or a quest to fight them is open.</summary>
        private static bool NorimcoEngaged(Faction norimco) =>
            Find.Maps.Any(m => m.mapPawns.SpawnedPawnsInFaction(norimco).Count > 0)
            || Find.QuestManager.QuestsListForReading.Any(q => !q.Historical
                && (q.root?.root is QuestNode_Root_ROCAPLANOutpost || q.root?.root is QuestNode_Root_ROCABossgroup));

        private void MigrateExistingSoldiers()
        {
            if (contacted || !ROCARankUtil.AllSoldiers().Any())
            {
                return;
            }
            StartContact(sendLetter: false, levelFromRanks: true);
            AddLog(0f, "ROCA_DMC_Log_Migrated".Translate());
            Find.LetterStack.ReceiveLetter("ROCA_DMC_MigratedLabel".Translate(), "ROCA_DMC_MigratedText".Translate(Faction?.Name ?? ""),
                LetterDefOf.NeutralEvent);
        }

        /// <summary>
        /// Picks the lowest cooperation level that covers every rank already held, so no soldier is
        /// above the cap. Ranks are never taken away. A raised level gets a grace period of reduced attrition.
        /// </summary>
        private void AssignLevelForExistingRanks()
        {
            ROCA_CooperationLevelDef chosen = ROCA_CooperationLevelDef.Lowest;
            if (chosen == null)
            {
                return;
            }
            foreach (Pawn p in ROCARankUtil.AllSoldiers())
            {
                ROCA_RankDef r = ROCARankUtil.GetRank(p);
                if (r == null)
                {
                    continue;
                }
                ROCA_CooperationLevelDef need = ROCA_CooperationLevelDef.LowestAllowing(r) ?? ROCA_CooperationLevelDef.Ordered.Last();
                if (need.level > chosen.level)
                {
                    chosen = need;
                }
            }
            level = chosen;
            merit = Mathf.Max(merit, chosen.meritRequired);
            if (chosen.level > 1)
            {
                graceUntilTick = Find.TickManager.TicksGame + Mathf.RoundToInt(GraceDays * GenDate.TicksPerDay);
            }
            AddLog(0f, "ROCA_DMC_Log_LevelAssigned".Translate(LevelLabel(chosen)));
            Find.LetterStack.ReceiveLetter("ROCA_DMC_LevelAssignedLabel".Translate(),
                "ROCA_DMC_LevelAssignedText".Translate(LevelLabel(chosen), MonthlyDecayAt(chosen).ToString("0"),
                    chosen.level > 1 ? "ROCA_DMC_LevelAssignedGrace".Translate(GraceDays.ToString("0")).ToString() : ""),
                LetterDefOf.NeutralEvent);
        }

        private void TrySendContactHint()
        {
            if (hintSent || !HasCommsAccess())
            {
                return;
            }
            hintSent = true;
            Find.LetterStack.ReceiveLetter("ROCA_DMC_HintLabel".Translate(), "ROCA_DMC_HintText".Translate(), LetterDefOf.NeutralEvent);
        }

        private static bool HasCommsAccess()
        {
            foreach (Map map in Find.Maps)
            {
                if (!map.IsPlayerHome)
                {
                    continue;
                }
                foreach (Building b in map.listerBuildings.allBuildingsColonist)
                {
                    if (b is Building_CommsConsole console && console.CanUseCommsNow)
                    {
                        return true;
                    }
                }
                foreach (Pawn p in map.mapPawns.FreeColonistsSpawned)
                {
                    if (p.apparel != null && p.apparel.WornApparel.Any(a => a.TryGetComp<CompRadioBackpack>() != null))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private void ProcessAttrition(int now)
        {
            if (lastDecayTick < 0)
            {
                lastDecayTick = now;
            }
            if (monthStartTick < 0)
            {
                monthStartTick = now;
            }
            while (!collapsed && now - lastDecayTick >= GenDate.TicksPerDay)
            {
                lastDecayTick += GenDate.TicksPerDay;
                float d = DailyDecay;
                decayThisMonth += d;
                ChangeFront(-d);
            }
            if (monthStartFront < 0f)
            {
                monthStartFront = front;
            }
            int monthTicks = Mathf.RoundToInt(S.decayPeriodDays * GenDate.TicksPerDay);
            bool monthEnded = false;
            float attrition = 0f;
            while (now - monthStartTick >= monthTicks)
            {
                monthStartTick += monthTicks;
                AddLog(-decayThisMonth, "ROCA_DMC_Log_MonthlyAttrition".Translate());
                attrition += decayThisMonth;
                decayThisMonth = 0f;
                donatedThisMonth = 0f;
                monthEnded = true;
            }
            if (monthEnded && !collapsed)
            {
                SendMonthlyReport(attrition);
                RollFrontEvent();
            }
        }

        /// <summary>
        /// Front event for the coming operational month (DESIGN §4.3): PLAN offensive (with an E2 order to
        /// win back half), our counteroffensive, supply disruption, or quiet.
        /// </summary>
        private void RollFrontEvent()
        {
            float offensive = S.eventOffensiveChance;
            float counter = Band == DMCFrontBand.Advantage ? S.eventCounterChanceAdvantage : S.eventCounterChance;
            float supply = S.eventSupplyChance;
            float roll = Rand.Value;
            if (roll < offensive)
            {
                float loss = Mathf.Round(S.eventOffensiveLoss.RandomInRange);
                AddFront(-loss, "ROCA_DMC_Log_EventOffensive".Translate());
                if (collapsed)
                {
                    return;
                }
                Quest q = WorldComponent_DMCMissions.Get?.IssueEvent(ROCA_DMCEvent_DefOf.ROCA_DMC_E2_StabilizeLine, Mathf.Round(loss * 0.5f));
                Find.LetterStack.ReceiveLetter("ROCA_DMC_EventOffensiveLabel".Translate(),
                    "ROCA_DMC_EventOffensiveText".Translate(loss.ToString("0"), Mathf.RoundToInt(front), Mathf.RoundToInt(S.frontMax),
                        q != null ? "ROCA_DMC_EventOffensiveOrder".Translate((loss * 0.5f).ToString("0")).ToString() : ""),
                    LetterDefOf.NegativeEvent, null, null, q);
            }
            else if (roll < offensive + counter)
            {
                float gain = Mathf.Round(S.eventCounterGain.RandomInRange);
                AddFront(gain, "ROCA_DMC_Log_EventCounter".Translate());
                Find.LetterStack.ReceiveLetter("ROCA_DMC_EventCounterLabel".Translate(),
                    "ROCA_DMC_EventCounterText".Translate(gain.ToString("0"), Mathf.RoundToInt(front), Mathf.RoundToInt(S.frontMax)),
                    LetterDefOf.PositiveEvent);
            }
            else if (roll < offensive + counter + supply)
            {
                supplyDisruptedUntilTick = Find.TickManager.TicksGame + Mathf.RoundToInt(S.decayPeriodDays * GenDate.TicksPerDay);
                AddLog(0f, "ROCA_DMC_Log_EventSupply".Translate());
                Find.LetterStack.ReceiveLetter("ROCA_DMC_EventSupplyLabel".Translate(),
                    "ROCA_DMC_EventSupplyText".Translate(S.eventSupplyDecayFactor.ToStringPercent(), S.eventSupplyDonationFactor.ToStringPercent()),
                    LetterDefOf.NegativeEvent);
            }
        }

        /// <summary>End-of-month situation report (戰報): what the month cost and where the line stands.</summary>
        private void SendMonthlyReport(float attrition)
        {
            float net = front - monthStartFront;
            monthStartFront = front;
            Find.LetterStack.ReceiveLetter("ROCA_DMC_ReportLabel".Translate(BandLabel(Band)),
                "ROCA_DMC_ReportText".Translate(
                    Mathf.RoundToInt(front), Mathf.RoundToInt(S.frontMax), BandLabel(Band),
                    net.ToString("+0;-0;0"), attrition.ToString("0"), (net + attrition).ToString("+0;-0;0"),
                    LevelLabel(level), MonthlyDecay.ToString("0"), ForecastDays.ToString("0")),
                Band == DMCFrontBand.Critical || net < 0f && Band == DMCFrontBand.Disadvantage
                    ? LetterDefOf.NegativeEvent
                    : LetterDefOf.NeutralEvent);
        }

        // ================================================================== mutations

        /// <summary>
        /// First contact: the DMC begins tracking the front. Starts at <paramref name="startLevel"/> (null = the lowest) with the merit
        /// that level asks for, unless <paramref name="levelFromRanks"/> (old-save migration), which derives the level from ranks already held.
        /// </summary>
        public void StartContact(bool sendLetter = true, bool levelFromRanks = false, ROCA_CooperationLevelDef startLevel = null)
        {
            if (contacted)
            {
                return;
            }
            contacted = true;
            EnsureAllied();
            EnsureNorimcoRelations();
            collapsed = false;
            front = S.frontInitial;
            int now = Find.TickManager.TicksGame;
            lastDecayTick = now;
            monthStartTick = now;
            decayThisMonth = 0f;
            monthStartFront = front;
            lastBand = S.BandFor(front);
            if (!levelFromRanks)
            {
                // Migrated saves leave this null; the next tick assigns it from existing ranks.
                level = startLevel ?? ROCA_CooperationLevelDef.Lowest;
                merit = Mathf.Max(merit, level?.meritRequired ?? 0);
            }
            AddLog(0f, "ROCA_DMC_Log_Contact".Translate());
            if (sendLetter)
            {
                Find.LetterStack.ReceiveLetter("ROCA_DMC_MobilizedLabel".Translate(),
                    "ROCA_DMC_MobilizedText".Translate(Faction?.Name ?? "", Mathf.RoundToInt(front), Mathf.RoundToInt(S.frontMax),
                        MonthlyDecay.ToString("0"), S.decayPeriodDays.ToString("0")),
                    LetterDefOf.PositiveEvent);
            }
        }

        /// <summary>Moves the front and records why. Use for missions, donations and events.</summary>
        public void AddFront(float amount, string reason)
        {
            if (!Active || amount == 0f)
            {
                return;
            }
            AddLog(amount, reason);
            ChangeFront(amount);
        }

        /// <summary>Books a donation: applies this month's diminishing returns, moves the front, returns the effective points.</summary>
        public float RecordDonation(float raw)
        {
            if (!Active || raw <= 0f)
            {
                return 0f;
            }
            float eff = DMCDonation.Effective(raw, donatedThisMonth, DonationThreshold) * (SupplyDisrupted ? S.eventSupplyDonationFactor : 1f);
            donatedThisMonth += raw;
            AddFront(eff, "ROCA_DMC_Log_Donation".Translate());
            return eff;
        }

        /// <summary>Adds merit (missions only). Announces when the next level becomes available.</summary>
        public void AddMerit(int amount, string reason)
        {
            if (!Active || amount <= 0)
            {
                return;
            }
            ROCA_CooperationLevelDef next = NextLevel;
            bool wasReady = next != null && merit >= next.meritRequired;
            merit += amount;
            spendableMerit += amount;
            AddLog(0f, "ROCA_DMC_Log_Merit".Translate(reason, amount));
            if (next != null && !wasReady && merit >= next.meritRequired)
            {
                Find.LetterStack.ReceiveLetter("ROCA_DMC_LevelReadyLabel".Translate(),
                    "ROCA_DMC_LevelReadyText".Translate(LevelLabel(next)),
                    LetterDefOf.PositiveEvent);
            }
        }

        /// <summary>Takes merit back (casualties on a mission that paid its own reward). Never below 0.</summary>
        public void RemoveMerit(int amount, string reason)
        {
            if (!Active || amount <= 0)
            {
                return;
            }
            amount = Mathf.Min(amount, merit);
            merit -= amount;
            spendableMerit = Mathf.Max(0, spendableMerit - amount);
            AddLog(0f, "ROCA_DMC_Log_MeritLost".Translate(reason, amount));
        }

        /// <summary>Pays for soldiers or cargo. The total that the cooperation level goes by stays as it is.</summary>
        public void SpendMerit(int amount, string reason)
        {
            spendableMerit = Mathf.Max(0, spendableMerit - amount);
            AddLog(0f, "ROCA_DMC_Log_MeritSpent".Translate(reason, amount));
        }

        /// <summary>Raises the cooperation level by one. Irreversible; attrition rises with it.</summary>
        public bool RequestLevelUp()
        {
            if (!CanRequestLevelUp().Accepted)
            {
                return false;
            }
            ROCA_CooperationLevelDef next = NextLevel;
            level = next;
            AddLog(0f, "ROCA_DMC_Log_LevelUp".Translate(LevelLabel(next)));
            Find.LetterStack.ReceiveLetter("ROCA_DMC_LevelUpLabel".Translate(LevelLabel(next)),
                "ROCA_DMC_LevelUpText".Translate(LevelLabel(next), CapsText(next), MonthlyDecay.ToString("0"), ForecastDays.ToString("0")),
                LetterDefOf.PositiveEvent);
            return true;
        }

        // ================================================================== echelon and unit type

        public AcceptanceReport CanPromoteEchelon()
        {
            if (!Active)
            {
                return false;
            }
            ROCA_EchelonDef next = Echelon?.Next;
            if (next == null)
            {
                return "ROCA_DMC_EchelonMax".Translate();
            }
            return DMCRequirement.Report(next.Requirements(this));
        }

        /// <summary>Raises the echelon by one. Conditions are only checked here; later losses do not lower it.</summary>
        public bool PromoteEchelon()
        {
            if (!CanPromoteEchelon().Accepted)
            {
                return false;
            }
            ROCA_EchelonDef mainBefore = MainEchelon;
            echelon = Echelon.Next;
            if (MainEchelon != mainBefore)
            {
                mainFormed = false; // the new company's type is chosen afresh
            }
            AddLog(0f, "ROCA_DMC_Log_Echelon".Translate(echelon.LabelCap));
            string unlocked = string.Join(", ", ROCA_UnitTypeDef.Ordered.Where(u => u.minEchelon == echelon).Select(u => u.LabelCap.ToString()));
            string text = "ROCA_DMC_EchelonUpText".Translate(echelon.LabelCap, unlocked.NullOrEmpty() ? "-" : unlocked);
            ROCA_EchelonDef below = ROCA_EchelonDef.Ordered.LastOrDefault(e => e.order < echelon.order);
            text += "\n\n" + "ROCA_DMC_EchelonUpSlots".Translate(echelon.commanderTitle, UnitsPerParent - 1, below.unitNoun);
            Find.LetterStack.ReceiveLetter("ROCA_DMC_EchelonUpLabel".Translate(echelon.LabelCap), text, LetterDefOf.PositiveEvent);
            if (CanNameBrigade)
            {
                Find.WindowStack.Add(new Dialog_NameBrigade(this));
            }
            return true;
        }

        /// <summary>
        /// Saved by name: a type or echelon can vanish with the mod that adds it (the armoured company needs
        /// Exosuit Framework), and the colony then falls back to the default instead of logging a load error.
        /// </summary>
        internal static void LookOptionalDef<T>(ref T def, string label) where T : Def
        {
            string name = def?.defName;
            Scribe_Values.Look(ref name, label);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                def = name.NullOrEmpty() ? null : DefDatabase<T>.GetNamedSilentFail(name);
            }
        }

        /// <summary>"enlisted X / officer Y" for a level.</summary>
        public static string CapsText(ROCA_CooperationLevelDef lv)
        {
            string e = lv?.enlistedRankCap != null ? lv.enlistedRankCap.LabelCap.ToString() : "-";
            string o = lv?.officerRankCap != null ? lv.officerRankCap.LabelCap.ToString() : "ROCA_DMC_NoCommission".Translate().ToString();
            return "ROCA_DMC_CapsText".Translate(e, o);
        }

        private void ChangeFront(float amount)
        {
            front = Mathf.Clamp(front + amount, 0f, S.frontMax);
            if ((!S.collapseEnabled || !ROCALogisticMod.Settings.dmcAllowCollapse) && front < 1f)
            {
                front = 1f;
            }
            if (front <= 0f)
            {
                Collapse();
                return;
            }
            DMCFrontBand band = S.BandFor(front);
            if (band != lastBand)
            {
                bool better = band < lastBand;
                lastBand = band;
                Find.LetterStack.ReceiveLetter("ROCA_DMC_BandLabel".Translate(BandLabel(band)),
                    "ROCA_DMC_BandText".Translate(BandLabel(band), Mathf.RoundToInt(front), Mathf.RoundToInt(S.frontMax),
                        ForecastDays.ToString("0")),
                    better ? LetterDefOf.PositiveEvent : LetterDefOf.NegativeEvent);
            }
        }

        public void Collapse()
        {
            if (collapsed)
            {
                return;
            }
            collapsed = true;
            front = 0f;
            lastBand = DMCFrontBand.Collapsed;
            AddLog(0f, "ROCA_DMC_Log_Collapse".Translate());
            Find.LetterStack.ReceiveLetter("ROCA_DMC_CollapseLabel".Translate(), "ROCA_DMC_CollapseText".Translate(Faction?.Name ?? ""),
                LetterDefOf.ThreatBig);
            // §4.4: the client is gone, so its orders end without counting as the player's failure.
            WorldComponent_DMCMissions.Get?.Notify_Collapsed();
            WorldComponent_DMCSupply.Get?.Notify_Collapsed();
            WorldComponent_DMCExchange.Get?.Notify_Collapsed();
            PendingReorganization?.Cancel();
            if (ROCALogisticMod.Settings.dmcRemnants)
            {
                remnantsTick = Find.TickManager.TicksGame + Mathf.RoundToInt(Rand.Range(3f, 10f) * GenDate.TicksPerDay);
            }
        }

        internal void AddLog(float delta, string text)
        {
            log.Insert(0, new DMCLogEntry(delta, text));
            while (log.Count > MaxLog)
            {
                log.RemoveAt(log.Count - 1);
            }
        }

        public static string BandLabel(DMCFrontBand band) => ("ROCA_DMC_Band_" + band).Translate();

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref initialized, "initialized");
            Scribe_Values.Look(ref hintSent, "hintSent");
            Scribe_Values.Look(ref contacted, "contacted");
            Scribe_Values.Look(ref collapsed, "collapsed");
            Scribe_Values.Look(ref front, "front");
            Scribe_Values.Look(ref lastDecayTick, "lastDecayTick", -1);
            Scribe_Values.Look(ref monthStartTick, "monthStartTick", -1);
            Scribe_Values.Look(ref decayThisMonth, "decayThisMonth");
            Scribe_Values.Look(ref monthStartFront, "monthStartFront", -1f);
            Scribe_Values.Look(ref lastBand, "lastBand", DMCFrontBand.Stalemate);
            Scribe_Collections.Look(ref log, "log", LookMode.Deep);
            Scribe_Defs.Look(ref level, "level");
            Scribe_Values.Look(ref merit, "merit");
            // Saves from before the exchange: everything earned so far can be spent.
            Scribe_Values.Look(ref spendableMerit, "spendableMerit", merit, forceSave: true);
            LookOptionalDef(ref echelon, "echelon");
            LookOptionalDef(ref unitType, "unitType");
            ExposeFormation();
            Scribe_Collections.Look(ref firstIssueDrawn, "firstIssueDrawn", LookMode.Value);
            Scribe_Values.Look(ref graceUntilTick, "graceUntilTick", -1);
            Scribe_Values.Look(ref remnantsTick, "remnantsTick", -1);
            Scribe_Values.Look(ref donatedThisMonth, "donatedThisMonth");
            Scribe_Values.Look(ref supplyDisruptedUntilTick, "supplyDisruptedUntilTick", -1);
            firstIssueDrawn ??= new HashSet<int>();
            if (Scribe.mode == LoadSaveMode.PostLoadInit && log == null)
            {
                log = new List<DMCLogEntry>();
            }
        }

        // ================================================================== dev

        [LudeonTK.DebugAction("ROCA DMC", "Make contact", allowedGameStates = LudeonTK.AllowedGameStates.Playing)]
        private static void DebugContact() => Get?.StartContact();

        [LudeonTK.DebugAction("ROCA DMC", "Front +100", allowedGameStates = LudeonTK.AllowedGameStates.Playing)]
        private static void DebugFrontUp() => Get?.AddFront(100f, "DEV");

        [LudeonTK.DebugAction("ROCA DMC", "Front -100", allowedGameStates = LudeonTK.AllowedGameStates.Playing)]
        private static void DebugFrontDown() => Get?.AddFront(-100f, "DEV");

        [LudeonTK.DebugAction("ROCA DMC", "Advance 1 month", allowedGameStates = LudeonTK.AllowedGameStates.Playing)]
        private static void DebugMonth()
        {
            WorldComponent_DMC c = Get;
            if (c == null || !c.Active)
            {
                return;
            }
            int ticks = Mathf.RoundToInt(S.decayPeriodDays * GenDate.TicksPerDay);
            c.lastDecayTick -= ticks;
            c.monthStartTick -= ticks;
            c.ProcessAttrition(Find.TickManager.TicksGame);
        }

        [LudeonTK.DebugAction("ROCA DMC", "Roll front event", allowedGameStates = LudeonTK.AllowedGameStates.PlayingOnMap)]
        private static void DebugFrontEvent()
        {
            WorldComponent_DMC c = Get;
            if (c != null && c.Active)
            {
                c.RollFrontEvent();
            }
        }

        [LudeonTK.DebugAction("ROCA DMC", "Force collapse", allowedGameStates = LudeonTK.AllowedGameStates.Playing)]
        private static void DebugCollapse() => Get?.Collapse();

        [LudeonTK.DebugAction("ROCA DMC", "Reset (uncontacted)", allowedGameStates = LudeonTK.AllowedGameStates.Playing)]
        private static void DebugReset()
        {
            WorldComponent_DMC c = Get;
            if (c == null)
            {
                return;
            }
            c.contacted = false;
            c.collapsed = false;
            c.hintSent = false;
            c.level = null;
            c.merit = 0;
            c.spendableMerit = 0;
            c.echelon = null;
            c.unitType = null;
            PendingReorganization?.Cancel();
            c.posts.Clear();
            c.supportUnits.Clear();
            c.mainFormed = false;
            c.brigadeNameTemplate = null;
            c.graceUntilTick = -1;
            c.log.Clear();
        }

        [LudeonTK.DebugAction("ROCA DMC", "Echelon +1 (ignore conditions)", allowedGameStates = LudeonTK.AllowedGameStates.Playing)]
        private static void DebugEchelon()
        {
            WorldComponent_DMC c = Get;
            if (c?.Echelon?.Next != null)
            {
                c.echelon = c.Echelon.Next;
            }
        }

        [LudeonTK.DebugAction("ROCA DMC", "Merit +50", allowedGameStates = LudeonTK.AllowedGameStates.Playing)]
        private static void DebugMerit() => Get?.AddMerit(50, "DEV");

        [LudeonTK.DebugAction("ROCA DMC", "Level up (ignore requirements)", allowedGameStates = LudeonTK.AllowedGameStates.Playing)]
        private static void DebugLevelUp()
        {
            WorldComponent_DMC c = Get;
            if (c?.NextLevel == null || !c.Active)
            {
                return;
            }
            // Skips every requirement (merit, front, rank held).
            c.merit = Mathf.Max(c.merit, c.NextLevel.meritRequired);
            c.level = c.NextLevel;
            c.AddLog(0f, "ROCA_DMC_Log_LevelUp".Translate(LevelLabel(c.level)) + " (DEV)");
        }
    }
}
