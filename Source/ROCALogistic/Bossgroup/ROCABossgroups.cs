using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace ROCALogistic
{
    /// <summary>
    /// Marks a BossgroupDef as one of this mod's stages (DESIGN_ProgressionFlow.md §5), called with the decoy station.
    /// </summary>
    public class DefModExtension_ROCABossgroup : DefModExtension
    {
        /// <summary>1 = first. The order in menus and in the situation report.</summary>
        public int stage;

        /// <summary>What the station needs before it can imitate a target this enemy comes out for.</summary>
        public ResearchProjectDef research;

        /// <summary>For the first victory, while the DMC is active and the colony has soldiers.</summary>
        public float frontReward;
        public int meritReward;

        /// <summary>First victory: time in rank credited to every soldier on the map.</summary>
        public float creditDays;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors())
            {
                yield return e;
            }
            if (stage < 1)
            {
                yield return "stage must be 1 or higher";
            }
            if (research == null)
            {
                yield return "no research";
            }
        }
    }

    /// <summary>
    /// Repeats a project's requiredAnalyzed. The game empties that list while loading when Biotech is not installed,
    /// so <see cref="ROCABossgroups.RestoreAnalysisLocks"/> puts it back from here.
    /// </summary>
    public class DefModExtension_ROCARequiredAnalyzed : DefModExtension
    {
        public List<ThingDef> things = new List<ThingDef>();
    }

    /// <summary>The boss groups of this mod, and whether their intelligence has been analyzed.</summary>
    public static class ROCABossgroups
    {
        private static List<BossgroupDef> all;

        public static List<BossgroupDef> All => all ??= DefDatabase<BossgroupDef>.AllDefs.Where(d => Ext(d) != null).OrderBy(d => Ext(d).stage).ToList();

        public static DefModExtension_ROCABossgroup Ext(BossgroupDef def) => def.GetModExtension<DefModExtension_ROCABossgroup>();

        public static BossgroupDef OfStage(int stage) => All.FirstOrDefault(d => Ext(d).stage == stage);

        public static bool Analyzed(BossgroupDef def) => Analyzed(def?.rewardDef);

        /// <summary>Not AnalysisManager.IsAnalysisComplete, which says yes to an item it has never heard of.</summary>
        public static bool Analyzed(ThingDef intel)
        {
            CompProperties_CompAnalyzableUnlockResearch props = intel?.GetCompProperties<CompProperties_CompAnalyzableUnlockResearch>();
            return props != null && Find.AnalysisManager.TryGetAnalysisProgress(props.analysisID, out AnalysisDetails details) && details.Satisfied;
        }

        public static void MarkAnalyzed(ThingDef intel)
        {
            CompProperties_CompAnalyzableUnlockResearch props = intel?.GetCompProperties<CompProperties_CompAnalyzableUnlockResearch>();
            if (props != null)
            {
                Find.AnalysisManager.ForceCompleteAnalysisProgress(props.analysisID);
            }
        }

        public static Faction EnemyFaction => Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);

        /// <summary>
        /// The first wave until it has been beaten and its intelligence analyzed, so losing never makes the next try harder.
        /// After that the waves climb with every call.
        /// </summary>
        public static int WaveFor(BossgroupDef def) =>
            Repeating(def) ? def.GetWaveIndex(1 + WorldComponent_ROCAProgression.Get.RepeatCalls(def)) : 0;

        public static Pawn Generate(PawnKindDef kind, Faction faction, PlanetTile tile) =>
            PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer, tile, forceGenerateNewPawn: true));

        /// <summary>Beaten too, not only analyzed: an older save may start with the intelligence but has never met the enemy.</summary>
        public static bool Repeating(BossgroupDef def) => Analyzed(def) && WorldComponent_ROCAProgression.Get?.Beaten(def) == true;

        // ---- where the player stands (situation tab) ----

        private static QuestScriptDef FinalMission => DefDatabase<QuestScriptDef>.AllDefs.FirstOrDefault(d => d.GetModExtension<DefModExtension_DMCMission>()?.directBelowLevel > 0);

        /// <summary>Early, middle, late, or the end: one step for every intelligence analyzed.</summary>
        public static string StageLabel => ("ROCA_Stage_" + All.TakeWhile(Analyzed).Count()).Translate();

        /// <summary>What to do next to reach the following stage.</summary>
        public static string NextStep
        {
            get
            {
                BossgroupDef next = All.FirstOrDefault(d => !Analyzed(d));
                if (next != null)
                {
                    ResearchProjectDef research = Ext(next).research;
                    if (!research.IsFinished)
                    {
                        return "ROCA_Stage_Research".Translate(research.label, next.label);
                    }
                    return WorldComponent_ROCAProgression.Get?.Beaten(next) == true
                        ? "ROCA_Stage_Analyze".Translate(next.rewardDef.label)
                        : "ROCA_Stage_DrawOut".Translate(next.label, next.rewardDef.label);
                }
                QuestScriptDef mission = FinalMission;
                DefModExtension_DMCMission ext = mission?.GetModExtension<DefModExtension_DMCMission>();
                if (ext == null || WorldComponent_DMCMissions.Get?.DirectOrderDone(mission) == true)
                {
                    return "ROCA_Stage_Done".Translate();
                }
                string name = WorldComponent_DMCMissions.MissionLabel(mission);
                if (ext.requiredResearch != null && !ext.requiredResearch.IsFinished)
                {
                    return "ROCA_Stage_FinalResearch".Translate(ext.requiredResearch.label, name);
                }
                ROCA_CooperationLevelDef level = ROCA_CooperationLevelDef.Ordered.FirstOrDefault(l => l.missionTier >= ext.tier);
                return WorldComponent_DMC.Get?.level?.missionTier >= ext.tier || level == null
                    ? "ROCA_Stage_FinalWait".Translate(name)
                    : "ROCA_Stage_FinalLevel".Translate(WorldComponent_DMC.LevelLabel(level), name);
            }
        }

        /// <summary>Whether the enemy can be drawn out now; who works the station is checked by the station.</summary>
        public static AcceptanceReport CanCall(BossgroupDef def)
        {
            ResearchProjectDef research = Ext(def).research;
            if (research != null && !research.IsFinished)
            {
                return "ROCA_Boss_NeedResearch".Translate(research.LabelCap);
            }
            if (EnemyFaction == null)
            {
                return "ROCA_Boss_NoEnemy".Translate();
            }
            if (!WorldComponent_DMC.NorimcoHostile)
            {
                return "ROCA_Boss_NotEnlisted".Translate();
            }
            return def.Worker.CanResolve(null);
        }

        public static void RestoreAnalysisLocks()
        {
            foreach (ResearchProjectDef project in DefDatabase<ResearchProjectDef>.AllDefs)
            {
                if (project.requiredAnalyzed.NullOrEmpty() && project.GetModExtension<DefModExtension_ROCARequiredAnalyzed>() is DefModExtension_ROCARequiredAnalyzed ext)
                {
                    project.requiredAnalyzed = ext.things.ToList();
                }
            }
        }
    }

    /// <summary>
    /// The game only keeps bosses out of ordinary groups while Biotech is active; without it the same rule applies here.
    /// </summary>
    [HarmonyPatch(typeof(PawnGroupMakerUtility), nameof(PawnGroupMakerUtility.PawnGenOptionValid))]
    public static class Patch_PawnGenOptionValid_NoBiotech
    {
        public static bool Prepare() => !ModsConfig.BiotechActive;

        public static void Postfix(PawnGenOption o, ref bool __result)
        {
            if (__result && Reserved(o.kind))
            {
                __result = false;
            }
        }

        public static bool Reserved(PawnKindDef kind) => ROCABossgroups.All.Any(d => d.boss.kindDef == kind) && Find.BossgroupManager.ReservedByBossgroup(kind);
    }

    /// <summary>Vanilla's rules with texts that also exist without Biotech.</summary>
    public class BossgroupWorker_ROCA : BossgroupWorker
    {
        public override AcceptanceReport CanResolve(Pawn caller)
        {
            int left = Find.BossgroupManager.lastBossgroupCalled + TimeBetweenAllBossgroups - Find.TickManager.TicksGame;
            if (left > 0)
            {
                return "ROCA_Boss_Cooldown".Translate(left.ToStringTicksToPeriod());
            }
            PawnKindDef pending = CallBossgroupUtility.GetPendingBossgroup();
            if (pending != null)
            {
                return "ROCA_Boss_Pending".Translate(pending.label);
            }
            return true;
        }

        public override AcceptanceReport ShouldSummonNow(Map map) => map != null && base.ShouldSummonNow(map);
    }

    /// <summary>
    /// Brings the group in and makes the escorts at that moment. Waiting off the map is fatal to the light dogge:
    /// CompMechPowerCell only gets its charge when it spawns, so the first tick in the world finds it empty and kills it.
    /// </summary>
    public class QuestPart_ROCABossgroupArrival : QuestPart_PawnsArrive
    {
        public BossgroupDef bossgroup;
        public int wave;
        public Faction faction;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            if (signal.tag != inSignal || bossgroup == null)
            {
                base.Notify_QuestSignalReceived(signal);
                return;
            }
            List<Pawn> escorts = new List<Pawn>();
            foreach (PawnKindDefCount e in bossgroup.GetWave(wave).escorts)
            {
                for (int i = 0; i < e.count; i++)
                {
                    escorts.Add(ROCABossgroups.Generate(e.kindDef, faction, mapParent?.Tile ?? PlanetTile.Invalid));
                }
            }
            pawns.AddRange(escorts);
            base.Notify_QuestSignalReceived(signal);
            foreach (Pawn p in escorts.Where(p => !p.Spawned))
            {
                pawns.Remove(p);
                Find.WorldPawns.PassToWorld(p, PawnDiscardDecideMode.Discard);
            }
            foreach (QuestPart_ROCABossgroup lord in quest.PartsListForReading.OfType<QuestPart_ROCABossgroup>())
            {
                lord.pawns.AddRange(escorts.Where(p => p.Spawned));
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref bossgroup, "bossgroup");
            Scribe_Values.Look(ref wave, "wave");
            Scribe_References.Look(ref faction, "faction");
        }
    }

    /// <summary>Vanilla's group, except that it forms up near where it walked in instead of at a drop point chosen beforehand.</summary>
    public class QuestPart_ROCABossgroup : QuestPart_Bossgroup
    {
        protected override Lord MakeLord()
        {
            Pawn first = pawns.FirstOrDefault(p => p.Spawned);
            IntVec3 entry = first?.Position ?? CellFinder.RandomEdgeCell(Map);
            stageLocation = RCellFinder.FindSiegePositionFrom(entry, Map, allowRoofed: false, errorOnFail: false);
            if (!stageLocation.IsValid)
            {
                stageLocation = entry;
            }
            return LordMaker.MakeNewLord(faction, new LordJob_BossgroupAssaultColony(faction, stageLocation, bosses), Map);
        }
    }

    /// <summary>
    /// Watches the bosses once they are on the map. When the last one is destroyed it leaves the intelligence behind;
    /// when one gets away, or the map is gone, the quest ends without it.
    /// </summary>
    public class QuestPart_ROCABossgroupOutcome : QuestPartActivable
    {
        private const int CheckInterval = 15;

        public BossgroupDef bossgroup;
        public MapParent mapParent;
        public Faction faction;
        public List<Pawn> bosses = new List<Pawn>();
        private IntVec3 lastCell = IntVec3.Invalid;

        public override void Notify_PawnKilled(Pawn pawn, DamageInfo? dinfo)
        {
            base.Notify_PawnKilled(pawn, dinfo);
            if (bosses.Contains(pawn))
            {
                lastCell = pawn.SpawnedOrAnyParentSpawned ? pawn.PositionHeld : pawn.Position;
            }
        }

        public override void QuestPartTick()
        {
            if (Find.TickManager.TicksGame % CheckInterval != 0)
            {
                return;
            }
            Map map = mapParent?.Map;
            if (map == null)
            {
                Finish(false);
                return;
            }
            bool standing = false;
            foreach (Pawn boss in bosses)
            {
                // One that the player has taken over is as good as destroyed.
                if (boss.Dead || boss.Faction == Faction.OfPlayer)
                {
                    continue;
                }
                if (boss.Destroyed || boss.MapHeld != map)
                {
                    Finish(false);
                    return;
                }
                standing = true;
            }
            if (!standing)
            {
                Finish(true);
            }
        }

        private void Finish(bool won)
        {
            string boss = bossgroup.boss.kindDef.label;
            if (!won)
            {
                Find.LetterStack.ReceiveLetter("ROCA_Boss_EscapedLabel".Translate(boss).CapitalizeFirst(), "ROCA_Boss_EscapedText".Translate(boss, bossgroup.rewardDef.label), LetterDefOf.NeutralEvent);
                quest.End(QuestEndOutcome.Fail, sendLetter: false, playSound: false);
                return;
            }
            Map map = mapParent.Map;
            Thing intel = ThingMaker.MakeThing(bossgroup.rewardDef);
            GenPlace.TryPlaceThing(intel, lastCell.InBounds(map) ? lastCell : map.Center, map, ThingPlaceMode.Near);
            string text = "ROCA_Boss_DefeatedText".Translate(boss, intel.Label);
            if (!ROCABossgroups.Analyzed(bossgroup))
            {
                text += "\n\n" + "ROCA_Boss_DefeatedStudy".Translate(intel.Label);
            }
            string reward = WorldComponent_ROCAProgression.Get?.Notify_BossgroupDefeated(bossgroup, map);
            if (!reward.NullOrEmpty())
            {
                text += "\n\n" + reward;
            }
            Find.LetterStack.ReceiveLetter("ROCA_Boss_DefeatedLabel".Translate(boss).CapitalizeFirst(), text, LetterDefOf.PositiveEvent, intel);
            quest.End(QuestEndOutcome.Success, sendLetter: false, playSound: false);
        }

        public override bool QuestPartReserves(Pawn p) => bosses.Contains(p);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref bossgroup, "bossgroup");
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_References.Look(ref faction, "faction");
            Scribe_Collections.Look(ref bosses, "bosses", LookMode.Reference);
            Scribe_Values.Look(ref lastCell, "lastCell", IntVec3.Invalid);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                bosses ??= new List<Pawn>();
                bosses.RemoveAll(p => p == null);
            }
        }
    }
}
