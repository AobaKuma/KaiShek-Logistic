using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.AI.Group;

namespace ROCALogistic
{
    [DefOf]
    public static class ROCA_DMCIntel_DefOf
    {
        public static ThingDef ROCA_DMC_PLANDataCore;
        public static SitePartDef ROCA_DMC_PLANCrashGuards;

        static ROCA_DMCIntel_DefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(ROCA_DMCIntel_DefOf));
    }

    /// <summary>
    /// M5 情報回收, setup step: the site is a vanilla item stash (holding only the PLAN data core) plus
    /// a PLAN guard detachment, owned by the PLAN faction. Runs before the vanilla site nodes.
    /// </summary>
    public class QuestNode_DMCIntelSetup : QuestNode
    {
        private static Faction PLAN => Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);

        private static void SetVars(Slate slate)
        {
            slate.Set("siteFaction", PLAN);
            slate.Set("sitePartDefs", new List<SitePartDef>
            {
                DefDatabase<SitePartDef>.GetNamed("ItemStash"),
                ROCA_DMCIntel_DefOf.ROCA_DMC_PLANCrashGuards,
            });
            slate.Set("itemStashSingleThing", ROCA_DMCIntel_DefOf.ROCA_DMC_PLANDataCore);
        }

        protected override bool TestRunInt(Slate slate)
        {
            if (PLAN == null)
            {
                return false;
            }
            SetVars(slate);
            return true;
        }

        protected override void RunInt()
        {
            SetVars(QuestGen.slate);
            DMCQuestGen.AddRewards();
        }
    }

    /// <summary>M5, after the site exists: watch the data core until it reaches a player home map.</summary>
    public class QuestNode_DMCCoreRetrieval : QuestNode
    {
        protected override bool TestRunInt(Slate slate) => true;

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            Thing core = slate.Get<List<Thing>>("generatedItemStashThings")?.FirstOrDefault(t => t.def == ROCA_DMCIntel_DefOf.ROCA_DMC_PLANDataCore);
            if (core == null)
            {
                Log.Error("[ROCA] M5: the site has no PLAN data core.");
                return;
            }
            QuestGen.quest.AddPart(new QuestPart_DMCCoreRetrieval
            {
                inSignalEnable = DMCQuestGen.InSignal(slate),
                core = core,
                site = slate.Get<Site>("site"),
            });
        }
    }

    public class QuestPart_DMCCoreRetrieval : QuestPartActivable
    {
        private const int CheckInterval = 250;

        public Thing core;
        public Site site;

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                if (core != null && core.SpawnedOrAnyParentSpawned)
                {
                    yield return core;
                }
                else if (site != null && !site.Destroyed)
                {
                    yield return site;
                }
            }
        }

        /// <summary>Neither on a map nor being carried anywhere.</summary>
        internal static bool LeftBehind(Thing item) => item.MapHeld == null && (item.ParentHolder == null || item.ParentHolder is Map)
            && !Find.WorldObjects.Caravans.Any(c => c.IsPlayerControlled && CaravanInventoryUtility.AllInventoryItems(c).Contains(item));

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (Find.TickManager.TicksGame % CheckInterval != 0)
            {
                return;
            }
            if (core == null || core.Destroyed || core.Discarded)
            {
                quest.End(QuestEndOutcome.Fail);
                return;
            }
            Map map = core.MapHeld;
            if (map != null && map.IsPlayerHome)
            {
                // A DMC courier takes the core off our hands.
                Messages.Message("ROCA_DMC_M5_Delivered".Translate(), new LookTargets(core.PositionHeld, map), MessageTypeDefOf.PositiveEvent);
                core.Destroy();
                quest.End(QuestEndOutcome.Success);
                return;
            }
            bool siteGone = site == null || site.Destroyed || !Find.WorldObjects.Contains(site);
            if (siteGone && LeftBehind(core))
            {
                quest.End(QuestEndOutcome.Fail);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref core, "core");
            Scribe_References.Look(ref site, "site");
        }
    }

    /// <summary>Map gen for the M5 site: a PLAN combat group from the site's threat points, holding the crash site around the map center.</summary>
    public class GenStep_DMCCrashGuards : GenStep
    {
        public override int SeedPart => 734190553;

        /// <summary>What the guards stand around.</summary>
        protected virtual IntVec3 PlaceWreckage(Map map)
        {
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 6, c => c.Standable(map) && !c.Fogged(map), out IntVec3 root))
            {
                root = CellFinder.RandomClosewalkCellNear(map.Center, map, 10);
            }
            // Wreckage of the downed command unit.
            for (int i = 0; i < 8; i++)
            {
                if (CellFinder.TryFindRandomCellNear(root, map, 5, c => c.Standable(map) && c.GetFirstItem(map) == null, out IntVec3 slag))
                {
                    GenSpawn.Spawn(ThingDefOf.ChunkSlagSteel, slag, map);
                }
            }
            return root;
        }

        public override void Generate(Map map, GenStepParams parms)
        {
            Faction faction = parms.sitePart?.site?.Faction ?? Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);
            if (faction == null)
            {
                return;
            }
            float points = parms.sitePart?.parms?.threatPoints ?? 300f;
            points = UnityEngine.Mathf.Max(points, faction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, null));
            IntVec3 root = PlaceWreckage(map);

            List<Pawn> pawns = PawnGroupMakerUtility.GeneratePawns(new PawnGroupMakerParms
            {
                groupKind = PawnGroupKindDefOf.Combat,
                tile = map.Tile,
                faction = faction,
                points = points,
            }, true).ToList();
            foreach (Pawn p in pawns)
            {
                GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(root, map, 8), map);
            }
            if (pawns.Count > 0)
            {
                LordMaker.MakeNewLord(faction, new LordJob_DefendPoint(root, 10f, 16f, false, false), map, pawns);
            }
        }
    }
}
