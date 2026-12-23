using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using ROCALogistic;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace ROCA_AutoTest
{
    /// <summary>
    /// Only acts when the game is started with -rocaautotest (run_autotest.ps1 does that, with -quicktest and
    /// an isolated -savedatafolder). Captures log errors from mod loading on, and replaces the quick test's
    /// Crashlanded game with the ROCA scenario.
    /// </summary>
    public class AutoTestMod : Mod
    {
        public AutoTestMod(ModContentPack content) : base(content)
        {
            if (!AutoTest.Active)
            {
                return;
            }
            AutoTest.Init();
            Harmony harmony = new Harmony("AOBA.ROCA.Armory.AutoTest");
            harmony.Patch(AccessTools.Method(typeof(Log), nameof(Log.Error), new[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(AutoTest), nameof(AutoTest.LogErrorPrefix)));
            harmony.Patch(AccessTools.Method(typeof(Log), nameof(Log.Warning), new[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(AutoTest), nameof(AutoTest.LogWarningPrefix)));
            harmony.Patch(AccessTools.Method(typeof(Root_Play), nameof(Root_Play.SetupForQuickTestPlay)),
                prefix: new HarmonyMethod(typeof(AutoTest), nameof(AutoTest.SetupPrefix)));
        }
    }

    /// <summary>Drives the test once a frame while a game is being played (Game.FillComponents adds it to every game).</summary>
    public class AutoTestGameComponent : GameComponent
    {
        public AutoTestGameComponent(Game game)
        {
        }

        public override void GameComponentUpdate()
        {
            if (AutoTest.Active)
            {
                AutoTest.Update();
            }
        }
    }

    /// <summary>Every rank's insignia side by side, drawn with the mod's own ROCAInsignia.Draw.</summary>
    public class Window_InsigniaGallery : Window
    {
        public override Vector2 InitialSize => new Vector2(1000f, 720f);

        public Window_InsigniaGallery()
        {
            doCloseX = true;
            forcePause = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            List<ROCA_RankDef> ranks = ROCARankUtil.RanksAscending;
            const int Columns = 6;
            float cellW = inRect.width / Columns;
            const float CellH = 120f;
            for (int i = 0; i < ranks.Count; i++)
            {
                Rect cell = new Rect(inRect.x + (i % Columns) * cellW, inRect.y + (i / Columns) * CellH, cellW, CellH).ContractedBy(4f);
                Widgets.DrawMenuSection(cell);
                ROCAInsignia.Draw(new Rect(cell.x + (cell.width - 110f) / 2f, cell.y + 4f, 110f, 74f), ranks[i]);
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(cell.x, cell.yMax - 34f, cell.width, 30f), ranks[i].LabelCap);
                Text.Anchor = TextAnchor.UpperLeft;
            }
        }
    }

    public static class AutoTest
    {
        private const string ScenarioDefName = "ROCA_Scenario";
        private const int DefaultTimeoutMinutes = 20;
        /// <summary>Frames to let a freshly opened window lay itself out and draw before it is captured.</summary>
        private const int SettleFrames = 30;

        public static bool Active => GenCommandLine.CommandLineArgPassed("rocaautotest");

        private static readonly Stopwatch clock = new Stopwatch();
        private static readonly object reportLock = new object();
        private static readonly StringBuilder body = new StringBuilder();
        private static readonly List<string> errors = new List<string>();
        private static readonly List<string> warnings = new List<string>();
        private static readonly List<string> shots = new List<string>();
        private static Timer watchdog;
        private static string reportPath;
        private static string seed;
        private static string phase = "loading mods";
        private static int passed;
        private static int failed;
        private static int waitFrames;
        private static int frame;
        private static int quitFrame = -1;
        private static bool finished;
        private static IEnumerator<int> script;

        private static readonly FieldInfo DmcTabField = AccessTools.Field(typeof(Dialog_DMC), "tab");

        public static void Init()
        {
            clock.Start();
            reportPath = GenCommandLine.TryGetCommandLineArg("rocareport", out string path) && !path.NullOrEmpty()
                ? path
                : Path.Combine(GenFilePaths.SaveDataFolderPath, "ROCA_AutoTest_Report.txt");
            seed = GenCommandLine.TryGetCommandLineArg("rocaseed", out string s) && !s.NullOrEmpty() ? s : "rocaautotest";
            int minutes = GenCommandLine.TryGetCommandLineArg("rocatimeout", out string m) && int.TryParse(m, out int parsed) ? parsed : DefaultTimeoutMinutes;
            // Last resort when the game never reaches a playable map.
            watchdog = new Timer(_ =>
            {
                Info("Timed out after " + minutes + " minutes in phase \"" + phase + "\".");
                failed++;
                WriteReport();
                Environment.Exit(2);
            }, null, TimeSpan.FromMinutes(minutes), Timeout.InfiniteTimeSpan);
            WriteReport();
        }

        // ---------------------------------------------------------------- log capture

        public static void LogErrorPrefix(string text)
        {
            lock (reportLock)
            {
                errors.Add("[" + phase + "] " + text);
            }
        }

        public static void LogWarningPrefix(string text)
        {
            lock (reportLock)
            {
                warnings.Add("[" + phase + "] " + text);
            }
        }

        // ---------------------------------------------------------------- game setup

        /// <summary>Root_Play.SetupForQuickTestPlay with the ROCA scenario, a fixed seed, and the start dialog on.</summary>
        public static bool SetupPrefix()
        {
            ScenarioDef scenarioDef = DefDatabase<ScenarioDef>.GetNamedSilentFail(ScenarioDefName);
            if (scenarioDef == null)
            {
                Check(false, "Scenario " + ScenarioDefName + " is loaded");
                Finish();
                return true;
            }
            try
            {
                phase = "world generation";
                Current.ProgramState = ProgramState.Entry;
                Game.ClearCaches();
                Current.Game = new Game();
                Current.Game.InitData = new GameInitData();
                Current.Game.Scenario = scenarioDef.scenario.CopyForEditing();
                Find.Scenario.PreConfigure();
                Current.Game.storyteller = new Storyteller(StorytellerDefOf.Cassandra, DifficultyDefOf.Rough);
                Current.Game.World = WorldGenerator.GenerateWorld(0.3f, seed, OverallRainfall.Normal, OverallTemperature.Normal, OverallPopulation.Normal, LandmarkDensity.Normal);
                Find.GameInitData.ChooseRandomStartingTile();
                Find.GameInitData.mapSize = 150;
                // As if started from the main menu: shows the start dialog.
                Find.GameInitData.startedFromEntry = true;
                phase = "starting pawns";
                Find.Scenario.PostIdeoChosen();
                phase = "map generation";
            }
            catch (Exception ex)
            {
                Check(false, "Game setup in phase \"" + phase + "\"", ex.ToString());
                WriteReport();
                throw;
            }
            return false;
        }

        // ---------------------------------------------------------------- driver

        public static void Update()
        {
            frame++;
            if (quitFrame >= 0)
            {
                if (frame - quitFrame > 240)
                {
                    Environment.Exit(failed == 0 ? 0 : 1);
                }
                return;
            }
            if (finished || Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null || LongEventHandler.AnyEventNowOrWaiting)
            {
                return;
            }
            if (waitFrames > 0)
            {
                waitFrames--;
                return;
            }
            Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
            script ??= Script();
            try
            {
                if (script.MoveNext())
                {
                    waitFrames = script.Current;
                }
                else
                {
                    Finish();
                }
                WriteReport();
            }
            catch (Exception ex)
            {
                Check(false, "Phase \"" + phase + "\" ran without an exception", ex.ToString());
                Finish();
            }
        }

        /// <summary>The whole test. Each yield waits that many frames, so windows get drawn before they are captured.</summary>
        private static IEnumerator<int> Script()
        {
            // ------------------------------------------------ arrival
            Section("Arrival");
            Map map = Find.CurrentMap;
            yield return SettleFrames;
            bool startDialog = Find.WindowStack.Windows.Any(w => w is Dialog_NodeTree);
            Check(startDialog, "The scenario's start dialog is shown");
            if (startDialog)
            {
                foreach (int w in Shot("01_StartDialog", 6.0)) { yield return w; }
            }
            CloseAll<Dialog_NodeTree>();

            int start = Find.TickManager.TicksGame;
            while (map.mapPawns.FreeColonistsSpawnedCount == 0 && Find.TickManager.TicksGame - start < 2500)
            {
                Find.TickManager.DoSingleTick();
            }
            TickFor(300);
            CloseAll<Dialog_NodeTree>();
            List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned.Where(p => p.RaceProps.Humanlike).ToList();
            Info("Colonists: " + string.Join(", ", colonists.Select(p => p.LabelShort + " (" + ROCARankUtil.GetRank(p)?.defName + ")")));
            Check(colonists.Count >= 2, "At least two colonists on the map", colonists.Count.ToString());
            Check(colonists.All(ROCARankUtil.IsSoldier), "Every starting colonist holds a rank (ScenPart_DMCContacted)");
            WorldComponent_DMC dmc = WorldComponent_DMC.Get;
            Check(dmc != null && dmc.Active, "In contact with the Defense Mobilization Command from the start");
            Check(dmc?.Faction != null, "The DMC faction exists", dmc?.Faction?.Name);
            if (colonists.Count == 0 || dmc?.Faction == null)
            {
                yield break;
            }

            // ------------------------------------------------ set up an officer and an NCO
            Section("Officer and NCO setup");
            Pawn officer = colonists[0];
            Pawn nco = colonists.Count > 1 ? colonists[1] : null;
            ROCA_RankDef lieutenant = DefDatabase<ROCA_RankDef>.GetNamedSilentFail("ROCA_Rank_Lieutenant");
            ROCA_RankDef sergeant = DefDatabase<ROCA_RankDef>.GetNamedSilentFail("ROCA_Rank_Sergeant");
            ROCA_BranchDef infantry = DefDatabase<ROCA_BranchDef>.GetNamedSilentFail("ROCA_Branch_Infantry");
            ROCARankUtil.SetRank(officer, lieutenant, infantry);
            Check(ROCARankUtil.GetRank(officer) == lieutenant && ROCARankUtil.GetBranch(officer) == infantry, officer.LabelShort + " is an infantry lieutenant");
            if (nco != null)
            {
                ROCARankUtil.SetRank(nco, sergeant, null);
                Check(ROCARankUtil.GetRank(nco) == sergeant, nco.LabelShort + " is a sergeant");
            }
            // Both sit on the Belt layer, so one each: the pouch on the officer, the radio on the NCO.
            Pawn radioman = nco ?? officer;
            foreach ((Pawn wearer, string defName) in new[] { (officer, "ROCA_Apparel_MaskPouch"), (radioman, "ROCA_Apparel_RadioBackpack") })
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                if (def == null)
                {
                    Check(false, defName + " exists");
                    continue;
                }
                if (!wearer.apparel.WornApparel.Any(a => a.def == def))
                {
                    Apparel apparel = (Apparel)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
                    wearer.apparel.Wear(apparel, dropReplacedApparel: true);
                }
                Check(wearer.apparel.WornApparel.Any(a => a.def == def), wearer.LabelShort + " wears " + defName);
            }
            officer.jobs.StopAll();
            Find.CameraDriver.JumpToCurrentMapLoc(officer.Position);
            Find.CameraDriver.SetRootPosAndSize(officer.DrawPos, 12f);

            if (Wanted("core"))
            {
                foreach (int w in CoreSections(map, officer, nco, radioman, colonists, dmc)) { yield return w; }
            }
            if (Wanted("core") || Wanted("training"))
            {
                foreach (int w in TrainingSection(map, colonists.Last(), dmc)) { yield return w; }
            }
            if (Wanted("storage"))
            {
                foreach (int w in LongStorageFlow(map, officer)) { yield return w; }
                foreach (int w in GarrisonLongStorageFlow(map)) { yield return w; }
            }
            if (Wanted("outpost"))
            {
                foreach (int w in OutpostConditions(map, officer)) { yield return w; }
            }
            if (Wanted("rewards"))
            {
                foreach (int w in RewardChoices(map, officer)) { yield return w; }
            }
            if (Wanted("casualties"))
            {
                foreach (int w in CasualtiesSection(map, dmc)) { yield return w; }
            }
            if (Wanted("synthroid"))
            {
                foreach (int w in PLANSynthroids(map, officer)) { yield return w; }
            }
            if (Wanted("mechs"))
            {
                foreach (int w in NORIMCOMechs(map, officer)) { yield return w; }
            }
            if (Wanted("pawnkinds"))
            {
                GenerateAllPawnKinds();
            }
            if (Wanted("uniform"))
            {
                foreach (int w in UniformPaint(map)) { yield return w; }
            }
            if (Wanted("pouch"))
            {
                foreach (int w in MaskPouchPaintSection(map)) { yield return w; }
            }
            if (Wanted("mask"))
            {
                foreach (int w in GasMaskSection(map, "ROCA_Apparel_MaskPouch", "ROCA_Hediff_MaskDeployed", "/GasMask", "21")) { yield return w; }
                if (DefDatabase<ThingDef>.GetNamedSilentFail("ROCA_Apparel_CBRNMask") != null)
                {
                    // Defined only with Combat Extended.
                    foreach (int w in GasMaskSection(map, "ROCA_Apparel_CBRNMask", "ROCA_Hediff_CBRNMaskDeployed", "/GasMaskAdvance", "23")) { yield return w; }
                }
            }
            if (Wanted("mask"))
            {
                foreach (int w in AutoMaskSection(map)) { yield return w; }
            }
            if (Wanted("nvg"))
            {
                foreach (int w in NightVisionSection(map)) { yield return w; }
            }
            if (Wanted("ce") && ModsConfig.IsActive("CETeam.CombatExtended"))
            {
                CombatExtendedAudit();
                CombatExtendedLive(map);
            }
            if (Wanted("locker"))
            {
                foreach (int w in LockerSection(map)) { yield return w; }
            }
            if (Wanted("translations"))
            {
                WriteTranslationErrors();
            }
        }

        // ---------------------------------------------------------------- M3 wounded soldiers

        /// <summary>The wounded join as unarmed, ranked lodgers outside the colony's establishment, and leave with the medevac.</summary>
        private static IEnumerable<int> CasualtiesSection(Map map, WorldComponent_DMC dmc)
        {
            Section("M3 casualties");
            QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamed("ROCA_DMC_M3_Casualties");
            foreach (bool success in new[] { true, false })
            {
                string run = success ? "Evacuated: " : "Failed: ";
                int soldiers = ROCARankUtil.ColonySoldierCount();
                int errorsBefore = errors.Count;
                Quest quest = WorldComponent_DMCMissions.Get.IssueEvent(def, 5f);
                Check(quest != null, run + "the order is issued");
                if (quest == null)
                {
                    yield break;
                }
                ChooseReward(quest, 0);
                quest.Accept(null);
                QuestPart_DMCCasualties part = quest.PartsListForReading.OfType<QuestPart_DMCCasualties>().Single();
                List<Pawn> pawns = part.affectedPawns.ToList();
                Check(pawns.Count == part.count, run + "all the wounded joined", pawns.Count + "/" + part.count);
                int landing = Find.TickManager.TicksGame;
                while (pawns.Any(p => !p.Spawned) && Find.TickManager.TicksGame - landing < 1500)
                {
                    Find.TickManager.DoSingleTick();
                    if (Find.TickManager.TicksGame % 50 == 0) { yield return 1; }
                }
                Check(pawns.All(p => p.Spawned && p.IsFreeColonist && p.IsQuestLodger() && p.GetExtraHomeFaction() == dmc.Faction),
                    run + "they land as colonists with the DMC as home faction");
                Check(pawns.All(p => p.equipment.Primary == null && !p.inventory.innerContainer.Any(t => t.def.IsWeapon)), run + "they carry no weapon");
                Check(pawns.All(p => p.apparel.WornApparel.All(p.apparel.IsLocked)), run + "their uniforms are locked");
                Check(pawns.All(ROCARankUtil.IsSoldier), run + "they hold a rank", string.Join(", ", pawns.Select(p => ROCARankUtil.GetRank(p)?.defName)));
                Check(ROCARankUtil.ColonySoldierCount() == soldiers && !ROCARankUtil.SoldiersOn(map).Any(pawns.Contains), run + "they do not count as the colony's soldiers");
                foreach (Pawn p in pawns)
                {
                    HealthUtility.HealNonPermanentInjuriesAndRestoreLegs(p);
                }
                Check(pawns.All(p => !p.Downed && p.IsColonistPlayerControlled), run + "once healed they take orders");
                if (success)
                {
                    Select(pawns[0]);
                    foreach (int w in Shot("19_Casualties_Lodger")) { yield return w; }
                    ThingWithComps gun = (ThingWithComps)ThingMaker.MakeThing(ThingDef.Named("Gun_Revolver"));
                    pawns[0].equipment.AddEquipment(gun);
                    part.stayTicks = 0;
                    int start = Find.TickManager.TicksGame;
                    while (!quest.Historical && Find.TickManager.TicksGame - start < 600) { Find.TickManager.DoSingleTick(); }
                    Check(quest.State == QuestState.EndedSuccess, run + "the order succeeds", quest.State.ToString());
                    Check(pawns.All(p => !p.Spawned && p.Faction == dmc.Faction), run + "everyone is back with the DMC");
                    Check(gun.Spawned, run + "the colony's weapon stays behind");
                }
                else
                {
                    // An order from before the wounded joined: armed, unranked guests of the DMC.
                    part.affectedPawns.Clear();
                    foreach (Pawn p in pawns)
                    {
                        ROCARankUtil.Discharge(p);
                        p.SetFaction(dmc.Faction);
                        p.guest.SetGuestStatus(Faction.OfPlayer);
                        p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(ThingDef.Named("Gun_Revolver")));
                    }
                    Traverse.Create(part).Field("joined").SetValue(false);
                    int upgrade = Find.TickManager.TicksGame;
                    while (Find.TickManager.TicksGame - upgrade < 260) { Find.TickManager.DoSingleTick(); }
                    Check(quest.State == QuestState.Ongoing && pawns.All(p => p.IsFreeColonist && p.IsQuestLodger()
                            && p.equipment.Primary == null && ROCARankUtil.IsSoldier(p)),
                        "Old save: armed guests become unarmed, ranked lodgers", quest.State.ToString());
                    int record = WorldComponent_DMCMissions.Get.Records.First(r => r.questId == quest.id).soldierDeaths;
                    pawns[0].Kill(null);
                    Check(WorldComponent_DMCMissions.Get.Records.First(r => r.questId == quest.id).soldierDeaths == record, run + "a dead lodger is not a colony casualty");
                    quest.End(QuestEndOutcome.Fail, false);
                    Check(pawns.Skip(1).All(p => p.Faction == dmc.Faction && !p.IsColonist), run + "the survivors return to the DMC and leave");
                }
                Check(errors.Count == errorsBefore, run + "no errors", string.Join(" | ", errors.Skip(errorsBefore)));
                yield return 5;
            }
        }

        // ---------------------------------------------------------------- footlocker

        /// <summary>The footlocker in all four rotations (left to right N/E/S/W) holding a uniform and cap, a vanilla outfit stand with the same, and beds it links to.</summary>
        private static IEnumerable<int> LockerSection(Map map)
        {
            Section("Footlocker");
            ThingDef locker = DefDatabase<ThingDef>.GetNamed("ROCA_Footlocker");
            Check(!locker.MadeFromStuff && locker.CostList.Count == 1 && locker.CostList[0].thingDef == ThingDefOf.Steel, "Locker: costs steel only");
            Check(!locker.building.paintable && locker.graphicData.color == Color.white, "Locker: cannot be painted or tinted");
            Check(locker.graphic != null && locker.graphic != BaseContent.BadGraphic, "Locker: the texture loads");
            Check(locker.drawerType == DrawerType.MapMeshOnly, "Locker: never draws the mannequin or clothes");
            Check(AccessTools.Field(typeof(Building_OutfitStand), "swapOutfitIcon").GetValue(null) != null, "Locker: the swap-outfit icon is loaded");
            List<ThingDef> allowed = locker.building.defaultStorageSettings.filter.AllowedThingDefs.ToList();
            Info("Locker allows by default: " + string.Join(", ", allowed.Select(d => d.defName)));
            Check(allowed.Count >= 8 && allowed.All(d => d.IsApparel && d.defName.StartsWith("ROCA_")), "Locker: allows only ROCA uniforms and caps by default", allowed.Count.ToString());
            Check(allowed.All(locker.building.fixedStorageSettings.filter.Allows), "Locker: every default is storable");

            CellRect Area(IntVec3 c) => CellRect.CenteredOn(c, 15, 11);
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 50, c => Area(c).Cells.All(x => x.InBounds(map) && !x.Fogged(map) && x.SupportsStructureType(map, TerrainAffordanceDefOf.Light) && x.GetFirstPawn(map) == null), out IntVec3 center))
            {
                Check(false, "Locker: found room");
                yield break;
            }
            foreach (IntVec3 c in Area(center).Cells)
            {
                foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && t is not Pawn).ToList()) { t.Destroy(); }
                map.roofGrid.SetRoof(c, null);
            }
            Building Place(ThingDef def, IntVec3 cell, Rot4 rot)
            {
                Building b = (Building)GenSpawn.Spawn(ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def)), cell, map, rot);
                b.SetFaction(Faction.OfPlayer);
                return b;
            }
            List<Building> beds = new[] { "Bed", "ROCA_BunkBed_Aluminium" }.Select((n, i) => Place(DefDatabase<ThingDef>.GetNamed(n), center + new IntVec3(-3 + i * 4, 0, -3), Rot4.South)).ToList();
            List<float> comfort = beds.Select(b => b.GetStatValue(StatDefOf.Comfort)).ToList();
            Building first = null;
            for (int i = 0; i < 5; i++)
            {
                Building b = Place(i < 4 ? locker : DefDatabase<ThingDef>.GetNamed("Building_OutfitStand"), center + new IntVec3(-5 + i * 2, 0, 1), i < 4 ? new Rot4(i) : Rot4.South);
                first ??= b;
                foreach (string name in new[] { "ROCA_Apparel_FieldUniform", "ROCA_Apparel_GarrisonCap" })
                {
                    ThingDef def = DefDatabase<ThingDef>.GetNamed(name);
                    Apparel apparel = (Apparel)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
                    Check(((IHaulDestination)b).Accepts(apparel) && ((Building_OutfitStand)b).AddApparel(apparel), b.def.defName + " " + b.Rotation.ToStringHuman() + " takes " + name);
                }
            }
            for (int i = 0; i < beds.Count; i++)
            {
                int links = beds[i].GetComp<CompAffectedByFacilities>().LinkedFacilitiesListForReading.Count(t => t.def == locker);
                float gain = beds[i].GetStatValue(StatDefOf.Comfort) - comfort[i];
                Check(links == 1 && gain > 0.04f, beds[i].def.defName + " links to one locker and gains comfort", links + " linked, +" + gain.ToString("0.###"));
            }
            Select(first);
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 11f);
            foreach (int w in Shot("18_Footlocker")) { yield return w; }

            // Shadow and scratches, close up, on the same lockers.
            Check(locker.graphicData.shadowData != null && locker.graphicData.damageData != null, "Locker: has shadow and damage data");
            Find.Selector.ClearSelection();
            foreach (Building b in Area(center).Cells.Select(c => c.GetEdifice(map)).Where(b => b?.def == locker).Distinct().ToList())
            {
                b.HitPoints = b.MaxHitPoints / 10;
                map.mapDrawer.MapMeshDirty(b.Position, MapMeshFlagDefOf.BuildingsDamage);
            }
            // Mid-afternoon: strong sun from the side, so the shadows show.
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + 15f - GenLocalDate.HourFloat(map)) % 24f * GenDate.TicksPerHour));
            foreach (int w in Shot("18c_Footlocker_Damaged")) { yield return w; }

            Find.Selector.ClearSelection();
            Find.DesignatorManager.Select(new Designator_Build(locker));
            Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Architect);
            MainTabWindow_Architect architect = (MainTabWindow_Architect)MainButtonDefOf.Architect.TabWindow;
            architect.selectedDesPanel = Field<List<ArchitectCategoryTab>>(architect, "desPanelsCached")?.FirstOrDefault(d => d.def == locker.designationCategory);
            foreach (int w in Shot("18b_Footlocker_BuildMenu")) { yield return w; }
            Find.DesignatorManager.Deselect();
            Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
        }

        // ---------------------------------------------------------------- every ROCA pawn kind

        private static float TileTemperature(PlanetTile tile) => GenTemperature.AverageTemperatureAtTileForTwelfth(tile, GenLocalDate.Twelfth(tile));

        /// <summary>The land tile whose average temperature is closest to this, for this part of the year.</summary>
        private static PlanetTile TileNear(float celsius) =>
            Find.WorldGrid.Surface.Tiles.Where(t => !t.WaterCovered).Select(t => t.tile).MinBy(t => Mathf.Abs(TileTemperature(t) - celsius));

        /// <summary>Generates (without spawning) every ROCA pawn kind once, with its default faction, and checks that required apparel is worn.</summary>
        private static void GenerateAllPawnKinds()
        {
            Section("Pawn kinds");
            // On a cold tile vanilla swaps required apparel for warm clothes, so the random home tile must not decide the result.
            PlanetTile mild = TileNear(18f);
            PlanetTile cold = TileNear(-30f);
            foreach (PlanetTile tile in new[] { mild, cold })
            {
                int lacking = 0;
                List<PawnKindDef> dressed = DefDatabase<PawnKindDef>.AllDefs.Where(k => k.defName.StartsWith("ROCA_") && !k.apparelRequired.NullOrEmpty()).ToList();
                string example = null;
                foreach (PawnKindDef kind in dressed)
                {
                    Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, Find.FactionManager.FirstFactionOfDef(kind.defaultFactionDef), PawnGenerationContext.NonPlayer, tile));
                    if (kind.apparelRequired.Any(d => !p.apparel.WornApparel.Any(a => a.def == d)))
                    {
                        lacking++;
                        example ??= kind.defName + " wears " + string.Join(", ", p.apparel.WornApparel.Select(a => a.def.defName));
                    }
                    p.Destroy();
                }
                Info(TileTemperature(tile).ToString("0") + "C tile: " + lacking + " of " + dressed.Count + " kinds lack required apparel. " + example);
            }
            foreach (PawnKindDef kind in DefDatabase<PawnKindDef>.AllDefs.Where(k => k.defName.StartsWith("ROCA_")).OrderBy(k => k.defName))
            {
                Faction faction = kind.defaultFactionDef == null ? null : Find.FactionManager.FirstFactionOfDef(kind.defaultFactionDef);
                int errorsBefore = errors.Count;
                Pawn pawn = null;
                try
                {
                    pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer, mild));
                }
                catch (Exception ex)
                {
                    Check(false, kind.defName + ": generates", ex.Message);
                    continue;
                }
                List<ThingDef> missing = (kind.apparelRequired ?? new List<ThingDef>())
                    .Where(d => pawn.apparel != null && !pawn.apparel.WornApparel.Any(a => a.def == d)).ToList();
                Check(missing.Count == 0 && errors.Count == errorsBefore, kind.defName + ": generates with its required apparel",
                    (missing.Count > 0 ? "missing " + string.Join(", ", missing.Select(d => d.defName)) + "; " : "")
                    + (errors.Count > errorsBefore ? string.Join(" | ", errors.Skip(errorsBefore)) + "; " : "")
                    + "weapon " + (pawn.equipment?.Primary?.def.defName ?? "none")
                    + (missing.Count > 0 ? "; worn " + string.Join(", ", pawn.apparel.WornApparel.Select(x => x.def.defName)) + "; outdoors " + Find.CurrentMap.mapTemperature.OutdoorTemp.ToString("0") + "C" : ""));
                pawn.Destroy();
            }
        }

        // ---------------------------------------------------------------- BDU paint

        /// <summary>The mask pouch's own art and paint: every body type (columns) and rotation (rows) over BDU and vest, then its ground icons.</summary>
        private static IEnumerable<int> MaskPouchPaintSection(Map map)
        {
            Section("Mask pouch paint");
            ThingDef pouch = DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_MaskPouch");
            ThingDef[] outfit = { DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_BDU"), DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_TacVest"), pouch };
            Check(pouch.HasComp(typeof(Fortified.CompPaintable)), "Pouch: it is paintable");
            Check(DefDatabase<PawnKindDef>.AllDefs.Select(k => k.GetModExtension<ROCALogistic.ModExtension_UniformPaint>()).Where(e => e != null).All(e => e.apparel.Contains(pouch)), "Pouch: every painted pawn kind paints it");
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 50, c => CellRect.CenteredOn(c, 13, 9).Cells.All(x => x.InBounds(map) && !x.Fogged(map) && x.Standable(map)), out IntVec3 center)
                && !CellFinder.TryFindRandomCellNear(map.Center, map, 100, c => CellRect.CenteredOn(c, 13, 9).Cells.All(x => x.InBounds(map) && !x.Fogged(map)), out center))
            {
                Check(false, "Pouch: found room");
                yield break;
            }
            foreach (IntVec3 c in CellRect.CenteredOn(center, 13, 9).Cells)
            {
                foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && t is not Pawn).ToList()) { t.Destroy(); }
            }
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + 12f - GenLocalDate.HourFloat(map)) % 24f * GenDate.TicksPerHour));
            Fortified.FFF_FactionPaintDef camo = DefDatabase<Fortified.FFF_FactionPaintDef>.GetNamed("ROCA_Paint_Camo");
            Fortified.FFF_FactionPaintDef black = DefDatabase<Fortified.FFF_FactionPaintDef>.GetNamed("ROCA_Paint_Black");
            Apparel Make(ThingDef def, Fortified.FFF_FactionPaintDef paint)
            {
                Apparel made = (Apparel)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
                if (paint != null)
                {
                    Fortified.CompPaintable c = made.GetComp<Fortified.CompPaintable>();
                    c.color1 = paint.color1.ToColor;
                    c.color2 = paint.color2.ToColor;
                    c.color3 = paint.color3.ToColor;
                    c.camoDef = paint.camoDef;
                    c.Notify_ColorChanged();
                }
                return made;
            }
            List<Thing> placed = new List<Thing>();
            List<(Pawn pawn, Rot4 rot)> pawns = new List<(Pawn, Rot4)>();
            BodyTypeDef[] bodies = { BodyTypeDefOf.Male, BodyTypeDefOf.Female, BodyTypeDefOf.Thin, BodyTypeDefOf.Hulk, BodyTypeDefOf.Fat };
            Rot4[] rotations = { Rot4.South, Rot4.East, Rot4.North, Rot4.West };
            for (int row = 0; row < 4; row++)
            {
                for (int col = 0; col < bodies.Length; col++)
                {
                    Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer, fixedGender: Gender.Male));
                    p.apparel.DestroyAll();
                    p.story.bodyType = bodies[col];
                    // The vest is painted black, so the camouflaged pouch stands out against it.
                    foreach (ThingDef def in outfit) { p.apparel.Wear(Make(def, def == pouch ? camo : black), dropReplacedApparel: false); }
                    GenSpawn.Spawn(p, center + new IntVec3(-6 + col * 2, 0, 3 - row * 2), map);
                    p.playerSettings.hostilityResponse = HostilityResponseMode.Ignore;
                    p.Drawer.renderer.SetAllGraphicsDirty();
                    placed.Add(p);
                    pawns.Add((p, rotations[row]));
                }
            }
            Fortified.FFF_FactionPaintDef[] looks = { camo, black, null };
            for (int row = 0; row < looks.Length; row++)
            {
                Apparel item = Make(pouch, looks[row]);
                placed.Add(GenSpawn.Spawn(item, center + new IntVec3(4, 0, 3 - row * 2), map));
                Material mat = item.Graphic.MatSingleFor(item);
                Check(mat.HasProperty(ShaderPropertyIDs.MaskTex) && mat.GetTexture(ShaderPropertyIDs.MaskTex) is { } mask && mask.name.EndsWith("_m"), "Pouch: the ground icon has its mask (" + (looks[row]?.defName ?? "unpainted") + ")", mat.shader.name);
            }
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 7f);
            // Vanilla turns drafted pawns south on every rotation update, so these stay undrafted and hold their posture.
            foreach ((Pawn p, Rot4 rot) in pawns)
            {
                p.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture), JobCondition.InterruptForced);
                p.Rotation = rot;
            }
            foreach (int w in Shot("22_MaskPouch_Paint")) { yield return w; }
            // Without the vest and with an unpainted BDU, the belt line the strap should follow is visible.
            foreach ((Pawn p, Rot4 _) in pawns)
            {
                p.apparel.WornApparel.First(a => a.def == outfit[1]).Destroy();
                p.apparel.WornApparel.First(a => a.def == outfit[0]).GetComp<Fortified.CompPaintable>().color1 = new Color(0.8f, 0.8f, 0.8f);
                p.Drawer.renderer.SetAllGraphicsDirty();
            }
            foreach (int w in Shot("22b_MaskPouch_BeltLine")) { yield return w; }
            Check(pawns.All(x => x.pawn.Rotation == x.rot), "Pouch: the screenshot shows all four rotations");
            foreach (Thing t in placed) { t.Destroy(); }
        }

        /// <summary>A mask deployed from its pouch is drawn over the face, beard and hair but under a helmet: four rotations, with and without one.</summary>
        private static IEnumerable<int> GasMaskSection(Map map, string pouchName, string hediffName, string texture, string shotPrefix)
        {
            Section("Gas mask " + pouchName);
            HediffDef deployed = DefDatabase<HediffDef>.GetNamed(hediffName);
            ThingDef pouch = DefDatabase<ThingDef>.GetNamed(pouchName);
            ThingDef helmet = DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_Helmet");
            BeardDef beard = DefDatabase<BeardDef>.AllDefs.Where(b => !b.noGraphic).OrderBy(b => b.defName).First();
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 50, c => CellRect.CenteredOn(c, 7, 5).Cells.All(x => x.InBounds(map) && !x.Fogged(map) && x.Standable(map)), out IntVec3 center))
            {
                Check(false, "Gas mask: found room");
                yield break;
            }
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + 11f - GenLocalDate.HourFloat(map)) % 24f * GenDate.TicksPerHour));
            List<Pawn> placed = new List<Pawn>();
            Rot4[] rotations = { Rot4.South, Rot4.East, Rot4.North, Rot4.West };
            for (int i = 0; i < 8; i++)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer, fixedGender: Gender.Male));
                p.apparel.DestroyAll();
                p.style.beardDef = beard;
                if (i < 4) { p.apparel.Wear((Apparel)ThingMaker.MakeThing(helmet, GenStuff.DefaultStuffFor(helmet))); }
                p.apparel.Wear((Apparel)ThingMaker.MakeThing(pouch, GenStuff.DefaultStuffFor(pouch)), dropReplacedApparel: false);
                GenSpawn.Spawn(p, center + new IntVec3(-3 + (i % 4) * 2, 0, i < 4 ? 1 : -1), map, rotations[i % 4]);
                p.playerSettings.hostilityResponse = HostilityResponseMode.Ignore;
                p.drafter.Drafted = true;
                p.Drawer.renderer.SetAllGraphicsDirty();
                placed.Add(p);
            }
            Find.Selector.ClearSelection();
            void Face()
            {
                for (int i = 0; i < placed.Count; i++) { placed[i].Rotation = rotations[i % 4]; }
            }
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 7f);
            Face();
            foreach (int w in Shot(shotPrefix + "a_GasMask_Stowed")) { yield return w; }
            foreach (Pawn p in placed) { FindCommand<Command_Toggle>(p, "ROCA_MaskPouch_Deploy")?.toggleAction(); }
            TickFor(700);
            Check(placed.All(p => p.health.hediffSet.HasHediff(deployed)), "Gas mask: deploying adds the hediff");
            Face();
            foreach (int w in Shot(shotPrefix + "b_GasMask_Deployed")) { yield return w; }

            // The render tree is resolved now that the pawns have been drawn.
            IEnumerable<PawnRenderNode> Nodes(PawnRenderNode node) => new[] { node }.Concat((node.children ?? Array.Empty<PawnRenderNode>()).SelectMany(Nodes));
            foreach (Pawn p in placed.Take(4))
            {
                List<PawnRenderNode> nodes = Nodes(p.Drawer.renderer.renderTree.rootNode).ToList();
                PawnDrawParms parms = new PawnDrawParms { pawn = p, facing = p.Rotation };
                float? Layer(Func<PawnRenderNode, bool> match) => nodes.Where(match).Select(n => (float?)n.Worker.LayerFor(n, parms)).FirstOrDefault();
                float? mask = Layer(n => n.hediff?.def == deployed);
                Check(nodes.Any(n => n.hediff?.def == deployed && n.PrimaryGraphic?.path.EndsWith(texture) == true), "Gas mask: drawn with " + texture);
                float? head = Layer(n => n is PawnRenderNode_Head);
                float? beardLayer = Layer(n => n is PawnRenderNode_Beard);
                float? helmetLayer = Layer(n => n.apparel?.def == helmet);
                Check(mask > head && mask > beardLayer && mask < helmetLayer, "Gas mask: drawn between the head and the helmet", "head " + head + ", beard " + beardLayer + ", mask " + mask + ", helmet " + helmetLayer);
            }
            placed[7].apparel.WornApparel.First(a => a.def == pouch).Destroy();
            Check(!placed[7].health.hediffSet.HasHediff(deployed), "Gas mask: destroying the worn pouch removes the hediff");
            foreach (Pawn p in placed) { FindCommand<Command_Toggle>(p, "ROCA_MaskPouch_Stow")?.toggleAction(); }
            Check(placed.All(p => !p.health.hediffSet.HasHediff(deployed)), "Gas mask: stowing removes the hediff");
            foreach (Pawn p in placed) { p.Destroy(); }
        }

        /// <summary>
        /// Lists this mod's loaded defs that still carry vanilla combat data while Combat Extended is active.
        /// CE types are matched by name, so the test mod needs no reference to CE.
        /// </summary>
        private static void CombatExtendedAudit()
        {
            Section("Combat Extended audit");
            ModContentPack mod = DefDatabase<ThingDef>.GetNamed("ROCA_Footlocker").modContentPack;
            List<ThingDef> things = DefDatabase<ThingDef>.AllDefs.Where(d => d.modContentPack == mod && !d.IsCorpse).ToList();
            StatDef bulk = StatDef.Named("Bulk");
            StatDef wornBulk = StatDef.Named("WornBulk");
            bool IsCE(object o)
            {
                for (Type t = o?.GetType(); t != null; t = t.BaseType)
                {
                    if (t.Namespace != null && (t.Namespace.StartsWith("CombatExtended") || t.Namespace.StartsWith("FortifiedCE") || t.Namespace.Contains(".CE"))) { return true; }
                }
                return false;
            }
            bool HasStat(ThingDef d, StatDef s) => d.statBases != null && d.statBases.Any(x => x.stat == s);
            bool HasExtension(Def d, string name) => d.modExtensions != null && d.modExtensions.Any(x => x.GetType().Name == name);
            void Report(string what, IEnumerable<string> bad)
            {
                List<string> list = bad.ToList();
                Check(list.Count == 0, "CE: " + what, list.Count == 0 ? null : list.Count + ": " + string.Join(", ", list));
            }
            List<ThingDef> guns = things.Where(d => d.IsRangedWeapon).ToList();
            Report("ranged weapons use CE verbs", guns.Where(d => d.Verbs.Any(v => v.defaultProjectile != null && !IsCE(v))).Select(d => d.defName));
            Report("ranged weapons feed on CE ammo", guns.Where(d => d.comps == null || !d.comps.Any(IsCE)).Select(d => d.defName));
            Report("weapons have bulk", things.Where(d => d.IsWeapon && !HasStat(d, bulk)).Select(d => d.defName));
            Report("melee tools are CE tools", things.Where(d => d.tools != null && d.tools.Any(t => !IsCE(t))).Select(d => d.defName));
            Report("apparel has bulk", things.Where(d => d.IsApparel && !HasStat(d, bulk)).Select(d => d.defName));
            Report("armor has worn bulk", things.Where(d => d.IsApparel && d.GetStatValueAbstract(StatDefOf.ArmorRating_Sharp) >= 5f && !HasStat(d, wornBulk)).Select(d => d.defName));
            Report("carried items have bulk", things.Where(d => d.category == ThingCategory.Item && d.EverHaulable && !d.IsWeapon && !d.IsApparel && !d.Minifiable && d.projectile == null && !HasStat(d, bulk)).Select(d => d.defName + " " + d.BaseMass + "kg"));
            // Vanilla shells that nothing fires with CE active do not matter.
            IEnumerable<ThingDef> fired = DefDatabase<AbilityDef>.AllDefs.Where(a => a.modContentPack == mod).SelectMany(a => a.comps).OfType<CompProperties_AbilityLaunchProjectile>().Select(c => c.projectileDef)
                .Concat(DefDatabase<ROCA_SupportDef>.AllDefs.Select(s => s.projectileDef)).Concat(guns.SelectMany(g => g.Verbs).Select(v => v.defaultProjectile)).Where(d => d != null).Distinct();
            Report("fired projectiles are CE projectiles or carry CE-scale penetration", fired.Where(d => d.projectile != null && !IsCE(d.projectile) && d.projectile.GetArmorPenetration(null) < 20f).Select(d => d.defName + " ap" + d.projectile.GetArmorPenetration(null)));
            Report("races have a CE body shape", things.Where(d => d.race != null && !HasExtension(d, "RacePropertiesExtensionCE")).Select(d => d.defName));
            Report("race armor is in mm RHA", things.Where(d => d.race != null && d.GetStatValueAbstract(StatDefOf.ArmorRating_Sharp) < 2f).Select(d => d.defName + " " + d.GetStatValueAbstract(StatDefOf.ArmorRating_Sharp)));
            Report("armed pawn kinds carry spare ammo", DefDatabase<PawnKindDef>.AllDefs.Where(k => k.modContentPack == mod && !k.weaponTags.NullOrEmpty() && !HasExtension(k, "LoadoutPropertiesExtension")).Select(k => k.defName + "[" + string.Join("/", k.weaponTags) + "]"));
            foreach (ThingDef d in things.Where(d => d.IsApparel || d.race != null))
            {
                Info("armor " + d.defName + " sharp " + d.GetStatValueAbstract(StatDefOf.ArmorRating_Sharp, d.MadeFromStuff ? GenStuff.DefaultStuffFor(d) : null).ToString("0.##") + " blunt " + d.GetStatValueAbstract(StatDefOf.ArmorRating_Blunt, d.MadeFromStuff ? GenStuff.DefaultStuffFor(d) : null).ToString("0.##")
                    + (d.race != null ? " size " + d.race.baseBodySize + " tools " + string.Join("|", (d.tools ?? new List<Tool>()).Select(t => t.GetType().Name + ":" + t.power)) + " ext " + string.Join("|", (d.modExtensions ?? new List<DefModExtension>()).Select(x => x.GetType().Name)) : ""));
            }
            foreach (string name in new[] { "Mech_CentipedeBlaster", "Mech_CentipedeGunner" })
            {
                ThingDef d = DefDatabase<ThingDef>.GetNamedSilentFail(name);
                if (d != null) { Info("reference " + name + " sharp " + d.GetStatValueAbstract(StatDefOf.ArmorRating_Sharp) + " blunt " + d.GetStatValueAbstract(StatDefOf.ArmorRating_Blunt)); }
            }
        }

        /// <summary>Fires the mech abilities at an armored target and puts a masked and an unmasked NPC in CE smoke.</summary>
        private static void CombatExtendedLive(Map map)
        {
            Section("Combat Extended in play");
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 60, c => CellRect.CenteredOn(c, 25, 5).Cells.All(x => x.InBounds(map) && !x.Fogged(map) && x.Standable(map)), out IntVec3 center))
            {
                Check(false, "CE: found a firing lane");
                return;
            }
            Faction enemy = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("ROCA_PLAN"));
            Pawn Spawn(PawnKindDef kind, Faction faction, IntVec3 cell)
            {
                Pawn p = (Pawn)GenSpawn.Spawn(PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer)), cell, map);
                p.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture), JobCondition.InterruptForced);
                return p;
            }
            foreach ((string shooterKind, string ability, string targetKind) in new[] { ("ROCA_Mech_MGCarrier", "ROCA_Ability_MechATGM", "ROCA_Mech_ArmouredWalker"), ("ROCA_Mech_ArmouredWalker", "ROCA_Ability_MechAPGrenade", "ROCA_Mech_Robot") })
            {
                Pawn shooter = Spawn(DefDatabase<PawnKindDef>.GetNamed(shooterKind), Faction.OfPlayer, center + new IntVec3(-6, 0, 0));
                Pawn target = Spawn(DefDatabase<PawnKindDef>.GetNamed(targetKind), enemy, center + new IntVec3(6, 0, 0));
                target.stances.stunner.StunFor(2000, null, addBattleLog: false);
                float before = target.health.summaryHealth.SummaryHealthPercent;
                Ability a = shooter.abilities?.abilities.FirstOrDefault(x => x.def.defName == ability);
                CompAbilityEffect_LaunchProjectile launch = a?.CompOfType<CompAbilityEffect_LaunchProjectile>();
                Check(launch != null, "CE: " + shooterKind + " can launch " + ability);
                if (launch != null)
                {
                    launch.Apply(target, target);
                    TickFor(120);
                    Check(target.Dead || target.Destroyed || target.health.hediffSet.hediffs.Any(h => h is Hediff_Injury || h is Hediff_MissingPart), "CE: " + ability + " hurts " + targetKind, target.Dead ? "dead" : before.ToString("P0") + " -> " + target.health.summaryHealth.SummaryHealthPercent.ToString("P0"));
                }
                foreach (Pawn p in new[] { shooter, target }) { if (!p.Destroyed) { p.Destroy(); } }
            }

            StatDef smokeStat = StatDef.Named("SmokeSensitivity");
            ThingDef smoke = DefDatabase<ThingDef>.GetNamed("Gas_BlackSmoke");
            Faction npc = Find.FactionManager.AllFactionsVisible.First(f => !f.IsPlayer && f.def.humanlikeFaction && !f.HostileTo(Faction.OfPlayer));
            foreach ((string pouchName, string hediffName) in new[] { ("ROCA_Apparel_MaskPouch", "ROCA_Hediff_MaskDeployed"), ("ROCA_Apparel_CBRNMask", "ROCA_Hediff_CBRNMaskDeployed") })
            {
                ThingDef pouch = DefDatabase<ThingDef>.GetNamed(pouchName);
                Pawn p = Spawn(PawnKindDefOf.Colonist, npc, center);
                p.apparel.DestroyAll();
                p.apparel.Wear((Apparel)ThingMaker.MakeThing(pouch, GenStuff.DefaultStuffFor(pouch)), dropReplacedApparel: false);
                for (int i = 0; i < 12; i++)
                {
                    if (p.Position.GetFirstThing(map, smoke) == null) { GenSpawn.Spawn(smoke, p.Position, map); }
                    TickFor(60);
                }
                Check(p.health.hediffSet.HasHediff(DefDatabase<HediffDef>.GetNamed(hediffName)), "CE: an NPC dons " + pouchName + " in smoke");
                Check(p.GetStatValue(smokeStat) <= 0.01f, "CE: " + hediffName + " blocks smoke", p.GetStatValue(smokeStat).ToString("0.##"));
                p.Destroy();
            }
            foreach (Thing t in map.listerThings.ThingsOfDef(smoke).ToList()) { t.Destroy(); }
        }

        /// <summary>Wearers outside the player's faction mask up near tox gas and stow afterwards; also times the pouch's tick.</summary>
        private static IEnumerable<int> AutoMaskSection(Map map)
        {
            Section("Auto mask");
            HediffDef deployed = DefDatabase<HediffDef>.GetNamed("ROCA_Hediff_MaskDeployed");
            ThingDef pouch = DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_MaskPouch");
            Faction npc = Find.FactionManager.AllFactionsVisible.FirstOrDefault(f => !f.IsPlayer && f.def.humanlikeFaction && !f.HostileTo(Faction.OfPlayer));
            if (npc == null || !CellFinder.TryFindRandomCellNear(map.Center, map, 50, c => CellRect.CenteredOn(c, 7, 5).Cells.All(x => x.InBounds(map) && !x.Fogged(map) && x.Standable(map)), out IntVec3 center))
            {
                Check(false, "Auto mask: found room and a friendly faction");
                yield break;
            }
            map.gasGrid.Debug_ClearAll();
            map.gasGrid.RecalculateEverHadGas();
            List<Pawn> npcs = new List<Pawn>();
            Pawn Place(Faction faction, IntVec3 cell)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, faction, PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true));
                p.apparel.DestroyAll();
                p.apparel.Wear((Apparel)ThingMaker.MakeThing(pouch, GenStuff.DefaultStuffFor(pouch)), dropReplacedApparel: false);
                GenSpawn.Spawn(p, cell, map, Rot4.South);
                p.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture), JobCondition.InterruptForced);
                return p;
            }
            for (int i = 0; i < 4; i++) { npcs.Add(Place(npc, center + new IntVec3(-3 + i * 2, 0, 1))); }
            Pawn colonist = Place(Faction.OfPlayer, center + new IntVec3(0, 0, -1));
            bool Masked(Pawn p) => p.health.hediffSet.HasHediff(deployed);
            Apparel PouchOf(Pawn p) => p.apparel.WornApparel.First(a => a.def == pouch);

            // Average cost of one pouch tick, hash intervals included. Each tick runs 200 pouches, so the loop's
            // own cost is spread thin; it is left in, which makes the result a slight overestimate.
            double NanosecondsPerTick(List<ThingComp> comps)
            {
                const int Ticks = 6000;
                const int PerTick = 200;
                int start = Find.TickManager.TicksGame;
                double best = double.MaxValue;
                for (int run = 0; run < 5; run++)
                {
                    Stopwatch loop = Stopwatch.StartNew();
                    for (int t = 0; t < Ticks; t++)
                    {
                        Find.TickManager.DebugSetTicksGame(start + t);
                        for (int c = 0; c < PerTick; c++) { comps[c % comps.Count].CompTick(); }
                    }
                    best = Math.Min(best, loop.Elapsed.TotalMilliseconds * 1e6 / ((double)Ticks * PerTick));
                }
                Find.TickManager.DebugSetTicksGame(start);
                return best;
            }
            List<ThingComp> npcComps = npcs.Select(p => (ThingComp)PouchOf(p).GetComp<ROCALogistic.CompMaskPouch>()).ToList();
            List<ThingComp> playerComps = new List<ThingComp> { PouchOf(colonist).GetComp<ROCALogistic.CompMaskPouch>() };
            Check(!map.gasGrid.CalculateGasEffects, "Auto mask: the map starts without gas");
            double player = NanosecondsPerTick(playerComps);
            double noGas = NanosecondsPerTick(npcComps);
            IntVec3 far = map.AllCells.Where(c => c.DistanceTo(center) > 60f && c.Standable(map) && !c.Fogged(map)).First();
            map.gasGrid.AddGas(far, GasType.ToxGas, 255, canOverflow: false);
            double farGas = NanosecondsPerTick(npcComps);
            Check(npcs.All(p => !Masked(p)), "Auto mask: distant gas is ignored");
            Info("Pouch tick, ns: player " + player.ToString("0.0") + ", NPC without gas " + noGas.ToString("0.0") + ", NPC with gas elsewhere (full scan) " + farGas.ToString("0.0")
                + "; 100 NPCs scanning: " + (farGas * 100 / 1000).ToString("0.00") + " us per tick");
            Check(farGas * 100 / 1000 < 50, "Auto mask: 100 scanning NPCs cost under 50 us per tick", (farGas * 100 / 1000).ToString("0.00") + " us");

            void Gas()
            {
                foreach (Pawn p in npcs.Append(colonist)) { map.gasGrid.AddGas(p.Position, GasType.ToxGas, 255, canOverflow: false); }
            }
            Gas();
            TickFor(120);
            Check(npcs.All(p => !Masked(p)), "Auto mask: donning takes time");
            for (int i = 0; i < 6; i++) { Gas(); TickFor(100); }
            Check(npcs.All(Masked), "Auto mask: NPCs don the mask near tox gas", npcs.Count(Masked) + "/4" + string.Concat(npcs.Where(p => !Masked(p)).Select(p =>
                "; " + p.LabelShort + " age " + p.ageTracker.AgeBiologicalYears + " dead " + p.Dead + " downed " + p.Downed + " spawned " + p.Spawned + " job " + p.CurJobDef?.defName
                + " hediffs " + string.Join(",", p.health.hediffSet.hediffs.Select(h => h.def.defName + " " + h.Severity.ToString("0.##"))))));
            Check(!Masked(colonist), "Auto mask: colonists stay under the player's control");
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 7f);
            foreach (int w in Shot("24_AutoMask_NPC")) { yield return w; }

            Apparel looted = PouchOf(npcs[0]);
            npcs[0].apparel.Remove(looted);
            Check(!Masked(npcs[0]), "Auto mask: taking the pouch removes the mask");
            PouchOf(colonist).Destroy();
            colonist.apparel.Wear(looted, dropReplacedApparel: false);
            TickFor(90);
            Check(!Masked(colonist), "Auto mask: a looted pouch starts stowed");
            map.gasGrid.Debug_ClearAll();
            TickFor(300);
            Check(npcs.Skip(1).All(Masked), "Auto mask: kept on shortly after the gas clears");
            TickFor(1100);
            Check(npcs.Skip(1).All(p => !Masked(p)), "Auto mask: stowed once the air stays clear");
            // Last, because the timing moves the clock the stow delay is counted from.
            for (int i = 0; i < 7; i++) { Gas(); TickFor(100); }
            Check(npcs.Skip(1).All(Masked), "Auto mask: donned again when the gas returns");
            Info("Pouch tick, ns: NPC masked in gas " + NanosecondsPerTick(npcs.Skip(1).Select(p => (ThingComp)PouchOf(p).GetComp<ROCALogistic.CompMaskPouch>()).ToList()).ToString("0.0"));
            foreach (Pawn p in npcs.Append(colonist).Where(p => !p.Destroyed)) { p.Destroy(); }
        }

        /// <summary>The NVG pouch puts a hediff on its wearer that draws the goggles: with and without a helmet, three rotations.</summary>
        private static IEnumerable<int> NightVisionSection(Map map)
        {
            Section("Night vision");
            HediffDef worn = DefDatabase<HediffDef>.GetNamed("ROCA_Hediff_NVGWorn");
            ThingDef pouch = DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_NVGPouch");
            ThingDef helmet = DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_Helmet");
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 50, c => CellRect.CenteredOn(c, 7, 5).Cells.All(x => x.InBounds(map) && !x.Fogged(map) && x.Standable(map)), out IntVec3 center))
            {
                Check(false, "Night vision: found room");
                yield break;
            }
            List<Pawn> placed = new List<Pawn>();
            Rot4[] rotations = { Rot4.South, Rot4.East, Rot4.North, Rot4.West };
            for (int i = 0; i < 8; i++)
            {
                Rot4 rot = rotations[i % 4];
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer, fixedGender: Gender.Male));
                p.apparel.DestroyAll();
                if (i < 4) { p.apparel.Wear((Apparel)ThingMaker.MakeThing(helmet, GenStuff.DefaultStuffFor(helmet))); }
                p.apparel.Wear((Apparel)ThingMaker.MakeThing(pouch, GenStuff.DefaultStuffFor(pouch)), dropReplacedApparel: false);
                GenSpawn.Spawn(p, center + new IntVec3(-3 + (i % 4) * 2, 0, i < 4 ? 1 : -1), map, rot);
                p.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture), JobCondition.InterruptForced);
                p.Rotation = rot;
                p.playerSettings.hostilityResponse = HostilityResponseMode.Ignore;
                Check(p.health.hediffSet.HasHediff(worn), "Night vision: wearing the pouch adds the hediff");
                placed.Add(p);
            }
            Find.Selector.ClearSelection();
            StatDef stat = DefDatabase<StatDef>.GetNamedSilentFail("NightVisionEfficiency") ?? StatDefOf.ShootingAccuracyPawn;
            float bonus = stat == StatDefOf.ShootingAccuracyPawn ? 1f : 0.6f;
            void ToHour(float hour)
            {
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + hour - GenLocalDate.HourFloat(map)) % 24f * GenDate.TicksPerHour));
                map.skyManager.ForceSetCurSkyGlow(hour == 12f ? 1f : 0f);
                TickFor(60);
            }
            bool AllAt(float severity) => placed.All(p => p.health.hediffSet.GetFirstHediffOfDef(worn)?.Severity == severity);
            string Seen() => string.Join(", ", placed.Select(p => p.health.hediffSet.GetFirstHediffOfDef(worn)?.Severity + " @ " + map.glowGrid.GroundGlowAt(p.Position).ToString("0.00")));
            void Face()
            {
                for (int i = 0; i < placed.Count; i++) { placed[i].Rotation = rotations[i % 4]; }
            }
            Pawn first = placed[0];
            // Capped or curved stats would hide the bonus, so read the stage's own offset as well as the final value.
            float Offset() => first.health.hediffSet.GetFirstHediffOfDef(worn)?.CurStage?.statOffsets.GetStatOffsetFromList(stat) ?? 0f;

            ToHour(12f);
            Check(AllAt(0.1f), "Night vision: stowed while undrafted by day", Seen());
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 7f);
            Face();
            foreach (int w in Shot("20a_NightVision_Undrafted")) { yield return w; }
            foreach (Pawn p in placed) { p.drafter.Drafted = true; }
            Check(AllAt(0.5f), "Night vision: worn as soon as drafted, without a tick", Seen());
            Check(Offset() == 0f, "Night vision: no bonus in daylight", stat.defName + " " + first.GetStatValue(stat));
            Face();
            foreach (int w in Shot("20b_NightVision_Drafted_Day")) { yield return w; }
            ToHour(0f);
            // The time jump trips vanilla's auto-undraft, so draft again; then go from light to dark while drafted.
            foreach (Pawn p in placed) { p.drafter.Drafted = true; }
            map.skyManager.ForceSetCurSkyGlow(0.5f);
            TickFor(30);
            Check(AllAt(0.5f), "Night vision: not active at exactly 50% light", Seen());
            map.skyManager.ForceSetCurSkyGlow(0.49f);
            TickFor(30);
            Check(AllAt(1f), "Night vision: active when drafted below 50% light", Seen());
            Check(Mathf.Approximately(Offset(), bonus), "Night vision: the bonus applies in the dark", stat.defName + " +" + Offset() + ", final " + first.GetStatValue(stat));
            Face();
            foreach (int w in Shot("20c_NightVision_Drafted_Night")) { yield return w; }
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 24f);
            foreach (int w in Shot("20d_NightVision_Drafted_Night_Far")) { yield return w; }
            foreach (Pawn p in placed) { p.drafter.Drafted = false; }
            Check(AllAt(0.1f) && Offset() == 0f, "Night vision: stowed again when undrafted", Seen());
            first.apparel.Remove(first.apparel.WornApparel.First(a => a.def == pouch));
            TickFor(120);
            Check(!first.health.hediffSet.HasHediff(worn), "Night vision: taking the pouch off removes the hediff");
            foreach (Pawn p in placed) { p.Destroy(); }
        }

        /// <summary>One BDU and one tactical vest def: pawn kinds paint them camouflage or black.</summary>
        private static IEnumerable<int> UniformPaint(Map map)
        {
            Section("Uniform paint");
            ThingDef bdu = DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_BDU");
            ThingDef vest = DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_TacVest");
            Fortified.FFF_FactionPaintDef camo = DefDatabase<Fortified.FFF_FactionPaintDef>.GetNamed("ROCA_Paint_Camo");
            Fortified.FFF_FactionPaintDef black = DefDatabase<Fortified.FFF_FactionPaintDef>.GetNamed("ROCA_Paint_Black");
            Check(new[] { "ROCA_Apparel_BDUASID", "ROCA_Apparel_BDUBlack", "ROCA_Apparel_TacVestASID", "ROCA_Apparel_TacVestBlack", "ROCA_Apparel_ASIDHelmet", "ROCA_Apparel_ASIDHelmetCover", "ROCA_Apparel_ASIDHelmetEyeCover", "ROCA_Apparel_ASIDHelmetGasMask", "ROCA_Apparel_ASIDHelmetNightVision" }.All(n => DefDatabase<ThingDef>.GetNamedSilentFail(n) == null), "Uniform: the old separate camouflage and black defs are gone");
            // The night vision helmet exists only with Combat Extended.
            List<ThingDef> helmets = new[] { "", "Cover", "EyeCover", "GasMask", "NightVision" }.Select(n => DefDatabase<ThingDef>.GetNamedSilentFail("ROCA_Apparel_Helmet" + n)).Prepend(DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_FieldCap")).Where(d => d != null).ToList();
            Check(helmets.Count >= 5 && helmets.All(d => d.HasComp(typeof(Fortified.CompPaintable))), "Uniform: the field cap and helmets are paintable", string.Join(", ", helmets.Select(d => d.defName)));
            Check(camo.camoDef?.Texture != null && camo.camoDef.Texture != BaseContent.BadTex, "Uniform: the camo texture loads", camo.camoDef?.Texture?.wrapMode.ToString());

            bool Matches(Apparel a, Fortified.FFF_FactionPaintDef paint)
            {
                Fortified.CompPaintable c = a?.GetComp<Fortified.CompPaintable>();
                return c != null && c.camoDef == paint.camoDef && (Color32)c.color1 is var one && (Color32)paint.color1.ToColor is var want
                    && one.r == want.r && one.g == want.g && one.b == want.b
                    && (paint.camoDef == null || (c.color2.IndistinguishableFrom(paint.color2.ToColor) && c.color3.IndistinguishableFrom(paint.color3.ToColor)));
            }

            HashSet<string> blackKinds = new HashSet<string>
            {
                "ROCA_MilitaryPolice", "ROCA_MilitaryPoliceSniper", "ROCA_MilitaryPoliceSapper", "ROCA_LiangshanTrooper", "ROCA_LiangshanSniper",
                "ROCA_LiangshanSapper", "ROCA_Gar_Sergeant", "ROCA_Gar_Marksman", "ROCA_Gar_Officer",
            };
            List<PawnKindDef> kinds = DefDatabase<PawnKindDef>.AllDefs.Where(k => k.apparelRequired != null && k.apparelRequired.Contains(bdu)).OrderBy(k => k.defName).ToList();
            Check(kinds.Count == 17, "Uniform: 17 pawn kinds wear it", kinds.Count + ": " + string.Join(", ", kinds.Select(k => k.defName)));
            Check(kinds.Count(k => k.apparelRequired.Contains(vest)) == 12, "Uniform: 12 of them wear the tactical vest", kinds.Count(k => k.apparelRequired.Contains(vest)).ToString());
            Check(kinds.All(k => k.GetModExtension<ROCALogistic.ModExtension_UniformPaint>() is { } e && helmets.All(e.apparel.Contains)), "Uniform: every kind paints the field cap and every helmet");
            PlanetTile mild = TileNear(18f);
            foreach (PawnKindDef kind in kinds)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, Find.FactionManager.FirstFactionOfDef(kind.defaultFactionDef), PawnGenerationContext.NonPlayer, mild));
                bool wantBlack = blackKinds.Contains(kind.defName);
                Fortified.FFF_FactionPaintDef want = wantBlack ? black : camo;
                List<Apparel> painted = p.apparel.WornApparel.Where(a => a.def == bdu || a.def == vest || helmets.Contains(a.def)).ToList();
                Check(painted.Any(a => a.def == bdu) && (!kind.apparelRequired.Contains(vest) || painted.Any(a => a.def == vest)) && painted.All(a => Matches(a, want)),
                    "Uniform: " + kind.defName + " wears " + (wantBlack ? "black" : "camouflage"), string.Join(", ", painted.Select(a => a.def.defName)));
                p.Destroy();
            }

            // Line-up: camouflage, black, unpainted; three rotations each, one helmet variant per row, and the items on the ground.
            CellRect area = CellRect.CenteredOn(map.Center, 11, 13);
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 50, c => CellRect.CenteredOn(c, 11, 13).Cells.All(x => x.InBounds(map) && !x.Fogged(map) && x.Standable(map)), out IntVec3 center))
            {
                Check(false, "Uniform: found room");
                yield break;
            }
            area = CellRect.CenteredOn(center, 11, 13);
            foreach (IntVec3 c in area.Cells)
            {
                foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && t is not Pawn).ToList()) { t.Destroy(); }
                map.roofGrid.SetRoof(c, null);
            }
            List<Thing> placed = new List<Thing>();
            Fortified.FFF_FactionPaintDef[] looks = { camo, black, null, black, camo, black };
            Rot4[] rotations = { Rot4.South, Rot4.East, Rot4.North };
            for (int row = 0; row < looks.Length; row++)
            {
                Apparel Make(ThingDef def)
                {
                    Apparel made = (Apparel)ThingMaker.MakeThing(def);
                    if (looks[row] != null)
                    {
                        Fortified.CompPaintable c = made.GetComp<Fortified.CompPaintable>();
                        c.color1 = looks[row].color1.ToColor;
                        c.color2 = looks[row].color2.ToColor;
                        c.color3 = looks[row].color3.ToColor;
                        c.camoDef = looks[row].camoDef;
                        c.Notify_ColorChanged();
                    }
                    return made;
                }
                ThingDef helmet = helmets[row % helmets.Count];
                for (int col = 0; col < 6; col++)
                {
                    IntVec3 cell = center + new IntVec3(-5 + col * 2, 0, 5 - row * 2);
                    if (col >= 3)
                    {
                        Apparel item = Make(col == 3 ? bdu : col == 4 ? vest : helmet);
                        placed.Add(GenSpawn.Spawn(item, cell, map));
                        // Without a mask the ground icon draws untinted, i.e. white.
                        Material mat = item.Graphic.MatSingleFor(item);
                        Check(mat.HasProperty(ShaderPropertyIDs.MaskTex) && mat.GetTexture(ShaderPropertyIDs.MaskTex) is { } mask && mask.name.EndsWith("_m"), "Uniform: the ground icon of " + item.def.defName + " has its mask (" + (looks[row]?.defName ?? "unpainted") + ")", mat.shader.name);
                        continue;
                    }
                    Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer, fixedGender: Gender.Male));
                    p.apparel.DestroyAll();
                    p.apparel.Wear(Make(bdu));
                    p.apparel.Wear(Make(vest), dropReplacedApparel: false);
                    p.apparel.Wear(Make(helmet), dropReplacedApparel: false);
                    GenSpawn.Spawn(p, cell, map, rotations[col]);
                    p.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture), JobCondition.InterruptForced);
                    p.Rotation = rotations[col];
                    Check(p.apparel.WornApparel.Count == 3, "Uniform: headgear, vest and BDU are worn together");
                    placed.Add(p);
                }
            }
            Find.Selector.ClearSelection();
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + 12f - GenLocalDate.HourFloat(map)) % 24f * GenDate.TicksPerHour));
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 9f);
            foreach (int w in Shot("19_UniformPaint")) { yield return w; }
            foreach (Thing t in placed) { t.Destroy(); }
        }

        // ---------------------------------------------------------------- PLAN synthroid (humanoid mech copied from M88 Rocky)

        /// <summary>Generates and spawns each synthroid kind for PLAN: mechanical-only body, weapon, apparel, head graphic, rendering, death.</summary>
        private static IEnumerable<int> PLANSynthroids(Map map, Pawn officer)
        {
            Section("PLAN synthroid");
            string[] kinds = { "ROCA_Mech_PLANSynthroid_Rifle", "ROCA_Mech_PLANSynthroid_LMG", "ROCA_Mech_PLANSynthroid_DMR" };
            Faction plan = Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);
            Check(plan != null, "The PLAN faction exists");
            ThingDef race = DefDatabase<ThingDef>.GetNamedSilentFail("ROCA_Mech_PLANSynthroid");
            Check(race != null, "ROCA_Mech_PLANSynthroid exists");
            if (plan == null || race == null)
            {
                yield break;
            }
            Check(race.race.body.AllParts.All(p => !p.def.alive || p.def.conceptual), "The synthroid body has no living parts",
                string.Join(", ", race.race.body.AllParts.Where(p => p.def.alive && !p.def.conceptual).Select(p => p.def.defName).Distinct()));
            Check(race.race.IsMechanoid && race.race.ToolUser, "The synthroid is a tool-using mechanoid");
            FactionDef planDef = plan.def;
            Check(planDef.pawnGroupMakers.Any(g => g.options.Any(o => o.kind.race == race)), "PLAN raids can field synthroids");

            List<Pawn> spawned = new List<Pawn>();
            IntVec3 center = officer.Position;
            int i = 0;
            foreach (string kindName in kinds)
            {
                PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(kindName);
                Check(kind != null, kindName + " exists");
                if (kind == null)
                {
                    continue;
                }
                Pawn pawn = null;
                try
                {
                    pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, plan, PawnGenerationContext.NonPlayer, mustBeCapableOfViolence: true));
                }
                catch (Exception ex)
                {
                    Check(false, kindName + ": generates", ex.ToString());
                    continue;
                }
                Check(pawn.GetType().FullName == "Fortified.HumanlikeMech", kindName + ": is a Fortified.HumanlikeMech", pawn.GetType().FullName);
                Check(pawn.equipment?.Primary != null, kindName + ": carries a weapon", pawn.equipment?.Primary?.def.defName);
                Check(pawn.apparel != null && pawn.apparel.WornApparelCount > 0, kindName + ": wears apparel",
                    pawn.apparel == null ? "no apparel tracker" : string.Join(", ", pawn.apparel.WornApparel.Select(a => a.def.defName)));
                Check(pawn.health.hediffSet.GetNotMissingParts().Any(p => p.def.defName == "ArtificialBrain"), kindName + ": has an artificial brain");
                Check(!pawn.Dead && pawn.health.capacities.CapableOf(PawnCapacityDefOf.Moving)
                    && pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
                    && pawn.health.capacities.CapableOf(PawnCapacityDefOf.Sight),
                    kindName + ": can move, manipulate and see",
                    "moving " + pawn.health.capacities.GetLevel(PawnCapacityDefOf.Moving).ToStringPercent()
                    + ", manipulation " + pawn.health.capacities.GetLevel(PawnCapacityDefOf.Manipulation).ToStringPercent()
                    + ", sight " + pawn.health.capacities.GetLevel(PawnCapacityDefOf.Sight).ToStringPercent());
                IntVec3 cell = CellFinder.StandableCellNear(center + new IntVec3(3 + i * 2, 0, 2), map, 4f);
                GenSpawn.Spawn(pawn, cell, map, Rot4.South);
                pawn.jobs?.StopAll();
                spawned.Add(pawn);
                i++;
            }
            if (spawned.Count == 0)
            {
                yield break;
            }
            Find.CameraDriver.JumpToCurrentMapLoc(spawned[spawned.Count / 2].Position);
            Find.CameraDriver.SetRootPosAndSize(spawned[spawned.Count / 2].DrawPos, 8f);
            yield return SettleFrames;
            foreach (int w in Shot("23_PLANSynthroid_South")) { yield return w; }
            foreach (Pawn p in spawned)
            {
                p.Rotation = Rot4.East;
                p.Drawer.renderer.SetAllGraphicsDirty();
            }
            foreach (int w in Shot("23_PLANSynthroid_East")) { yield return w; }
            foreach (Pawn p in spawned)
            {
                p.Rotation = Rot4.North;
                p.Drawer.renderer.SetAllGraphicsDirty();
            }
            foreach (int w in Shot("23_PLANSynthroid_North")) { yield return w; }

            Pawn first = spawned[0];
            Select(first);
            yield return 10;
            InspectTabBase health = first.GetInspectTabs().FirstOrDefault(t => t is ITab_Pawn_Health);
            Check(health != null, "The synthroid has a health tab");
            if (health != null)
            {
                InspectPaneUtility.OpenTab(health.GetType());
                yield return SettleFrames;
                Check(OpenTabIs<ITab_Pawn_Health>(), "The health tab opens");
                foreach (int w in Shot("24_PLANSynthroid_Health")) { yield return w; }
                CloseInspectTab();
            }

            // Shoot the head off one and kill another: no render errors with a missing mechanical head, corpse is left.
            Pawn headless = spawned[0];
            BodyPartRecord head = headless.health.hediffSet.GetNotMissingParts().FirstOrDefault(p => p.def.defName == "MechanicalHead");
            if (head != null)
            {
                headless.health.AddHediff(HediffDefOf.MissingBodyPart, head);
                Check(headless.Dead || headless.Downed || !headless.health.capacities.CanBeAwake, "Losing the mechanical head takes a synthroid out",
                    headless.Dead ? "dead" : headless.Downed ? "downed" : "still active");
            }
            if (spawned.Count > 1 && !spawned[1].Dead)
            {
                spawned[1].Kill(null);
                Check(spawned[1].Dead && spawned[1].Corpse != null && spawned[1].Corpse.Spawned, "A killed synthroid leaves a corpse");
            }
            yield return SettleFrames;
            foreach (int w in Shot("25_PLANSynthroid_Down")) { yield return w; }

            foreach (Pawn p in spawned)
            {
                if (p.Corpse != null && !p.Corpse.Destroyed)
                {
                    p.Corpse.Destroy();
                }
                else if (!p.Destroyed)
                {
                    p.Destroy();
                }
            }
        }

        // ---------------------------------------------------------------- NORIMCO unmanned mechs (ROCA_Mechs.xml)

        /// <summary>Spawns each new NORIMCO mech kind, checks weapons, turrets and abilities, reloads the ATGM magazine and sets off a light dogge.</summary>
        private static IEnumerable<int> NORIMCOMechs(Map map, Pawn officer)
        {
            Section("NORIMCO mechs");
            string[] kinds = { "ROCA_Mech_Robot", "ROCA_Drone_LightDogge", "ROCA_Mech_MGWalker", "ROCA_Mech_MGWalker_AT", "ROCA_Mech_MGCarrier", "ROCA_Mech_ArmouredWalker" };
            Faction norimco = Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);
            Check(norimco != null, "The NORIMCO faction exists", norimco?.Name);
            if (norimco == null)
            {
                yield break;
            }
            List<Pawn> spawned = new List<Pawn>();
            IntVec3 origin = officer.Position + new IntVec3(-6, 0, -12);
            int i = 0;
            foreach (string kindName in kinds)
            {
                PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(kindName);
                Check(kind != null, kindName + " exists");
                if (kind == null)
                {
                    continue;
                }
                Check(norimco.def.pawnGroupMakers.Any(g => g.options.Any(o => o.kind == kind)), kindName + ": NORIMCO raids can field it");
                int errorsBefore = errors.Count;
                Pawn pawn;
                try
                {
                    pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, norimco, PawnGenerationContext.NonPlayer, mustBeCapableOfViolence: true));
                }
                catch (Exception ex)
                {
                    Check(false, kindName + ": generates", ex.ToString());
                    continue;
                }
                IntVec3 want = origin + new IntVec3(i * 3, 0, 0);
                if (!CellFinder.TryFindRandomCellNear(want, map, 6, c => c.Standable(map) && !c.Fogged(map) && !c.Roofed(map) && c.GetFirstPawn(map) == null, out IntVec3 cell))
                {
                    cell = CellFinder.StandableCellNear(want, map, 3f);
                }
                try
                {
                    GenSpawn.Spawn(pawn, cell, map, Rot4.South);
                    pawn.jobs?.StopAll();
                }
                catch (Exception ex)
                {
                    Check(false, kindName + ": spawns", ex.ToString());
                    continue;
                }
                spawned.Add(pawn);
                i++;
                string comps = string.Join(", ", pawn.AllComps.Select(c => c.GetType().Name).Distinct());
                Check(errors.Count == errorsBefore, kindName + ": generates and spawns without errors",
                    string.Join(" | ", errors.Skip(errorsBefore)));
                Info(kindName + ": class " + pawn.GetType().FullName + ", weapon " + (pawn.equipment?.Primary?.def.defName ?? "none")
                    + ", inventory [" + string.Join(", ", pawn.inventory?.innerContainer.Select(t => t.def.defName + "x" + t.stackCount) ?? Enumerable.Empty<string>()) + "]"
                    + ", abilities [" + string.Join(", ", pawn.abilities?.abilities.Select(a => a.def.defName + " " + a.RemainingCharges + "/" + a.maxCharges) ?? Enumerable.Empty<string>()) + "]"
                    + ", comps [" + comps + "]");
                Check(!pawn.Dead && pawn.health.capacities.CapableOf(PawnCapacityDefOf.Moving) && pawn.health.capacities.CapableOf(PawnCapacityDefOf.Sight),
                    kindName + ": can move and see",
                    "moving " + pawn.health.capacities.GetLevel(PawnCapacityDefOf.Moving).ToStringPercent() + ", sight " + pawn.health.capacities.GetLevel(PawnCapacityDefOf.Sight).ToStringPercent());
                switch (kindName)
                {
                    case "ROCA_Drone_LightDogge":
                        Check(pawn.AllComps.Any(c => c.GetType().Name == "CompExplosiveOnMelee"), kindName + ": has CompExplosiveOnMelee");
                        Check(pawn.inventory != null && pawn.inventory.innerContainer.Any(t => t.TryGetComp<CompExplosive>() != null || t.def.GetType().Name == "AmmoDef"), kindName + ": carries explosives");
                        break;
                    case "ROCA_Mech_MGWalker_AT":
                        Check(pawn.equipment?.Primary?.def.defName == "ROCA_M72Rocket", kindName + ": carries the M72 rocket", pawn.equipment?.Primary?.def.defName);
                        break;
                    case "ROCA_Mech_MGCarrier":
                        Check(pawn.equipment?.Primary?.def.defName == "ROCA_MechGun_CarrierHMG", kindName + ": mounts the heavy machine gun", pawn.equipment?.Primary?.def.defName);
                        Check(pawn.abilities?.abilities.Any(a => a.def.defName == "ROCA_Ability_MechATGM") == true, kindName + ": has the ATGM ability");
                        break;
                    case "ROCA_Mech_ArmouredWalker":
                        Check(pawn.equipment?.Primary?.def.defName == "ROCA_MechGun_LowPressureCannon", kindName + ": mounts the low-pressure cannon", pawn.equipment?.Primary?.def.defName);
                        Check(pawn.AllComps.Any(c => c.GetType().Name.Contains("Turret")), kindName + ": has a sub-turret comp", comps);
                        Check(pawn.abilities?.abilities.Any(a => a.def.defName == "ROCA_Ability_MechAPGrenade") == true, kindName + ": has the AP grenade ability");
                        break;
                    default:
                        Check(pawn.equipment?.Primary != null, kindName + ": carries a weapon", pawn.equipment?.Primary?.def.defName);
                        break;
                }
            }
            if (spawned.Count == 0)
            {
                yield break;
            }
            Find.CameraDriver.SetRootPosAndSize(spawned[spawned.Count / 2].DrawPos, 9f);
            yield return SettleFrames;
            foreach (Rot4 rot in new[] { Rot4.South, Rot4.East, Rot4.North, Rot4.West })
            {
                foreach (Pawn p in spawned)
                {
                    p.Rotation = rot;
                    p.Drawer.renderer.SetAllGraphicsDirty();
                }
                foreach (int w in Shot("26_NORIMCOMechs_" + rot.ToStringHuman())) { yield return w; }
            }
            Select(spawned.FirstOrDefault(p => p.def.defName == "ROCA_Mech_ArmouredWalker") ?? spawned[0]);
            yield return SettleFrames;
            foreach (int w in Shot("27_NORIMCOMechs_Selected")) { yield return w; }

            // ATGM magazine: empty it, load guided missiles, check the charges come back.
            Pawn carrier = spawned.FirstOrDefault(p => p.def.defName == "ROCA_Mech_MGCarrier");
            CompAbilityEffect_MissileAmmo magazine = carrier == null ? null : CompAbilityEffect_MissileAmmo.FindOn(carrier);
            Check(magazine != null, "The carrier's ATGM has a missile magazine");
            if (magazine != null)
            {
                Ability atgm = magazine.parent;
                Check(atgm.RemainingCharges == atgm.maxCharges && atgm.maxCharges > 0, "The magazine starts full", atgm.RemainingCharges + "/" + atgm.maxCharges);
                atgm.RemainingCharges = 0;
                Check(atgm.GizmoDisabled(out string why), "An empty magazine disables the ATGM", why);
                Thing missiles = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("ROCA_GuidedMissile"));
                missiles.stackCount = 5;
                int loaded = magazine.Load(missiles);
                Check(loaded == atgm.maxCharges && atgm.RemainingCharges == atgm.maxCharges && missiles.stackCount == 5 - loaded,
                    "Loading guided missiles refills the magazine", "loaded " + loaded + ", charges " + atgm.RemainingCharges + "/" + atgm.maxCharges + ", left in stack " + missiles.stackCount);
                Check(!magazine.GizmoDisabled(out string why2), "A loaded magazine no longer blocks the ATGM", why2);
                missiles.Destroy();
            }

            foreach (int w in CarrierPaint(map, norimco, spawned)) { yield return w; }

            // Clear the line-up, then let a light dogge ram a wall away from the colony.
            foreach (Pawn p in spawned.Where(p => p.def.defName != "ROCA_Drone_LightDogge" && !p.Destroyed))
            {
                p.Destroy();
            }
            Pawn dogge = spawned.FirstOrDefault(p => p.def.defName == "ROCA_Drone_LightDogge" && !p.Destroyed);
            if (dogge != null)
            {
                // The dogge must stand right next to the wall, or its melee attack cannot start.
                bool Free(IntVec3 c) => c.InBounds(map) && c.Standable(map) && !c.Fogged(map) && c.GetFirstPawn(map) == null;
                Check(CellFinder.TryFindRandomCellNear(officer.Position + new IntVec3(18, 0, -10), map, 15, c => Free(c) && Free(c + IntVec3.West), out IntVec3 wallCell),
                    "Found room for the wall and the dogge");
                Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.WoodLog), wallCell, map);
                IntVec3 doggeCell = wallCell + IntVec3.West;
                dogge.Position = doggeCell;
                dogge.Notify_Teleported();
                int errorsBefore = errors.Count;
                // Its own AI would override an ordered job, so fire the melee verb at the wall directly.
                dogge.jobs.StopAll();
                Verb melee = dogge.meleeVerbs.TryGetMeleeVerb(wall);
                Check(melee != null, "The light dogge has a melee verb");
                bool cast = melee != null && melee.TryStartCastOn(wall);
                Info("Melee verb " + (melee?.ToString() ?? "none") + " started: " + cast + ", adjacent " + dogge.Position.AdjacentTo8WayOrInside(wall.Position));
                Find.CameraDriver.SetRootPosAndSize(wall.DrawPos, 10f);
                int start = Find.TickManager.TicksGame;
                IntVec3 lastCell = dogge.Position;
                string carried = string.Join(", ", dogge.inventory.innerContainer.Select(t => t.def.defName + "x" + t.stackCount));
                while (Find.TickManager.TicksGame - start < 600 && !dogge.Dead && !dogge.Destroyed)
                {
                    lastCell = dogge.Position;
                    Find.TickManager.DoSingleTick();
                }
                Info("Dogge last at " + lastCell + ", wall at " + wall.Position + " (distance " + lastCell.DistanceTo(wall.Position).ToString("F1") + "), carried [" + carried
                    + "], explosive radius " + DefDatabase<ThingDef>.GetNamed("Shell_HighExplosive").GetCompProperties<CompProperties_Explosive>()?.explosiveRadius
                    + ", wall " + wall.def.defName + " stuff " + wall.Stuff?.defName + ", corpse " + (dogge.Corpse != null));
                Check(dogge.Dead || dogge.Destroyed, "A light dogge's melee hit detonates it",
                    (Find.TickManager.TicksGame - start) + " ticks, job " + dogge.CurJobDef?.defName);
                TickFor(60); // the blast spreads outward over several ticks
                Check(wall.Destroyed || wall.HitPoints < wall.MaxHitPoints, "The blast damages the target", wall.Destroyed ? "destroyed" : wall.HitPoints + "/" + wall.MaxHitPoints);
                Check(errors.Count == errorsBefore, "No errors during the detonation", string.Join(" | ", errors.Skip(errorsBefore)));
                yield return SettleFrames;
                foreach (int w in Shot("28_LightDogge_Detonated")) { yield return w; }
                if (dogge.Corpse != null && !dogge.Corpse.Destroyed) dogge.Corpse.Destroy();
                if (!dogge.Destroyed) dogge.Destroy();
                if (!wall.Destroyed) wall.Destroy();
            }
        }

        /// <summary>Four carriers, one per facing: the turret must take the hull's paint, and keep its own once painted separately.</summary>
        private static IEnumerable<int> CarrierPaint(Map map, Faction faction, List<Pawn> cleanup)
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed("ROCA_Mech_MGCarrier");
            Check(CellFinder.TryFindRandomCellNear(map.Center, map, 60, c => CellRect.CenteredOn(c, 6).InBounds(map)
                && CellRect.CenteredOn(c, 6).Cells.All(x => !x.Fogged(map) && x.GetEdifice(map) == null && x.Walkable(map)), out IntVec3 center), "Found open ground for the carriers");
            foreach (Thing t in CellRect.CenteredOn(center, 6).Cells.SelectMany(c => c.GetThingList(map).ToList()).Where(t => t is Plant || t.def.category == ThingCategory.Item).ToList()) { t.Destroy(); }
            List<Pawn> carriers = new List<Pawn>();
            for (int i = 0; i < 4; i++)
            {
                Rot4 rot = new Rot4(i);
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer));
                GenSpawn.Spawn(p, center + new IntVec3(i % 2 * 3 - 1, 0, i / 2 * 3 - 1), map, rot);
                p.jobs?.StopAll();
                p.Rotation = rot;
                Traverse.Create(p.AllComps.First(c => c.GetType().Name == "CompVehicleWeapon")).Field("_currentAngle").SetValue(rot.AsAngle);
                p.Drawer.renderer.SetAllGraphicsDirty();
                carriers.Add(p);
                cleanup.Add(p);
            }
            ThingComp Paint(ThingWithComps t) => t.AllComps.FirstOrDefault(c => c.GetType().Name == "CompPaintable");
            Graphic Turret(Pawn p) => Traverse.Create(p.AllComps.First(c => c.GetType().Name == "CompVehicleWeapon")).Method("TurretGraphicFor", new[] { typeof(Thing) }).GetValue<Graphic>(p.equipment.Primary);
            void SetPaint(ThingComp comp, Color color)
            {
                Traverse.Create(comp).Field("color1").SetValue(color);
                comp.Notify_ColorChanged();
            }
            string ColorOf(Graphic g) => ((Color32)(Color)g.MatSingle.GetVector("_ColorOne")).ToString() /* paint is stored as Color32 */;

            Pawn first = carriers[0];
            ThingComp gunPaint = Paint(first.equipment.Primary);
            Check(gunPaint != null, "The carrier's gun is paintable");
            if (gunPaint == null) { yield break; }
            Check(Traverse.Create(gunPaint).Property("IsDefaultPaint").GetValue<bool>(), "A new gun has the default paint");
            Info("Turret shader " + Turret(first).MatSingle.shader.name + ", default colour " + ColorOf(Turret(first)));
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 11f);
            yield return SettleFrames;
            foreach (int w in Shot("29_Carrier_DefaultPaint")) { yield return w; }

            Color sand = new Color(0.75f, 0.55f, 0.25f);
            foreach (Pawn p in carriers) { SetPaint(Paint(p), sand); }
            Check(ColorOf(Turret(first)) == ((Color32)sand).ToString(), "The turret takes the hull's paint", ColorOf(Turret(first)));
            foreach (int w in Shot("30_Carrier_HullPainted")) { yield return w; }

            Color blue = new Color(0.2f, 0.35f, 0.8f);
            foreach (Pawn p in carriers) { SetPaint(Paint(p.equipment.Primary), blue); }
            Check(ColorOf(Turret(first)) == ((Color32)blue).ToString(), "A gun painted on its own keeps its colour", ColorOf(Turret(first)));
            foreach (int w in Shot("31_Carrier_GunPainted")) { yield return w; }
        }

        /// <summary>Test groups picked with -rocaonly=core,storage,outpost,translations (default: all). Arrival and the officer setup always run.</summary>
        private static bool Wanted(string group)
        {
            if (!GenCommandLine.TryGetCommandLineArg("rocaonly", out string only) || only.NullOrEmpty())
            {
                return true;
            }
            return only.Split(',').Any(g => g.Trim().Equals(group, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>The UI sections: gizmos, tabs, float menus, DMC screen, alerts, mask pouch, muster spot, insignia, every ROCA quest.</summary>
        private static IEnumerable<int> CoreSections(Map map, Pawn officer, Pawn nco, Pawn radioman, List<Pawn> colonists, WorldComponent_DMC dmc)
        {
            // ------------------------------------------------ gizmos
            Section("Gizmos");
            Select(officer);
            yield return SettleFrames;
            List<Command> commands = officer.GetGizmos().OfType<Command>().ToList();
            Info("Officer's commands: " + string.Join(" | ", commands.Select(c => c.defaultLabel ?? c.GetType().Name)));
            Command_Action support = FindCommand<Command_Action>(officer, "ROCA_CallSupport");
            Command_Action radio = FindCommand<Command_Action>(radioman, "ROCA_Radio_OpenComms");
            Command_Toggle mask = FindCommand<Command_Toggle>(officer, "ROCA_MaskPouch_Deploy");
            foreach (string moved in new[] { "ROCA_Promote", "ROCA_Ceremony_Gizmo", "ROCA_Discharge" })
            {
                Check(FindCommand<Command_Action>(officer, moved) == null, "The officer no longer carries the command " + moved);
            }
            Check(radio != null, "Radio backpack comms command");
            Check(mask != null, "Mask pouch deploy toggle");
            Info("Call support: " + (support == null ? "not granted at this rank" : support.Disabled ? "disabled - " + support.disabledReason : "ready"));
            foreach (int w in Shot("02_Gizmos_Officer")) { yield return w; }

            // ------------------------------------------------ service record tab
            Section("Service record tab");
            foreach (int w in OpenServiceTab(officer)) { yield return w; }
            Check(OpenTabIs<ITab_ROCAService>(), "The service record tab opens for the officer");
            Hediff_ROCARank officerRecord = ROCARankUtil.RankHediff(officer);
            Check(officerRecord != null && !officerRecord.Visible, "The service record is hidden from the health tab");
            foreach (int w in Shot("03_ITab_Service_Officer")) { yield return w; }
                Check(OpenTabIs<ITab_ROCAService>(), "The service record tab stays open while it is drawn (officer)");
            if (nco != null)
            {
                Select(nco);
                foreach (int w in OpenServiceTab(nco)) { yield return w; }
                Check(OpenTabIs<ITab_ROCAService>(), "The service record tab opens for the NCO");
                foreach (int w in Shot("04_ITab_Service_NCO")) { yield return w; }
                Check(OpenTabIs<ITab_ROCAService>(), "The service record tab stays open while it is drawn (nco)");
            }
            // A recruit's record: no abilities before 一兵, time in rank counted in years.
            Pawn recruit = colonists.LastOrDefault(c => c != officer && c != nco && c != radioman);
            if (recruit != null)
            {
                ROCA_RankDef trooper = DefDatabase<ROCA_RankDef>.GetNamed("ROCA_Rank_Trooper");
                ROCA_RankDef senior = DefDatabase<ROCA_RankDef>.GetNamed("ROCA_Rank_Private");
                AbilityDef quickFire = DefDatabase<AbilityDef>.GetNamed("ROCA_Ability_QuickFire");
                ROCARankUtil.Discharge(recruit);
                ROCARankUtil.SetRank(recruit, trooper, null);
                Check(ROCARankUtil.GrantedAbilities(ROCARankUtil.RankHediff(recruit)).Count == 0, "A recruit (二兵) has no abilities");
                recruit.abilities.GainAbility(quickFire);
                ROCARankUtil.SyncAbilities(recruit);
                Check(recruit.abilities.GetAbility(quickFire) == null, "An ability the rank no longer grants is taken back");
                Hediff_ROCARank record2 = ROCARankUtil.RankHediff(recruit);
                int now = Find.TickManager.TicksGame;
                record2.tickRankAchieved = now - 14 * GenDate.TicksPerDay;
                Info("Blockers after 14 days: " + string.Join("; ", ROCARankUtil.PromotionBlockers(recruit, senior, null)));
                bool early = ROCARankUtil.PromotionBlockers(recruit, senior, null).Any(b => b.Contains("0.25"));
                foreach (int w in OpenServiceTab(recruit)) { yield return w; }
                foreach (int w in Shot("04a_ITab_Service_Recruit")) { yield return w; }
                record2.tickRankAchieved = now - 15 * GenDate.TicksPerDay;
                bool late = ROCARankUtil.PromotionBlockers(recruit, senior, null).Any(b => b.Contains("0.25"));
                Check(early && !late, "一兵 takes 0.25 years (15 days) in rank", early + " / " + late);
                ROCARankUtil.SetRank(recruit, senior, null);
                Check(recruit.abilities.GetAbility(quickFire) != null, "一兵 grants the first ability");
                Select(recruit);
                foreach (int w in OpenServiceTab(recruit)) { yield return w; }
                foreach (int w in Shot("04b_ITab_Service_SeniorPrivate")) { yield return w; }
                CloseInspectTab();
                Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Inspect, playSound: false);
                (MainButtonDefOf.Inspect.TabWindow as MainTabWindow_Inspect).OpenTabType = typeof(ITab_Pawn_Character);
                foreach (int w in Shot("04c_ITab_VanillaCharacter")) { yield return w; }
            }
            CloseInspectTab();
            Select(officer);
            yield return SettleFrames;

            // ------------------------------------------------ float menus
            Section("Float menus");
            if (support != null && !support.Disabled)
            {
                support.action();
                PinFloatMenu();
                Check(Find.WindowStack.IsOpen<FloatMenu>(), "Call support opens the support menu");
                foreach (int w in Shot("06_FloatMenu_Support")) { yield return w; }
                CloseAll<FloatMenu>();
            }
            if (radio != null && !radio.Disabled)
            {
                Select(radioman);
                radio.action();
                PinFloatMenu();
                FloatMenu menu = Find.WindowStack.WindowOfType<FloatMenu>();
                Check(menu != null, "The radio backpack opens the comms menu");
                foreach (int w in Shot("07_FloatMenu_RadioComms")) { yield return w; }
                CloseAll<FloatMenu>();
            }

            foreach (int w in AssemblyGroundSection(map, officer)) { yield return w; }

            // ------------------------------------------------ DMC command screen
            Section("Defense Mobilization Command screen");
            DMCComms.OpenComms(officer, dmc.Faction);
            Dialog_DMC dialog = Find.WindowStack.WindowOfType<Dialog_DMC>();
            Check(dialog != null, "Calling the DMC opens the command screen");
            if (dialog != null)
            {
                Array tabs = Enum.GetValues(DmcTabField.FieldType);
                for (int i = 0; i < tabs.Length; i++)
                {
                    DmcTabField.SetValue(dialog, tabs.GetValue(i));
                    foreach (int w in Shot("09_DMC_" + (i + 1) + "_" + tabs.GetValue(i))) { yield return w; }
                }
                CloseAll<Dialog_DMC>();
            }

            Find.WindowStack.Add(new Dialog_DMCEnlist(colonists));
            Check(Find.WindowStack.IsOpen<Dialog_DMCEnlist>(), "The enlistment window opens");
            foreach (int w in Shot("10_DMC_Enlist")) { yield return w; }
            CloseAll<Dialog_DMCEnlist>();

            // Before first contact: the recruitment broadcast.
            dmc.contacted = false;
            DMCComms.OpenComms(officer, dmc.Faction);
            Check(Find.WindowStack.IsOpen<Dialog_Negotiation>(), "Before contact, the call answers the recruitment broadcast");
            foreach (int w in Shot("11_DMC_Broadcast")) { yield return w; }
            CloseAll<Dialog_Negotiation>();
            dmc.contacted = true;

            // After the command collapses: a dead channel.
            dmc.collapsed = true;
            DMCComms.OpenComms(officer, dmc.Faction);
            Check(Find.WindowStack.IsOpen<Dialog_Negotiation>(), "After collapse, the call reaches a dead channel");
            foreach (int w in Shot("12_DMC_DeadChannel")) { yield return w; }
            CloseAll<Dialog_Negotiation>();
            dmc.collapsed = false;

            // ------------------------------------------------ alerts
            Section("Alerts");
            // The alert readout stays empty for the first 600 ticks of a game (AlertsReadout).
            if (Find.TickManager.TicksGame < 900)
            {
                TickFor(900 - Find.TickManager.TicksGame);
            }
            float front = dmc.front;
            dmc.front = Math.Max(1f, ROCA_DMCSettingsDef.Settings.bandDisadvantage * 0.5f);
            Check(dmc.Band == DMCFrontBand.Critical, "The front is critical for the alert test", dmc.Band.ToString());
            yield return 180;
            Check(new Alert_DMCFrontCritical().GetReport().active, "The front-critical alert reports active");
            foreach (int w in Shot("13_Alert_FrontCritical")) { yield return w; }
            dmc.front = front;

            // ------------------------------------------------ mask pouch
            Section("Mask pouch");
            if (mask != null)
            {
                mask.toggleAction();
                TickFor(700);
                Command_Toggle stow = FindCommand<Command_Toggle>(officer, "ROCA_MaskPouch_Stow");
                Check(stow != null && stow.isActive(), "After deploying, the toggle offers to stow the mask");
                Check(officer.health.hediffSet.hediffs.Any(h => h.def.defName == "ROCA_Hediff_MaskDeployed"), "After deploying, the officer wears the mask");
                Find.CameraDriver.SetRootPosAndSize(officer.DrawPos, 8f);
                Select(officer);
                foreach (int w in Shot("14_MaskPouch_Deployed")) { yield return w; }
                stow?.toggleAction();
                TickFor(60);
            }

            // ------------------------------------------------ muster spot
            Section("Muster spot");
            ThingDef musterDef = DefDatabase<ThingDef>.GetNamedSilentFail("ROCA_MusterSpot");
            if (musterDef == null || !ModsConfig.IdeologyActive)
            {
                Info("No muster spot (Ideology inactive).");
            }
            else if (CellFinder.TryFindRandomCellNear(officer.Position, map, 8, c => c.Standable(map) && c.GetFirstBuilding(map) == null && !c.Fogged(map), out IntVec3 cell))
            {
                Thing spot = GenSpawn.Spawn(ThingMaker.MakeThing(musterDef), cell, map);
                spot.SetFaction(Faction.OfPlayer);
                Find.CameraDriver.SetRootPosAndSize(spot.DrawPos, 12f);
                Select(spot);
                yield return SettleFrames;
                List<Command> spotCommands = spot.GetGizmos().OfType<Command>().ToList();
                Check(spotCommands.Any(c => c.defaultLabel == "ROCA_MusterAutoToggle".Translate()), "The muster spot has the auto-muster toggle");
                foreach (int w in Shot("15_MusterSpot")) { yield return w; }
            }

            // ------------------------------------------------ insignia
            Section("Insignia");
            Find.Selector.ClearSelection();
            Find.WindowStack.Add(new Window_InsigniaGallery());
            foreach (int w in Shot("16_Insignia_AllRanks")) { yield return w; }
            CloseAll<Window_InsigniaGallery>();

            // ------------------------------------------------ quests
            Section("Quests");
            float points = Math.Max(StorytellerUtility.DefaultThreatPointsNow(map), 800f);
            foreach (QuestScriptDef def in DefDatabase<QuestScriptDef>.AllDefs.Where(d => d.defName.StartsWith("ROCA_") && d.IsRootAny).ToList())
            {
                Slate slate = new Slate();
                slate.Set("points", Math.Max(points, def.rootMinPoints + 200f));
                // As the DMC scheduler does (DMCMissions): the quests name the target map in their text.
                slate.Set("map", map);
                Quest quest = null;
                try
                {
                    if (def.CanRun(slate, map))
                    {
                        quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
                    }
                }
                catch (Exception ex)
                {
                    Check(false, def.defName + ": generates without an exception", ex.Message);
                    continue;
                }
                if (quest == null)
                {
                    Info(def.defName + ": cannot run now (needs conditions the test does not set up).");
                    continue;
                }
                string text = quest.name + " " + quest.description;
                Check(!text.Contains("ROCA_"), def.defName + ": generates with translated text", quest.name);
                Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Quests, playSound: false);
                (MainButtonDefOf.Quests.TabWindow as MainTabWindow_Quests)?.Select(quest);
                foreach (int w in Shot("17_Quest_" + def.defName)) { yield return w; }
                Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
                quest.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
            }

        }


        /// <summary>
        /// The load-error parts of the vanilla translation report, for the active language. Vanilla's own
        /// "save translation report" writes to the desktop; this writes next to the test report instead.
        /// </summary>
        private static void WriteTranslationErrors()
        {
            Section("Translation load errors (" + LanguageDatabase.activeLanguage + ")");
            StringBuilder sb = new StringBuilder();
            foreach (string name in new[] { "AppendGeneralLoadErrors", "AppendDefInjectionsLoadErros", "AppendArgumentCountMismatches" })
            {
                MethodInfo m = AccessTools.Method(typeof(LanguageReportGenerator), name);
                if (m == null)
                {
                    Info("LanguageReportGenerator." + name + " not found");
                    continue;
                }
                m.Invoke(null, new object[] { sb });
            }
            string path = Path.Combine(Path.GetDirectoryName(ShotPath("x")), "..", "TranslationErrors.txt");
            File.WriteAllText(path, sb.ToString());
            List<string> ours = sb.ToString().Split('\n').Where(l => l.Contains("ROCA") || l.Contains("_KaiShek")).ToList();
            Check(ours.Count == 0, "No translation load errors from this mod", "lines mentioning ROCA: " + ours.Count + " (see TranslationErrors.txt)");

            // Missing translations: not a failure, but listed so they can be filled in.
            StringBuilder missing = new StringBuilder();
            foreach (string name in new[] { "AppendMissingKeyedTranslations", "AppendMissingDefInjections" })
            {
                MethodInfo m = AccessTools.Method(typeof(LanguageReportGenerator), name);
                m?.Invoke(null, m.GetParameters().Length == 2 ? new object[] { missing, new List<string>() } : new object[] { missing });
            }
            List<string> ourMissing = missing.ToString().Split('\n').Where(l => l.Contains("ROCA")).Select(l => l.Trim()).ToList();
            File.WriteAllLines(Path.Combine(Path.GetDirectoryName(ShotPath("x")), "..", "MissingTranslations.txt"), ourMissing);
            Info("Missing translations from this mod: " + ourMissing.Count + " (see MissingTranslations.txt)");
            foreach (string l in ours.Take(40))
            {
                Info(l.Trim());
            }
        }

        // ---------------------------------------------------------------- M8 officer-led / M10 commander

        /// <summary>
        /// M8: the reward part carries the officer condition and can see our officer on the site map.
        /// M10: when the site map is generated, the commander spawns with its command core and joins the garrison.
        /// The home map stands in for the site map: it is tagged as the quest's site for the duration of the check.
        /// </summary>
        private static IEnumerable<int> OutpostConditions(Map map, Pawn officer)
        {
            Section("Outpost reward row (DMC front and merit)");
            foreach (int w in OutpostRewardRow(map)) { yield return w; }

            Section("Stronghold assault (M8) and decapitation (M10)");
            float points = Math.Max(StorytellerUtility.DefaultThreatPointsNow(map), 2500f);
            foreach (string defName in new[] { "ROCA_DMC_M8_StrongholdAssault", "ROCA_DMC_M10_Decapitation" })
            {
                QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamedSilentFail(defName);
                if (def == null)
                {
                    Check(false, defName + " exists");
                    continue;
                }
                Slate slate = new Slate();
                slate.Set("points", Math.Max(points, def.rootMinPoints + 200f));
                slate.Set("map", map);
                Quest quest = null;
                try
                {
                    quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
                }
                catch (Exception ex)
                {
                    Check(false, defName + ": generates", ex.Message);
                    continue;
                }
                if (quest == null)
                {
                    Check(false, defName + ": generates");
                    continue;
                }
                string desc = quest.description.RawText ?? "";
                Check(!desc.Contains("[noOfficerPercent]") && !desc.Contains("[commanderLabel]"), defName + ": description placeholders resolved");
                QuestPart_ROCADMCMissionReward reward = quest.PartsListForReading.OfType<QuestPart_ROCADMCMissionReward>().FirstOrDefault();
                QuestPart_ROCAPLANCommander commanderPart = quest.PartsListForReading.OfType<QuestPart_ROCAPLANCommander>().FirstOrDefault();
                string siteTag = "Quest" + quest.id + ".site";
                if (map.Parent.questTags == null)
                {
                    map.Parent.questTags = new List<string>();
                }
                map.Parent.questTags.Add(siteTag);
                try
                {
                    Check(QuestPart_ROCADMCMissionReward.SiteMap(quest) == map, defName + ": finds the site map by quest tag");
                    if (defName.Contains("M8"))
                    {
                        Check(reward != null && reward.requireOfficer && reward.noOfficerFactor > 0f && reward.noOfficerFactor < 1f,
                            defName + ": reward requires an officer", reward == null ? "no reward part" : "factor " + reward.noOfficerFactor);
                        bool onSite = reward != null && Traverse.Create(reward).Method("OfficerOnSite").GetValue<bool>();
                        Check(onSite, defName + ": sees our officer on the site", officer?.LabelShort);
                    }
                    else
                    {
                        Check(commanderPart != null && commanderPart.kind != null, defName + ": has a commander part", commanderPart?.kind?.defName);
                        if (commanderPart != null)
                        {
                            Faction plan = Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);
                            int before = plan == null ? 0 : map.mapPawns.SpawnedPawnsInFaction(plan).Count;
                            commanderPart.Notify_QuestSignalReceived(new Signal(commanderPart.inSignal));
                            Pawn boss = Field<Pawn>(commanderPart, "commander");
                            Check(boss != null && boss.Spawned && boss.Map == map, defName + ": commander spawns on site map generation",
                                plan == null ? "no PLAN faction" : "PLAN pawns " + before + " -> " + map.mapPawns.SpawnedPawnsInFaction(plan).Count);
                            if (boss != null && boss.Spawned)
                            {
                                Check(commanderPart.hediff == null || boss.health.hediffSet.HasHediff(commanderPart.hediff),
                                    defName + ": commander has its command core", commanderPart.hediff?.defName);
                                Check(boss.GetLord() != null, defName + ": commander joins a lord");
                                Find.CameraDriver.JumpToCurrentMapLoc(boss.Position);
                                Select(boss);
                                foreach (int w in Shot("20_M10_Commander")) { yield return w; }
                                boss.Destroy();
                            }
                        }
                    }
                }
                finally
                {
                    map.Parent.questTags.Remove(siteTag);
                }
                quest.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
            }
        }

        /// <summary>
        /// Every quest built on the PLAN outpost root shows the DMC front and merit it pays in the reward row of each
        /// choice, with the same numbers the payout part credits.
        /// </summary>
        private static IEnumerable<int> OutpostRewardRow(Map map)
        {
            float points = Math.Max(StorytellerUtility.DefaultThreatPointsNow(map), 2500f);
            foreach (string defName in new[] { "ROCA_PLANOutpostAssault", "ROCA_DMC_M8_StrongholdAssault", "ROCA_DMC_M10_Decapitation" })
            {
                QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamedSilentFail(defName);
                if (def == null)
                {
                    Info(defName + ": not defined, skipped.");
                    continue;
                }
                Slate slate = new Slate();
                slate.Set("points", Math.Max(points, def.rootMinPoints + 200f));
                slate.Set("map", map);
                Quest quest = null;
                try
                {
                    quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
                }
                catch (Exception ex)
                {
                    Check(false, defName + ": generates", ex.Message);
                    continue;
                }
                if (quest == null)
                {
                    Check(false, defName + ": generates");
                    continue;
                }
                QuestPart_ROCADMCMissionReward payout = quest.PartsListForReading.OfType<QuestPart_ROCADMCMissionReward>().FirstOrDefault();
                List<QuestPart_Choice.Choice> choices = quest.PartsListForReading.OfType<QuestPart_Choice>().SelectMany(p => p.choices).ToList();
                List<Reward_ROCADMC> shown = choices.Select(c => c.rewards.OfType<Reward_ROCADMC>().FirstOrDefault()).ToList();
                Check(choices.Count > 0 && shown.All(r => r != null), defName + ": every reward choice shows the DMC reward",
                    choices.Count + " choices, " + shown.Count(r => r != null) + " with it");
                Reward_ROCADMC first = shown.FirstOrDefault(r => r != null);
                if (payout != null && first != null)
                {
                    Check(Math.Abs(first.front - payout.front) < 0.01f && first.merit == payout.merit,
                        defName + ": shown numbers match the payout", "front " + first.front + " merit " + first.merit);
                    Check(choices.Count == ROCA_DMCSettingsDef.Settings.missionRewardOptions.Count, defName + ": several rewards to choose from", choices.Count.ToString());
                    Check(first.StackElements.Count() == ((first.front != 0f ? 1 : 0) + (first.merit > 0 ? 1 : 0)),
                        defName + ": one reward chip each for front and merit");
                    string desc = first.GetDescription(default);
                    Check(!desc.Contains("ROCA_Reward"), defName + ": reward text translated", desc);
                }
                Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Quests, playSound: false);
                (MainButtonDefOf.Quests.TabWindow as MainTabWindow_Quests)?.Select(quest);
                foreach (int w in Shot("21_Rewards_" + defName)) { yield return w; }
                Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
                quest.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
            }
        }

        // ---------------------------------------------------------------- reward choices

        /// <summary>Picks a reward the way the accept button does; index past the end picks the last one.</summary>
        private static QuestPart_Choice.Choice ChooseReward(Quest quest, int index)
        {
            QuestPart_Choice part = quest.PartsListForReading.OfType<QuestPart_Choice>().FirstOrDefault();
            if (part == null || part.choices.Count == 0)
            {
                return null;
            }
            QuestPart_Choice.Choice pick = part.choices[Math.Min(index, part.choices.Count - 1)];
            part.Choose(pick);
            return pick;
        }

        /// <summary>
        /// Every DMC mission offers its rewards as vanilla choices and keeps them out of the text; whichever option is
        /// accepted is what gets paid, supplies included; a failed or lapsed one pays nothing.
        /// </summary>
        private static IEnumerable<int> RewardChoices(Map map, Pawn officer)
        {
            Section("Mission reward choices");
            WorldComponent_DMC dmc = WorldComponent_DMC.Get;
            WorldComponent_DMCMissions missions = WorldComponent_DMCMissions.Get;
            Check(dmc != null && dmc.Active, "The DMC is active");
            Quest Issue(QuestScriptDef def, bool fromBoard, float frontOverride = -1f) =>
                Traverse.Create(missions).Method("Issue", new[] { typeof(QuestScriptDef), typeof(Map), typeof(bool), typeof(float) }, new object[] { def, map, fromBoard, frontOverride }).GetValue<Quest>();

            // The test map's own threat is too low for the outposts and the supply contract.
            Quest IssueWithPoints(QuestScriptDef def)
            {
                Slate slate = new Slate();
                slate.Set("points", 2500f);
                slate.Set("map", map);
                slate.Set("dmcMission", true);
                return QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
            }

            int optionCount = ROCA_DMCSettingsDef.Settings.missionRewardOptions.Count;
            foreach (QuestScriptDef def in DefDatabase<QuestScriptDef>.AllDefs.Where(d => d.GetModExtension<DefModExtension_DMCMission>() != null).ToList())
            {
                Quest quest = null;
                try
                {
                    quest = def.rootMinPoints > 0f ? IssueWithPoints(def)
                        : Issue(def, false, def.GetModExtension<DefModExtension_DMCMission>().eventOnly ? 45f : -1f);
                }
                catch (Exception ex)
                {
                    Check(false, def.defName + ": is issued", ex.Message);
                }
                if (quest == null)
                {
                    continue;
                }
                List<QuestPart_Choice> parts = quest.PartsListForReading.OfType<QuestPart_Choice>().ToList();
                List<QuestPart_Choice.Choice> choices = parts.SelectMany(p => p.choices).ToList();
                Check(parts.Count == 1 && choices.SelectMany(c => c.rewards.OfType<Reward_Items>()).All(i => i.TotalMarketValue >= 150f) && choices.Count >= (def.defName == "ROCA_SupplyChain" ? 1 : optionCount) && choices.All(c => c.rewards.OfType<Reward_ROCADMC>().Count() == 1),
                    def.defName + ": rewards are a choice in the reward row",
                    string.Join(" | ", choices.Select(c => string.Join(" + ", c.rewards.Select(r => r is Reward_ROCADMC d ? "front " + d.front + " merit " + d.merit : r is Reward_Items i ? "items $" + i.TotalMarketValue.ToString("0") : r.GetType().Name)))));
                string text = quest.description.Resolve();
                Reward_ROCADMC std0 = choices[0].rewards.OfType<Reward_ROCADMC>().First();
                Check(!System.Text.RegularExpressions.Regex.IsMatch(text, "(戰線|战线|front)[^。.\\n]{0,24}[−+-]?[0-9]+(?![0-9%])") && !text.Contains("FrontDegree"), def.defName + ": front changes are told in words",
                    ROCA_DMCSettingsDef.FrontDegree(std0.front));
                Reward_ROCADMC std = choices[0].rewards.OfType<Reward_ROCADMC>().First();
                Check(!text.Contains("+" + std.merit) && !text.Contains(std.merit + " merit") && !text.Contains("Gain]"), def.defName + ": the text no longer states the reward");
                Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Quests, playSound: false);
                (MainButtonDefOf.Quests.TabWindow as MainTabWindow_Quests)?.Select(quest);
                foreach (int w in Shot("22_Choice_" + def.defName)) { yield return w; }
                Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
                float before = dmc.front;
                int beforeMerit = dmc.merit;
                quest.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
                if (dmc.front > before || dmc.merit != beforeMerit || dmc.front < before && !def.GetModExtension<DefModExtension_DMCMission>().emergency)
                {
                    Check(false, def.defName + ": a declined order pays nothing", before + " -> " + dmc.front);
                }
            }

            QuestScriptDef m1 = DefDatabase<QuestScriptDef>.GetNamed("ROCA_DMC_M1_DelayingAction");
            for (int i = 0; i < optionCount; i++)
            {
                Traverse.Create(dmc).Field("front").SetValue(500f);
                Quest quest = Issue(m1, i == 0);
                QuestPart_Choice.Choice pick = ChooseReward(quest, i);
                Reward_ROCADMC shown = pick.rewards.OfType<Reward_ROCADMC>().First();
                Reward_Items items = pick.rewards.OfType<Reward_Items>().FirstOrDefault();
                List<Thing> supplies = items?.items.ToList() ?? new List<Thing>();
                bool wantSupplies = ROCA_DMCSettingsDef.Settings.missionRewardOptions[i].supplies;
                quest.Accept(null);
                Traverse.Create(dmc).Field("front").SetValue(100f); // a worse front must not change what was agreed
                int merit = dmc.merit;
                quest.End(QuestEndOutcome.Success, sendLetter: false, playSound: false);
                Check(Math.Abs(dmc.front - 100f - shown.front) < 0.01f && dmc.merit - merit == shown.merit, "Option " + (i + 1) + ": pays what it showed",
                    "front +" + (dmc.front - 100f) + " / " + shown.front + ", merit +" + (dmc.merit - merit) + " / " + shown.merit);
                TickFor(600);
                Check(wantSupplies == supplies.Count > 0 && supplies.All(t => !t.Destroyed || t.stackCount == 0 || t.ParentHolder != null),
                    "Option " + (i + 1) + ": " + (wantSupplies ? "supplies arrive" : "no supplies"), string.Join(", ", supplies.Select(t => t.LabelCap + (t.Spawned ? " spawned" : " " + t.ParentHolder))));
            }
            Traverse.Create(dmc).Field("front").SetValue(500f);
            Quest failed = Issue(m1, false);
            ChooseReward(failed, 2);
            failed.Accept(null);
            int meritBefore = dmc.merit;
            failed.End(QuestEndOutcome.Fail, sendLetter: false, playSound: false);
            Check(dmc.front < 500f && dmc.merit == meritBefore, "A failed order only costs the front", "500 -> " + dmc.front);
            Traverse.Create(dmc).Field("front").SetValue(500f);

            // Outpost: its own payout part follows the accepted option too.
            Quest raid = IssueWithPoints(DefDatabase<QuestScriptDef>.GetNamed("ROCA_PLANOutpostAssault"));
            Reward_ROCADMC raidPick = ChooseReward(raid, 1).rewards.OfType<Reward_ROCADMC>().First();
            QuestPart_ROCADMCMissionReward payout = raid.PartsListForReading.OfType<QuestPart_ROCADMCMissionReward>().First();
            int m0 = dmc.merit;
            payout.Notify_QuestSignalReceived(new Signal(payout.inSignal));
            Check(Math.Abs(dmc.front - 500f - raidPick.front) < 0.01f && dmc.merit - m0 == raidPick.merit, "Outpost raid: pays the accepted option",
                "front +" + (dmc.front - 500f) + ", merit +" + (dmc.merit - m0));
            raid.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
            Traverse.Create(dmc).Field("front").SetValue(500f);
            Quest saved = Issue(m1, false);
            int errorsBefore = errors.Count;
            GameDataSaveLoader.SaveGame("ROCA_AutoTest_Rewards");
            Check(errors.Count == errorsBefore, "The game saves without errors while a choice is open");
            saved.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
        }

        // ---------------------------------------------------------------- long-term storage (M7) end to end

        /// <summary>
        /// Accept → containers drop uninstalled → integrity drops while not installed → install one outdoors and see
        /// the unmet conditions → skip the storage period → lifter lands → auto-load marks uninstalls → hand over → success.
        /// </summary>
        private static IEnumerable<int> LongStorageFlow(Map map, Pawn officer)
        {
            Section("Long-term storage (M7)");
            QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamedSilentFail("ROCA_DMC_M7_LongStorage");
            if (def == null)
            {
                Check(false, "ROCA_DMC_M7_LongStorage exists");
                yield break;
            }
            Slate slate = new Slate();
            slate.Set("points", 900f); // the "standard" storage standard: roofed, indoors, temperature
            slate.Set("map", map);
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
            QuestPart_ROCALongStorage part = quest.PartsListForReading.OfType<QuestPart_ROCALongStorage>().FirstOrDefault();
            Check(part != null, "The storage quest has its quest part");
            if (part == null)
            {
                yield break;
            }
            Check(!quest.description.RawText.Contains("ROCA_") && quest.description.RawText.Length > 200, "The storage order describes its conditions", part.containerDef?.defName + " x" + part.containerCount);
            ChooseReward(quest, 0);
            quest.Accept(null);
            TickFor(1200); // drop pods land and open

            List<Thing> containers = Field<List<Thing>>(part, "containers");
            Check(containers != null && containers.Count == part.containerCount, "The containers were dropped", (containers?.Count ?? 0) + " / " + part.containerCount);
            if (containers == null || containers.Count == 0)
            {
                yield break;
            }
            Check(containers.All(c => c.ParentHolder is MinifiedThing m && m.Spawned), "The containers arrive uninstalled on the map");

            CompROCAStoredCargo first = containers[0].TryGetComp<CompROCAStoredCargo>();
            TickFor(GenDate.TicksPerHour * 2);
            Check(first != null && first.integrity < 1f, "Integrity drops while a container is not installed", first?.integrity.ToStringPercent());

            // Install every container outdoors next to the officer: roofed and indoors are then unmet.
            foreach (Thing c in containers)
            {
                if (!(c.ParentHolder is MinifiedThing minified))
                {
                    continue;
                }
                if (!CellFinder.TryFindRandomCellNear(officer.Position, map, 15,
                        x => GenAdj.OccupiedRect(x, Rot4.North, c.def.size).Cells.All(y => y.InBounds(map) && y.Standable(map) && y.GetFirstBuilding(map) == null && y.GetFirstPawn(map) == null && !y.Fogged(map)),
                        out IntVec3 cell))
                {
                    continue;
                }
                Thing inner = minified.InnerThing;
                minified.GetDirectlyHeldThings().Remove(inner);
                minified.Destroy();
                GenSpawn.Spawn(inner, cell, map, Rot4.North);
            }
            Check(containers.All(c => c.Spawned), "The containers can be installed");
            List<string> unmet = first?.Violations() ?? new List<string>();
            Check(unmet.Count > 0, "Unmet conditions are reported for a container in the open", string.Join(", ", unmet));
            Find.CameraDriver.SetRootPosAndSize(containers[0].DrawPos, 10f);
            Select(containers[0]);
            foreach (int w in Shot("18_Storage_Container")) { yield return w; }

            // Variant A: a command inspector visits while the cargo sits outdoors, so the inspection fails.
            Check(part.StartInspection(map), "Variant A: a command inspector arrives");
            Pawn inspector = Field<Pawn>(part, "inspector");
            Lord inspectionLord = inspector?.GetLord();
            Check(inspector != null && inspector.Spawned && inspector.Faction == WorldComponent_DMC.Get?.Faction && inspectionLord?.LordJob is LordJob_VisitColony,
                "Variant A: the inspector belongs to the command and stays as a visitor", inspector?.kindDef?.defName + " / " + inspectionLord?.LordJob?.GetType().Name);
            if (inspector != null)
            {
                IntVec3 entered = inspector.Position;
                TickFor(GenDate.TicksPerHour * 2);
                Info("Inspector: " + entered + " -> " + inspector.Position + ", nearest container " + containers.Min(c => c.Position.DistanceTo(inspector.Position)).ToString("0")
                    + ", job " + inspector.CurJobDef?.defName + ", toil " + inspectionLord.CurLordToil?.GetType().Name);
                Check(Field<int>(part, "inspectionHours") >= 1 && Field<int>(part, "inspectionCompliantHours") == 0, "Variant A: the inspector logs hours out of standard",
                    Field<int>(part, "inspectionCompliantHours") + " / " + Field<int>(part, "inspectionHours"));
                Find.CameraDriver.SetRootPosAndSize(inspector.DrawPos, 12f);
                Select(inspector);
                foreach (int w in Shot("21_Storage_Inspector")) { yield return w; }
                float before = first.integrity;
                foreach (Pawn p in inspectionLord.ownedPawns.ToList())
                {
                    p.ExitMap(false, Rot4.North);
                }
                TickFor(300);
                Check(Field<Pawn>(part, "inspector") == null && first.integrity < before - part.inspectionPenalty + 0.02f,
                    "Variant A: a failed inspection costs integrity", before.ToStringPercent() + " -> " + first.integrity.ToStringPercent());
                Check(quest.State == QuestState.Ongoing, "Variant A: the order goes on after the inspector leaves", quest.State.ToString());
            }

            // Variant B: a raid that goes for the cargo itself.
            Faction plan = Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);
            Check(plan != null && part.TryCargoRaid(map, plan), "Variant B: a cargo raid arrives");
            List<Pawn> raiders = plan == null ? new List<Pawn>() : map.mapPawns.SpawnedPawnsInFaction(plan).Where(p => p.GetLord()?.LordJob is LordJob_AssaultThings).ToList();
            Check(raiders.Count > 0, "Variant B: the raiders are ordered to assault the cargo", raiders.Count + " raiders");
            if (raiders.Count > 0)
            {
                List<Thing> targets = Field<List<Thing>>(raiders[0].GetLord().LordJob, "things");
                Check(targets != null && containers.All(targets.Contains), "Variant B: every stored container is a target");
                Find.CameraDriver.SetRootPosAndSize(raiders[0].DrawPos, 14f);
                Select(raiders[0]);
                foreach (int w in Shot("22_Storage_CargoRaid")) { yield return w; }
            }
            foreach (Pawn p in raiders)
            {
                p.Destroy();
            }

            // Carrying a crate whole: to a chosen spot, then a carry that gets interrupted.
            WorkGiver_ROCACarryCrate giver = DefDatabase<WorkGiverDef>.GetNamedSilentFail("ROCA_CarryCrate")?.Worker as WorkGiver_ROCACarryCrate;
            Check(giver != null, "Carry: the carry work giver exists");
            Thing crate = containers[0];
            CompROCAStoredCargo crateComp = crate.TryGetComp<CompROCAStoredCargo>();
            bool FreeSpot(IntVec3 x, float minDist) => x.DistanceTo(crate.Position) > minDist
                && ROCACrateCarry.FootprintFree(map, x, crate.Rotation, crate.def.size, crate, officer)
                && !GenAdj.OccupiedRect(x, crate.Rotation, crate.def.size).Contains(officer.Position)
                && officer.CanReach(x, PathEndMode.Touch, Danger.Deadly);
            if (giver != null && CellFinder.TryFindRandomCellNear(officer.Position, map, 12, x => FreeSpot(x, 4f), out IntVec3 dest))
            {
                crateComp.OrderMove(dest, crate.Rotation);
                Check(giver.HasJobOnThing(officer, crate), "Carry: a hauler can take the move order");
                officer.jobs.TryTakeOrderedJob(giver.JobOnThing(officer, crate), JobTag.Misc);
                float slowest = 1f;
                int start = Find.TickManager.TicksGame;
                while (Find.TickManager.TicksGame - start < 6000 && !(crate.Spawned && crate.Position == dest))
                {
                    Find.TickManager.DoSingleTick();
                    slowest = Mathf.Min(slowest, ROCACrateCarry.SpeedFactor(officer));
                }
                Check(crate.Spawned && crate.Position == dest && !crateComp.HasMoveOrder, "Carry: the crate is set down whole at the chosen spot",
                    crate.Position + " / " + dest + ", " + (Find.TickManager.TicksGame - start) + " ticks");
                Check(slowest < 1f, "Carry: carrying the crate slows the hauler", "x" + slowest.ToStringPercent() + " (" + crate.GetStatValue(StatDefOf.Mass) + " kg)");

                if (CellFinder.TryFindRandomCellNear(officer.Position, map, 25, x => FreeSpot(x, 12f), out IntVec3 far))
                {
                    crateComp.OrderMove(far, crate.Rotation);
                    officer.jobs.TryTakeOrderedJob(giver.JobOnThing(officer, crate), JobTag.Misc);
                    start = Find.TickManager.TicksGame;
                    while (Find.TickManager.TicksGame - start < 3000 && officer.carryTracker.CarriedThing == null)
                    {
                        Find.TickManager.DoSingleTick();
                    }
                    bool wasCarried = officer.carryTracker.CarriedThing is MinifiedThing;
                    TickFor(60);
                    Find.CameraDriver.SetRootPosAndSize(officer.DrawPos, 10f);
                    Select(officer);
                    foreach (int w in Shot("23_Storage_Carrying")) { yield return w; }
                    officer.jobs.EndCurrentJob(Verse.AI.JobCondition.InterruptForced);
                    crateComp.CancelMove();
                    Check(wasCarried && crate.Spawned && officer.carryTracker.CarriedThing == null && crate.Position.DistanceTo(officer.Position) < 8f,
                        "Carry: an interrupted carry sets the crate down as a building", crate.Spawned ? crate.Position + " near " + officer.Position : "not spawned");
                }
            }
            else
            {
                Check(false, "Carry: found a spot to move a crate to");
            }

            // Skip the storage period.
            Traverse.Create(part).Field("storeStartTick").SetValue(Find.TickManager.TicksGame - part.storageTicks - 1);
            TickFor(1200);
            Thing lifter = Field<Thing>(part, "lifter");
            CompROCASupplyRequest pod = lifter?.TryGetComp<CompROCASupplyRequest>();
            Check(pod != null && lifter.Spawned, "The cargo lifter lands when storage ends");
            if (pod == null)
            {
                yield break;
            }
            Check(pod.requestedThings != null && pod.requestedThings.Count == containers.Count, "The lifter asks for exactly the stored containers");

            Command_Action auto = FindCommand<Command_Action>(lifter, "ROCA_SupplyPod_AutoDesignate");
            auto?.action();
            Check(containers.All(c => c.TryGetComp<CompROCAStoredCargo>()?.moveOnto == lifter), "Auto-load orders the installed crates carried aboard",
                string.Join("; ", containers.Select(c => c.Position + (c.Spawned ? " spawned" : " in " + c.ParentHolder?.GetType().Name) + (c.TryGetComp<CompROCAStoredCargo>()?.moveOnto == lifter ? " ordered" : " not ordered")))
                + " | matching " + pod.MatchingCount + ", planned " + Traverse.Create(pod).Property("MatchingPlannedCount").GetValue());
            Find.CameraDriver.SetRootPosAndSize(lifter.DrawPos, 12f);
            Select(lifter);
            foreach (int w in Shot("19_Storage_Lifter")) { yield return w; }

            // The officer carries each crate aboard, then the handover is confirmed.
            // Another hauler may already have reserved a crate, or a need may interrupt a carry: retry for a while.
            for (int round = 0; round < 60 && !pod.Satisfied; round++)
            foreach (Thing c in containers.ToList())
            {
                if (giver == null || !c.Spawned || !giver.HasJobOnThing(officer, c))
                {
                    TickFor(250);
                    continue;
                }
                officer.jobs.TryTakeOrderedJob(giver.JobOnThing(officer, c), JobTag.Misc);
                int start = Find.TickManager.TicksGame;
                while (Find.TickManager.TicksGame - start < 8000 && (c.Spawned || officer.carryTracker.CarriedThing != null))
                {
                    Find.TickManager.DoSingleTick();
                }
            }
            Check(pod.Satisfied, "The loaded containers satisfy the lifter", pod.MatchingCount + " / " + pod.requestedCount + "; " + string.Join("; ", containers.Select(c =>
                c.Position + (c.Spawned ? " spawned" : " in " + c.ParentHolder?.GetType().Name) + (c.TryGetComp<CompROCAStoredCargo>()?.HasMoveOrder == true ? " ordered" : "")
                + (c.Spawned ? ", reserved by " + (map.reservationManager.FirstRespectedReserver(c, officer)?.LabelShort ?? "-") : ""))));
            pod.Deliver();
            Check(quest.State == QuestState.EndedSuccess, "Handing over the containers completes the order", quest.State.ToString());
        }

        // ---------------------------------------------------------------- long-term storage, garrison version

        /// <summary>
        /// The non-DMC version: issued by a garrison quartermaster, letters name the garrison, the inspector is
        /// garrison, success pays the reward choice, and a failed order costs goodwill.
        /// </summary>
        private static IEnumerable<int> GarrisonLongStorageFlow(Map map)
        {
            Section("Long-term storage (garrison)");
            QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamedSilentFail("ROCA_Garrison_LongStorage");
            Faction garrison = Find.FactionManager.AllFactions.FirstOrDefault(f => f.def.defName == "ROCA_GarrisonCommand");
            if (def == null || garrison == null)
            {
                Check(false, "ROCA_Garrison_LongStorage and the garrison faction exist", (def != null) + " / " + (garrison != null));
                yield break;
            }
            Check(def.rootSelectionWeight > 0f && !def.isRootSpecial, "Garrison: the quest is in the general quest pool", def.rootSelectionWeight.ToString());

            Quest Make()
            {
                Slate slate = new Slate();
                slate.Set("points", 900f);
                slate.Set("map", map);
                Quest q = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
                // Pick the reward the way the accept dialog would, so Accept does not log an unresolved choice.
                foreach (QuestPart_Choice choice in q.PartsListForReading.OfType<QuestPart_Choice>().ToList())
                {
                    if (choice.choices.Count >= 2)
                    {
                        choice.Choose(choice.choices[0]);
                    }
                }
                return q;
            }

            // Success: reward choice paid on handover.
            Quest quest = Make();
            QuestPart_ROCALongStorage part = quest.PartsListForReading.OfType<QuestPart_ROCALongStorage>().FirstOrDefault();
            Check(part != null && part.issuer == garrison && !part.successSignal.NullOrEmpty() && !part.failSignal.NullOrEmpty(),
                "Garrison: the order is issued by the garrison", part?.issuer?.Name);
            if (part == null)
            {
                yield break;
            }
            string desc = quest.description.RawText;
            Check(!desc.Contains("ROCA_") && !desc.Contains("[") && desc.Contains(garrison.Name), "Garrison: the description names the garrison and resolves", desc.Length + " chars");
            Check(quest.PartsListForReading.OfType<QuestPart_Choice>().Any(c => c.inSignalChoiceUsed == part.successSignal || c.choices.Count > 0),
                "Garrison: the order offers a reward choice");
            Check(quest.PartsListForReading.OfType<QuestPart_FactionGoodwillChange>().Any(g => g.inSignal == part.failSignal && g.faction == garrison && g.change < 0),
                "Garrison: failing the order costs garrison goodwill");
            quest.Accept(null);
            TickFor(1200);
            List<Thing> containers = Field<List<Thing>>(part, "containers");
            Check(containers != null && containers.Count == part.containerCount, "Garrison: the containers were dropped", (containers?.Count ?? 0) + " / " + part.containerCount);
            if (containers == null || containers.Count == 0)
            {
                yield break;
            }
            Letter arrived = Find.LetterStack.LettersListForReading.LastOrDefault(l => l is ChoiceLetter c && c.quest == quest);
            Check(arrived is ChoiceLetter cl && cl.Text.RawText.Contains(garrison.Name) && !cl.Text.RawText.Contains("Defense Mobilization"),
                "Garrison: the arrival letter names the garrison");

            Check(part.StartInspection(map), "Garrison: an inspector arrives");
            Pawn inspector = Field<Pawn>(part, "inspector");
            Check(inspector != null && inspector.Faction == garrison, "Garrison: the inspector is from the garrison", inspector?.Faction?.Name);
            if (inspector != null)
            {
                foreach (Pawn p in inspector.GetLord()?.ownedPawns.ToList() ?? new List<Pawn> { inspector })
                {
                    p.ExitMap(false, Rot4.North);
                }
                TickFor(300);
            }

            // Loading dock: built before pickup, so the lifter lands on its pad and the dock crew loads the apron.
            CompROCALoadingDock dock = null;
            foreach (int w in BuildLoadingDock(map, d => dock = d)) { yield return w; }

            Traverse.Create(part).Field("storeStartTick").SetValue(Find.TickManager.TicksGame - part.storageTicks - 1);
            // Someone standing on the pad at touchdown must not push the lifter off it.
            Pawn standIn = map.mapPawns.FreeColonistsSpawned.First();
            for (int t = 0; t < 1200; t++)
            {
                if (dock != null && Field<Thing>(part, "lifter")?.Spawned != true)
                {
                    standIn.Position = dock.PadCenter;
                }
                Find.TickManager.DoSingleTick();
            }
            Thing lifter = Field<Thing>(part, "lifter");
            CompROCASupplyRequest pod = lifter?.TryGetComp<CompROCASupplyRequest>();
            Check(pod != null, "Garrison: the cargo lifter lands when storage ends");
            if (pod == null)
            {
                yield break;
            }
            bool onDock = dock != null && lifter.Position == dock.PadCenter;
            if (dock != null)
            {
                Check(onDock && standIn.Spawned && !lifter.OccupiedRect().Contains(standIn.Position), "Dock: a pawn on the pad is moved aside", standIn.Position.ToString());
                Check(onDock, "Dock: the lifter lands on the dock pad", lifter.Position + " / pad " + dock.PadCenter);
            }
            if (onDock)
            {
                // Set the crates down on the apron: installed where one fits, otherwise uninstalled.
                CellRect pad = dock.PadRect;
                CellRect apron = dock.ApronRect;
                int installed = 0;
                foreach (Thing c in containers)
                {
                    Thing inner = c;
                    if (c.ParentHolder is MinifiedThing m)
                    {
                        if (m.Spawned) { m.DeSpawn(); }
                        m.GetDirectlyHeldThings().Remove(inner);
                        m.Destroy();
                    }
                    else if (c.Spawned)
                    {
                        c.DeSpawn();
                    }
                    IntVec3 spot = IntVec3.Invalid;
                    Rot4 rot = Rot4.North;
                    foreach (Rot4 r in new[] { Rot4.North, Rot4.East })
                    {
                        spot = apron.Cells.FirstOrDefault(x => GenAdj.OccupiedRect(x, r, inner.def.size).Cells.All(y => apron.Contains(y) && !pad.Contains(y))
                            && ROCACrateCarry.FootprintFree(map, x, r, inner.def.size));
                        if (spot.IsValid && apron.Contains(spot))
                        {
                            rot = r;
                            break;
                        }
                        spot = IntVec3.Invalid;
                    }
                    if (spot.IsValid)
                    {
                        GenSpawn.Spawn(inner, spot, map, rot);
                        installed++;
                    }
                    else
                    {
                        GenPlace.TryPlaceThing(inner.MakeMinified(), apron.Cells.First(x => !pad.Contains(x) && x.Standable(map)), map, ThingPlaceMode.Near);
                    }
                }
                Check(containers.All(c => apron.Contains((c.ParentHolder is MinifiedThing mm ? (Thing)mm : c).Position)), "Dock: the crates are set down on the apron",
                    installed + " installed, " + (containers.Count - installed) + " uninstalled");
                Find.CameraDriver.SetRootPosAndSize(lifter.DrawPos, 14f);
                Select(dock.parent);
                foreach (int w in Shot("24_Storage_LoadingDock")) { yield return w; }
                int start = Find.TickManager.TicksGame;
                while (!pod.Satisfied && Find.TickManager.TicksGame - start < dock.Props.loadIntervalTicks * (containers.Count + 2))
                {
                    Find.TickManager.DoSingleTick();
                }
                Check(pod.Satisfied, "Dock: the dock crew loads the crates from the apron", pod.MatchingCount + " / " + pod.requestedCount + " in " + (Find.TickManager.TicksGame - start) + " ticks");
            }
            if (!pod.Satisfied)
            {
                foreach (Thing c in containers)
                {
                    Thing outer = c.ParentHolder is MinifiedThing m ? (Thing)m : c.Spawned ? c.MakeMinified() : c;
                    if (outer.Spawned)
                    {
                        outer.DeSpawn();
                    }
                    if (outer.ParentHolder != pod.GetDirectlyHeldThings())
                    {
                        pod.GetDirectlyHeldThings().TryAdd(outer);
                    }
                }
            }
            int podsBefore = map.listerThings.ThingsOfDef(ThingDefOf.DropPodIncoming).Count;
            int goodwillBefore = garrison.PlayerGoodwill;
            pod.Deliver();
            int podsAfter = map.listerThings.ThingsOfDef(ThingDefOf.DropPodIncoming).Count;
            Check(quest.State == QuestState.EndedSuccess, "Garrison: handing over completes the order", quest.State.ToString());
            Check(podsAfter > podsBefore || garrison.PlayerGoodwill > goodwillBefore, "Garrison: the reward is paid",
                "reward pods " + podsBefore + " -> " + podsAfter + ", goodwill " + goodwillBefore + " -> " + garrison.PlayerGoodwill);
            if (onDock)
            {
                // Wait for the leaving skyfaller to clear the pad.
                int liftoff = Find.TickManager.TicksGame;
                while (Find.TickManager.TicksGame - liftoff < 2500 && dock.PadCenter.GetThingList(map).Any(t => t is Skyfaller))
                {
                    Find.TickManager.DoSingleTick();
                }
                Check(!dock.PadCenter.GetThingList(map).Any(t => t.def.defName == "ROCA_SupplyLifterPlatform") && dock.PadBlockedReason() == null,
                    "Dock: the lifter leaves no platform and the pad is clear again", dock.PadBlockedReason());
            }
            TickFor(600);

            // Failure: a destroyed container ends the order and costs goodwill.
            Quest failQuest = Make();
            QuestPart_ROCALongStorage failPart = failQuest.PartsListForReading.OfType<QuestPart_ROCALongStorage>().FirstOrDefault();
            failQuest.Accept(null);
            TickFor(1200);
            List<Thing> failContainers = failPart == null ? null : Field<List<Thing>>(failPart, "containers");
            if (failContainers == null || failContainers.Count == 0)
            {
                Check(false, "Garrison: the second order dropped its containers");
                yield break;
            }
            int before = garrison.PlayerGoodwill;
            Thing victim = failContainers[0].ParentHolder is MinifiedThing vm ? (Thing)vm : failContainers[0];
            victim.Destroy();
            TickFor(500);
            Check(failQuest.State == QuestState.EndedFailed && garrison.PlayerGoodwill < before, "Garrison: a lost container fails the order and costs goodwill",
                failQuest.State + ", goodwill " + before + " -> " + garrison.PlayerGoodwill);
            foreach (Thing t in failContainers.Skip(1))
            {
                Thing o = t.ParentHolder is MinifiedThing om ? (Thing)om : t;
                if (!o.Destroyed)
                {
                    o.Destroy();
                }
            }
        }

        /// <summary>Builds a loading dock near the colonists where its pad is clear, and checks the pad rules.</summary>
        private static IEnumerable<int> BuildLoadingDock(Map map, System.Action<CompROCALoadingDock> result)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("ROCA_LoadingDock");
            CompProperties_ROCALoadingDock props = def?.GetCompProperties<CompProperties_ROCALoadingDock>();
            Check(props != null, "Dock: the loading dock exists");
            if (props == null)
            {
                yield break;
            }
            IntVec3 near = map.mapPawns.FreeColonistsSpawned.FirstOrDefault()?.Position ?? map.Center;
            bool Fits(IntVec3 x)
            {
                if (!x.Standable(map) || x.GetFirstBuilding(map) != null || x.Roofed(map))
                {
                    return false;
                }
                CellRect apron = CompROCALoadingDock.PadRectFor(x, Rot4.North, props).ExpandedBy(props.apronWidth);
                return apron.Cells.All(y => y.InBounds(map) && y.Standable(map) && !y.Roofed(map) && !y.Fogged(map) && y.GetFirstBuilding(map) == null && y.GetFirstPawn(map) == null
                    && !y.GetThingList(map).Any(t => t.def.category == ThingCategory.Item));
            }
            if (!CellFinder.TryFindRandomCellNear(near, map, 40, Fits, out IntVec3 cell))
            {
                Check(false, "Dock: found room for a loading dock");
                yield break;
            }
            Thing mast = GenSpawn.Spawn(ThingMaker.MakeThing(def), cell, map, Rot4.North);
            mast.SetFaction(Faction.OfPlayer);
            CompROCALoadingDock dock = mast.TryGetComp<CompROCALoadingDock>();
            Check(dock.PadBlockedReason() == null && CompROCALoadingDock.TryFindLandingCell(map, out IntVec3 landing) && landing == dock.PadCenter,
                "Dock: a clear pad is offered as the landing spot", dock.PadBlockedReason());
            IntVec3 corner = dock.PadRect.Cells.First();
            map.roofGrid.SetRoof(corner, RoofDefOf.RoofConstructed);
            Check(dock.PadBlockedReason() != null, "Dock: a roofed pad is not used", dock.PadBlockedReason());
            map.roofGrid.SetRoof(corner, null);
            Check(!dock.parent.GetInspectString().NullOrEmpty() && !dock.parent.GetInspectString().Contains("ROCA_"), "Dock: the inspect string reads", dock.parent.GetInspectString());
            result(dock);
        }

        private static T Field<T>(object obj, string name) => Traverse.Create(obj).Field(name).GetValue<T>();

        // ---------------------------------------------------------------- UI helpers

        /// <summary>Lets the current UI draw, then captures the screen to Screenshots/&lt;name&gt;.png.</summary>
        private static IEnumerable<int> Shot(string name, double settleSeconds = 2.0)
        {
            // Frames and wall time both: an unfocused window is presented at a low rate, so a frame count
            // alone can capture what the window showed a step earlier.
            Stopwatch settle = Stopwatch.StartNew();
            for (int i = 0; i < SettleFrames || settle.Elapsed.TotalSeconds < settleSeconds; i++)
            {
                yield return 1;
            }
            string path = ShotPath(name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            shots.Add(name);
            // Captured through Windows on a worker thread (see WindowCapture); the game keeps drawing meanwhile.
            // PrintWindow hands back DWM's last copy of the window and asks it to refresh, so the first call
            // only primes it: capture once, let the window present again, then capture for real.
            for (int pass = 0; pass < 2; pass++)
            {
                shotResult = null;
                System.Threading.Tasks.Task.Run(() =>
                {
                    try
                    {
                        shotResult = WindowCapture.CaptureToPng(path);
                    }
                    catch (Exception ex)
                    {
                        shotResult = ex.GetType().Name + ": " + ex.Message;
                    }
                });
                for (int i = 0; i < 120 && shotResult == null; i++)
                {
                    yield return 5;
                }
                if (pass == 0)
                {
                    Stopwatch again = Stopwatch.StartNew();
                    for (int i = 0; i < 10 || again.Elapsed.TotalSeconds < 1.0; i++)
                    {
                        yield return 1;
                    }
                }
            }
            bool ok = shotResult != null && shotResult.StartsWith("ok:") && File.Exists(path);
            Info("Screenshot " + name + ".png" + (ok ? " (" + shotResult.Substring(3) + ")" : " NOT WRITTEN: " + (shotResult ?? "capture timed out")));
            yield return 5;
        }

        private static volatile string shotResult;

        /// <summary>
        /// Float menus open at the mouse and vanish once it is far away; the real cursor is not over the
        /// unattended game window, so keep the menu open and put it in the middle of the screen.
        /// </summary>
        private static void PinFloatMenu()
        {
            FloatMenu menu = Find.WindowStack.WindowOfType<FloatMenu>();
            if (menu == null)
            {
                return;
            }
            menu.vanishIfMouseDistant = false;
            menu.windowRect.x = (UI.screenWidth - menu.windowRect.width) / 2f;
            menu.windowRect.y = (UI.screenHeight - menu.windowRect.height) / 2f;
        }

        private static void Select(Thing thing)
        {
            Find.Selector.ClearSelection();
            Find.Selector.Select(thing, playSound: false, forceDesignatorDeselect: false);
        }

        /// <summary>Unlock rule, the ground's three commands, and a real ceremony held on it.</summary>
        private static IEnumerable<int> AssemblyGroundSection(Map map, Pawn officer)
        {
            Section("Assembly ground");
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("ROCA_AssemblyGround");
            Check(def != null && def.size == new IntVec2(5, 5), "The assembly ground def exists and is 5x5");
            if (def == null)
            {
                yield break;
            }

            Designator_Build designator = new Designator_Build(def);
            Check(designator.Visible, "The assembly ground can be built while the colony has a soldier");
            List<(Pawn pawn, Hediff_ROCARank record)> records = ROCARankUtil.AllSoldiers().ToList()
                .Select(p => (p, ROCARankUtil.RankHediff(p))).ToList();
            List<(ROCA_RankDef rank, ROCA_BranchDef branch)> saved = records.Select(r => (r.record.rank, r.record.branch)).ToList();
            foreach ((Pawn pawn, Hediff_ROCARank record) in records)
            {
                record.rank = null;
            }
            Check(!designator.Visible, "The assembly ground is hidden while the colony has no soldier");
            for (int i = 0; i < records.Count; i++)
            {
                records[i].record.rank = saved[i].rank;
            }

            if (!CellFinder.TryFindRandomCellNear(officer.Position, map, 30,
                c => CellRect.CenteredOn(c, 3).Cells.All(x => x.InBounds(map) && x.Standable(map) && !x.Fogged(map) && x.GetFirstBuilding(map) == null)
                    && officer.CanReach(c, Verse.AI.PathEndMode.OnCell, Danger.Some), out IntVec3 cell))
            {
                Check(false, "Found room for the assembly ground");
                yield break;
            }
            Thing ground = ThingMaker.MakeThing(def);
            ground.SetFactionDirect(Faction.OfPlayer);
            GenSpawn.Spawn(ground, cell, map);
            Find.CameraDriver.SetRootPosAndSize(ground.DrawPos, 12f);
            Select(ground);
            yield return SettleFrames;
            Command_Action promote = FindCommand<Command_Action>(ground, "ROCA_Promote");
            Command_Action discharge = FindCommand<Command_Action>(ground, "ROCA_Discharge");
            Check(promote != null && !promote.Disabled, "The ground has a usable Promote command");
            Check(FindCommand<Command_Action>(ground, "ROCA_Ceremony_Gizmo") != null, "The ground has the ceremony command");
            Check(discharge != null && !discharge.Disabled, "The ground has a usable Discharge command");
            foreach (int w in Shot("05a_AssemblyGround")) { yield return w; }

            string officerName = officer.LabelShort;
            foreach ((string key, string shot) in new[] { ("ROCA_Promote", "05_FloatMenu_Promote"), ("ROCA_Discharge", "08_Dialog_DischargeConfirm") })
            {
                FindCommand<Command_Action>(ground, key)?.action();
                PinFloatMenu();
                FloatMenu roster = Find.WindowStack.WindowOfType<FloatMenu>();
                FloatMenuOption entry = FloatMenuOptions(roster).FirstOrDefault(o => o.Label.StartsWith(officerName));
                Check(entry != null, key + ": the roster lists the officer");
                foreach (int w in Shot(shot + "_Roster")) { yield return w; }
                CloseAll<FloatMenu>();
                entry?.action();
                PinFloatMenu();
                Check(key == "ROCA_Promote" ? Find.WindowStack.IsOpen<FloatMenu>() : Find.WindowStack.IsOpen<Dialog_MessageBox>(),
                    key + ": choosing the officer opens the next step");
                foreach (int w in Shot(shot)) { yield return w; }
                CloseAll<FloatMenu>();
                CloseAll<Dialog_MessageBox>();
            }

            // A ceremony started from the ground takes place on it.
            List<Pawn> others = map.mapPawns.FreeColonistsSpawned.Where(p => p != officer && ROCARankUtil.IsSoldier(p)).ToList();
            ROCA_RankDef target = ROCARankUtil.RanksAscending.LastOrDefault(r => r.track == ROCARankTrack.Officer && r.rankOrder < ROCARankUtil.GetRank(officer).rankOrder)
                ?? ROCARankUtil.RanksAscending.First(r => r.track == ROCARankTrack.Officer);
            Pawn candidate = others.FirstOrDefault(p => p.CanReach(cell, Verse.AI.PathEndMode.OnCell, Danger.Some));
            if (candidate == null)
            {
                Check(false, "Found a candidate for the ceremony");
                yield break;
            }
            ROCACeremonyUtil.BeginFlow(candidate, target, null, ground, officer);
            PromotionCeremony ceremony = ROCACeremonyUtil.CeremonyOf(candidate);
            CellRect rect = ground.OccupiedRect();
            Check(ceremony != null && rect.Contains(ceremony.spot) && rect.Contains(ceremony.candidateCell),
                "The ceremony places the presider and the candidate on the ground");
            for (int i = 0; ceremony != null && i < 30 && officer.Position != ceremony.spot; i++)
            {
                TickFor(100);
                yield return 1;
            }
            Check(ceremony != null && officer.Position == ceremony.spot, "The presider reaches the ground");
            if (ceremony != null)
            {
                TickFor(300);
                Check(candidate.Position == ceremony.candidateCell, "The candidate stands on the ground before the presider");
                List<Pawn> attendees = ceremony.attendees.ToList();
                Check(attendees.Count > 0 && attendees.All(p => rect.Contains(p.Position)), "The attendees fall in on the ground",
                    string.Join(", ", attendees.Select(p => p.LabelShort + " " + (p.Position - cell))));
                Find.Selector.ClearSelection();
                // Drawn positions only catch up with real ones while the game runs; the test ticks it while paused.
                foreach (Pawn p in attendees.Concat(new[] { officer, candidate }))
                {
                    p.Drawer.tweener.ResetTweenedPosToRoot();
                }
                foreach (int w in Shot("05b_AssemblyGround_Ceremony")) { yield return w; }
                ROCACeremonyUtil.Comp(map).Cancel(ceremony, "autotest");
            }
            foreach (int w in CeremonyWindowSection(map, officer, candidate, ground)) { yield return w; }
            foreach (int w in ConferralSection(map, officer, candidate, ground)) { yield return w; }
            Select(officer);
        }

        /// <summary>The ritual-style planning window, from the ground's command through to the rank being conferred.</summary>
        private static IEnumerable<int> CeremonyWindowSection(Map map, Pawn officer, Pawn candidate, Thing ground)
        {
            Section("Promotion ceremony window");
            ROCA_RankDef captain = DefDatabase<ROCA_RankDef>.GetNamed("ROCA_Rank_Captain");
            ROCA_RankDef target = DefDatabase<ROCA_RankDef>.GetNamed("ROCA_Rank_FirstLieutenant");
            ROCA_RankDef lieutenant = DefDatabase<ROCA_RankDef>.GetNamed("ROCA_Rank_Lieutenant");
            ROCA_RankDef officerRank = ROCARankUtil.GetRank(officer), candidateRank = ROCARankUtil.GetRank(candidate);
            ROCA_BranchDef officerBranch = ROCARankUtil.GetBranch(officer), candidateBranch = ROCARankUtil.GetBranch(candidate);
            WorldComponent_DMC dmc = WorldComponent_DMC.Get;
            ROCA_CooperationLevelDef level = dmc.level;
            (int soldiers, float days, List<ROCA_SkillReq> skills, int billet) saved =
                (target.requiredColonySoldiers, target.minYearsInPreviousRank, target.skillRequirements, target.billetSoldiersPer);

            List<ROCA_SkillReq> branchSkills = officerBranch.skillRequirements;
            Pawn second = map.mapPawns.FreeColonistsSpawned.First(p => p != officer && p != candidate && ROCARankUtil.IsSoldier(p));
            ROCA_RankDef secondRank = ROCARankUtil.GetRank(second);
            ROCA_BranchDef secondBranch = ROCARankUtil.GetBranch(second);

            // Make exactly two soldiers eligible: lieutenants, with a captain to preside.
            officerBranch.skillRequirements = new List<ROCA_SkillReq>();
            target.requiredColonySoldiers = 0;
            target.minYearsInPreviousRank = 0f;
            target.skillRequirements = new List<ROCA_SkillReq>();
            target.billetSoldiersPer = 0;
            dmc.level = DefDatabase<ROCA_CooperationLevelDef>.AllDefsListForReading.OrderByDescending(l => l.level).First();
            ROCARankUtil.SetRank(officer, captain, officerBranch);
            ROCARankUtil.SetRank(candidate, lieutenant, officerBranch);
            ROCARankUtil.SetRank(second, lieutenant, officerBranch);
            List<string> blockers = ROCARankUtil.FullBlockers(candidate, ROCARankUtil.PromotionOptions(candidate).First(), out ROCARankUtil.PromotionRoute route);
            Check(blockers.Count == 0 && route == ROCARankUtil.PromotionRoute.Ceremony, "The test candidate qualifies for a ceremony", string.Join("; ", blockers) + " " + route);

            Select(ground);
            yield return 45;
            Command_Action command = FindCommand<Command_Action>(ground, "ROCA_Ceremony_Gizmo");
            Check(command != null && !command.Disabled, "The ceremony command is enabled with an eligible soldier", command?.disabledReason);
            command?.action();
            Dialog_PromotionCeremony dialog = Find.WindowStack.WindowOfType<Dialog_PromotionCeremony>();
            Check(dialog != null, "The ceremony command opens the planning window");
            if (dialog != null)
            {
                CeremonyAssignments a = dialog.Assignments;
                Check(a.Presider == officer && a.Candidate == candidate && a.Option.rank == target, "The window fills in the presider, candidate and rank",
                    a.Presider?.LabelShort + " / " + a.Candidate?.LabelShort + " / " + a.Option.rank?.defName);
                Check(a.SpectatorsForReading.Count > 1, "Off-duty soldiers are in formation by default", a.SpectatorsForReading.Count.ToString());
                Check(dialog.CanBegin, "The ceremony can begin");
                foreach (int w in Shot("05c_CeremonyWindow")) { yield return w; }

                // Swap in the other lieutenant, then the captain (who qualifies for nothing), and back.
                a.RemoveParticipant(candidate);
                Check(a.TryAssign(second, a.candidateRole, out _), "The other lieutenant can be the candidate");
                a.Reconcile();
                Check(a.Candidate == second && a.Presider == officer && a.Option.rank == target && dialog.CanBegin, "Swapping the candidate keeps a valid plan");
                Check(a.PawnNotAssignableReason(officer, a.candidateRole) != null, "The presider does not qualify as candidate", a.PawnNotAssignableReason(officer, a.candidateRole));
                a.RemoveParticipant(second);
                Check(a.TryAssign(candidate, a.candidateRole, out _) && a.TryAssignSpectate(second), "The first candidate can be put back");
                a.Reconcile();

                Pawn trooper = a.SpectatorsForReading.Last(p => p != second);
                Check(a.PawnNotAssignableReason(trooper, a.presiderRole) != null && !a.TryAssign(trooper, a.candidateRole, out _),
                    "A trooper can take neither role", a.PawnNotAssignableReason(trooper, a.presiderRole) + " / " + a.PawnNotAssignableReason(trooper, a.candidateRole));
                a.RemoveParticipant(trooper);
                a.RemoveParticipant(officer);
                foreach (int w in Shot("05d_CeremonyWindow_NoPresider")) { yield return w; }
                Check(!dialog.CanBegin && a.Presider == null, "Clearing the presider blocks the start and stays cleared");
                dialog.OnAcceptKeyPressed();
                Check(Find.WindowStack.IsOpen<Dialog_PromotionCeremony>() && ROCACeremonyUtil.CeremonyOf(candidate) == null, "The accept key does not start a blocked ceremony");
                Check(a.TryAssign(officer, a.presiderRole, out _) && dialog.CanBegin, "Assigning the presider again allows it");

                List<Pawn> chosen = a.SpectatorsForReading.ToList();
                dialog.OnAcceptKeyPressed();
                PromotionCeremony ceremony = ROCACeremonyUtil.CeremonyOf(candidate);
                Check(!Find.WindowStack.IsOpen<Dialog_PromotionCeremony>() && ceremony != null, "Starting closes the window and begins the ceremony");
                Check(ceremony != null && ceremony.presider == officer && ceremony.attendees.SetsEqual(chosen), "Only the chosen soldiers attend");
                for (int i = 0; i < 60 && ROCACeremonyUtil.CeremonyOf(candidate) != null; i++)
                {
                    TickFor(100);
                    yield return 1;
                }
                Check(ROCARankUtil.GetRank(candidate) == target, "The finished ceremony confers the rank", ROCARankUtil.GetRank(candidate)?.defName);
                Check(candidate.relations.DirectRelationExists(ROCA_DefOf.ROCA_Relation_Mentor, officer), "The presider becomes the candidate's superior");
                CloseAll<Dialog_PromotionCeremony>();
            }

            (target.requiredColonySoldiers, target.minYearsInPreviousRank, target.skillRequirements, target.billetSoldiersPer) = saved;
            officerBranch.skillRequirements = branchSkills;
            dmc.level = level;
            ROCARankUtil.SetRank(second, secondRank, secondBranch);
            ROCARankUtil.SetRank(officer, officerRank, officerBranch);
            ROCARankUtil.SetRank(candidate, candidateRank, candidateBranch);
        }

        /// <summary>The unit's senior officer is promoted by one flown in from headquarters: once to the end, once attacked.</summary>
        private static IEnumerable<int> ConferralSection(Map map, Pawn officer, Pawn candidate, Thing ground)
        {
            Section("Conferral by headquarters");
            ROCA_RankDef target = DefDatabase<ROCA_RankDef>.GetNamed("ROCA_Rank_FirstLieutenant");
            ROCA_RankDef lieutenant = DefDatabase<ROCA_RankDef>.GetNamed("ROCA_Rank_Lieutenant");
            ROCA_RankDef officerRank = ROCARankUtil.GetRank(officer), candidateRank = ROCARankUtil.GetRank(candidate);
            ROCA_BranchDef officerBranch = ROCARankUtil.GetBranch(officer), candidateBranch = ROCARankUtil.GetBranch(candidate);
            WorldComponent_DMC dmc = WorldComponent_DMC.Get;
            ROCA_CooperationLevelDef level = dmc.level;
            (int soldiers, float days, List<ROCA_SkillReq> skills, int billet) saved =
                (target.requiredColonySoldiers, target.minYearsInPreviousRank, target.skillRequirements, target.billetSoldiersPer);
            List<ROCA_SkillReq> branchSkills = officerBranch.skillRequirements;

            // Two lieutenants and nobody above them.
            officerBranch.skillRequirements = new List<ROCA_SkillReq>();
            target.requiredColonySoldiers = 0;
            target.minYearsInPreviousRank = 0f;
            target.skillRequirements = new List<ROCA_SkillReq>();
            target.billetSoldiersPer = 0;
            dmc.level = DefDatabase<ROCA_CooperationLevelDef>.AllDefsListForReading.OrderByDescending(l => l.level).First();
            ROCARankUtil.SetRank(officer, lieutenant, officerBranch);

            foreach (bool attack in new[] { false, true })
            {
                string run = attack ? "Attacked visit: " : "Visit: ";
                ROCARankUtil.SetRank(candidate, lieutenant, officerBranch);
                ROCARankUtil.PromotionOption option = ROCARankUtil.PromotionOptions(candidate).First();
                List<string> blockers = ROCARankUtil.FullBlockers(candidate, option, out ROCARankUtil.PromotionRoute route);
                Check(blockers.Count == 0 && route == ROCARankUtil.PromotionRoute.Conferral, run + "with nobody above the new rank, headquarters confers it",
                    string.Join("; ", blockers) + " " + route);
                ROCARankUtil.ExecutePromotion(candidate, option, route, ground);
                QuestPart_ROCAConferral part = ROCAConferralUtil.Open().FirstOrDefault(c => c.candidate == candidate);
                Check(part != null && ROCARankUtil.GetRank(candidate) == lieutenant, run + "the promotion becomes a quest and is not granted yet");
                if (part == null)
                {
                    break;
                }
                Quest quest = part.quest;
                Pawn visitor = part.officer;
                Check(ROCAConferralUtil.CanRequest(candidate).Accepted == false, run + "a second request is refused", ROCAConferralUtil.CanRequest(candidate).Reason);
                Check(ROCARankUtil.GetRank(visitor).rankOrder > target.rankOrder, run + "the officer outranks the new rank", ROCARankUtil.GetRank(visitor).defName);
                AcceptanceReport can = quest.PartsListForReading.OfType<QuestPart_ROCAConferralRequirements>().First().CanAccept();
                Check(can.Accepted, run + "the quest can be accepted", can.Reason);
                if (!attack)
                {
                    Check(!quest.description.Resolve().Contains("[") && !quest.description.Resolve().Contains("ROCA_"), "The quest text resolves", quest.name);
                    Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Quests, playSound: false);
                    (MainButtonDefOf.Quests.TabWindow as MainTabWindow_Quests)?.Select(quest);
                    foreach (int w in Shot("05e_Conferral_Quest")) { yield return w; }
                    Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
                }

                quest.Accept(officer);
                for (int i = 0; i < 80 && !(part.OfficerWaiting && part.party.All(p => p.Spawned && p.Position.DistanceTo(ground.Position) < 10f)); i++)
                {
                    TickFor(100);
                    yield return 1;
                }
                Check(part.OfficerWaiting && part.party.All(p => p.Spawned && p.Position.DistanceTo(ground.Position) < 10f), run + "the party lands and gathers at the ground",
                    string.Join(", ", part.party.Select(p => p.kindDef.defName + (p.Spawned ? " " + (p.Position - ground.Position) : " unspawned"))));
                Thing shuttle = part.Shuttle;
                Check(shuttle != null && shuttle.Spawned && !shuttle.OccupiedRect().Overlaps(ground.OccupiedRect()), run + "the transport stands clear of the ground");
                if (!part.OfficerWaiting)
                {
                    quest.End(QuestEndOutcome.Fail, sendLetter: false);
                    break;
                }

                if (attack)
                {
                    float front = dmc.front;
                    visitor.TakeDamage(new DamageInfo(DamageDefOf.Blunt, 1f, instigator: officer));
                    TickFor(30);
                    Check(quest.State == QuestState.EndedFailed, run + "harming the officer fails the quest", quest.State.ToString());
                    Check(dmc.front < front, run + "headquarters pulls support from the front", front + " -> " + dmc.front);
                }
                else
                {
                    string label = "ROCA_Conferral_Begin".Translate(candidate.LabelShort);
                    Check(visitor.GetGizmos().OfType<Command_Action>().Any(c => c.defaultLabel == label && !c.Disabled), "The visiting officer offers the ceremony");
                    Select(ground);
                    Find.CameraDriver.SetRootPosAndSize(ground.DrawPos, 14f);
                    foreach (int w in Shot("05f_Conferral_Waiting")) { yield return w; }
                    int errorsBefore = errors.Count;
                    GameDataSaveLoader.SaveGame("ROCA_AutoTest_Conferral");
                    Check(errors.Count == errorsBefore, "The game saves without errors while the officer waits");

                    ground.GetGizmos().OfType<Command_Action>().FirstOrDefault(c => c.defaultLabel == label)?.action();
                    Dialog_PromotionCeremony dialog = Find.WindowStack.WindowOfType<Dialog_PromotionCeremony>();
                    Check(dialog != null, "The assembly ground opens the planning window for the conferral");
                    if (dialog != null)
                    {
                        CeremonyAssignments a = dialog.Assignments;
                        a.RemoveParticipant(visitor);
                        a.TryAssignSpectate(candidate);
                        Check(a.Presider == visitor && a.Candidate == candidate && a.Option.rank == target, "The presider and candidate are fixed by the order");
                        Check(!a.TryAssign(officer, a.presiderRole, out _) && a.PawnSpectating(officer), "Everyone else can only attend", a.PawnNotAssignableReason(officer, a.presiderRole));
                        Check(dialog.CanBegin, "The conferral can begin");
                        foreach (int w in Shot("05g_Conferral_Window")) { yield return w; }
                        dialog.OnAcceptKeyPressed();
                        CloseAll<Dialog_PromotionCeremony>();
                    }
                    for (int i = 0; i < 80 && quest.State == QuestState.Ongoing; i++)
                    {
                        TickFor(100);
                        yield return 1;
                    }
                    Check(ROCARankUtil.GetRank(candidate) == target, "The visiting officer confers the rank", ROCARankUtil.GetRank(candidate)?.defName);
                    Check(quest.State == QuestState.EndedSuccess, "The quest succeeds", quest.State.ToString());
                    Check(candidate.relations.DirectRelationExists(ROCA_DefOf.ROCA_Relation_Mentor, visitor), "The visiting officer becomes the candidate's superior");
                }
                for (int i = 0; i < 80 && (part.party.Any(p => p.Spawned) || shuttle.Spawned); i++)
                {
                    TickFor(100);
                    yield return 1;
                }
                Check(!part.party.Any(p => p.Spawned) && !shuttle.Spawned && part.party.All(p => !p.Dead), run + "the party boards and flies out");
            }

            (target.requiredColonySoldiers, target.minYearsInPreviousRank, target.skillRequirements, target.billetSoldiersPer) = saved;
            officerBranch.skillRequirements = branchSkills;
            dmc.level = level;
            ROCARankUtil.SetRank(officer, officerRank, officerBranch);
            ROCARankUtil.SetRank(candidate, candidateRank, candidateBranch);
        }

        /// <summary>Crossing between soldier, NCO and officer goes through the training quest: request, board, course, graduation.</summary>
        private static IEnumerable<int> TrainingSection(Map map, Pawn trainee, WorldComponent_DMC dmc)
        {
            Section("Promotion training");
            int Tier(ROCA_RankDef r) => r.track == ROCARankTrack.Officer ? 2 : r.rankOrder >= 3 ? 1 : 0;
            foreach (ROCA_RankDef to in DefDatabase<ROCA_RankDef>.AllDefs.Where(r => r.promoteFrom.Any(f => Tier(f) != Tier(r))))
            {
                Check(ROCAOfficerTrainingUtil.RequiresTraining(to), to.defName + " needs a course", string.Join(", ", to.promoteFrom.Select(f => f.LabelCap)));
            }
            Check(!ROCAOfficerTrainingUtil.RequiresTraining(DefDatabase<ROCA_RankDef>.GetNamed("ROCA_Rank_Sergeant")), "Promotion within the NCO tier needs no course");

            Faction garrison = QuestNode_Root_ROCAOfficerTraining.Config.Command;
            Info("Garrison relation: " + garrison?.PlayerRelationKind);
            if (garrison != null && garrison.HostileTo(Faction.OfPlayer))
            {
                garrison.TryAffectGoodwillWith(Faction.OfPlayer, 200, false, false);
            }
            ROCA_CooperationLevelDef level = dmc.level;
            dmc.level = DefDatabase<ROCA_CooperationLevelDef>.AllDefsListForReading.OrderByDescending(l => l.level).First();
            ROCA_RankDef oldRank = ROCARankUtil.GetRank(trainee);
            ROCA_BranchDef oldBranch = ROCARankUtil.GetBranch(trainee), infantry = DefDatabase<ROCA_BranchDef>.GetNamed("ROCA_Branch_Infantry");
            List<ROCA_SkillReq> branchSkills = infantry.skillRequirements;
            infantry.skillRequirements = new List<ROCA_SkillReq>();

            foreach ((string from, string to) in new[] { ("ROCA_Rank_PFC", "ROCA_Rank_Corporal"), ("ROCA_Rank_StaffSergeant", "ROCA_Rank_Lieutenant") })
            {
                ROCA_RankDef start = DefDatabase<ROCA_RankDef>.GetNamed(from), target = DefDatabase<ROCA_RankDef>.GetNamed(to);
                string run = target.LabelCap + ": ";
                (int soldiers, float years, List<ROCA_SkillReq> skills, int billet) saved =
                    (target.requiredColonySoldiers, target.minYearsInPreviousRank, target.skillRequirements, target.billetSoldiersPer);
                (target.requiredColonySoldiers, target.minYearsInPreviousRank, target.skillRequirements, target.billetSoldiersPer) =
                    (0, 0f, new List<ROCA_SkillReq>(), 0);
                ROCARankUtil.Discharge(trainee);
                ROCARankUtil.SetRank(trainee, start, null);
                ROCARankUtil.PromotionOption option = ROCARankUtil.PromotionOptions(trainee)
                    .First(o => o.rank == target && (o.branch == null || o.branch == infantry));
                List<string> blockers = ROCARankUtil.FullBlockers(trainee, option, out ROCARankUtil.PromotionRoute route);
                Check(blockers.Count == 0 && route == ROCARankUtil.PromotionRoute.Training, run + "the promotion goes through training", string.Join("; ", blockers) + " " + route);
                string alertError = null;
                try { new Alert_ROCACeremonyAvailable().GetReport(); }
                catch (Exception ex) { alertError = ex.GetType().Name; }
                Check(alertError == null, run + "the ceremony alert copes with a soldier who qualifies for training", alertError);
                foreach (int w in OpenServiceTab(trainee)) { yield return w; }
                foreach (int w in Shot("06a_Training_ServiceTab_" + to)) { yield return w; }
                CloseInspectTab();

                ROCARankUtil.ExecutePromotion(trainee, option, route, null);
                Quest quest = ROCAOfficerTrainingUtil.GetActiveTraining(trainee);
                Check(quest != null && ROCARankUtil.GetRank(trainee) == start, run + "a training quest is offered and the rank is not granted yet");
                if (quest != null)
                {
                    string text = quest.name + "\n" + quest.description.Resolve();
                    Check(!text.Contains("[") && !text.Contains("ROCA_"), run + "the quest text resolves", quest.name);
                    Check(!ROCAOfficerTrainingUtil.CanRequest(trainee, target).Accepted, run + "a second course is refused");
                    Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Quests, playSound: false);
                    (MainButtonDefOf.Quests.TabWindow as MainTabWindow_Quests)?.Select(quest);
                    foreach (int w in Shot("06b_Training_Quest_" + to)) { yield return w; }
                    Find.MainTabsRoot.EscapeCurrentTab(playSound: false);

                    quest.Accept(trainee);
                    Thing shuttle = quest.PartsListForReading.OfType<QuestPart_ROCATrainingShuttle>().First().shuttle;
                    for (int i = 0; i < 40 && !shuttle.Spawned; i++) { TickFor(100); yield return 1; }
                    Check(shuttle.Spawned, run + "the transport lands");
                    QuestPart_LendColonistsToFaction lend = quest.PartsListForReading.OfType<QuestPart_LendColonistsToFaction>().First();
                    QuestPart_Delay course = quest.PartsListForReading.OfType<QuestPart_Delay>().First(d => d.expiryInfoPart == "ROCA_Training_CourseInfo".Translate());
                    Info(run + "course " + quest.PartsListForReading.OfType<QuestPart_ROCATrainingGraduation>().First().courseName + ", " + course.delayTicks / GenDate.TicksPerDay + " days");
                    for (int i = 0; i < 80 && lend.State != QuestPartState.Enabled; i++)
                    {
                        if (trainee.Spawned && shuttle.Spawned && trainee.CurJobDef != JobDefOf.EnterTransporter)
                        {
                            trainee.jobs.StartJob(JobMaker.MakeJob(JobDefOf.EnterTransporter, shuttle), Verse.AI.JobCondition.InterruptForced);
                        }
                        TickFor(100);
                        yield return 1;
                    }
                    Check(lend.State == QuestPartState.Enabled && !trainee.Spawned && lend.LentColonistsListForReading.Contains(trainee), run + "the trainee boards and leaves for the course", trainee.CurJobDef?.defName);
                    int errorsBefore = errors.Count;
                    GameDataSaveLoader.SaveGame("ROCA_AutoTest_Training");
                    Check(errors.Count == errorsBefore, run + "the game saves without errors during the course");
                    TickFor(200);
                    Check(ROCARankUtil.GetRank(trainee) == start, run + "no promotion before graduation");

                    // Skip the days of the course itself.
                    course.delayTicks = 300;
                    for (int i = 0; i < 40 && !(quest.State != QuestState.Ongoing && trainee.Spawned); i++) { TickFor(100); yield return 1; }
                    Check(ROCARankUtil.GetRank(trainee) == target, run + "graduation confers the rank", ROCARankUtil.GetRank(trainee)?.defName);
                    Check(quest.State == QuestState.EndedSuccess && trainee.Spawned, run + "the trainee is returned and the quest succeeds", quest.State + ", spawned " + trainee.Spawned);
                    Letter letter = Find.LetterStack.LettersListForReading.LastOrDefault(l => l.def == LetterDefOf.PositiveEvent);
                    Info(run + "letter: " + letter?.Label.ToString());
                }
                (target.requiredColonySoldiers, target.minYearsInPreviousRank, target.skillRequirements, target.billetSoldiersPer) = saved;
            }
            infantry.skillRequirements = branchSkills;
            dmc.level = level;
            ROCARankUtil.Discharge(trainee);
            ROCARankUtil.SetRank(trainee, oldRank, oldBranch);
        }

        private static IEnumerable<FloatMenuOption> FloatMenuOptions(FloatMenu menu)
        {
            System.Reflection.FieldInfo field = typeof(FloatMenu).GetField("options",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            return (menu == null ? null : field?.GetValue(menu) as IEnumerable<FloatMenuOption>) ?? Enumerable.Empty<FloatMenuOption>();
        }

        /// <summary>Selects the pawn and opens its service record tab.</summary>
        private static IEnumerable<int> OpenServiceTab(Pawn pawn)
        {
            Select(pawn);
            yield return 10;
            InspectPaneUtility.OpenTab(typeof(ITab_ROCAService));
            yield return 5;
        }

        private static bool OpenTabIs<T>() where T : InspectTabBase
        {
            MainTabWindow_Inspect inspect = MainButtonDefOf.Inspect.TabWindow as MainTabWindow_Inspect;
            return inspect?.OpenTabType == typeof(T);
        }

        private static void CloseInspectTab()
        {
            if (MainButtonDefOf.Inspect.TabWindow is MainTabWindow_Inspect inspect)
            {
                inspect.CloseOpenTab();
            }
        }

        private static T FindCommand<T>(Thing thing, string labelKey) where T : Command
        {
            string label = labelKey.Translate();
            return thing.GetGizmos().OfType<T>().FirstOrDefault(c => c.defaultLabel != null && c.defaultLabel.StartsWith(label));
        }

        private static void CloseAll<T>() where T : Window
        {
            foreach (Window window in Find.WindowStack.Windows.ToList())
            {
                if (window is T)
                {
                    Find.WindowStack.TryRemove(window, doCloseSound: false);
                }
            }
        }

        private static void TickFor(int ticks)
        {
            int end = Find.TickManager.TicksGame + ticks;
            while (Find.TickManager.TicksGame < end)
            {
                Find.TickManager.DoSingleTick();
            }
        }

        // ---------------------------------------------------------------- report

        private static void Check(bool ok, string what, string detail = null)
        {
            lock (reportLock)
            {
                if (ok)
                {
                    passed++;
                }
                else
                {
                    failed++;
                }
                body.AppendLine((ok ? "PASS  " : "FAIL  ") + what + (detail.NullOrEmpty() ? "" : "   [" + detail + "]"));
            }
        }

        private static void Info(string text)
        {
            lock (reportLock)
            {
                body.AppendLine("      " + text);
            }
        }

        private static void Section(string name)
        {
            phase = name;
            lock (reportLock)
            {
                body.AppendLine();
                body.AppendLine("== " + name);
            }
        }

        private static void Finish()
        {
            if (finished)
            {
                return;
            }
            finished = true;
            phase = "finished";
            List<string> missing = shots.Where(s => !File.Exists(ShotPath(s))).ToList();
            Check(shots.Count > 0 && missing.Count == 0, "Every screenshot was written", shots.Count + " taken" + (missing.Count == 0 ? "" : ", missing: " + string.Join(", ", missing)));
            List<string> ours = errors.Where(IsOurs).ToList();
            Check(ours.Count == 0, "No errors from this mod", ours.Count.ToString());
            WriteReport();
            watchdog?.Dispose();
            quitFrame = frame;
            try
            {
                Root.Shutdown();
            }
            catch (Exception)
            {
                Environment.Exit(failed == 0 ? 0 : 1);
            }
        }

        private static string ShotPath(string name) => Path.Combine(GenFilePaths.ScreenshotFolderPath, name + ".png");

        private static bool IsOurs(string error)
        {
            string[] markers = { "ROCA", "ROCALogistic", "DMC" };
            return markers.Any(m => error.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static void WriteReport()
        {
            lock (reportLock)
            {
                StringBuilder text = new StringBuilder();
                text.AppendLine("ROCA auto test - UI screenshots");
                text.AppendLine("Written " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ", " + clock.Elapsed.TotalSeconds.ToString("0") + " s after mod load, world seed \"" + seed + "\"");
                text.AppendLine((finished ? "FINISHED" : "IN PROGRESS (phase: " + phase + ")") + " - " + passed + " passed, " + failed + " failed, "
                    + errors.Count + " errors and " + warnings.Count + " warnings logged");
                text.Append(body);
                text.AppendLine();
                text.AppendLine("== Screenshots (" + shots.Count + ") in " + GenFilePaths.ScreenshotFolderPath);
                foreach (string shot in shots)
                {
                    text.AppendLine("      " + shot + ".png");
                }
                text.AppendLine();
                text.AppendLine("== Errors logged (" + errors.Count + ")");
                foreach (string error in errors)
                {
                    text.AppendLine((IsOurs(error) ? "OURS  " : "      ") + error.Replace("\n", "\n      "));
                }
                text.AppendLine();
                text.AppendLine("== Warnings logged (" + warnings.Count + ")");
                foreach (string warning in warnings)
                {
                    text.AppendLine((IsOurs(warning) ? "OURS  " : "      ") + warning.Replace("\n", "\n      "));
                }
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
                    File.WriteAllText(reportPath, text.ToString(), new UTF8Encoding(false));
                }
                catch (Exception)
                {
                    // Nowhere left to report to.
                }
            }
        }
    }
}
