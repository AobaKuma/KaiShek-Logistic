using Fortified;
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

    public static partial class AutoTest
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
            if (GenCommandLine.TryGetCommandLineArg("rocaload", out string save) && !save.NullOrEmpty())
            {
                foreach (int w in OldSaveSection(save)) { yield return w; }
                yield break;
            }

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
            Check(colonists.All(p => p.ageTracker.AgeBiologicalYears >= 16 && p.ageTracker.AgeBiologicalYears <= 25), "The squad starts between 16 and 25 years old", string.Join(", ", colonists.Select(p => p.ageTracker.AgeBiologicalYears)));
            Check(colonists.All(p => !DMCComms.CannotFight(p)), "Nobody in the starting squad is incapable of violence");
            // Test pawns are of any age: the service limits are only in force in their own section.
            ROCA_DMCSettingsDef.Settings.serviceLimits = false;
            WorldComponent_DMC dmc = WorldComponent_DMC.Get;
            Check(dmc != null && dmc.Active, "In contact with the Defense Mobilization Command from the start");
            Check(dmc?.Faction != null, "The DMC faction exists", dmc?.Faction?.Name);
            StartingKitChecks(map, colonists, dmc);
            if (colonists.Count == 0 || dmc?.Faction == null)
            {
                yield break;
            }

            // ------------------------------------------------ set up an officer and an NCO
            Section("Officer and NCO setup");
            // The colonists are random, and some can never learn what a command post asks for: those go last.
            colonists = colonists.OrderBy(p => ROCA_EchelonDef.Ordered.SelectMany(e => e.commanderSkills).Count(q => p.skills.GetSkill(q.skill).TotallyDisabled)).ToList();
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
            if (Wanted("card"))
            {
                foreach (int w in CharacterCardSection(officer, nco)) { yield return w; }
            }
            if (Wanted("core") || Wanted("training"))
            {
                foreach (int w in TrainingSection(map, colonists.Last(), dmc)) { yield return w; }
            }
            if (Wanted("unit"))
            {
                foreach (int w in UnitSection(map, officer, dmc)) { yield return w; }
            }
            if (Wanted("supply"))
            {
                foreach (int w in SupplySection(map, officer, dmc)) { yield return w; }
            }
            if (Wanted("exchange"))
            {
                foreach (int w in ExchangeSection(map, officer, dmc)) { yield return w; }
            }
            if (Wanted("mortar"))
            {
                foreach (int w in MortarSection(map, officer, dmc)) { yield return w; }
            }
            if (Wanted("airdefense"))
            {
                foreach (int w in AirDefenseSection(map, officer, dmc)) { yield return w; }
            }
            if (Wanted("armor"))
            {
                foreach (int w in ArmorSection(map, officer, dmc)) { yield return w; }
            }
            if (Wanted("modules"))
            {
                foreach (int w in AvengerModulesSection(map, officer)) { yield return w; }
            }
            if (Wanted("drone") && ModsConfig.IsActive("aoba.exosuit.framework"))
            {
                foreach (int w in UnmannedAvengerSection(map, officer)) { yield return w; }
            }
            if (Wanted("antiarmor"))
            {
                foreach (int w in AntiArmorSection(map, officer, dmc)) { yield return w; }
            }
            if (Wanted("age"))
            {
                foreach (int w in ServiceAgeSection(map, officer, dmc)) { yield return w; }
            }
            if (Wanted("services"))
            {
                foreach (int w in ServiceSection(map, officer, dmc)) { yield return w; }
            }
            if (Wanted("formation"))
            {
                foreach (int w in FormationSection(map, officer, dmc)) { yield return w; }
            }
            if (Wanted("aviation"))
            {
                foreach (int w in AviationSection(map, officer, dmc)) { yield return w; }
            }
            if (Wanted("factions"))
            {
                foreach (int w in FactionsSection(map)) { yield return w; }
            }
            if (Wanted("norimco"))
            {
                foreach (int w in NorimcoRelationsSection(map, dmc)) { yield return w; }
            }
            if (Wanted("warehouse"))
            {
                foreach (int w in WarehouseSection(map, officer)) { yield return w; }
            }
            if (Wanted("storagelevels"))
            {
                StorageLevelsSection(map);
            }
            if (Wanted("freight"))
            {
                foreach (int w in FreightSection(map, officer)) { yield return w; }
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
            if (Wanted("containers"))
            {
                foreach (int w in ContainerUnlockSection(map)) { yield return w; }
            }
            if (Wanted("rewards"))
            {
                foreach (int w in RewardChoices(map, officer)) { yield return w; }
            }
            if (Wanted("firstaid"))
            {
                foreach (int w in FirstAidSection(map)) { yield return w; }
            }
            if (Wanted("casualties"))
            {
                foreach (int w in CasualtiesSection(map, dmc)) { yield return w; }
                foreach (int w in CasualtyJoinSection(map, dmc)) { yield return w; }
            }
            if (Wanted("synthroid"))
            {
                foreach (int w in PLANSynthroids(map, officer)) { yield return w; }
            }
            if (Wanted("mechs"))
            {
                foreach (int w in NORIMCOMechs(map, officer)) { yield return w; }
            }
            if (Wanted("carrier"))
            {
                foreach (int w in CarrierLoiter(map)) { yield return w; }
            }
            if (Wanted("type59"))
            {
                foreach (int w in Type59Section(map, Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN))) { yield return w; }
            }
            if (Wanted("walkerguns"))
            {
                foreach (int w in WalkerGuns(map, Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN))) { yield return w; }
            }
            if (Wanted("walkersmoke"))
            {
                foreach (int w in WalkerSmoke(map, Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN))) { yield return w; }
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
            if (Wanted("guns"))
            {
                foreach (int w in GunArtSection(map)) { yield return w; }
            }
            if (Wanted("transport"))
            {
                foreach (int w in TransportArtSection(map)) { yield return w; }
            }
            if (Wanted("canteen"))
            {
                foreach (int w in CanteenArtSection(map)) { yield return w; }
                foreach (int w in CanteenTradeSection(map, officer)) { yield return w; }
            }
            if (Wanted("radio"))
            {
                foreach (int w in WornOnBackSection(map, "ROCA_Apparel_RadioBackpack", "Radio", "25_RadioBackpack")) { yield return w; }
            }
            if (Wanted("flight"))
            {
                // The parent's costs must not be added to these (the attribute is Inherit, with a capital).
                string Cost(string def) => string.Join(", ", ThingDef.Named(def).costList.OrderBy(x => x.thingDef.defName).Select(x => x.count + " " + x.thingDef.defName));
                Check(Cost("ROCA_Apparel_M1Helmet") == "35 Steel", "The M1 helmet costs steel only", Cost("ROCA_Apparel_M1Helmet"));
                Check(Cost("ROCA_Apparel_HelmetPASGT") == "2 ComponentIndustrial, 30 Steel", "The PASGT helmet costs no plasteel", Cost("ROCA_Apparel_HelmetPASGT"));
                if (DefDatabase<RecipeDef>.GetNamedSilentFail("Make_ROCA_Apparel_HelmetNightVision") is { } nightVision)
                {
                    List<ResearchProjectDef> needs = (nightVision.researchPrerequisites ?? new List<ResearchProjectDef>()).Concat(new[] { nightVision.researchPrerequisite }).Where(r => r != null).ToList();
                    Check(needs.Count == 1 && needs[0].defName == "CE_AdvancedNV" && nightVision.AllRecipeUsers.Any(), "The night vision helmet needs only advanced night vision, and has a bench", string.Join(", ", needs.Select(r => r.defName)) + "; " + string.Join(", ", nightVision.AllRecipeUsers.Select(b => b.defName)) + "; Crafting " + nightVision.skillRequirements?.FirstOrDefault()?.minLevel + "; " + nightVision.unfinishedThingDef?.defName);
                }
                foreach (string def in new[] { "ROCA_Apparel_Helmet", "ROCA_Apparel_HelmetGasMask", "ROCA_Apparel_HelmetNightVision" }.Where(d => DefDatabase<ThingDef>.GetNamedSilentFail(d) != null)) { Info(def + " costs " + Cost(def) + "; made at " + string.Join(", ", ThingDef.Named(def).AllRecipes?.Select(r => r.defName) ?? new string[0]) + " " + (DefDatabase<RecipeDef>.GetNamedSilentFail("Make_" + def)?.AllRecipeUsers.Count() ?? 0) + " benches"); }
                foreach (int w in WornOnBackSection(map, "ROCA_Apparel_FlightSuit", "Flight suit", "85_FlightSuit_Worn", alone: true, headgear: "ROCA_Apparel_FlightHelmet")) { yield return w; }
                foreach (int w in WornOnBackSection(map, "ROCA_Apparel_FlightSuit", "Flight suit and mask", "86_FlightSuit_Oxygen", alone: true, headgear: "ROCA_Apparel_FlightHelmetOxygen", paint: new Color(0.41f, 0.44f, 0.33f))) { yield return w; }
            }
            if (Wanted("hazmat"))
            {
                foreach (int w in HazmatSection(map, officer, dmc)) { yield return w; }
                foreach (int w in WornOnBackSection(map, "ROCA_Apparel_HazmatSuit", "Level A suit", "87_HazmatSuit_Worn", alone: true)) { yield return w; }
            }
            if (Wanted("helmets"))
            {
                foreach (int w in WornOnBackSection(map, "ROCA_Apparel_FieldUniform", "M1 helmet", "88_M1Helmet_Worn", alone: true, headgear: "ROCA_Apparel_M1Helmet")) { yield return w; }
                foreach (int w in WornOnBackSection(map, "ROCA_Apparel_FieldUniform", "PASGT helmet", "89_PASGT_Worn", alone: true, headgear: "ROCA_Apparel_HelmetPASGT")) { yield return w; }
                foreach (int w in WornOnBackSection(map, "ROCA_Apparel_NVGPouch", "NVG pouch", "90_NVGPouch_Worn")) { yield return w; }
            }
            if (Wanted("crates"))
            {
                foreach (int w in CratesSection(map)) { yield return w; }
            }
            if (Wanted("hazards"))
            {
                foreach (int w in HazardSection(map)) { yield return w; }
            }
            if (Wanted("progression"))
            {
                foreach (int w in ResearchTreeSection()) { yield return w; }
            }
            if (Wanted("credit"))
            {
                foreach (int w in CreditSection(map, officer, colonists.Last(), dmc)) { yield return w; }
            }
            if (Wanted("campaign"))
            {
                foreach (int w in CampaignSection(map, officer, nco, dmc)) { yield return w; }
            }
            if (Wanted("bossgroup"))
            {
                foreach (int w in BossgroupSection(map, officer, dmc)) { yield return w; }
            }
            if (Wanted("floors"))
            {
                foreach (int w in FloorSection(map)) { yield return w; }
            }
            if (Wanted("signs"))
            {
                foreach (int w in SignSection(map)) { yield return w; }
            }
            if (Wanted("pilot"))
            {
                foreach (int w in PilotRescueSection(map, dmc)) { yield return w; }
            }
            if (Wanted("blackbox"))
            {
                foreach (int w in BlackBoxSection(map, dmc)) { yield return w; }
            }
            if (Wanted("coverall"))
            {
                foreach (int w in WornOnBackSection(map, "ROCA_Apparel_MechanicCoverall", "Coverall", "84_Coverall_Worn", alone: true)) { yield return w; }
            }
            if (Wanted("stinger"))
            {
                foreach (int w in WornOnBackSection(map, "FFF_Apparel_StingerLauncher", "Stinger", "60_Stinger_Worn")) { yield return w; }
                foreach (int w in WornOnBackSection(map, "ROCA_Apparel_JavelinLauncher", "Javelin", "71_Javelin_Worn")) { yield return w; }
                foreach (int w in WornOnBackSection(map, "ROCA_Apparel_TOW", "TOW", "99_TOW_Worn")) { yield return w; }
                foreach (int w in WornOnBackSection(map, "ROCA_Apparel_TOW", "TOW, sand paint", "99b_TOW_Painted", paint: new Color(0.68f, 0.6f, 0.42f))) { yield return w; }
            }
            if (GenCommandLine.TryGetCommandLineArg("rocaonly", out string only) && !only.NullOrEmpty())
            {
                if (Wanted("balance1")) { foreach (int w in BalanceSection(map, 180, "96a_WeaponBalance", "ROCA_M249SAW", "ROCA_FNMAG")) { yield return w; } }
                if (Wanted("balance3")) { foreach (int w in BalanceSection(map, 180, "96c_WeaponBalance", "ROCA_T85GL", "ROCA_T65K2AR", "ROCA_T91SAR")) { yield return w; } }
                if (Wanted("balance4")) { foreach (int w in BalanceSection(map, 180, "96d_WeaponBalance", "ROCA_XT68AR", "ROCA_T91AR", "ROCA_T91AR_Bayonet")) { yield return w; } }
                if (Wanted("balance2")) { foreach (int w in BalanceSection(map, 180, "96b_WeaponBalance", "ROCA_T74GPMG", "ROCA_Turret_T74GPMG", "ROCA_Turret_T91GMG")) { yield return w; } }
            }
            if (Wanted("m72"))
            {
                foreach (int w in RocketSection(map)) { yield return w; }
            }
            if (Wanted("t74"))
            {
                foreach (int w in MachineGunSection(map, officer)) { yield return w; }
            }
            if (Wanted("fnmag"))
            {
                foreach (int w in EmplacedGunSection(map, officer)) { yield return w; }
            }
            if (Wanted("t91"))
            {
                foreach (int w in GrenadeGunSection(map, officer)) { yield return w; }
                foreach (int w in WornOnBackSection(map, "ROCA_Apparel_T91GMG", "T91", "98_T91GMG_Worn")) { yield return w; }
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
                CombatExtendedSupplyChain(map);
                CombatExtendedLive(map);
            }
            if (Wanted("atgm"))
            {
                foreach (int w in AtgmSection(map)) { yield return w; }
            }
            if (Wanted("launchfx"))
            {
                foreach (int w in LaunchFxSection(map)) { yield return w; }
            }
            if (Wanted("muzzleflash"))
            {
                foreach (int w in MuzzleFlashSection(map)) { yield return w; }
            }
            if (Wanted("bunk"))
            {
                foreach (int w in BunkSection(map)) { yield return w; }
            }
            if (Wanted("locker"))
            {
                foreach (int w in LockerSection(map)) { yield return w; }
            }
            if (Wanted("statues"))
            {
                foreach (int w in StatueSection(map, officer)) { yield return w; }
            }
            if (Wanted("bronze") && ModsConfig.AnomalyActive)
            {
                foreach (int w in BronzeSection(map, officer)) { yield return w; }
            }
            if (Wanted("translations"))
            {
                WriteTranslationErrors();
            }
        }

        // ---------------------------------------------------------------- order of battle

        private static ROCA_EchelonDef EchelonOf(string n) => DefDatabase<ROCA_EchelonDef>.GetNamed("ROCA_Echelon_" + n);
        private static ROCA_RankDef RankOf(string n) => DefDatabase<ROCA_RankDef>.GetNamed("ROCA_Rank_" + n);
        private static ROCA_BranchDef BranchOf(string n) => DefDatabase<ROCA_BranchDef>.GetNamed("ROCA_Branch_" + n);
        private static ROCA_UnitTypeDef UnitOf(string n) => DefDatabase<ROCA_UnitTypeDef>.GetNamed("ROCA_Unit_" + n);

        /// <summary>Sets the echelon with an empty order of battle, so that the main unit's type is free to choose.</summary>
        private static void ResetFormation(WorldComponent_DMC dmc, ROCA_EchelonDef echelon)
        {
            WorldComponent_DMC.PendingReorganization?.Cancel();
            AccessTools.Field(typeof(WorldComponent_DMC), "echelon").SetValue(dmc, echelon);
            AccessTools.Field(typeof(WorldComponent_DMC), "unitType").SetValue(dmc, ROCA_UnitTypeDef.Default);
            AccessTools.Field(typeof(WorldComponent_DMC), "mainFormed").SetValue(dmc, false);
            ((List<DMCPost>)AccessTools.Field(typeof(WorldComponent_DMC), "posts").GetValue(dmc)).Clear();
            ((List<DMCSupportUnit>)AccessTools.Field(typeof(WorldComponent_DMC), "supportUnits").GetValue(dmc)).Clear();
        }

        /// <summary>Gives a soldier the rank and skills for a post and appoints them.</summary>
        private static bool Command(WorldComponent_DMC dmc, Pawn p, ROCA_EchelonDef e, string rank, string branch)
        {
            ROCARankUtil.SetRank(p, RankOf(rank), branch == null ? null : BranchOf(branch));
            foreach (ROCA_SkillReq q in e.commanderSkills)
            {
                SkillRecord r = p.skills.GetSkill(q.skill);
                r.Level = Math.Max(r.Level, q.minLevel);
            }
            return dmc.Appoint(p, e);
        }

        /// <summary>A new colonist able to learn every skill a post may ask for.</summary>
        private static Pawn SpawnFutureOfficer(Map map, IntVec3 near)
        {
            Pawn p;
            do
            {
                p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer));
            }
            while (ROCA_EchelonDef.Ordered.SelectMany(e => e.commanderSkills).Any(q => p.skills.GetSkill(q.skill).TotallyDisabled));
            GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(near, map, 8), map);
            ROCARankUtil.SetRank(p, ROCARankUtil.LowestRank, null);
            return p;
        }

        private static AcceptanceReport CanFormMain(WorldComponent_DMC dmc, ROCA_UnitTypeDef u) => dmc.CanForm(dmc.MainEchelon, 1, u);

        private static bool FormMain(WorldComponent_DMC dmc, ROCA_UnitTypeDef u) => dmc.Form(dmc.MainEchelon, 1, u) && dmc.UnitType == u;

        /// <summary>Asks for equipment and ammunition on their own forms and drops both at once.</summary>
        private static bool RequestAndDrop(WorldComponent_DMCSupply supply, Dictionary<ThingDef, int> want, Map map)
        {
            supply.equipment.ClearCooldown();
            supply.ammunition.ClearCooldown();
            bool a = supply.equipment.Submit(want, map).Accepted, b = supply.ammunition.Submit(want, map).Accepted;
            int asked = supply.equipment.Pending.Concat(supply.ammunition.Pending).Sum(l => l.count);
            Check(asked == want.Values.Sum(), "Everything wanted is on one of the two forms", asked + " of " + want.Values.Sum());
            return (!a || supply.equipment.TryDeliver()) & (!b || supply.ammunition.TryDeliver()) & (a || b);
        }

        /// <summary>The supply crates lying on the map, as one: what is in the smaller ones is moved into the largest.</summary>
        private static Building_ROCASupplyCrate LandedCrate(Map map)
        {
            List<Building_ROCASupplyCrate> crates = SupplyCrates(map);
            foreach (Building_ROCASupplyCrate other in crates.Skip(1))
            {
                other.GetDirectlyHeldThings().TryTransferAllToContainer(crates[0].GetDirectlyHeldThings());
                other.Destroy();
            }
            return crates.FirstOrDefault();
        }

        private static List<Building_ROCASupplyCrate> SupplyCrates(Map map) =>
            map.listerThings.AllThings.OfType<Building_ROCASupplyCrate>().OrderByDescending(c => c.def.size.Area).ToList();

        /// <summary>What the Lost Squad scenario starts with: cooperation level 2 and a full squad kit, on the ground or already worn.</summary>
        private static void StartingKitChecks(Map map, List<Pawn> colonists, WorldComponent_DMC dmc)
        {
            Check(dmc?.level?.level == 2 && dmc.merit == dmc.level.meritRequired, "Starts at cooperation level 2 with its merit", dmc?.level?.defName + ", merit " + dmc?.merit);
            AcceptanceReport request = WorldComponent_DMCSupply.Get.equipment.CanRequest(map);
            Check(request.Accepted, "Supplies can be requested from the start", request.Reason);
            List<Thing> all = map.listerThings.AllThings.Where(t => t.def.category == ThingCategory.Item)
                .Concat(colonists.SelectMany(p => p.apparel.WornApparel)).Concat(colonists.SelectMany(p => p.equipment.AllEquipmentListForReading)).ToList();
            int Count(string defName) => all.Where(t => t.def.defName == defName).Sum(t => t.stackCount);
            List<(string, int)> kit = new List<(string, int)> { ("ROCA_T65K2AR", 2), ("ROCA_M249SAW", 1), ("ROCA_Apparel_M1Helmet", 5), ("ROCA_Apparel_MaskPouch", 3), ("ROCA_Apparel_RadioBackpack", 1), ("ROCA_Apparel_JavelinLauncher", 1), ("ROCA_Weeder", 1) };
            if (ModsConfig.IsActive("CETeam.CombatExtended"))
            {
                kit.Add(("Ammo_556x45mmNATO_FMJ", 1500));
                kit.Add(("Ammo_9x19mmPara_FMJ", 150));
            }
            foreach ((string defName, int n) in kit) { Check(Count(defName) >= n, "Starting kit: " + defName, Count(defName) + " / " + n); }
            int missiles = Count("ROCA_Missile_Javelin") + all.Select(t => t.TryGetComp<CompJavelinLauncher>()).Where(c => c != null).Sum(c => c.RemainingCharges);
            Check(missiles == 1, "Exactly one Javelin missile, already in its launcher", missiles.ToString());
            Info("Weapons in hand: " + string.Join(", ", colonists.Select(p => p.equipment.Primary?.def.defName ?? "none")));
            Info("Scenario summary: " + Find.Scenario.GetFullInformationText().Replace("\n", " / "));
        }

        /// <summary>Echelon promotion, commanders, and the main unit's type: free the first time, paperwork afterwards.</summary>
        private static IEnumerable<int> UnitSection(Map map, Pawn officer, WorldComponent_DMC dmc)
        {
            Section("Echelon, commanders and unit type");
            void Coop(int n) => dmc.level = ROCA_CooperationLevelDef.Ordered.First(l => l.level == n);
            ROCA_CooperationLevelDef oldLevel = dmc.level;
            ROCA_RankDef oldRank = ROCARankUtil.GetRank(officer);
            ROCA_BranchDef oldBranch = ROCARankUtil.GetBranch(officer);
            List<Pawn> extras = new List<Pawn>();
            void Strength(int n)
            {
                while (ROCARankUtil.ColonySoldierCount() < n)
                {
                    Pawn p = SpawnFutureOfficer(map, officer.Position);
                    extras.Add(p);
                }
            }
            ROCA_EchelonDef platoon = EchelonOf("Platoon"), company = EchelonOf("Company");

            Check(ROCA_EchelonDef.Ordered.SequenceEqual(new[] { platoon, company, EchelonOf("Battalion"), EchelonOf("Brigade") }), "Four echelons in order");
            Check(dmc.Echelon == platoon && dmc.UnitType == UnitOf("Infantry") && dmc.MainEchelon == platoon && !dmc.MainFormed, "Starts as an infantry platoon whose type is still open");
            Coop(2);
            Check(UnitOf("Infantry").ItemsAt(2).Select(d => d.defName).OrderBy(x => x).SequenceEqual(new[] { "ROCA_Apparel_FieldUniform", "ROCA_Apparel_M1Helmet", "ROCA_Apparel_MaskPouch", "ROCA_T65AR" }.OrderBy(x => x)),
                "Infantry at level 2 is issued exactly the four basic items", string.Join(", ", UnitOf("Infantry").ItemsAt(2)));
            Check(ROCA_UnitTypeDef.Ordered.SelectMany(u => u.supplySlots).Concat(ROCA_DMCSettingsDef.Settings.ammoSlots).All(x => ("ROCA_DMC_Slot_" + x.key).CanTranslate()), "Every supply slot has a name");
            Coop(1);
            Check(!CanFormMain(dmc, UnitOf("Recon")).Accepted, "Reconnaissance refused at cooperation level 1", CanFormMain(dmc, UnitOf("Recon")).Reason);
            Coop(2);
            Check(CanFormMain(dmc, UnitOf("Recon")).Accepted, "Reconnaissance open to a platoon at level 2, without officers", CanFormMain(dmc, UnitOf("Recon")).Reason);

            // platoon leader
            ROCARankUtil.SetRank(officer, RankOf("Corporal"), null);
            Check(!dmc.CanAppoint(officer, platoon).Accepted, "A corporal cannot lead the platoon", dmc.CanAppoint(officer, platoon).Reason);
            ROCARankUtil.SetRank(officer, RankOf("Sergeant"), null);
            SkillRecord social = officer.skills.GetSkill(SkillDefOf.Social);
            int oldSocial = social.Level;
            social.Level = 0;
            Check(!dmc.CanAppoint(officer, platoon).Accepted, "Nor a sergeant without the skills", dmc.CanAppoint(officer, platoon).Reason);
            social.Level = oldSocial;
            Check(!dmc.CanAppoint(officer, company).Accepted, "There is no company to command yet");
            foreach (int w in UnitShot(officer, dmc, "39_DMC_Unit_Vacant", platoon, 1, UnitOf("Recon"))) { yield return w; }
            Check(Command(dmc, officer, platoon, "Sergeant", null) && dmc.Commander(platoon) == officer, "A sergeant with the skills becomes platoon leader");

            // each echelon: refused while any one condition is missing, then granted
            foreach ((string name, int coop, int soldiers, string rank, string lower) in new[]
                     {
                         ("Company", 3, 8, "FirstLieutenant", "Lieutenant"),
                         ("Battalion", 4, 13, "Major", "Captain"),
                         ("Brigade", 5, 20, "Colonel", "LtColonel"),
                     })
            {
                Coop(coop);
                ROCARankUtil.SetRank(officer, RankOf(rank), BranchOf("Infantry"));
                int before = ROCARankUtil.ColonySoldierCount();
                Check(before < soldiers && !dmc.PromoteEchelon(), name + " refused with " + before + " soldiers", dmc.CanPromoteEchelon().Reason);
                Strength(soldiers);
                Coop(coop - 1);
                Check(!dmc.PromoteEchelon(), name + " refused at cooperation level " + (coop - 1), dmc.CanPromoteEchelon().Reason);
                Coop(coop);
                ROCARankUtil.SetRank(officer, RankOf(lower), BranchOf("Infantry"));
                Check(!dmc.PromoteEchelon(), name + " refused with only a " + lower, dmc.CanPromoteEchelon().Reason);
                if (name == "Company")
                {
                    Check(!CanFormMain(dmc, UnitOf("Weapons")).Accepted, "Weapons company refused in a platoon", CanFormMain(dmc, UnitOf("Weapons")).Reason);
                    foreach (int w in UnitShot(officer, dmc, "40_DMC_Unit_Platoon", platoon, 1, UnitOf("Weapons"))) { yield return w; }
                }
                ROCARankUtil.SetRank(officer, RankOf(rank), BranchOf("Infantry"));
                Check(dmc.PromoteEchelon() && dmc.Echelon == EchelonOf(name), "Promoted to " + name);
                Check((Find.WindowStack.WindowOfType<Dialog_NameBrigade>() != null) == (name == "Brigade"), name == "Brigade" ? "A brigade is offered a name" : "No name is asked for yet");
                CloseAll<Dialog_NameBrigade>();

                if (name == "Company")
                {
                    Check(dmc.MainEchelon == company && !dmc.MainFormed, "The new company's type is chosen afresh");
                    Pawn second = extras[0];
                    Check(!CanFormMain(dmc, UnitOf("Weapons")).Accepted, "Weapons company refused without a company commander", CanFormMain(dmc, UnitOf("Weapons")).Reason);
                    Command(dmc, officer, company, "FirstLieutenant", "Infantry");
                    Check(dmc.Commander(company) == officer && dmc.Commander(platoon) == null, "Taking the company vacates the platoon");
                    Command(dmc, second, platoon, "Lieutenant", "Weapons");
                    Check(!CanFormMain(dmc, UnitOf("Weapons")).Accepted, "A weapons officer elsewhere does not count: the commander must be one", CanFormMain(dmc, UnitOf("Weapons")).Reason);
                    Check(Command(dmc, second, company, "FirstLieutenant", "Weapons") && dmc.Commander(company) == second && dmc.PostOf(officer) == null, "The command changes hands");
                    Check(FormMain(dmc, UnitOf("Weapons")) && WorldComponent_DMC.PendingReorganization == null && dmc.MainFormed, "The first choice is free: a weapons company");

                    // from now on it takes paperwork
                    int letters = Find.LetterStack.LettersListForReading.Count;
                    Check(dmc.Form(company, 1, UnitOf("Infantry")) && dmc.UnitType == UnitOf("Weapons"), "Changing it starts paperwork and changes nothing yet");
                    QuestPart_ROCAReorganization part = WorldComponent_DMC.PendingReorganization;
                    Check(part != null && part.Documents.Count == company.reorganizeDocuments && Find.LetterStack.LettersListForReading.Count > letters, "The documents are sent, with a letter", part?.Documents.Count + "");
                    if (part == null) { yield break; }
                    Info("Quest: " + part.quest.name + " | " + part.quest.description.ToString().Replace("\n", " "));
                    Check(!CanFormMain(dmc, UnitOf("Recon")).Accepted, "One reorganisation at a time", CanFormMain(dmc, UnitOf("Recon")).Reason);
                    TickFor(600);
                    yield return 1;
                    List<Thing> docs = part.Documents.ToList();
                    Check(docs.All(d => d.Spawned) && part.State == QuestPartState.Enabled, "All of them land", string.Join(", ", docs.Select(d => d.LabelCap)));
                    void Work(Thing d) => d.TryGetComp<CompROCAQuestDocument>().DoWork(1e9f, officer);
                    Work(docs[0]);
                    Check(part.Processed == 1 && dmc.UnitType == UnitOf("Weapons"), "One document is not enough");
                    foreach (int w in UnitShot(officer, dmc, "53_DMC_Unit_Reorganizing", company, 1, UnitOf("Infantry"))) { yield return w; }
                    foreach (Thing d in docs.Skip(1)) { Work(d); }
                    Check(dmc.UnitType == UnitOf("Infantry") && part.quest.State == QuestState.EndedSuccess, "The last one completes the reorganisation", part.quest.State + "");

                    dmc.Form(company, 1, UnitOf("Weapons"));
                    part = WorldComponent_DMC.PendingReorganization;
                    TickFor(600);
                    yield return 1;
                    docs = part.Documents.ToList();
                    docs[0].Destroy(DestroyMode.KillFinalize);
                    Check(dmc.UnitType == UnitOf("Infantry") && part.quest.State == QuestState.EndedFailed && docs.All(d => d.Destroyed), "Losing a document voids it and withdraws the rest", part.quest.State + "");
                    dmc.Form(company, 1, UnitOf("Weapons"));
                    part = WorldComponent_DMC.PendingReorganization;
                    docs = part.Documents.ToList();
                    part.Cancel();
                    Check(WorldComponent_DMC.PendingReorganization == null && docs.All(d => d.Destroyed) && dmc.UnitType == UnitOf("Infantry") && CanFormMain(dmc, UnitOf("Weapons")).Accepted, "Called off, it can be asked for again at once");

                    // losing the commander
                    int posts = Find.LetterStack.LettersListForReading.Count;
                    ROCARankUtil.SetRank(second, ROCARankUtil.LowestRank, null);
                    Check(dmc.Commander(company) == null, "A demoted commander no longer holds the post");
                    AccessTools.Method(typeof(WorldComponent_DMC), "CheckPosts").Invoke(dmc, null);
                    Check(Find.LetterStack.LettersListForReading.Count == posts + 1, "And a letter says so");
                    Command(dmc, officer, company, "FirstLieutenant", "Infantry");
                    Check(!CanFormMain(dmc, UnitOf("MilitaryPolice")).Accepted, "Military police refused in a company", CanFormMain(dmc, UnitOf("MilitaryPolice")).Reason);
                }
                if (name == "Battalion")
                {
                    Check(dmc.MainFormed && dmc.UnitType == UnitOf("Infantry"), "The company keeps its type inside a battalion");
                    Command(dmc, officer, company, "Captain", "Infantry");
                    Check(CanFormMain(dmc, UnitOf("MilitaryPolice")).Accepted, "Military police allowed in a battalion", CanFormMain(dmc, UnitOf("MilitaryPolice")).Reason);
                    Check(!CanFormMain(dmc, UnitOf("SpecialForces")).Accepted, "Special forces refused at level 4", CanFormMain(dmc, UnitOf("SpecialForces")).Reason);
                }
            }
            Check(dmc.Echelon.Next == null && !dmc.PromoteEchelon(), "Brigade is the top", dmc.CanPromoteEchelon().Reason);
            Command(dmc, officer, company, "Captain", "Infantry");
            Check(CanFormMain(dmc, UnitOf("SpecialForces")).Accepted, "Special forces allowed at level 5", CanFormMain(dmc, UnitOf("SpecialForces")).Reason);

            // can the posts all be filled by the book? billets at the promotion thresholds
            foreach ((ROCA_EchelonDef top, int men) in new[] { (EchelonOf("Battalion"), 13), (EchelonOf("Brigade"), 20) })
            {
                List<ROCA_EchelonDef> needed = ROCA_EchelonDef.Ordered.Where(e => e.order <= top.order && e.commanderRank.track == top.commanderRank.track).OrderByDescending(e => e.order).ToList();
                // The top post is filled by whoever met minRankHeld, so it uses a billet of every lower rank as well.
                bool fits = needed.Select((e, i) => ROCARankUtil.BilletAllowed(i == 0 ? top.minRankHeld : e.commanderRank, men) is int n && (n < 0 || n >= i + 1)).All(x => x);
                Check(fits, "With " + men + " soldiers the billets allow every commander of a " + top.label, string.Join(", ", needed.Select(e => e.label + " " + ROCARankUtil.BilletAllowed(e.commanderRank, men))));
            }

            // one soldier stuck at every rank must not keep a second from the highest open rank
            string full = "ROCA_Block_Billet".Translate(9, 9);
            full = full.Substring(0, full.IndexOf('9'));
            foreach (ROCARankTrack track in new[] { ROCARankTrack.Enlisted, ROCARankTrack.Officer })
            {
                foreach (Pawn p in ROCARankUtil.AllSoldiers().ToList()) { ROCARankUtil.SetRank(p, ROCARankUtil.LowestRank, null); }
                int men = ROCARankUtil.ColonySoldierCount();
                List<ROCA_RankDef> ladder = ROCARankUtil.RanksAscending.Where(r => r.track == track && r.billetSoldiersPer > 0 && r.requiredColonySoldiers <= men).ToList();
                ROCA_BranchDef branch = track == ROCARankTrack.Officer ? BranchOf("Infantry") : null;
                bool Full(Pawn p, ROCA_RankDef r) => ROCARankUtil.PromotionBlockers(p, r, branch).Any(x => x.StartsWith(full));
                for (int i = 0; i < ladder.Count; i++) { ROCARankUtil.SetRank(extras[i], ladder[i], branch); }
                Pawn climber = extras[ladder.Count], third = extras[ladder.Count + 1];
                ROCA_RankDef highest = ladder.Last(), blocked = null;
                foreach (ROCA_RankDef r in ladder)
                {
                    if (Full(climber, r)) { blocked = r; break; }
                    ROCARankUtil.SetRank(climber, r, branch);
                }
                Check(blocked == null && ROCARankUtil.BilletHolders(highest, null) == 2, "With one soldier stuck at every rank, a second still reaches " + highest.label + " (" + men + " soldiers)", blocked == null ? null : "full at " + blocked.label);
                Check(Full(third, highest), "A third " + highest.label + " is refused");
            }

            // losses do not lower the echelon
            foreach (Pawn p in extras) { p.Destroy(); }
            Check(ROCARankUtil.ColonySoldierCount() < 8 && dmc.Echelon == EchelonOf("Brigade"), "The echelon survives losses", ROCARankUtil.ColonySoldierCount() + " soldiers");
            ResetFormation(dmc, platoon);
            dmc.level = oldLevel;
            social.Level = oldSocial;
            ROCARankUtil.SetRank(officer, oldRank, oldBranch);
        }

        private static IEnumerable<int> UnitShot(Pawn officer, WorldComponent_DMC dmc, string name, ROCA_EchelonDef size, int index, ROCA_UnitTypeDef select)
        {
            DMCComms.OpenComms(officer, dmc.Faction);
            Dialog_DMC dialog = Find.WindowStack.WindowOfType<Dialog_DMC>();
            Check(dialog != null, "The command screen opens for " + name);
            if (dialog != null)
            {
                DmcTabField.SetValue(dialog, Enum.Parse(DmcTabField.FieldType, "Unit"));
                DMCFormationPanel panel = new DMCFormationPanel(officer.Map);
                panel.Select(size, index, select);
                AccessTools.Field(typeof(Dialog_DMC), "formationPanel").SetValue(dialog, panel);
                foreach (int w in Shot(name)) { yield return w; }
                CloseAll<Dialog_DMC>();
            }
        }

        // ---------------------------------------------------------------- supply requisition and enlistment issue

        /// <summary>Quotas, cooldown, delivery, the crate itself (install, open, wreck, save), and what new privates are given.</summary>
        private static IEnumerable<int> SupplySection(Map map, Pawn officer, WorldComponent_DMC dmc)
        {
            Section("Supply requisition");
            WorldComponent_DMCSupply all = WorldComponent_DMCSupply.Get;
            DMCSupplyOrder supply = all.equipment, ammo = all.ammunition;
            ROCA_DMCSettingsDef s = ROCA_DMCSettingsDef.Settings;
            FieldInfo next = AccessTools.Field(typeof(DMCSupplyOrder), "nextRequestTick");
            FieldInfo arrival = AccessTools.Field(typeof(DMCSupplyOrder), "arrivalTick");
            FieldInfo dest = AccessTools.Field(typeof(DMCSupplyOrder), "destination");
            ROCA_CooperationLevelDef oldLevel = dmc.level;
            void Coop(int n) => dmc.level = ROCA_CooperationLevelDef.Ordered.First(l => l.level == n);
            // The unit section may leave another type behind; this section is about the infantry list.
            ResetFormation(dmc, ROCA_EchelonDef.Lowest);
            ThingDef rifle = ThingDef.Named("ROCA_T65AR"), helmet = ThingDef.Named("ROCA_Apparel_M1Helmet"),
                bdu = ThingDef.Named("ROCA_Apparel_FieldUniform"), cap = ThingDef.Named("ROCA_Apparel_FieldCap"), k2 = ThingDef.Named("ROCA_T65K2AR");
            string Camo(Thing t)
            {
                ThingComp comp = ((ThingWithComps)t).AllComps.FirstOrDefault(c => c.GetType().Name == "CompPaintable");
                return (AccessTools.Field(comp.GetType(), "camoDef").GetValue(comp) as Def)?.defName;
            }
            void Tick(int n) { for (int i = 0; i < n; i++) { Find.TickManager.DoSingleTick(); } }

            // quota
            ROCA_SupplySlot slot = ROCA_UnitTypeDef.Default.supplySlots.First(x => x.key == "Rifle");
            string quotas = string.Join(",", new[] { 0, 1, 6, 16, 24, 30 }.Select(slot.Quota));
            Check(quotas == "0,2,3,8,12,12", "Quota for 0/1/6/16/24/30 soldiers", quotas);
            Check(WorldComponent_DMCSupply.CrateFor(8).defName == "ROCA_SupplyCrate_Small" && WorldComponent_DMCSupply.CrateFor(9).defName == "ROCA_SupplyCrate_Medium"
                && WorldComponent_DMCSupply.CrateFor(25).defName == "ROCA_SupplyCrate_Large", "Crate size follows the load");

            // enlistment issue
            List<Pawn> recruits = new List<Pawn>();
            for (int i = 0; i < 2; i++)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer, mustBeCapableOfViolence: true));
                GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(officer.Position, map, 8), map);
                recruits.Add(p);
            }
            Find.WindowStack.Add(new Dialog_DMCEnlist(recruits));
            foreach (int w in Shot("42_DMC_Enlist_Issue")) { yield return w; }
            CloseAll<Dialog_DMCEnlist>();
            List<Thing> Lying(ThingDef d) => map.listerThings.ThingsOfDef(d).ToList();
            HashSet<Thing> old = new HashSet<Thing>(Lying(bdu).Concat(Lying(cap)));
            Check(DMCComms.Enlist(recruits) == 2 && recruits.All(p => ROCARankUtil.GetRank(p) == ROCARankUtil.LowestRank), "Two recruits become privates and are issued kit");
            Tick(600);
            yield return 1;
            List<Thing> kit = Lying(bdu).Concat(Lying(cap)).Where(t => !old.Contains(t)).ToList();
            Check(kit.Count(t => t.def == bdu) == 4 && kit.Count(t => t.def == cap) == 2, "They get two BDUs and one field cap each",
                kit.Count(t => t.def == bdu) + " BDU, " + kit.Count(t => t.def == cap) + " caps");
            Check(kit.All(t => Camo(t) == "ROCA_Camo_Digital"), "The issued kit is painted in digital camouflage", string.Join(", ", kit.Select(Camo)));
            Check(kit.All(t => !t.IsForbidden(Faction.OfPlayer) && t.HitPoints >= t.MaxHitPoints - 3), "It is allowed and undamaged (some wear from lying outdoors)",
                string.Join(", ", kit.Select(t => t.def.defName + " " + t.HitPoints + "/" + t.MaxHitPoints + (t.IsForbidden(Faction.OfPlayer) ? " forbidden" : "") + " " + t.Position)));
            if (kit.Count > 0)
            {
                Find.CameraDriver.JumpToCurrentMapLoc(kit[0].Position);
                Select(kit[0]);
                foreach (int w in Shot("43_Enlist_Issue_Dropped")) { yield return w; }
            }
            ROCARankUtil.Discharge(recruits[0]);
            Check(DMCComms.Enlist(recruits) == 0 && ROCARankUtil.IsSoldier(recruits[0]), "Discharging and enlisting again gives nothing more");

            // who may request
            next.SetValue(supply, -1);
            arrival.SetValue(supply, -1);
            Coop(1);
            Check(!supply.CanRequest(map).Accepted, "Refused at cooperation level 1", supply.CanRequest(map).Reason);
            foreach (int w in SupplyShot(officer, dmc, "44_DMC_Supply_Level1", null)) { yield return w; }
            Coop(2);
            Check(supply.CanRequest(map).Accepted, "Open at cooperation level 2", supply.CanRequest(map).Reason);
            Check(!supply.Submit(new Dictionary<ThingDef, int>(), map).Accepted && !supply.InTransit && supply.CooldownDaysLeft == 0f, "An empty request is refused and costs nothing");
            Check(!supply.Submit(new Dictionary<ThingDef, int> { [k2] = 1, [cap] = 5 }, map).Accepted, "Equipment above the level or outside the list is refused");
            int quota = slot.Quota(ROCARankUtil.ColonySoldierCount());
            Dictionary<ThingDef, int> want = new Dictionary<ThingDef, int> { [rifle] = 99, [helmet] = 1, [bdu] = 2 };
            foreach (int w in SupplyShot(officer, dmc, "45_DMC_Supply_Choose", new Dictionary<ThingDef, int> { [rifle] = quota, [helmet] = 1, [bdu] = 2 })) { yield return w; }

            // cooldown and delivery time
            int now = Find.TickManager.TicksGame;
            List<float> days = new List<float>();
            for (int i = 0; i < 200; i++)
            {
                next.SetValue(supply, -1);
                arrival.SetValue(supply, -1);
                supply.Submit(want, map);
                days.Add(((int)arrival.GetValue(supply) - now) / (float)GenDate.TicksPerDay);
            }
            Check(days.Min() >= 7f && days.Max() <= 15f && days.Max() - days.Min() > 6f, "Delivery takes 7 to 15 days", days.Min().ToString("0.0") + " to " + days.Max().ToString("0.0"));
            Check(supply.Pending.First(l => l.def == rifle).count == quota, "Amounts above the quota are cut to it", quota + " rifles");
            Check(!supply.Submit(want, map).Accepted, "No second request while waiting", supply.CanRequest(map).Reason);
            foreach (int w in SupplyShot(officer, dmc, "46_DMC_Supply_InTransit", null)) { yield return w; }

            // saving in transit
            string path = Path.Combine(GenFilePaths.SaveDataFolderPath, "supply_roundtrip.xml");
            object home = dest.GetValue(supply);
            Check(home == map.Parent, "Bound for the map it was asked from");
            dest.SetValue(supply, null); // a cross-reference cannot resolve outside a full load
            int errorsBefore = errors.Count;
            Scribe.saver.InitSaving(path, "test");
            all.ExposeData();
            Scribe.saver.FinalizeSaving();
            WorldComponent_DMCSupply loadedAll = new WorldComponent_DMCSupply(Find.World);
            Scribe.loader.InitLoading(path);
            loadedAll.ExposeData();
            Scribe.loader.FinalizeLoading();
            DMCSupplyOrder copy = loadedAll.equipment;
            Check(WorldComponent_DMCSupply.ListText(copy.Pending) == WorldComponent_DMCSupply.ListText(supply.Pending) && copy.InTransit
                && Equals(arrival.GetValue(copy), arrival.GetValue(supply)) && copy.CooldownDaysLeft == supply.CooldownDaysLeft && errors.Count == errorsBefore, "A request in transit survives saving");
            dest.SetValue(supply, home);

            // arrival through the world tick
            int due = (int)arrival.GetValue(supply);
            int hour = (due / GenDate.TicksPerHour + 1) * GenDate.TicksPerHour;
            Find.TickManager.DebugSetTicksGame(hour - GenDate.TicksPerHour);
            all.WorldComponentTick();
            Check(supply.InTransit, "Nothing arrives early");
            Find.TickManager.DebugSetTicksGame(hour);
            int letters = Find.LetterStack.LettersListForReading.Count;
            all.WorldComponentTick();
            Check(!supply.InTransit && Find.LetterStack.LettersListForReading.Count == letters + 1, "It is dropped on the first hour after its time, with a letter");
            string letterText = (Find.LetterStack.LettersListForReading.Last() as ChoiceLetter)?.Text.ToString() ?? "";
            Check(letterText.Contains(rifle.LabelCap.ToString() + " x" + quota), "The letter lists the contents", letterText.Replace("\n", " | "));
            Find.TickManager.DebugSetTicksGame(now + 30 * GenDate.TicksPerDay - 10);
            Check(!supply.CanRequest(map).Accepted, "Refused just before day 30", supply.CanRequest(map).Reason);
            Find.TickManager.DebugSetTicksGame(now + 30 * GenDate.TicksPerDay);
            Check(supply.CanRequest(map).Accepted, "Allowed on day 30", supply.CanRequest(map).Reason);
            Find.TickManager.DebugSetTicksGame(hour);
            Tick(600);
            yield return 1;

            // the crate
            Building_ROCASupplyCrate crate = LandedCrate(map);
            Check(crate != null && !crate.def.Minifiable && crate.Faction == Faction.OfPlayer && !map.listerThings.ThingsInGroup(ThingRequestGroup.MinifiedThing).OfType<MinifiedThing>().Any(m => m.InnerThing is Building_ROCASupplyCrate),
                "A supply crate has landed as a building that cannot be packed");
            if (crate != null)
            {
                ThingOwner held = crate.GetDirectlyHeldThings();
                Check(held.Count(t => t.def == rifle) == quota && held.Count(t => t.def == helmet) == 1 && held.Count(t => t.def == bdu) == 2 && held.Count == quota + 3,
                    "It holds exactly what was asked for", held.ContentsString);
                Check(held.All(t => !t.TryGetQuality(out QualityCategory q) || q == QualityCategory.Poor), "Everything in it is of poor quality");
                Check(held.Where(t => t.def == bdu).All(t => Camo(t) == "ROCA_Camo_Digital"), "The uniforms in it are camouflaged");
                errorsBefore = errors.Count;
                crate.SetFactionDirect(null);
                Scribe.saver.InitSaving(path, "test");
                Thing saved = crate;
                Scribe_Deep.Look(ref saved, "crate");
                Scribe.saver.FinalizeSaving();
                crate.SetFactionDirect(Faction.OfPlayer);
                string packXml = File.ReadAllText(path);
                Check(packXml.Split(new[] { "<def>ROCA_T65AR</def>" }, StringSplitOptions.None).Length - 1 == quota && errors.Count == errorsBefore, "Its contents are written to a save");

                // landed: it can be opened there
                IntVec3 cell = crate.Position;
                officer.Position = CellFinder.RandomClosewalkCellNear(cell, map, 6);
                officer.Notify_Teleported();
                Check(crate.CanOpen && held.Count == quota + 3 && !crate.GetGizmos().OfType<Designator_Install>().Any(), "It can be opened where it landed, and offers no reinstalling");
                Select(crate);
                Find.CameraDriver.JumpToCurrentMapLoc(crate.Position);
                CloseAll<Dialog_GiveName>(); // vanilla asks for a colony name once days have passed
                foreach (int w in Shot("48_SupplyCrate_Landed")) { yield return w; }
                // push it somewhere else by hand, with everything in it
                foreach (Thing t in map.listerThings.ThingsOfDef(ThingDef.Named("ROCA_PalletJack")).ToList()) { t.Destroy(); }
                CompRelocatable move = crate.GetComp<CompRelocatable>();
                IntVec3 to = GenRadial.RadialCellsAround(cell, 20f, false).FirstOrDefault(c => c.DistanceTo(cell) > 5f && move.CanPlaceAt(c, Rot4.North, map).Accepted);
                move.SetOrder(to, Rot4.North);
                officer.drafter.Drafted = false;
                officer.needs.food.CurLevelPercentage = 1f;
                officer.needs.rest.CurLevelPercentage = 1f;
                officer.jobs.TryTakeOrderedJob(((WorkGiver_Scanner)DefDatabase<WorkGiverDef>.GetNamed("FFF_Relocate").Worker).JobOnThing(officer, crate), JobTag.Misc);
                for (int i = 0; i < 6000 && !(crate.Spawned && crate.Position == to); i++)
                {
                    Find.TickManager.DoSingleTick();
                    if (i % 100 == 0) { yield return 1; }
                }
                Check(crate.Spawned && crate.Position == to && held.Count == quota + 3, "Pushed elsewhere by hand, with its contents", cell + " to " + crate.Position + ", wanted " + to + "; " + held.Count + " items");
                if (!crate.Spawned) { yield break; }
                Pawn opener = recruits[0];
                opener.drafter.Drafted = false;
                opener.needs.food.CurLevelPercentage = 1f;
                opener.needs.rest.CurLevelPercentage = 1f;
                map.designationManager.AddDesignation(new Designation(crate, DesignationDefOf.Open));
                Check(opener.CanReserveAndReach(crate, PathEndMode.InteractionCell, Danger.Deadly), "A colonist can reach it to open it");
                opener.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Open, crate), JobCondition.InterruptForced);
                List<Thing> contents = held.ToList();
                for (int i = 0; i < 4000 && crate.HasAnyContents; i++)
                {
                    Find.TickManager.DoSingleTick();
                    if (i % 100 == 0) { yield return 1; }
                }
                Check(!crate.HasAnyContents && contents.All(t => t.Spawned), "The colonist opens it and everything comes out", contents.Count(t => t.Spawned) + "/" + contents.Count);
                List<string> donatable = new List<string>();
                int judged = 0;
                foreach (ROCA_CooperationLevelDef l in ROCA_CooperationLevelDef.Ordered.Where(x => x.level >= 2))
                {
                    foreach (Thing t in ROCA_UnitTypeDef.Ordered.SelectMany(u => u.ItemsAt(l.level)).Concat(s.ammoSlots.SelectMany(x => x.ItemsAt(l.level))).Distinct().SelectMany(d => DMCIssue.Make(d, 1, l.supplyQuality, null)))
                    {
                        judged++;
                        if (DMCDonation.Evaluate(t, l).Accepted) { donatable.Add(t.def.defName + "@" + l.level); }
                        t.Destroy();
                    }
                }
                Check(judged > 20 && donatable.Count == 0, "Nothing the command issues at any level can be donated back", judged + " judged; accepted: " + string.Join(", ", donatable));
                crate.Destroy(DestroyMode.Deconstruct);
                foreach (Thing t in contents.Where(t => !t.Destroyed)) { t.Destroy(); }
            }

            // landing: clear of the pallets
            CellFinder.TryFindRandomCellNear(map.Center, map, 60, c => CellRect.CenteredOn(c, 6).Cells.All(o => o.InBounds(map) && o.Standable(map) && !o.Roofed(map) && !o.Fogged(map) && o.GetFirstItem(map) == null), out IntVec3 yard);
            Thing pallet = ThingMaker.MakeThing(DefDatabase<ThingDef>.AllDefs.First(d => typeof(Building_ROCAPallet).IsAssignableFrom(d.thingClass) && d.size.Area >= 6), null);
            pallet.SetFactionDirect(Faction.OfPlayer);
            GenSpawn.Spawn(pallet, yard, map);
            foreach (ThingDef d in ROCA_DMCSettingsDef.Settings.supplyCrates.Select(o => o.crateDef))
            {
                bool found = ROCACrates.TryFindLanding(d, yard, map, new List<CellRect>(), out IntVec3 at, out Rot4 r, usePallets: false);
                CellRect rect = GenAdj.OccupiedRect(at, r, d.size);
                Check(found && !rect.Overlaps(pallet.OccupiedRect()) && rect.Cells.All(o => o.Standable(map) && !o.Roofed(map)), d.defName + " lands on open ground beside a pallet, not on it", at + " against " + pallet.OccupiedRect());
            }
            pallet.Destroy();

            // the large one goes on a pallet jack, loaded
            Building_ROCASupplyCrate big = (Building_ROCASupplyCrate)ThingMaker.MakeThing(ThingDef.Named("ROCA_SupplyCrate_Large"));
            big.SetFactionDirect(Faction.OfPlayer);
            Thing load0 = ThingMaker.MakeThing(ThingDefOf.Steel);
            load0.stackCount = 50;
            big.TryAcceptThing(load0);
            GenSpawn.Spawn(big, yard + new IntVec3(4, 0, 2), map, Rot4.North);
            officer.Position = yard;
            officer.Notify_Teleported();
            foreach (int w in MoveByJack(map, officer, big, yard + new IntVec3(-3, 0, 2), "48b_SupplyCrate_Jack")) { yield return w; }
            Check(big.Spawned && big.GetDirectlyHeldThings().Contains(load0) && load0.stackCount == 50, "Its load came with it");
            big.Destroy();

            // wrecked unopened
            next.SetValue(supply, -1);
            supply.Submit(want, map);
            Check(supply.TryDeliver(), "A second delivery");
            Tick(600);
            yield return 1;
            crate = LandedCrate(map);
            Check(crate != null, "It lands too");
            if (crate != null)
            {
                // as an older save has it: packed up, lying on the ground
                List<Thing> contents = crate.GetDirectlyHeldThings().ToList();
                IntVec3 at = crate.Position;
                crate.DeSpawn();
                MinifiedThing pack = (MinifiedThing)ThingMaker.MakeThing(ThingDefOf.MinifiedThing);
                pack.InnerThing = crate;
                GenSpawn.Spawn(pack, at, map);
                Traverse.Create(all).Field("checkedForPacked").SetValue(false); // as after loading
                all.WorldComponentTick();
                Check(pack.Destroyed && crate.Spawned && crate.Position.DistanceTo(at) < 5f && crate.GetDirectlyHeldThings().Count == contents.Count, "Old saves: a packed crate is set down with its contents", crate.Position + " from " + at);

                crate.Destroy(DestroyMode.KillFinalize);
                Check(contents.Count == quota + 3 && contents.All(t => t.Spawned), "Wrecking a crate spills the contents", contents.Count(t => t.Spawned) + "/" + contents.Count);
                foreach (Thing t in contents.Where(t => !t.Destroyed)) { t.Destroy(); }
            }

            // the command falls while supplies are on the way; reorganising does not change a request
            next.SetValue(supply, -1);
            supply.Submit(want, map);
            letters = Find.LetterStack.LettersListForReading.Count;
            all.Notify_Collapsed();
            Check(!supply.InTransit && Find.LetterStack.LettersListForReading.Count == letters + 1, "Supplies in transit are lost when the command collapses, with a letter");
            all.Notify_Collapsed();
            Check(Find.LetterStack.LettersListForReading.Count == letters + 1, "No letter when nothing was on the way");

            // ammunition: its own form and cooldown
            bool ce = ModsConfig.IsActive("CETeam.CombatExtended");
            supply.ClearCooldown();
            ammo.ClearCooldown();
            Coop(4);
            int men = ROCARankUtil.ColonySoldierCount();
            Check(ROCA_UnitTypeDef.Ordered.All(u => WorldComponent_DMC.IssueSlots(u, 6, false).All(x => !x.items.Any(d => d.defName.StartsWith("Ammo_") || d.defName.StartsWith("Shell_") || d.defName.Contains("Missile_")))), "No ammunition is left on the equipment form");
            if (!ce)
            {
                Check(dmc.IssueSlots(6, true).Count == 0 && !ammo.Submit(want, map).Accepted, "Infantry has no ammunition to ask for without Combat Extended", ammo.Submit(want, map).Reason);
                foreach (int w in SupplyShot(officer, dmc, "49_DMC_Supply_NoAmmo", null, true)) { yield return w; }
            }
            else
            {
                List<ThingDef> rounds = dmc.IssueSlots(6, true).SelectMany(x => x.items).ToList();
                Check(rounds.Count == 3 && rounds.All(d => d.defName.EndsWith("_FMJ")) && dmc.IssueSlots(2, true).SelectMany(x => x.items).SequenceEqual(rounds), "Rifle, machine gun and pistol rounds from level 2, full metal jacket only", string.Join(", ", rounds.Select(d => d.LabelCap)));
                int most = dmc.IssueSlots(2, true)[0].Quota(men);
                Check(most == Mathf.Clamp(men * 180, 360, 3600), "180 rounds a head", men + " soldiers: " + most);
                foreach (int w in SupplyShot(officer, dmc, "49_DMC_Supply_Ammo", new Dictionary<ThingDef, int> { [rounds[0]] = 240, [rounds[1]] = 60 }, true)) { yield return w; }
                Dictionary<ThingDef, int> load = new Dictionary<ThingDef, int> { [rounds[0]] = 240, [rounds[1]] = 99999, [rifle] = 1 };
                Check(ammo.Submit(load, map).Accepted && ammo.Pending.Sum(l => l.count) == most && ammo.Pending.All(l => rounds.Contains(l.def)), "Cut to the quota, and equipment is not on this form", WorldComponent_DMCSupply.ListText(ammo.Pending).Replace("\n", ", "));
                Check(supply.Submit(want, map).Accepted && !ammo.CanRequest(map).Accepted, "Equipment can be requested while ammunition is on its way", ammo.CanRequest(map).Reason);

                // both land at the same moment
                foreach (DMCSupplyOrder o in new[] { supply, ammo }) { arrival.SetValue(o, Find.TickManager.TicksGame); }
                Find.TickManager.DebugSetTicksGame((Find.TickManager.TicksGame / GenDate.TicksPerHour + 1) * GenDate.TicksPerHour);
                all.WorldComponentTick();
                Tick(600);
                yield return 1;
                List<Building_ROCASupplyCrate> both = SupplyCrates(map);
                Building_ROCASupplyCrate one = LandedCrate(map);
                List<Thing> got = one?.GetDirectlyHeldThings().ToList() ?? new List<Thing>();
                Check(both.Count == 2 && got.Where(t => rounds.Contains(t.def)).Sum(t => t.stackCount) == most && got.Count(t => t.def == rifle) == quota, "Two crates land side by side with everything in them", both.Count + " crates: " + string.Join(", ", got.Select(t => t.LabelCap)));
                one?.Destroy();
            }

            File.Delete(path);
            Find.TickManager.DebugSetTicksGame(now + 2000);
            supply.ClearCooldown();
            ammo.ClearCooldown();
            foreach (Thing t in kit.Where(t => !t.Destroyed)) { t.Destroy(); }
            foreach (Pawn p in recruits) { p.Destroy(); }
            dmc.level = oldLevel;
        }

        private static IEnumerable<int> SupplyShot(Pawn officer, WorldComponent_DMC dmc, string name, Dictionary<ThingDef, int> choose, bool ammo = false)
        {
            DMCComms.OpenComms(officer, dmc.Faction);
            Dialog_DMC dialog = Find.WindowStack.WindowOfType<Dialog_DMC>();
            Check(dialog != null, "The command screen opens for " + name);
            if (dialog != null)
            {
                DmcTabField.SetValue(dialog, Enum.Parse(DmcTabField.FieldType, "Supply"));
                DMCSupplyPanel panel = new DMCSupplyPanel(officer.Map);
                AccessTools.Field(typeof(DMCSupplyPanel), "chosenFor").SetValue(panel, dmc.UnitType);
                AccessTools.Field(typeof(DMCSupplyPanel), "ammo").SetValue(panel, ammo);
                Dictionary<ThingDef, int> chosen = (Dictionary<ThingDef, int>)AccessTools.Field(typeof(DMCSupplyPanel), "chosen").GetValue(panel);
                foreach (KeyValuePair<ThingDef, int> p in choose ?? new Dictionary<ThingDef, int>()) { chosen[p.Key] = p.Value; }
                AccessTools.Field(typeof(Dialog_DMC), "supplyPanel").SetValue(dialog, panel);
                foreach (int w in Shot(name)) { yield return w; }
                CloseAll<Dialog_DMC>();
            }
        }

        // ---------------------------------------------------------------- service age

        /// <summary>Enlisting up to 32; notice a year ahead; discharge at the age limit of each rank, officers included.</summary>
        private static IEnumerable<int> ServiceAgeSection(Map map, Pawn officer, WorldComponent_DMC dmc)
        {
            Section("Service limits");
            ROCA_DMCSettingsDef.Settings.serviceLimits = true;
            Dictionary<Pawn, long> ages = ROCARankUtil.AllSoldiers().ToDictionary(p => p, p => p.ageTracker.AgeBiologicalTicks);
            void Age(Pawn p, float years) => p.ageTracker.AgeBiologicalTicks = (long)(years * GenDate.TicksPerYear);
            foreach (Pawn p in ages.Keys) { Age(p, 22f); }
            List<Pawn> made = new List<Pawn>();
            Pawn Make(float years, string rank)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer, mustBeCapableOfViolence: true, fixedBiologicalAge: 22f));
                GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(officer.Position, map, 8), map);
                Age(p, years);
                if (rank != null) { ROCARankUtil.SetRank(p, RankOf(rank), rank == "Lieutenant" ? BranchOf("Infantry") : null); }
                made.Add(p);
                return p;
            }
            string Text(string label) => (Find.LetterStack.LettersListForReading.LastOrDefault(l => l.Label == label.Translate()) as ChoiceLetter)?.Text.ToString();
            void Hour() { for (int i = 0; i < 2500; i++) { Find.TickManager.DoSingleTick(); } }

            Pawn young = Make(32.9f, null), old = Make(33.01f, null);
            Check(DMCComms.EnlistCandidates().Contains(young) && !DMCComms.EnlistCandidates().Contains(old), "32 may enlist, 33 may not");
            Pawn pacifist = null;
            for (int i = 0; i < 400 && pacifist == null; i++)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true, fixedBiologicalAge: 22f));
                if (DMCComms.CannotFight(p)) { pacifist = p; } else { p.Destroy(); }
            }
            Check(pacifist != null, "A colonist incapable of violence for the test");
            if (pacifist == null) { yield break; }
            GenSpawn.Spawn(pacifist, CellFinder.RandomClosewalkCellNear(officer.Position, map, 8), map);
            made.Add(pacifist);
            Check(!DMCComms.EnlistCandidates().Contains(pacifist) && DMCComms.Civilians().Contains(pacifist), "One incapable of violence may not enlist", DMCComms.EnlistBlocker(pacifist));
            DMCComms.Enlist(new[] { pacifist });
            Check(!ROCARankUtil.IsSoldier(pacifist), "Not even when enlisted directly");
            DMCComms.OpenComms(officer, dmc.Faction);
            DmcTabField.SetValue(Find.WindowStack.WindowOfType<Dialog_DMC>(), Enum.Parse(DmcTabField.FieldType, "Personnel"));
            foreach (int w in Shot("81_DMC_Personnel_Age")) { yield return w; }
            CloseAll<Dialog_DMC>();
            DMCComms.OpenEnlistWindow();
            foreach (int w in Shot("82_DMC_Enlist_Age")) { yield return w; }
            CloseAll<Dialog_DMCEnlist>();
            DMCComms.Enlist(new[] { young, old });
            Check(ROCARankUtil.IsSoldier(young) && !ROCARankUtil.IsSoldier(old), "Nor can one of 33 be enlisted along with others");

            // past the old limit of 30, and within the limits of their ranks
            Pawn sergeant = Make(48.5f, "StaffSergeant"), chief = Make(52f, "SFC"), lieutenant = Make(35f, "Lieutenant"), exempt = Make(55f, "Sergeant");
            Pawn captain = Make(49.5f, "Captain"), general = Make(80f, "GeneralFirstClass");
            ROCARankUtil.RankHediff(exempt).serviceAgeExempt = true;
            Age(young, 44.5f);
            Check(DMCServiceAge.PromotionBlocker(ROCARankUtil.RankHediff(chief), RankOf("Lieutenant")) != null
                && DMCServiceAge.PromotionBlocker(ROCARankUtil.RankHediff(chief), RankOf("MasterSergeant")) == null
                && DMCServiceAge.PromotionBlocker(ROCARankUtil.RankHediff(sergeant), RankOf("Lieutenant")) == null,
                "A sergeant first class of 52 is too old for a commission, not for master sergeant", DMCServiceAge.PromotionBlocker(ROCARankUtil.RankHediff(chief), RankOf("Lieutenant")));
            Hour();
            string notice = Text("ROCA_DMC_AgeWarnLabel");
            Check(notice != null && notice.Contains(young.LabelShortCap) && notice.Contains(captain.LabelShortCap) && notice.Split('\n').Count(l => l.StartsWith("  - ")) == 2, "Notice is given within a year of the limit, not earlier", notice);
            int letters = Find.LetterStack.LettersListForReading.Count(l => l.Label == "ROCA_DMC_AgeWarnLabel".Translate());
            Hour();
            Check(Find.LetterStack.LettersListForReading.Count(l => l.Label == "ROCA_DMC_AgeWarnLabel".Translate()) == letters, "Only once");
            foreach (int w in OpenServiceTab(young)) { yield return w; }
            foreach (int w in Shot("83_ITab_ServiceAge")) { yield return w; }
            CloseInspectTab();
            Age(young, 44.9999f);
            Age(sergeant, 50.01f);
            Age(captain, 50.01f);
            // the first hourly check may fall just before the birthday
            Hour();
            Hour();
            string gone = Text("ROCA_DMC_AgeDischargeLabel");
            Check(!ROCARankUtil.IsSoldier(young) && !ROCARankUtil.IsSoldier(sergeant) && young.IsFreeColonist, "A private of 45 and a staff sergeant of 50 are discharged and stay as colonists", gone);
            Check(!ROCARankUtil.IsSoldier(captain), "So is a captain of 50");
            Check(gone != null && gone.Contains(sergeant.LabelShortCap), "A letter names them");
            Check(ROCARankUtil.IsSoldier(lieutenant) && ROCARankUtil.IsSoldier(chief) && ROCARankUtil.IsSoldier(general) && ROCARankUtil.IsSoldier(exempt) && ages.Keys.All(ROCARankUtil.IsSoldier), "Those within the limits of their rank, a general first class of 80, exempt veterans and the young stay in service");
            Check(!DMCComms.EnlistCandidates().Contains(young), "The discharged cannot enlist again");

            // a rank record from a save older than the rule
            string path = Path.Combine(GenFilePaths.SaveDataFolderPath, "age_roundtrip.xml");
            Pawn veteran = Make(55f, "Sergeant");
            Hediff_ROCARank Reload(bool strip)
            {
                Hediff_ROCARank h = ROCARankUtil.RankHediff(veteran), copy = null;
                Scribe.saver.InitSaving(path, "test");
                Scribe_Deep.Look(ref h, "h");
                Scribe.saver.FinalizeSaving();
                if (strip) { File.WriteAllText(path, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path), "<rocaService(Age|Limit)[^\n]*\n", "\n")); }
                Scribe.loader.InitLoading(path);
                Scribe_Deep.Look(ref copy, "h");
                copy.pawn = veteran;
                Scribe.loader.FinalizeLoading();
                return copy;
            }
            Hediff_ROCARank before = Reload(true), after = Reload(false);
            yield return 5;
            Check(before.serviceAgeExempt && !after.serviceAgeExempt, "Soldiers already past the limit of their rank in a save older than the rule are exempt, others are not", before.serviceAgeExempt + " / " + after.serviceAgeExempt);
            File.Delete(path);

            foreach (Pawn p in made) { p.Destroy(); }
            foreach (KeyValuePair<Pawn, long> p in ages) { p.Key.ageTracker.AgeBiologicalTicks = p.Value; }
            ROCA_DMCSettingsDef.Settings.serviceLimits = false;
        }

        // ---------------------------------------------------------------- garrison, medical, chemical and maintenance companies

        /// <summary>The four support companies: conditions, a request for one of everything, its delivery, and their off-map support.</summary>
        private static IEnumerable<int> ServiceSection(Map map, Pawn officer, WorldComponent_DMC dmc)
        {
            Section("Garrison, medical, chemical and maintenance companies");
            WorldComponent_DMCSupply supply = WorldComponent_DMCSupply.Get;
            ROCA_RankDef oldRank = ROCARankUtil.GetRank(officer);
            ROCA_BranchDef oldBranch = ROCARankUtil.GetBranch(officer);
            ROCA_CooperationLevelDef oldLevel = dmc.level;
            int shot = 72;
            foreach ((string name, string echelon, string below, int level, string rank, string lower) in new[]
                     {
                         ("Guard", "Company", "Platoon", 3, "FirstLieutenant", null),
                         ("Medical", "Company", "Platoon", 3, "FirstLieutenant", "Lieutenant"),
                         ("Chemical", "Battalion", "Company", 4, "Captain", "FirstLieutenant"),
                         ("Maintenance", "Brigade", "Battalion", 5, "Captain", "FirstLieutenant"),
                     })
            {
                ROCA_UnitTypeDef unit = UnitOf(name);
                dmc.level = ROCA_CooperationLevelDef.Ordered.First(l => l.level == level);
                ResetFormation(dmc, EchelonOf(below));
                Check(!CanFormMain(dmc, unit).Accepted, name + " refused in a " + below, CanFormMain(dmc, unit).Reason);
                ResetFormation(dmc, EchelonOf(echelon));
                if (lower != null)
                {
                    Command(dmc, officer, dmc.MainEchelon, lower, "Infantry");
                    Check(!CanFormMain(dmc, unit).Accepted, name + " refused under a " + lower, CanFormMain(dmc, unit).Reason);
                }
                Command(dmc, officer, dmc.MainEchelon, rank, "Infantry");
                bool formed = FormMain(dmc, unit);
                Check(formed, name + " formed under a " + rank, CanFormMain(dmc, unit).Reason);
                if (!formed) { continue; }
                Check(unit.symbol != "" && unit.SymbolFor(EchelonOf("Company")) != null && unit.SymbolFor(EchelonOf("Company")) != BaseContent.BadTex, name + " has a symbol");
                Info(name + " slots at 5 / 12 / 24 soldiers: " + string.Join("; ", unit.supplySlots.Select(s => s.key + " " + s.Quota(5) + "/" + s.Quota(12) + "/" + s.Quota(24))));
                foreach (int w in UnitShot(officer, dmc, shot++ + "_DMC_Unit_" + name, dmc.MainEchelon, 1, unit)) { yield return w; }

                // one kind from every slot, as much as the quota allows
                int men = ROCARankUtil.ColonySoldierCount();
                Dictionary<ThingDef, int> want = new Dictionary<ThingDef, int>();
                foreach (DMCIssueSlot s in dmc.IssueSlots(level, false).Concat(dmc.IssueSlots(level, true)))
                {
                    int left = s.Quota(men);
                    foreach (ThingDef d in s.items) { int n = d == s.items.Last() ? left : Math.Min(left, Math.Max(1, s.slot.step)); if (n > 0) { want[d] = n; left -= n; } }
                }
                foreach (int w in SupplyShot(officer, dmc, shot++ + "_DMC_Supply_" + name, want)) { yield return w; }
                Check(RequestAndDrop(supply, want, map), name + ": everything on the list is requested and dropped", supply.equipment.CanRequest(map).Reason);
                for (int i = 0; i < 600; i++) { Find.TickManager.DoSingleTick(); }
                yield return 1;
                Building_ROCASupplyCrate pack = LandedCrate(map);
                Check(pack != null, name + ": the crate lands");
                if (pack != null)
                {
                    List<Thing> held = pack.GetDirectlyHeldThings().ToList();
                    Dictionary<ThingDef, int> got = held.GroupBy(t => t.GetInnerIfMinified().def).ToDictionary(g => g.Key, g => g.Sum(t => t.stackCount));
                    Check(got.Count == want.Count && want.All(p => got.TryGetValue(p.Key, out int n) && n == p.Value), name + ": the crate holds exactly what was asked for", string.Join(", ", held.Select(t => t.LabelCap)));
                    Check(held.All(t => !DMCDonation.Evaluate(t.GetInnerIfMinified(), dmc.level).Accepted), name + ": none of it can be donated back", string.Join(", ", held.Where(t => DMCDonation.Evaluate(t.GetInnerIfMinified(), dmc.level).Accepted).Select(t => t.LabelCap)));
                    pack.Destroy();
                }
            }

            // off-map support: each call does what it says
            IntVec3 Target() => GenRadial.RadialCellsAround(officer.Position, 50f, false)      // looked for anew each time: the last drop may have left something there
                .Where(c => c.DistanceTo(officer.Position) > 10f && c.InBounds(map) && DropCellFinder.IsGoodDropSpot(c, map, false, false))
                .OrderByDescending(c => CellRect.CenteredOn(c, 6).Cells.Count(o => o.InBounds(map) && o.Standable(map) && !o.Roofed(map) && !o.Fogged(map))).First();
            foreach (ROCA_SupportDef s in new[] { "Guard", "Medical", "Chemical", "Maintenance" }.SelectMany(n => UnitOf(n).formations).SelectMany(f => f.supports).Distinct())
            {
                IntVec3 target = Target();
                Check(s.Worker.CanUseNow(officer).Accepted && s.Worker.ValidTarget(map, target).Accepted, s.label + " can be called here", s.Worker.CanUseNow(officer).Reason + s.Worker.ValidTarget(map, target).Reason);
                HashSet<Thing> before = new HashSet<Thing>(map.listerThings.AllThings);
                Dictionary<ThingDef, int> stock = s.things.ToDictionary(x => x.thingDef, x => map.listerThings.ThingsOfDef(x.thingDef).Sum(t => t.stackCount));
                Check(s.Worker.Execute(officer, target), s.label + " is carried out");
                bool seen = false;
                string result = "";
                for (int i = 0; i < 1800 && !seen; i++)
                {
                    Find.TickManager.DoSingleTick();
                    if (i % 30 != 0) { continue; }
                    if (s.things.Count > 0)
                    {
                        seen = s.things.All(x => map.listerThings.ThingsOfDef(x.thingDef).Sum(t => t.stackCount) - stock[x.thingDef] == x.count);
                        result = string.Join(", ", s.things.Select(x => x.thingDef.label + " " + (map.listerThings.ThingsOfDef(x.thingDef).Sum(t => t.stackCount) - stock[x.thingDef])));
                    }
                    else if (s.factionDef != null)
                    {
                        List<Pawn> men = map.mapPawns.AllPawnsSpawned.Where(p => !before.Contains(p) && p.Faction?.def == s.factionDef).ToList();
                        seen = i > 900 && men.Count > 1 && men.All(p => !p.HostileTo(Faction.OfPlayer));
                        result = men.Count + " soldiers";
                    }
                    else if (s.defName == "ROCA_Support_Firefoam")
                    {
                        result = map.listerThings.ThingsOfDef(ThingDefOf.Filth_FireFoam).Count(t => !before.Contains(t)) + " cells of foam";
                        seen = i > 900 && !result.StartsWith("0 ");
                    }
                    else
                    {
                        int smoke = GenRadial.RadialCellsAround(target, s.scatterRadius, true).Count(c => c.InBounds(map) && map.gasGrid.DensityAt(c, GasType.BlindSmoke) > 0);
                        result = smoke + " cells of smoke";
                        seen = smoke > 40;
                    }
                }
                Check(seen, s.label + " arrives", result);
                if (s.defName == "ROCA_Support_SmokeWall")
                {
                    Find.CameraDriver.JumpToCurrentMapLoc(target);
                    foreach (int w in Shot("80_Support_SmokeCurtain")) { yield return w; }
                }
                foreach (Thing t in map.listerThings.AllThings.Where(t => !before.Contains(t) && (t is Pawn p ? p.Faction?.def == s.factionDef && s.factionDef != null : s.things.Any(x => x.thingDef == t.def))).ToList()) { t.Destroy(); }
                yield return 1;
            }

            supply.equipment.ClearCooldown();
            supply.ammunition.ClearCooldown();
            ResetFormation(dmc, EchelonOf("Platoon"));
            dmc.level = oldLevel;
            ROCARankUtil.SetRank(officer, oldRank, oldBranch);
        }

        // ---------------------------------------------------------------- mortar company

        /// <summary>The mortar company's conditions and supplies, and the portable mortar from crate to firing to pick-up.</summary>
        private static IEnumerable<int> MortarSection(Map map, Pawn officer, WorldComponent_DMC dmc)
        {
            Section("Mortar company");
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + 11f - GenLocalDate.HourFloat(map)) % 24f * GenDate.TicksPerHour)); // daylight, for the colours in the screenshots
            WorldComponent_DMCSupply supply = WorldComponent_DMCSupply.Get;
            ROCA_UnitTypeDef unit = DefDatabase<ROCA_UnitTypeDef>.GetNamed("ROCA_Unit_Mortar");
            ThingDef mortarDef = ThingDef.Named("ROCA_Turret_Mortar81mm"), he = ThingDef.Named("Shell_HighExplosive"), smoke = ThingDef.Named("Shell_Smoke");
            ROCA_RankDef oldRank = ROCARankUtil.GetRank(officer);
            ROCA_BranchDef oldBranch = ROCARankUtil.GetBranch(officer);
            ROCA_CooperationLevelDef oldLevel = dmc.level;
            ROCA_CooperationLevelDef Level(int n) => ROCA_CooperationLevelDef.Ordered.First(l => l.level == n);

            // conditions
            dmc.level = Level(3);
            ResetFormation(dmc, EchelonOf("Company"));
            Check(!CanFormMain(dmc, unit).Accepted, "Refused without a mortar officer", CanFormMain(dmc, unit).Reason);
            Command(dmc, officer, dmc.MainEchelon, "FirstLieutenant", "Mortar");
            Check(FormMain(dmc, unit), "A mortar officer in command can form the company");
            Check(unit.ItemsAt(3).Contains(mortarDef) && unit.ItemsAt(3).Contains(he) && !unit.ItemsAt(3).Any(d => d.defName == "Shell_Incendiary") && unit.ItemsAt(4).Any(d => d.defName == "Shell_Incendiary"),
                "Mortars, HE and smoke at level 3, incendiary at level 4");
            foreach (int w in UnitShot(officer, dmc, "50_DMC_Unit_Mortar", dmc.MainEchelon, 1, unit)) { yield return w; }
            Dictionary<ThingDef, int> want = new Dictionary<ThingDef, int> { [mortarDef] = 1, [he] = 4, [smoke] = 2 };
            foreach (int w in SupplyShot(officer, dmc, "51_DMC_Supply_Mortar", want)) { yield return w; }
            Check(!DMCDonation.Evaluate(DMCIssue.Make(he, 1, QualityCategory.Poor, null).First(), dmc.level).Accepted, "Issued shells cannot be donated back");
            RecipeDef recipe = DefDatabase<RecipeDef>.GetNamedSilentFail("Make_ROCA_Turret_Mortar81mm");
            Check(recipe != null && recipe.ProducedThingDef == mortarDef && recipe.AllRecipeUsers.Any(u => u.defName == "TableMachining"), "It can be made at the machining table");
            foreach (Fortified.DefRename r in DefDatabase<Fortified.DefRenameDef>.GetNamed("ROCA_DefRenames").renames)
            {
                // Some targets exist only with or without Combat Extended or Exosuit Framework.
                if (GenDefDatabase.GetDefSilentFail(r.defType, r.newDefName, false) == null) { continue; }
                Check(GenDefDatabase.GetDefSilentFail(r.defType, r.oldDefName, false) == null && BackCompatibility.BackCompatibleDefName(r.defType, r.oldDefName) == r.newDefName, "Old saves: " + r.oldDefName + " loads as " + r.newDefName);
            }

            // delivery
            Check(RequestAndDrop(supply, want, map), "A mortar and shells are requested and dropped", supply.equipment.CanRequest(map).Reason);
            for (int i = 0; i < 600; i++) { Find.TickManager.DoSingleTick(); }
            yield return 1;
            Building_ROCASupplyCrate crate = LandedCrate(map);
            Check(crate?.def.defName == "ROCA_SupplyCrate_Medium", "Bulky equipment comes in a medium crate", crate?.def.defName);
            if (crate == null) { yield break; }
            IntVec3 post = CellFinder.RandomClosewalkCellNear(officer.Position, map, 15, c => CellRect.CenteredOn(c, 3).Cells.All(o => o.InBounds(map) && o.Standable(map) && !o.Roofed(map)));
            crate.DeSpawn();
            GenSpawn.Spawn(crate, post + new IntVec3(2, 0, 1), map, Rot4.North);
            List<Thing> contents = crate.GetDirectlyHeldThings().ToList();
            crate.Open();
            crate.Destroy();
            Thing folded = contents.FirstOrDefault(t => t.GetInnerIfMinified().def == mortarDef);
            Check(folded is Fortified.MinifiedThingDeployable && folded.Spawned && contents.Where(t => t.def == he).Sum(t => t.stackCount) == 4, "The crate holds a folded mortar and its shells", string.Join(", ", contents.Select(t => t.LabelCap)));
            if (!(folded is Fortified.MinifiedThingDeployable)) { yield break; }
            Select(folded);
            Find.CameraDriver.JumpToCurrentMapLoc(folded.Position);
            foreach (int w in Shot("52_Mortar_Folded")) { yield return w; }

            // carry
            officer.Position = post;
            officer.Notify_Teleported();
            officer.needs.food.CurLevelPercentage = 1f;
            officer.needs.rest.CurLevelPercentage = 1f;
            float mass = folded.GetStatValue(StatDefOf.Mass);
            Check(mass > 10f && mass < 25f, "One soldier can carry it", mass.ToString("0.#") + " kg");
            folded.TryGetComp<Fortified.CompMinifyToInventory>().DoEffect(officer);
            Check(officer.inventory.innerContainer.Contains(folded), "Picking it up puts it in the inventory");
            officer.drafter.Drafted = true;
            Gizmo deploy = ((Fortified.MinifiedThingDeployable)folded).GetGizmoForPawn(officer);
            Check(deploy != null && !deploy.Disabled, "A drafted soldier has the deploy command");

            // set up, load, fire
            IntVec3 cell = post + IntVec3.North;
            Check(((Fortified.MinifiedThingDeployable)folded).Deploy(cell, officer), "It is set up on the next cell");
            Building_Turret mortar = cell.GetEdifice(map) as Building_Turret;
            Check(mortar?.def == mortarDef && mortar.Faction == Faction.OfPlayer && officer.CurJobDef == JobDefOf.ManTurret, "It stands there and the soldier mans it", mortar + " / " + officer.CurJobDef);
            if (mortar == null) { yield break; }
            CellFinder.TryFindRandomCellNear(post, map, 60, c => c.DistanceTo(post) > 32f && !c.Roofed(map) && !c.Fogged(map)
                && !map.mapPawns.AllPawnsSpawned.Any(p => p.Position.DistanceTo(c) < 22f), out IntVec3 target);
            foreach (Pawn p in map.mapPawns.FreeColonistsSpawned.Where(p => p != officer).ToList()) { p.drafter.Drafted = true; }
            mortar.OrderAttack(target);
            Select(mortar);
            Find.CameraDriver.JumpToCurrentMapLoc(mortar.Position);
            Thing round = null;
            bool shotTaken = false;
            int shells = map.listerThings.ThingsOfDef(he).Concat(map.listerThings.ThingsOfDef(smoke)).Sum(t => t.stackCount);
            int start = Find.TickManager.TicksGame;
            for (int i = 0; i < 8000 && round == null; i++)
            {
                Find.TickManager.DoSingleTick();
                round = map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).FirstOrDefault();
                if (i == 120) { foreach (int w in Shot("53_Mortar_Deployed")) { yield return w; } shotTaken = true; }
                if (i % 60 == 0) { yield return 1; }
            }
            Check(shotTaken && round != null, "The soldier loads it and it fires", round == null ? "no shot; job " + officer.CurJobDef + "; " + mortar.GetInspectString().Replace("\n", " | ") : round.def.defName + " after " + (Find.TickManager.TicksGame - start) + " ticks");
            IntVec3 landed = IntVec3.Invalid;
            for (int i = 0; i < 3000 && round != null && !round.Destroyed; i++)
            {
                landed = round.Position;
                Find.TickManager.DoSingleTick();
                if (i % 60 == 0) { yield return 1; }
            }
            Check(round != null && round.Destroyed && landed.DistanceTo(target) < 25f, "The round lands near the target", landed.DistanceTo(target).ToString("0.#") + " cells off, range " + target.DistanceTo(post).ToString("0"));
            int left = map.listerThings.ThingsOfDef(he).Concat(map.listerThings.ThingsOfDef(smoke)).Sum(t => t.stackCount);
            Check(left < shells, "Shells are used up", shells + " -> " + left);

            // a loaded shell survives folding
            object gun = AccessTools.Field(mortar.GetType(), mortar is Building_TurretGun ? "gun" : "gunInt")?.GetValue(mortar) ?? AccessTools.Property(mortar.GetType(), "Gun")?.GetValue(mortar);
            ThingComp magazine = (gun as ThingWithComps)?.AllComps.FirstOrDefault(c => c.GetType().Name == "CompAmmoUser");
            CompChangeableProjectile tube = (gun as ThingWithComps)?.GetComp<CompChangeableProjectile>();
            officer.jobs.EndCurrentJob(JobCondition.InterruptForced);
            string Loaded() => magazine != null ? AccessTools.Property(magazine.GetType(), "CurMagCount").GetValue(magazine).ToString() : (tube?.LoadedShell?.defName ?? "empty");
            if (magazine != null) { AccessTools.Property(magazine.GetType(), "CurMagCount").SetValue(magazine, 1); } else { tube?.LoadShell(he, 1); }
            string before = Loaded();
            Check(mortar.TryGetComp<CompUsable>().CanBeUsedBy(officer).Accepted, "It can be picked up", mortar.TryGetComp<CompUsable>().CanBeUsedBy(officer).Reason);
            mortar.TryGetComp<Fortified.CompMinifyToInventory>().DoEffect(officer);
            Thing stowed = officer.inventory.innerContainer.FirstOrDefault(t => t.GetInnerIfMinified() == mortar);
            Check(stowed != null && !mortar.Spawned && officer.equipment.Primary != stowed, "Picked up into the inventory, hands free");
            Check(before != "empty" && before != "0" && Loaded() == before, "A loaded shell stays in it", before + " -> " + Loaded());
            if (stowed is Fortified.MinifiedThingDeployable again)
            {
                Check(again.Deploy(cell, officer) && mortar.Spawned && Loaded() == before, "It can be set up again");
            }

            if (!mortar.Destroyed) { mortar.Destroy(); }
            foreach (Thing t in contents.Where(t => !t.Destroyed)) { t.Destroy(); }
            foreach (Pawn p in map.mapPawns.FreeColonistsSpawned.ToList()) { p.drafter.Drafted = false; }
            supply.equipment.ClearCooldown();
            supply.ammunition.ClearCooldown();
            ResetFormation(dmc, ROCA_EchelonDef.Lowest);
            dmc.level = oldLevel;
            ROCARankUtil.SetRank(officer, oldRank, oldBranch);
        }

        // ---------------------------------------------------------------- air defence company

        /// <summary>The air defence company's conditions and supplies, then the Stinger and radar from crate to shooting down drop pods.</summary>
        private static IEnumerable<int> AirDefenseSection(Map map, Pawn officer, WorldComponent_DMC dmc)
        {
            Section("Air defence company");
            WorldComponent_DMCSupply supply = WorldComponent_DMCSupply.Get;
            ROCA_UnitTypeDef unit = DefDatabase<ROCA_UnitTypeDef>.GetNamed("ROCA_Unit_AirDefense"), infantry = DefDatabase<ROCA_UnitTypeDef>.GetNamed("ROCA_Unit_Infantry");
            ThingDef launcherDef = ThingDef.Named("FFF_Apparel_StingerLauncher"), missileDef = ThingDef.Named("FFF_Missile_Stinger"), radarDef = ThingDef.Named("ROCA_InfantrySearchRadar");
            ThingDef[] gear = { launcherDef, missileDef, radarDef };
            ROCA_RankDef oldRank = ROCARankUtil.GetRank(officer);
            ROCA_BranchDef oldBranch = ROCARankUtil.GetBranch(officer);
            ROCA_CooperationLevelDef oldLevel = dmc.level;

            // conditions
            dmc.level = ROCA_CooperationLevelDef.Ordered.First(l => l.level == 4);
            ResetFormation(dmc, EchelonOf("Company"));
            Command(dmc, officer, dmc.MainEchelon, "Captain", "Infantry");
            Check(!CanFormMain(dmc, unit).Accepted, "Refused below battalion", CanFormMain(dmc, unit).Reason);
            AccessTools.Field(typeof(WorldComponent_DMC), "echelon").SetValue(dmc, EchelonOf("Battalion"));
            Check(FormMain(dmc, unit), "A captain in a battalion can form the company");
            Check(gear.All(g => unit.ItemsAt(4).Contains(g) && !unit.ItemsAt(3).Contains(g)), "Launcher, missile and radar from level 4");
            Check(unit.supplySlots.Where(x => x.ammo).Select(x => x.key).SequenceEqual(new[] { "Missile" }), "Missiles are on the ammunition form");
            foreach (int w in UnitShot(officer, dmc, "56_DMC_Unit_AirDefense", dmc.MainEchelon, 1, unit)) { yield return w; }
            Dictionary<ThingDef, int> want = new Dictionary<ThingDef, int> { [launcherDef] = 1, [missileDef] = 2, [radarDef] = 1 };
            foreach (int w in SupplyShot(officer, dmc, "57_DMC_Supply_AirDefense", want)) { yield return w; }
            foreach (ThingDef g in gear)
            {
                RecipeDef recipe = DefDatabase<RecipeDef>.AllDefsListForReading.FirstOrDefault(r => r.ProducedThingDef == g);
                Check(recipe != null && recipe.AllRecipeUsers.Any(u => u.defName == "TableMachining") && recipe.AvailableNow == g.recipeMaker.researchPrerequisite.IsFinished, g.LabelCap + " can be made at the machining table", recipe?.defName);
                Check(!DMCDonation.Evaluate(DMCIssue.Make(g, 1, QualityCategory.Poor, null).First(), dmc.level).Accepted && g.tradeability == Tradeability.None, g.LabelCap + " cannot be donated or traded", "value " + g.BaseMarketValue.ToString("0"));
            }
            List<IncidentDef> events = DefDatabase<IncidentDef>.AllDefsListForReading.Where(i => i.workerClass?.Name.Contains("LaunchSite") == true).ToList();
            bool expedition = ModsConfig.IsActive("aoba.deadmanswitch.expedition");
            Check(expedition || events.Count == 0, "These defs bring no enemy missile sites with them", string.Join(", ", events.Select(e => e.defName)));

            // delivery
            Check(RequestAndDrop(supply, want, map), "Requested and dropped", supply.equipment.CanRequest(map).Reason);
            for (int i = 0; i < 600; i++) { Find.TickManager.DoSingleTick(); }
            yield return 1;
            Building_ROCASupplyCrate crate = LandedCrate(map);
            Check(crate?.def.defName == "ROCA_SupplyCrate_Medium", "It comes in a medium crate", crate?.def.defName);
            if (crate == null) { yield break; }
            IntVec3 post = CellFinder.RandomClosewalkCellNear(officer.Position, map, 15, c => CellRect.CenteredOn(c, 3).Cells.All(o => o.InBounds(map) && o.Standable(map) && !o.Roofed(map)));
            crate.DeSpawn();
            GenSpawn.Spawn(crate, post + new IntVec3(2, 0, 1), map, Rot4.North);
            List<Thing> contents = crate.GetDirectlyHeldThings().ToList();
            crate.Open();
            crate.Destroy();
            Apparel launcher = contents.OfType<Apparel>().FirstOrDefault(t => t.def == launcherDef);
            Fortified.MinifiedThingDeployable folded = contents.OfType<Fortified.MinifiedThingDeployable>().FirstOrDefault(t => t.InnerThing.def == radarDef);
            List<Thing> missiles = contents.Where(t => t.def == missileDef).ToList();
            Check(launcher != null && folded != null && missiles.Count == 2, "The crate holds the launcher, two missiles and the folded radar", string.Join(", ", contents.Select(t => t.LabelCap)));
            if (launcher == null || folded == null || missiles.Count == 0) { yield break; }

            // wear and reload
            officer.jobs.StopAll();
            officer.Position = post;
            officer.Notify_Teleported();
            officer.needs.food.CurLevelPercentage = 1f;
            officer.needs.rest.CurLevelPercentage = 1f;
            List<Apparel> before = officer.apparel.WornApparel.ToList();
            officer.apparel.Wear(launcher, true);
            Info("Wearing it takes off: " + string.Join(", ", before.Except(officer.apparel.WornApparel).Select(x => x.LabelCap)));
            Fortified.CompManPortableSAM sam = launcher.GetComp<Fortified.CompManPortableSAM>();
            Check(sam.RemainingCharges == 2 && Fortified.CompManPortableSAM.WornBy(officer) == sam, "A new launcher is worn with two missiles in it");
            sam.UsedOnce();
            sam.ReloadFrom(missiles[0]);
            Check(sam.RemainingCharges == 2 && missiles[0].Destroyed && sam.NextConfig?.body?.defName == "FFF_MissileBody_Stinger", "A missile reloads it", sam.LabelRemaining);

            // the radar
            Fortified.MapComponent_AirDefense air = map.GetComponent<Fortified.MapComponent_AirDefense>();
            Faction enemy = Find.FactionManager.RandomEnemyFaction(allowNonHumanlike: false);
            IntVec3 dropSpot = post;
            Pawn Raider()
            {
                Pawn raider = PawnGenerator.GeneratePawn(PawnKindDefOf.Drifter, enemy);
                CellFinder.TryFindRandomCellNear(post, map, 25, c => c.Standable(map) && !c.Roofed(map) && !c.Fogged(map) && c.DistanceTo(post) > 14f, out dropSpot);
                ActiveTransporterInfo info = new ActiveTransporterInfo { openDelay = 30, leaveSlag = false };
                info.innerContainer.TryAdd(raider);
                DropPodUtility.MakeDropPodAt(dropSpot, map, info);
                return raider;
            }
            bool Lands(Pawn p)
            {
                for (int i = 0; i < 600 && !p.Spawned; i++) { Find.TickManager.DoSingleTick(); }
                bool landed = p.Spawned;
                if (!p.Destroyed) { p.Destroy(); }
                return landed;
            }
            foreach (Pawn p in map.mapPawns.FreeColonistsSpawned.ToList()) { p.drafter.Drafted = true; }
            Pawn first = Raider();
            Check(air.Waves.Count == 0 && Lands(first), "Without a radar an enemy pod lands as usual");
            folded.TryGetComp<Fortified.CompMinifyToInventory>().DoEffect(officer);
            Gizmo deploy = folded.GetGizmoForPawn(officer);
            Check(officer.inventory.innerContainer.Contains(folded) && deploy != null && !deploy.Disabled, "The folded radar is carried and can be set up when drafted");
            Building radar = (Building)folded.InnerThing;
            Check(folded.Deploy(post + IntVec3.North, officer) && radar.Spawned && radar.Faction == Faction.OfPlayer, "It is set up on the next cell");
            Fortified.CompSearchRadar search = radar.GetComp<Fortified.CompSearchRadar>();
            Fortified.CompBuiltInBattery battery = radar.GetComp<Fortified.CompBuiltInBattery>();
            for (int i = 0; i < 300; i++) { Find.TickManager.DoSingleTick(); }
            Check(search.Active && battery.Stored < battery.Props.capacity, "It runs on its own battery", radar.GetInspectString().Replace("\n", " | "));
            // another one set up in the open and a folded one, seen from close by
            Thing second = GenSpawn.Spawn(ThingMaker.MakeThing(radarDef), post + new IntVec3(-1, 0, 2), map);
            second.SetFaction(Faction.OfPlayer);
            Thing spare = ThingMaker.MakeThing(radarDef).MakeMinified();
            GenSpawn.Spawn(spare, post + new IntVec3(1, 0, 1), map);
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize((post + IntVec3.North).ToVector3Shifted(), 4f);
            foreach (int w in Shot("58b_Radar")) { yield return w; }
            spare.Destroy();
            second.Destroy();

            // friendly supplies pass
            Thing steel = ThingMaker.MakeThing(ThingDefOf.Steel);
            DropPodUtility.DropThingsNear(post, map, new[] { steel }, forbid: false);
            Check(air.Waves.Count == 0, "Supply pods are left alone");
            for (int i = 0; i < 400; i++) { Find.TickManager.DoSingleTick(); }

            // shoot pods down
            SkillRecord shooting = officer.skills.GetSkill(SkillDefOf.Shooting);
            int oldSkill = shooting.Level;
            shooting.Level = 14;
            int fired = 0, downed = 0, landedAfterMiss = 0;
            float chance = 0f;
            bool shown = false;
            JobDef fire = DefDatabase<JobDef>.GetNamed("FFF_FireManPortableSAM");
            for (int round = 0; round < 12 && (downed == 0 || fired < 4); round++)
            {
                while (sam.RemainingCharges < 2) { sam.ReloadFrom(ThingMaker.MakeThing(missileDef)); }
                for (int i = 0; i < 400 && sam.OnCooldown; i++) { Find.TickManager.DoSingleTick(); }
                Pawn raider = Raider();
                if (round == 0)
                {
                    int eta = air.Waves.Count == 0 ? 0 : air.Waves[0].tickToImpact - Find.TickManager.TicksGame;
                    Check(!raider.Spawned && eta > 300 && sam.EngageableTargets(officer).Count() == 1, "The radar catches an enemy pod before it lands", eta + " ticks of warning");
                    Gizmo command = sam.CompGetWornGizmosExtra().OfType<Command_Action>().FirstOrDefault(g => g.defaultLabel == "FFF.ManPortableSAM.Fire".Translate());
                    Check(command != null && !command.Disabled, "The soldier has the air defence command", command?.disabledReason);
                }
                Fortified.AirDefenseTarget target = sam.EngageableTargets(officer).FirstOrDefault();
                if (target == null) { Lands(raider); continue; }
                chance = sam.HitChance(officer, target, air.Waves[0].tickToImpact - Find.TickManager.TicksGame);
                Job job = JobMaker.MakeJob(fire, officer);
                job.count = target.id;
                officer.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                if (!shown)
                {
                    TickFor(45);
                    Select(officer);
                    Find.CameraDriver.SetRootPosAndSize(post.ToVector3Shifted(), 9f);
                    foreach (int w in Shot("58_Stinger_Aim")) { yield return w; }
                }
                int charges = sam.RemainingCharges;
                for (int i = 0; i < 200 && sam.RemainingCharges == charges; i++) { Find.TickManager.DoSingleTick(); }
                if (sam.RemainingCharges < charges) { fired++; }
                if (!shown)
                {
                    TickFor(12);
                    foreach (int w in Shot("59_Stinger_Launch", 0.1)) { yield return w; }
                    shown = true;
                }
                for (int i = 0; i < 1500 && air.GetTarget(target.id) != null; i++) { Find.TickManager.DoSingleTick(); }
                if (Lands(raider)) { landedAfterMiss++; } else { downed++; }
                yield return 1;
            }
            Check(chance > 0.2f && chance < 0.8f, "The hit chance is neither hopeless nor certain", chance.ToStringPercent());
            Check(fired >= 4 && downed > 0, "Stingers shoot pods down; a miss lets the pod land", fired + " fired, " + downed + " down, " + landedAfterMiss + " landed, hit chance " + chance.ToStringPercent());

            // at the ground
            while (sam.RemainingCharges < 2) { sam.ReloadFrom(ThingMaker.MakeThing(missileDef)); }
            CellFinder.TryFindRandomCellNear(post, map, 20, c => c.DistanceTo(post) > 12f && c.Standable(map) && GenSight.LineOfSight(post, c, map) && !map.mapPawns.AllPawnsSpawned.Any(p => p.Position.DistanceTo(c) < 8f), out IntVec3 ground);
            Verb verb = sam.AllVerbs.First();
            officer.jobs.StopAll();
            verb.TryStartCastOn(ground);
            Thing missile = null;
            IntVec3 landing = IntVec3.Invalid;
            for (int i = 0; i < 600 && (missile == null || !missile.Destroyed); i++)
            {
                Find.TickManager.DoSingleTick();
                missile = missile ?? map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).FirstOrDefault();
                if (missile != null && !missile.Destroyed) { landing = missile.Position; }
            }
            Check(missile != null && missile.Destroyed && landing.DistanceTo(ground) < 8f && sam.RemainingCharges == 1, "It can also be fired at the ground", missile == null ? "no shot" : missile.def.defName + ", " + landing.DistanceTo(ground).ToString("0.#") + " cells off");

            // radar off, pick up
            battery.Stored = 0f;
            for (int i = 0; i < 30; i++) { Find.TickManager.DoSingleTick(); }
            Pawn last = Raider();
            Check(!search.Active && air.Waves.Count == 0 && Lands(last), "With the battery empty pods land again");
            battery.Stored = 30f;
            radar.GetComp<Fortified.CompMinifyToInventory>().DoEffect(officer);
            Check(!radar.Spawned && officer.inventory.innerContainer.Any(t => t.GetInnerIfMinified() == radar) && Mathf.Approximately(battery.Stored, 30f), "It folds back into the inventory and keeps its charge");

            ((radar.ParentHolder as MinifiedThing) ?? (Thing)radar).Destroy();
            shooting.Level = oldSkill;
            if (!launcher.Destroyed) { launcher.Destroy(); }
            foreach (Apparel old in before.Where(x => !x.Destroyed && x.Wearer == null)) { if (old.Spawned) { old.DeSpawn(); } officer.apparel.Wear(old, true); }
            foreach (Thing t in contents.Where(t => !t.Destroyed)) { t.Destroy(); }
            foreach (Pawn p in map.mapPawns.FreeColonistsSpawned.ToList()) { p.drafter.Drafted = false; }
            supply.equipment.ClearCooldown();
            supply.ammunition.ClearCooldown();
            ResetFormation(dmc, ROCA_EchelonDef.Lowest);
            dmc.level = oldLevel;
            ROCARankUtil.SetRank(officer, oldRank, oldBranch);
        }

        // ---------------------------------------------------------------- anti-armour company

        /// <summary>
        /// The anti-armour company: conditions and supplies, then every weapon from the crate to a hit on a Type 59 with its reactive armour intact.
        /// The TOW and the Javelin must get through it; the Kestrels must only wear it down.
        /// </summary>
        private static IEnumerable<int> AntiArmorSection(Map map, Pawn officer, WorldComponent_DMC dmc)
        {
            Section("Anti-armour company");
            bool ce = ModsConfig.IsActive("CETeam.CombatExtended");
            WorldComponent_DMCSupply supply = WorldComponent_DMCSupply.Get;
            ROCA_UnitTypeDef unit = DefDatabase<ROCA_UnitTypeDef>.GetNamed("ROCA_Unit_AntiArmor"), infantry = ROCA_UnitTypeDef.Default;
            ThingDef tow = ThingDef.Named("ROCA_Apparel_TOW"), towRound = ThingDef.Named(ce ? "Ammo_BGM71_HEAT" : "ROCA_Missile_TOW"), kestrel = ThingDef.Named("ROCA_Kestrel"), kestrel2 = ThingDef.Named("ROCA_KestrelII"),
                javelin = ThingDef.Named("ROCA_Apparel_JavelinLauncher"), javelinRound = ThingDef.Named("ROCA_Missile_Javelin");
            ROCA_RankDef oldRank = ROCARankUtil.GetRank(officer);
            ROCA_BranchDef oldBranch = ROCARankUtil.GetBranch(officer);
            ROCA_CooperationLevelDef oldLevel = dmc.level;

            // conditions and supplies
            dmc.level = ROCA_CooperationLevelDef.Ordered.First(l => l.level == 5);
            ResetFormation(dmc, EchelonOf("Company"));
            Command(dmc, officer, dmc.MainEchelon, "FirstLieutenant", "Weapons");
            Check(!CanFormMain(dmc, unit).Accepted, "Refused below battalion", CanFormMain(dmc, unit).Reason);
            AccessTools.Field(typeof(WorldComponent_DMC), "echelon").SetValue(dmc, EchelonOf("Battalion"));
            Check(FormMain(dmc, unit), "A weapons officer in a battalion can form the company");
            Check(new[] { tow, towRound, kestrel }.All(d => unit.ItemsAt(4).Contains(d) && !unit.ItemsAt(3).Contains(d)), "TOW, its missile and the Kestrel from level 4");
            Check(new[] { javelin, javelinRound, kestrel2 }.All(d => unit.ItemsAt(5).Contains(d) && !unit.ItemsAt(4).Contains(d)), "Javelin, its missile and the Kestrel II from level 5");
            foreach (int w in UnitShot(officer, dmc, "64_DMC_Unit_AntiArmor", dmc.MainEchelon, 1, unit)) { yield return w; }
            foreach (int w in SupplyShot(officer, dmc, "65_DMC_Supply_AntiArmor", new Dictionary<ThingDef, int> { [tow] = 1, [towRound] = 2, [kestrel2] = 1 })) { yield return w; }
            foreach (ThingDef d in new[] { tow, towRound, javelin, javelinRound })
            {
                if (d.defName.StartsWith("ROCA_")) { Check(!DMCDonation.Evaluate(DMCIssue.Make(d, 1, QualityCategory.Poor, null).First(), dmc.level).Accepted, d.LabelCap + " cannot be donated"); }
            }

            // delivery: two requests, since one launcher slot covers both launchers for a small unit
            List<Thing> issued = new List<Thing>();
            CellFinder.TryFindRandomCellNear(map.Center, map, 60, c => CellRect.CenteredOn(c, 37, 7).Cells.All(o => o.InBounds(map) && o.GetRoof(map)?.isThickRoof != true && o.GetTerrain(map).affordances.Contains(TerrainAffordanceDefOf.Light)), out IntVec3 middle);
            if (!middle.IsValid || !CellRect.CenteredOn(middle, 37, 7).InBounds(map)) { Check(false, "Found room for a firing range"); yield break; }
            foreach (IntVec3 c in CellRect.CenteredOn(middle, 37, 7).Cells)
            {
                map.fogGrid.Unfog(c);
                map.roofGrid.SetRoof(c, null);
                foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && t is not Pawn).ToList()) { t.Destroy(); }
            }
            IntVec3 post = middle + new IntVec3(-14, 0, 0), field = middle + new IntVec3(13, 0, 0);
            foreach (Dictionary<ThingDef, int> want in new[] { new Dictionary<ThingDef, int> { [tow] = 1, [towRound] = 2, [kestrel] = 1, [kestrel2] = 1 }, new Dictionary<ThingDef, int> { [javelin] = 1, [javelinRound] = 1 } })
            {
                Check(RequestAndDrop(supply, want, map), "Requested and dropped: " + string.Join(", ", want.Select(x => x.Key.label)), supply.equipment.CanRequest(map).Reason);
                for (int i = 0; i < 600; i++) { Find.TickManager.DoSingleTick(); }
                yield return 1;
                Building_ROCASupplyCrate crate = LandedCrate(map);
                if (crate == null) { Check(false, "A crate arrived"); yield break; }
                Info("Crate: " + crate.def.defName);
                crate.DeSpawn();
                GenSpawn.Spawn(crate, post + new IntVec3(-3, 0, 0), map, Rot4.North);
                issued.AddRange(crate.GetDirectlyHeldThings());
                crate.Open();
                crate.Destroy();
            }
            Thing Issued(ThingDef d) => issued.FirstOrDefault(t => !t.Destroyed && t.GetInnerIfMinified()?.def == d);
            Check(new[] { tow, towRound, kestrel, kestrel2, javelin, javelinRound }.All(d => Issued(d) != null), "Everything asked for is in the crates", string.Join(", ", issued.Select(t => t.LabelCap)));
            if (!(Issued(tow) is Apparel_FoldedTurret folded)) { Check(false, "The TOW comes folded, ready to wear"); yield break; }
            Fortified.CompPaintable foldedPaint = folded.GetComp<Fortified.CompPaintable>();
            Fortified.FFF_CamoDef issuedCamo = foldedPaint.camoDef;
            Check(issuedCamo != null && folded.Graphic != folded.def.graphicData.Graphic, "The issued launcher is painted", issuedCamo?.defName);
            Select(folded);
            Find.CameraDriver.SetRootPosAndSize(folded.Position.ToVector3Shifted(), 6f);
            foreach (int w in Shot("66_AntiArmor_Issued")) { yield return w; }

            // the officer stays put and fed; a stunned Type 59 is the target
            void Ready()
            {
                officer.jobs.StopAll();
                officer.Position = post;
                officer.Notify_Teleported();
                officer.needs.food.CurLevelPercentage = 1f;
                officer.needs.rest.CurLevelPercentage = 1f;
                officer.drafter.Drafted = true;
            }
            Faction plan = Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);
            // Combat Extended says why a verb cannot hit
            string WhyNot(Verb v, IntVec3 from, Thing at)
            {
                MethodInfo m = v.GetType().GetMethods().FirstOrDefault(x => x.Name == "CanHitTargetFrom" && x.GetParameters().Length == 3);
                object[] args = { from, new LocalTargetInfo(at), null };
                string line = string.Join(", ", GenSight.PointsOnLineOfSight(from, at.Position).SelectMany(c => c.GetThingList(map).Select(t => t.def.defName + " " + (c - from).x)).Distinct());
                return "can hit " + (m?.Invoke(v, args) ?? v.CanHitTargetFrom(from, at)) + " (" + args[2] + "), weather " + map.weatherManager.curWeather.defName + ", glow " + map.glowGrid.GroundGlowAt(at.Position).ToString("0.0") + ", on the line: " + line;
            }
            // Fragments of the last shot must not hit the next target. Combat Extended throws them frame by frame, not tick by tick.
            IEnumerable<int> Settle()
            {
                for (int i = 0; i < 300 && (i < 40 || map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Any()); i++)
                {
                    for (int k = 0; k < 6; k++) { Find.TickManager.DoSingleTick(); }
                    yield return 1;
                }
            }
            Pawn NewTank(int nearer = 0)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed("ROCA_Mech_Type59Tank"), plan, PawnGenerationContext.NonPlayer));
                p.equipment?.DestroyAllEquipment();
                GenSpawn.Spawn(p, field + new IntVec3(-nearer, 0, 0), map, Rot4.West);
                p.stances.stunner.StunFor(60000, null, false, false);
                return p;
            }
            int Charges(Pawn p) => p.GetComp<Fortified.Comp_DamageBlocker>().CurrentCharges;
            float Hurt(Pawn p) => p.Dead ? 9999f : p.health.hediffSet.hediffs.OfType<Hediff_Injury>().Sum(h => h.Severity) + p.health.hediffSet.hediffs.OfType<Hediff_MissingPart>().Sum(h => h.Part.def.GetMaxHealth(p));
            SkillRecord shooting = officer.skills.GetSkill(SkillDefOf.Shooting);
            int oldShooting = shooting.Level;
            shooting.Level = 20;
            foreach (Pawn p in map.mapPawns.FreeColonistsSpawned.Where(p => p != officer).ToList()) { p.drafter.Drafted = true; p.drafter.FireAtWill = false; if (p.Position.DistanceTo(middle) < 25f) { p.DeSpawn(); GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(map.Center, map, 10, c => c.DistanceTo(middle) > 25f), map); } }

            // Kestrels: one shot each, stopped by the reactive armour
            foreach (ThingDef d in new[] { kestrel, kestrel2 })
            {
                foreach (int w in Settle()) { yield return w; }
                Pawn target = NewTank(14);
                Ready();
                string impacts = "";
                IntVec3 last = IntVec3.Invalid;
                int full = Charges(target), shots = 0;
                bool gone = true;
                for (; shots < 6 && Charges(target) == full; shots++)
                {
                    officer.equipment.DestroyAllEquipment();
                    ThingWithComps gun = shots == 0 ? (ThingWithComps)Issued(d) : (ThingWithComps)ThingMaker.MakeThing(d);
                    if (gun.Spawned) { gun.DeSpawn(); }
                    officer.equipment.AddEquipment(gun);
                    officer.stances.CancelBusyStanceHard();
                    Verb shot = officer.TryGetAttackVerb(target);
                    if (!shot.TryStartCastOn(target) && shots == 0) { Info("Cannot shoot: " + shot + "; " + WhyNot(shot, officer.Position, target)); }
                    for (int i = 0; i < 900 && (i < 60 || !gun.Destroyed || map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Any()); i++)
                    {
                        Find.TickManager.DoSingleTick();
                        if (map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).FirstOrDefault() is { } flying) { last = flying.Position; }
                        if (i % 60 == 0) { yield return 1; }
                    }
                    impacts += " " + (last - target.Position);
                    gone &= gun.Destroyed && officer.equipment.Primary == null;
                }
                Check(gone, d.LabelCap + " is thrown away after its shot");
                Check(Charges(target) < full && !target.Dead, d.LabelCap + " is stopped by the reactive armour", "blocks " + full + " -> " + Charges(target) + " after " + shots + " shot(s), damage " + Hurt(target).ToString("0") + ", landed at" + impacts);
                target.Destroy();
            }

            // TOW: carried, set up, loaded and fired by its gunner
            foreach (int w in Settle()) { yield return w; }
            Pawn tank = NewTank();
            Ready();
            Check(folded.GetStatValue(StatDefOf.Mass) < 35f, "One soldier can carry the TOW", folded.GetStatValue(StatDefOf.Mass).ToString("0.#") + " kg");
            officer.apparel.WornApparel.Where(a => a.def.apparel.layers.Contains(ApparelLayerDefOf.Belt)).ToList().ForEach(a => a.Destroy());
            folded.DeSpawn();
            officer.apparel.Wear(folded);
            Find.Selector.ClearSelection();
            Find.Selector.Select(officer);
            // the button counts once, and it is there from the inventory too
            Command_Target Button() => officer.GetGizmos().OfType<Command_Target>().SingleOrDefault(c => c.defaultLabel == "ROCA_SetUpTurret".Translate(folded.TurretDef.label));
            Check(folded.Wearer == officer && Button() is { Disabled: false }, "Worn on the belt layer, it has a button to set it up");
            officer.apparel.Remove(folded);
            officer.inventory.innerContainer.TryAdd(folded);
            Check(Button() is { Disabled: false }, "So it has in the inventory");
            officer.inventory.innerContainer.Remove(folded);
            officer.apparel.Wear(folded);
            foreach (int w in Shot("67a_TOW_Carried")) { yield return w; }
            folded.HitPoints = folded.MaxHitPoints / 2;
            Check(!folded.Deploy(IntVec3.Invalid, officer) && folded.Wearer == officer, "Refused, it stays on the back");
            Find.Selector.ClearSelection(); // a click into the window during the shot selects something else, and the button goes away
            Find.Selector.Select(officer);
            Button().action(post + IntVec3.East);
            Check(folded.Destroyed && !officer.apparel.WornApparel.Contains(folded), "Set up, it is no longer worn");
            Building_Turret launcher = (post + IntVec3.East).GetEdifice(map) as Building_Turret;
            Check(launcher?.def == folded.TurretDef && officer.CurJobDef == JobDefOf.ManTurret, "The soldier mans it", launcher + " / " + officer.CurJobDef);
            if (launcher == null) { yield break; }
            CompPaintableTurret paint = launcher.GetComp<CompPaintableTurret>();
            Check(paint.camoDef == issuedCamo && launcher.HitPoints == launcher.MaxHitPoints / 2, "It keeps its paint and its damage", paint.camoDef?.defName + ", " + launcher.HitPoints + "/" + launcher.MaxHitPoints);
            Check(launcher.TurretTopMaterial != launcher.def.building.turretTopMat && launcher.TurretTopMaterial != BaseContent.BadMat, "The launcher on the tripod is painted");
            if (!ce)
            {
                Thing shell = GenSpawn.Spawn(ThingDef.Named("Shell_HighExplosive"), post + new IntVec3(0, 0, 1), map);
                Check(JobDriver_ManTurret.FindAmmoForTurret(officer, (Building_TurretGun)launcher)?.def == towRound, "Its crew loads TOW missiles, not a nearer shell");
                Building_TurretGun mortar = (Building_TurretGun)GenSpawn.Spawn(ThingMaker.MakeThing(ThingDef.Named("ROCA_Turret_Mortar81mm")), post + new IntVec3(-1, 0, 1), map);
                mortar.SetFaction(Faction.OfPlayer);
                Check(JobDriver_ManTurret.FindAmmoForTurret(officer, mortar) is { } m && m.def != towRound, "A mortar crew does not load TOW missiles", JobDriver_ManTurret.FindAmmoForTurret(officer, mortar)?.LabelCap);
                mortar.Destroy();
                shell.Destroy();
            }
            Check(GenSight.LineOfSight(post, field, map), "The firing range is clear");
            launcher.OrderAttack(tank);
            Find.Selector.ClearSelection();
            int blocks = Charges(tank);
            Thing round = null;
            for (int i = 0; i < 6000 && round == null; i++)
            {
                Find.TickManager.DoSingleTick();
                round = map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).FirstOrDefault();
                if (i == 100)
                {
                    Find.CameraDriver.SetRootPosAndSize(launcher.Position.ToVector3Shifted(), 6f);
                    foreach (int w in Shot("67_TOW_Deployed")) { yield return w; }
                }
                if (i % 60 == 0) { yield return 1; }
            }
            if (round == null) { Info("The TOW does not fire: " + WhyNot(launcher.AttackVerb, launcher.Position, tank)); }
            Check(round != null, "It is loaded and fired", round?.def.defName ?? "job " + officer.CurJobDef + "; " + launcher.GetInspectString().Replace("\n", " | "));
            for (int i = 0; i < 6000 && Hurt(tank) < 1f; i++)
            {
                Find.TickManager.DoSingleTick();
                if (i % 60 == 0) { yield return 1; }
            }
            Check(Hurt(tank) > 50f, "The TOW goes through intact reactive armour", "blocks " + blocks + " -> " + (tank.Dead ? "dead" : Charges(tank).ToString()) + ", damage " + Hurt(tank).ToString("0"));
            if (!tank.Destroyed) { tank.Destroy(); }
            FFF_CamoCheck(launcher, officer, paint);

            // Javelin: up, off the map, and down on the target
            foreach (int w in Settle()) { yield return w; }
            tank = NewTank();
            Ready();
            officer.equipment.DestroyAllEquipment();
            Apparel worn = (Apparel)Issued(javelin);
            worn.DeSpawn();
            officer.apparel.Wear(worn);
            Fortified.CompManPortableSAM sam = worn.GetComp<Fortified.CompManPortableSAM>();
            List<Gizmo> buttons = worn.GetWornGizmos().ToList();
            Check(sam is CompJavelinLauncher && buttons.OfType<Command_VerbTarget>().Count() == 1 && !buttons.OfType<Command_Action>().Any(c => c.defaultLabel == "FFF.ManPortableSAM.Fire".Translate()), "Worn, it has a fire button and no anti-air button", string.Join(", ", buttons.OfType<Command>().Select(b => b.Label)));
            Verb fire = buttons.OfType<Command_VerbTarget>().First().verb;
            blocks = Charges(tank);
            Check(sam.RemainingCharges == 1 && fire.TryStartCastOn(tank), "A soldier aims at the tank", "missiles " + sam.RemainingCharges);
            Find.CameraDriver.SetRootPosAndSize(post.ToVector3Shifted() + new Vector3(0f, 0f, 3f), 9f);
            int began = Find.TickManager.TicksGame;
            bool up = false, down = false;
            for (int i = 0; i < 3000 && Hurt(tank) < 1f; i++)
            {
                Find.TickManager.DoSingleTick();
                if (i == 90) { foreach (int w in Shot("68_Javelin_Aiming", 0.5)) { yield return w; } }
                List<Thing> flying = map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).ToList();
                if (!up && flying.FirstOrDefault(t => t.def.defName == "ROCA_Launch_Javelin") is { } l && ++i > 0)
                {
                    up = true;
                    for (int k = 0; k < 35; k++) { Find.TickManager.DoSingleTick(); }
                    foreach (int w in Shot("69_Javelin_Launch", 0.5)) { yield return w; }
                }
                if (!down && flying.Any(t => t.def.defName == "ROCA_Incoming_Javelin"))
                {
                    down = true;
                    Find.CameraDriver.SetRootPosAndSize(field.ToVector3Shifted() + new Vector3(0f, 0f, 3f), 9f);
                    for (int k = 0; k < 40 && Hurt(tank) < 1f; k++) { Find.TickManager.DoSingleTick(); }
                    foreach (int w in Shot("70_Javelin_Dive", 0.5)) { yield return w; }
                }
                if (i % 60 == 0) { yield return 1; }
            }
            if (!up)
            {
                Info("Hurt before the launch by: " + string.Join("; ", tank.health.hediffSet.hediffs.OfType<Hediff_Injury>().Select(h => h.def.defName + " from " + h.sourceDef + " " + h.combatLogText).Concat(Find.BattleLog.Battles.SelectMany(b => b.Entries).Where(e => e.Concerns(tank)).Take(4).Select(e => e.ToGameStringFromPOV(null))))
                    + " | flying: " + string.Join(", ", map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Select(t => t.def.defName + " " + (t.Position - tank.Position)))
                    + " | near: " + string.Join(", ", GenRadial.RadialDistinctThingsAround(tank.Position, map, 4f, true).Where(t => t.def.category != ThingCategory.Filth && t.def.category != ThingCategory.Plant).Select(t => t.def.defName)));
            }
            Check(up && down, "The missile climbs off the map and comes back down");
            Check(Hurt(tank) > 50f, "The Javelin goes through intact reactive armour", "blocks " + blocks + " -> " + (tank.Dead ? "dead" : Charges(tank).ToString()) + ", damage " + Hurt(tank).ToString("0") + ", " + (Find.TickManager.TicksGame - began) + " ticks after aiming");
            Check(sam.RemainingCharges == 0 && !worn.Destroyed && sam.NeedsReload(true), "The launch unit is kept and wants a new missile");
            Thing spare = Issued(javelinRound);
            sam.ReloadFrom(spare);
            Check(sam.RemainingCharges == 1 && sam.NextConfig?.body?.defName == "ROCA_MissileBody_Javelin", "An issued missile reloads it");
            if (!tank.Destroyed) { tank.Destroy(); }

            // The way up, in every direction: nose, movement and flame in one line, and off the top of the screen
            foreach (int w in Settle()) { yield return w; }
            IntVec3 row = new IntVec3(Mathf.Clamp(field.x, 22, map.Size.x - 23), 0, field.z);   // the range may lie at the edge of the map
            Find.CameraDriver.SetRootPosAndSize(row.ToVector3Shifted() + new Vector3(0f, 0f, 6f), 17f);
            List<Fortified.Projectile_MissileLaunch> rising = new List<Fortified.Projectile_MissileLaunch>();
            IntVec3[] aims = { new IntVec3(30, 0, 0), new IntVec3(-30, 0, 0), new IntVec3(0, 0, -30), new IntVec3(0, 0, 30), new IntVec3(20, 0, 20), new IntVec3(30, 0, 0) };
            for (int k = 0; k < aims.Length; k++)
            {
                bool stinger = k == aims.Length - 1;
                IntVec3 cell = row + new IntVec3(-20 + k * 8, 0, 0);
                rising.Add((Fortified.Projectile_MissileLaunch)Fortified.MissileProjectileMaker.LaunchLocalReentry(ThingDef.Named(stinger ? "FFF_Launch_Stinger" : "ROCA_Launch_Javelin"),
                    cell, map, Rot4.FromAngleFlat(aims[k].AngleFlat), null, stinger ? null : new Fortified.LocalReentry { aimCell = cell + aims[k], origin = cell }));
            }
            Vector3[] was = rising.Select(m => m.LaunchDrawPos).ToArray();
            float worstTurn = 0f, worstTail = 0f;
            for (int k = 1; k <= 110; k++)
            {
                Find.TickManager.DoSingleTick();
                for (int m = 0; m < rising.Count; m++)
                {
                    rising[m].GetLaunchPose(out Vector3 at, out float nose);
                    if (m < rising.Count - 1) { worstTurn = Mathf.Max(worstTurn, Mathf.Abs(Mathf.DeltaAngle(nose, (at - was[m]).AngleFlat()))); }
                    was[m] = at;
                    // Where the flame starts, against the tail of the picture as drawn (0.55 cells behind the centre for the Javelin, 0.60 for the Stinger)
                    Projectile_MissileLaunchSynced synced = (Projectile_MissileLaunchSynced)rising[m];
                    synced.DrawnPose(out Vector3 drawn, out float drawnNose);
                    Fortified.LaunchFxEmitter fx = synced.GetComp<Fortified.CompEffecterLaunch>().LaunchFx;
                    if (k > 2)
                    {
                        Vector3 before = (Vector3)HarmonyLib.AccessTools.Field(typeof(Fortified.LaunchFxEmitter), "prevNozzle").GetValue(fx);
                        Vector3 gap = Vector3.Lerp(before, fx.Nozzle, Fortified.TickInterpolation.Alpha) - (drawn - Vector3Utility.HorizontalVectorFromAngle(drawnNose) * (m == rising.Count - 1 ? 0.6f : 0.55f));
                        worstTail = Mathf.Max(worstTail, gap.Yto0().magnitude);
                    }
                }
                if (k == 12 || k == 24 || k == 38 || k == 52) { foreach (int w in Shot("72_Ascent_" + k, 0.5)) { yield return w; } }
            }
            Check(worstTurn < 1f, "The Javelin always flies where its nose points", "largest difference " + worstTurn.ToString("0.00") + " degrees");
            Check(worstTail < 0.12f, "The flame starts at the tail", "off by " + worstTail.ToString("0.00") + " cells");
            Check(rising.Take(5).All(m => m.LaunchDrawPos.z - m.Position.z > 40f), "Whatever the direction, the Javelin climbs up the screen", string.Join(", ", rising.Take(5).Select(m => (m.LaunchDrawPos - m.Position.ToVector3Shifted()).ToString("0"))));
            foreach (Fortified.Projectile_MissileLaunch m in rising) { m.Destroy(); }

            worn.Destroy();
            foreach (Thing t in issued.Where(t => !t.Destroyed)) { t.Destroy(); }
            foreach (Pawn p in map.mapPawns.FreeColonistsSpawned.ToList()) { p.drafter.Drafted = false; p.drafter.FireAtWill = true; }
            shooting.Level = oldShooting;
            supply.equipment.ClearCooldown();
            supply.ammunition.ClearCooldown();
            ResetFormation(dmc, ROCA_EchelonDef.Lowest);
            dmc.level = oldLevel;
            ROCARankUtil.SetRank(officer, oldRank, oldBranch);
        }

        /// <summary>Folding a painted launcher keeps its paint, and repainting it refreshes both of its pictures.</summary>
        private static void FFF_CamoCheck(Building_Turret launcher, Pawn officer, CompPaintableTurret paint)
        {
            Material before = launcher.TurretTopMaterial;
            Fortified.FFF_CamoDef camo = paint.camoDef;
            officer.jobs.EndCurrentJob(JobCondition.InterruptForced);
            launcher.GetComp<CompFoldIntoApparel>().DoEffect(officer);
            Apparel_FoldedTurret worn = officer.apparel.WornApparel.OfType<Apparel_FoldedTurret>().SingleOrDefault();
            Check(worn != null && !launcher.Spawned && worn.GetComp<Fortified.CompPaintable>().camoDef == camo, "Picked up again, it is worn and keeps its paint");
            if (worn == null) { return; }
            Check(officer.outfits.forcedHandler.IsForced(worn) && Scribe.saver.DebugOutputFor(worn).Contains(launcher.ThingID), "It stays on and is saved with the launcher inside");
            IntVec3 next = officer.Position + IntVec3.East;
            Check(worn.Deploy(next, officer) && next.GetEdifice(officer.Map) == launcher, "Set up again, it is the same launcher");
            officer.jobs.EndCurrentJob(JobCondition.InterruptForced);
            Apparel belt = (Apparel)ThingMaker.MakeThing(ThingDef.Named("ROCA_Apparel_NVGPouch"));
            officer.apparel.Wear(belt);
            launcher.GetComp<CompFoldIntoApparel>().DoEffect(officer);
            Thing stowed = officer.inventory.innerContainer.FirstOrDefault(x => x is Apparel_FoldedTurret);
            Check(officer.apparel.WornApparel.Contains(belt) && stowed != null, "With the belt taken it goes into the inventory");
            belt.Destroy();
            paint.camoDef = null;
            paint.color1 = Color.red;
            paint.Notify_ColorChanged();
            Check(paint.GunMaterial != before && paint.GunMaterial != BaseContent.BadMat, "Repainting changes the launcher");
            stowed?.Destroy();
        }

        // ---------------------------------------------------------------- armour company

        /// <summary>
        /// The armour company: conditions, supplies, and an Avenger from crate to gantry to pilot. Needs -Exosuit;
        /// without the framework it checks that nothing of it is left. The framework is used by reflection only.
        /// </summary>
        private static IEnumerable<int> ArmorSection(Map map, Pawn officer, WorldComponent_DMC dmc)
        {
            Section("Armour company");
            WorldComponent_DMCSupply supply = WorldComponent_DMCSupply.Get;
            ROCA_UnitTypeDef unit = DefDatabase<ROCA_UnitTypeDef>.GetNamedSilentFail("ROCA_Unit_Armor"), infantry = ROCA_UnitTypeDef.Default;
            ROCA_RankDef oldRank = ROCARankUtil.GetRank(officer);
            ROCA_BranchDef oldBranch = ROCARankUtil.GetBranch(officer);
            ROCA_CooperationLevelDef oldLevel = dmc.level;
            ROCA_EchelonDef brigade = DefDatabase<ROCA_EchelonDef>.GetNamed("ROCA_Echelon_Brigade");

            // a save made with the armour company, loaded without the framework
            string path = Path.Combine(GenFilePaths.SaveDataFolderPath, "armor_roundtrip.xml");
            WorldComponent_DMC Reload(string name)
            {
                Scribe.saver.InitSaving(path, "test");
                dmc.ExposeData();
                Scribe.saver.FinalizeSaving();
                File.WriteAllText(path, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path), "<unitType>[^<]*</unitType>", "<unitType>" + name + "</unitType>"));
                WorldComponent_DMC copy = new WorldComponent_DMC(Find.World);
                Scribe.loader.InitLoading(path);
                copy.ExposeData();
                Scribe.loader.FinalizeLoading();
                return copy;
            }
            ResetFormation(dmc, ROCA_EchelonDef.Lowest);
            int errorsBefore = errors.Count;
            Check(Reload("ROCA_Unit_NoSuchType").UnitType == infantry && errors.Count == errorsBefore, "A save whose unit type is gone falls back to infantry");

            dmc.level = ROCA_CooperationLevelDef.Ordered.First(l => l.level == 5);
            if (!ModsConfig.IsActive("aoba.exosuit.framework"))
            {
                Check(unit == null && !ROCA_UnitTypeDef.Ordered.Any(u => u.order == 60), "Without the framework there is no armour company", string.Join(", ", ROCA_UnitTypeDef.Ordered.Select(u => u.defName)));
                ResetFormation(dmc, brigade);
                Check(dmc.Echelon == brigade, "The brigade echelon works without it");
                dmc.level = oldLevel;
                ResetFormation(dmc, ROCA_EchelonDef.Lowest);
                yield break;
            }
            Check(unit != null, "The armour company exists");
            if (unit == null) { yield break; }
            Check(Reload("ROCA_Unit_Armor").UnitType == unit, "It survives saving and loading");
            ThingDef frameDef = ThingDef.Named("ROCA_Module_Avenger"), rackDef = ThingDef.Named("ROCA_Module_WeaponRack"), gunDef = ThingDef.Named("ROCA_FNMAG");
            List<ThingDef> moduleDefs = new[] { "AirDefense", "LoaderArm", "Javelin", "RocketPod", "Autocannon" }.Select(x => ThingDef.Named("ROCA_Module_Avenger" + x)).ToList();
            ThingDef podDef = moduleDefs[3], cannonDef = moduleDefs[4];

            // conditions
            ResetFormation(dmc, EchelonOf("Battalion"));
            Command(dmc, officer, dmc.MainEchelon, "Captain", "Infantry");
            Check(!CanFormMain(dmc, unit).Accepted, "Refused below brigade", CanFormMain(dmc, unit).Reason);
            AccessTools.Field(typeof(WorldComponent_DMC), "echelon").SetValue(dmc, brigade);
            Command(dmc, officer, dmc.MainEchelon, "FirstLieutenant", "Infantry");
            Check(!CanFormMain(dmc, unit).Accepted, "Refused without a captain", CanFormMain(dmc, unit).Reason);
            Command(dmc, officer, dmc.MainEchelon, "Captain", "Infantry");
            Check(FormMain(dmc, unit), "A captain in a brigade can form the company");
            string Quotas(string key) => string.Join(",", new[] { 0, 5, 20, 21, 40 }.Select(n => WorldComponent_DMC.IssueSlots(unit, 5, false).First(x => x.slot.key == key).Quota(n)));
            Check(Quotas("Frame") == "0,1,1,2,2" && Quotas("Rack") == "0,1,1,2,2", "One frame up to 20 soldiers, two above", Quotas("Frame"));
            Check(Quotas("Module") == "0,2,2,3,4", "Two shoulder modules for each frame", Quotas("Module"));
            Check(moduleDefs.All(d => unit.ItemsAt(5).Contains(d)) && !moduleDefs.Any(d => unit.ItemsAt(4).Contains(d)), "All five shoulder modules are issued from cooperation level 5");
            foreach (int w in UnitShot(officer, dmc, "61_DMC_Unit_Armor", dmc.MainEchelon, 1, unit)) { yield return w; }
            Dictionary<ThingDef, int> want = new Dictionary<ThingDef, int> { [frameDef] = 1, [rackDef] = 1, [gunDef] = 1, [podDef] = 1, [cannonDef] = 1 };
            foreach (int w in SupplyShot(officer, dmc, "62_DMC_Supply_Armor", want)) { yield return w; }
            foreach (ROCA_UnitTypeDef u in ROCA_UnitTypeDef.Ordered)
            {
                float worth = u.supplySlots.Sum(s => s.Quota(24) * s.ItemsAt(6).Where(d => d.tradeability.PlayerCanSell()).Select(d => StatDefOf.MarketValue.Worker.GetValue(StatRequest.For(d, GenStuff.DefaultStuffFor(d), QualityCategory.Normal))).DefaultIfEmpty(0f).Max());
                Info("Full sellable request at 24 soldiers, " + u.LabelCap + ": " + worth.ToString("0"));
            }
            foreach (ThingDef d in new[] { frameDef, rackDef }.Concat(moduleDefs))
            {
                Check(!DMCDonation.Evaluate(DMCIssue.Make(d, 1, QualityCategory.Poor, null).First(), dmc.level).Accepted, d.LabelCap + " cannot be donated", "value " + d.BaseMarketValue.ToString("0") + ", " + d.tradeability);
            }

            // delivery
            Check(RequestAndDrop(supply, want, map), "Requested and dropped", supply.equipment.CanRequest(map).Reason);
            for (int i = 0; i < 600; i++) { Find.TickManager.DoSingleTick(); }
            yield return 1;
            Building_ROCASupplyCrate crate = LandedCrate(map);
            Check(crate?.def.defName == "ROCA_SupplyCrate_Large", "A walker frame comes in the large crate", crate?.def.defName);
            if (crate == null) { yield break; }
            CellFinder.TryFindRandomCellNear(map.Center, map, 60, c => CellRect.CenteredOn(c, 6).Cells.All(o => o.InBounds(map) && o.Standable(map) && !o.Roofed(map) && !o.Fogged(map)), out IntVec3 post);
            if (!post.IsValid || !post.InBounds(map)) { post = map.Center; }
            crate.DeSpawn();
            GenSpawn.Spawn(crate, post + new IntVec3(4, 0, 3), map, Rot4.North);
            List<Thing> contents = crate.GetDirectlyHeldThings().ToList();
            crate.Open();
            crate.Destroy();
            Thing frame = contents.FirstOrDefault(t => t.def == frameDef), rack = contents.FirstOrDefault(t => t.def == rackDef), gun = contents.FirstOrDefault(t => t.def == gunDef);
            Check(frame != null && rack != null && gun != null && frame.Spawned && frame.HitPoints == frame.MaxHitPoints, "The crate holds the frame, the rack and the gun, undamaged", string.Join(", ", contents.Select(t => t.LabelCap)));
            Check(new[] { podDef, cannonDef }.All(d => contents.Any(t => t.def == d && t.Spawned && t.HitPoints == t.MaxHitPoints)), "The crate holds the shoulder modules, undamaged");
            if (frame == null || rack == null || gun == null) { yield break; }

            // gantry and pilot
            Building bay = (Building)GenSpawn.Spawn(ThingMaker.MakeThing(ThingDef.Named("MF_Building_MaintenanceBay"), GenStuff.DefaultStuffFor(ThingDef.Named("MF_Building_MaintenanceBay"))), post, map, Rot4.South);
            bay.SetFaction(Faction.OfPlayer);
            MethodInfo Bay(string name) => AccessTools.Method(bay.GetType(), name);
            foreach (Thing t in new[] { frame, rack }) { t.DeSpawn(); Bay("AddOrReplaceModule").Invoke(bay, new object[] { t }); }
            TickFor(5);
            Check((bool)AccessTools.Property(bay.GetType(), "HasGearCore").GetValue(bay), "Both modules fit at a maintenance gantry");
            officer.jobs.StopAll();
            officer.Position = bay.InteractionCell;
            officer.Notify_Teleported();
            Bay("GearUp").Invoke(bay, new object[] { officer });
            string worn = string.Join(", ", officer.apparel.WornApparel.Select(x => x.def.defName).Where(x => x.Contains("Avenger") || x.Contains("Rack")));
            Check(worn.Contains("ROCA_Apparel_Avenger") && worn.Contains("ROCA_Apparel_WeaponRack"), "A soldier gets in", worn);
            officer.equipment.DropAllEquipment(officer.Position, false);
            gun.DeSpawn();
            officer.equipment.AddEquipment((ThingWithComps)gun);
            officer.drafter.Drafted = true;
            officer.Position = bay.InteractionCell + new IntVec3(0, 0, -2);
            officer.Notify_Teleported();
            officer.Rotation = Rot4.South;
            TickFor(120);
            Check(officer.equipment.Primary == gun, "The pilot carries the issued machine gun");
            Select(officer);
            Find.CameraDriver.SetRootPosAndSize(post.ToVector3Shifted(), 9f);
            foreach (int w in Shot("63_Avenger_Issued")) { yield return w; }

            officer.drafter.Drafted = false;
            officer.Position = bay.InteractionCell;
            officer.Notify_Teleported();
            Bay("GearDown").Invoke(bay, new object[] { officer });
            Check(!officer.apparel.WornApparel.Any(x => x.def.defName == "ROCA_Apparel_Avenger"), "And out again at the gantry");
            bay.Destroy();
            foreach (Thing t in contents.Where(t => !t.Destroyed)) { t.Destroy(); }
            supply.equipment.ClearCooldown();
            supply.ammunition.ClearCooldown();
            ResetFormation(dmc, ROCA_EchelonDef.Lowest);
            dmc.level = oldLevel;
            ROCARankUtil.SetRank(officer, oldRank, oldBranch);
        }

        // ---------------------------------------------------------------- Avenger modules

        /// <summary>The Avenger's three modules at the gantry and on a pilot: slots, pictures from four sides, reloading, firing and the machine gun sweep. Needs -Exosuit.</summary>
        private static IEnumerable<int> AvengerModulesSection(Map map, Pawn officer)
        {
            Section("Avenger modules");
            bool framework = ModsConfig.IsActive("aoba.exosuit.framework"), ce = ModsConfig.IsActive("CETeam.CombatExtended"), dmse = ModsConfig.IsActive("Aoba.DeadManSwitch.Expedition");
            ThingDef frameDef = DefDatabase<ThingDef>.GetNamedSilentFail("ROCA_Module_Avenger");
            string[] names = { "AvengerAirDefense", "AvengerLoaderArm", "AvengerJavelin", "AvengerRocketPod", "AvengerAutocannon" };
            if (!framework)
            {
                Check(names.All(n => DefDatabase<ThingDef>.GetNamedSilentFail("ROCA_Module_" + n) == null), "Without the framework there are no modules");
                yield break;
            }
            Building bay = PlaceGantry(map, out IntVec3 post);
            object Bay(string name, params object[] args) => AccessTools.Method(bay.GetType(), name).Invoke(bay, args);
            officer.jobs.StopAll();
            officer.equipment.DestroyAllEquipment();
            foreach (Apparel old in officer.apparel.WornApparel.Where(a => a.GetComp<Fortified.CompManPortableSAM>() != null).ToList()) { officer.apparel.Remove(old); }
            officer.skills.GetSkill(SkillDefOf.Shooting).Level = 14;

            void Install(string name) => Bay("AddOrReplaceModule", ThingMaker.MakeThing(ThingDef.Named("ROCA_Module_" + name)));
            void In()
            {
                officer.drafter.Drafted = false;
                officer.jobs.StopAll();
                officer.Position = bay.InteractionCell;
                officer.Notify_Teleported();
                Bay("GearUp", officer);
                officer.drafter.Drafted = true;
                officer.Position = post + new IntVec3(0, 0, -7);
                officer.Notify_Teleported();
                TickFor(5);
            }
            void Out()
            {
                officer.drafter.Drafted = false;
                officer.jobs.StopAll();
                officer.Position = bay.InteractionCell;
                officer.Notify_Teleported();
                Bay("GearDown", officer);
            }
            Apparel Worn(string name) => officer.apparel.WornApparel.FirstOrDefault(a => a.def.defName == "ROCA_Apparel_" + name);
            string Gear() => string.Join(", ", officer.apparel.WornApparel.Select(a => a.def.defName));

            Bay("AddOrReplaceModule", ThingMaker.MakeThing(frameDef));
            TickFor(5);
            In();
            float carryBare = officer.GetStatValue(StatDefOf.CarryingCapacity), buildBare = officer.GetStatValue(StatDefOf.ConstructionSpeed), speedBare = officer.GetStatValue(StatDefOf.MoveSpeed);
            Out();

            int number = 72;
            foreach (string name in names)
            {
                Install(name);
                TickFor(5);
                In();
                Apparel module = Worn(name);
                Check(module != null && Worn("Avenger") != null, name + " goes on the frame and out with the pilot", Gear());
                if (module == null) { Out(); continue; }
                string Sides(string n) => string.Join("", ((System.Collections.IEnumerable)AccessTools.Field(ThingDef.Named("ROCA_Module_" + n).comps.First(c => c.GetType().Name == "CompProperties_ExosuitModule").GetType(), "occupiedSlots").GetValue(ThingDef.Named("ROCA_Module_" + n).comps.First(c => c.GetType().Name == "CompProperties_ExosuitModule"))).Cast<Def>().Select(d => d.defName == "MountLeft" ? "L" : "R"));
                Check(names.All(n => n == name || Worn(n) == null || !Sides(n).Any(c => Sides(name).Contains(c))), name + " replaced whatever used its slots", Gear());
                Info(name + ": carrying " + carryBare.ToString("0") + " -> " + officer.GetStatValue(StatDefOf.CarryingCapacity).ToString("0") + ", construction " + buildBare.ToStringPercent() + " -> " + officer.GetStatValue(StatDefOf.ConstructionSpeed).ToStringPercent()
                    + ", speed " + speedBare.ToString("0.##") + " -> " + officer.GetStatValue(StatDefOf.MoveSpeed).ToString("0.##") + ", value " + ThingDef.Named("ROCA_Module_" + name).BaseMarketValue.ToString("0"));
                Select(officer);
                foreach (Rot4 rot in new[] { Rot4.South, Rot4.North, Rot4.East, Rot4.West })
                {
                    officer.jobs.StopAll();
                    officer.Rotation = rot;
                    Find.CameraDriver.SetRootPosAndSize(officer.DrawPos, 6f);
                    foreach (int w in Shot(number + "_" + name + "_" + rot.ToStringWord(), 0.5)) { yield return w; }
                }
                number++;

                if (name == "AvengerLoaderArm")
                {
                    Check(officer.GetStatValue(StatDefOf.CarryingCapacity) > carryBare + 50f && officer.GetStatValue(StatDefOf.ConstructionSpeed) > buildBare, "The loading arms let it carry more and build faster");
                }
                else if (name == "AvengerRocketPod" || name == "AvengerAutocannon")
                {
                    foreach (int w in AvengerGuns(map, officer, module, name, post, ce)) { yield return w; }
                    if (name == "AvengerAutocannon")
                    {
                        Out();
                        Check(officer.equipment.Primary?.def.defName != "ROCA_Gun_T82AC", "The gun stays with the frame", officer.equipment.Primary?.def.defName);
                        In();
                        Check(Worn(name) != null && CannonMenu(Worn(name)).options.Any(), "And can be taken out again");
                    }
                }
                else
                {
                    bool air = name == "AvengerAirDefense";
                    Fortified.CompManPortableSAM sam = module.GetComp<Fortified.CompManPortableSAM>();
                    int full = air ? 8 : 2;
                    ThingDef round = ThingDef.Named(!air ? "ROCA_Missile_Javelin" : "FFF_Missile_Stinger");
                    Check(sam.Props.maxCharges == full && sam.Props.ammoDef == round, "It holds " + full + " " + round.defName, sam.Props.maxCharges + " " + sam.Props.ammoDef.defName + ", now " + sam.RemainingCharges);
                    AccessTools.Field(typeof(CompApparelVerbOwner_Charged), "remainingCharges").SetValue(sam, 0);
                    foreach (int w in ReloadByPilot(map, officer, sam, full, officer.Position)) { yield return w; }

                    // Combat Extended pilots carry the frame's weight too, so the shot below is the real test of usability there
                    IntVec3 aim = officer.Position + new IntVec3(0, 0, -15);
                    Command_VerbTarget button = module.GetWornGizmos().OfType<Command_VerbTarget>().FirstOrDefault();
                    Check(button != null && !button.Disabled, "The pilot can fire it", button?.disabledReason);
                    if (button != null)
                    {
                        officer.jobs.StopAll();
                        // ordered like a player does; a cast started without a job is dropped when the pawn picks up something to do
                        button.verb.OrderForceTarget(aim);
                        bool began = officer.CurJob?.verbToUse == button.verb;
                        HashSet<string> seen = new HashSet<string>();
                        for (int i = 0; i < 1200 && (sam.RemainingCharges == full || seen.Count == 0); i++)
                        {
                            Find.TickManager.DoSingleTick();
                            seen.AddRange(map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Select(t => t.def.defName));
                        }
                        Check(began && sam.RemainingCharges == full - 1 && seen.Count > 0, "One missile per shot", sam.LabelRemaining + ", " + "began " + began + ", job now " + officer.CurJobDef + ", " + string.Join(", ", seen));
                        TickFor(900);
                    }
                    if (air)
                    {
                        Ability sweep = officer.abilities.GetAbility(DefDatabase<AbilityDef>.GetNamed("ROCA_Ability_AvengerStrafe"), true);
                        Check(sweep != null, "The pilot has the machine gun sweep");
                        if (sweep != null)
                        {
                            int left = sam.RemainingCharges, errorsBefore = errors.Count;
                            officer.jobs.StopAll();
                            officer.Position = post + new IntVec3(0, 0, -7);
                            officer.Notify_Teleported();
                            sweep.QueueCastingJob(aim, aim);
                            HashSet<int> bullets = new HashSet<int>();
                            HashSet<string> kinds = new HashSet<string>();
                            bool shown = false;
                            for (int i = 0; i < 400; i++)
                            {
                                Find.TickManager.DoSingleTick();
                                foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile)) { bullets.Add(t.thingIDNumber); kinds.Add(t.def.defName); }
                                if (!shown && bullets.Count >= 8)
                                {
                                    shown = true;
                                    Find.CameraDriver.SetRootPosAndSize(officer.DrawPos + new Vector3(0f, 0f, -6f), 11f);
                                    foreach (int w in Shot("72_AvengerStrafe", 0.1)) { yield return w; }
                                }
                            }
                            Check(bullets.Count == 24 && kinds.SetEquals(new[] { ce ? "Bullet_50BMG_FMJ" : "ROCA_Bullet_MechHMG" }), "It fires 24 rounds", bullets.Count + " " + string.Join(", ", kinds));
                            Check(sam.RemainingCharges == left && sweep.OnCooldown && errors.Count == errorsBefore, "It uses no missile and goes on cooldown", sam.LabelRemaining);
                        }

                        // With a second launcher worn before it, the air defence order must go to the loaded Stingers
                        Apparel belt = (Apparel)ThingMaker.MakeThing(ThingDef.Named("ROCA_Apparel_JavelinLauncher"));
                        officer.apparel.WornApparel.Insert(0, belt);
                        Check(Fortified.CompManPortableSAM.WornBy(officer) == sam, "A Javelin on the pilot does not hide the Stingers");
                        officer.apparel.WornApparel.Remove(belt);
                    }
                    int kept = sam.RemainingCharges;
                    Out();
                    In();
                    Check(Worn(name)?.GetComp<Fortified.CompManPortableSAM>().RemainingCharges == kept, "Getting out and in keeps the missiles", kept.ToString());
                }
                Out();
                CompApparelReloadable gear = ((IEnumerable<Apparel>)AccessTools.Property(bay.GetType(), "SubjectModules").GetValue(bay)).FirstOrDefault(a => a.def.defName == "ROCA_Apparel_" + name)?.GetComp<CompApparelReloadable>();
                if (gear != null)
                {
                    int errorsBefore = errors.Count, want = Mathf.Min(gear.MaxCharges, 3);
                    AccessTools.Field(typeof(CompApparelVerbOwner_Charged), "remainingCharges").SetValue(gear, 0);
                    List<Thing> laid = LayAmmo(map, gear.AmmoDef, want * gear.Props.ammoCountPerCharge, bay.InteractionCell + new IntVec3(0, 0, -2));
                    officer.jobs.StopAll();
                    WorkGiver_Scanner giver = (WorkGiver_Scanner)DefDatabase<WorkGiverDef>.AllDefs.First(d => d.giverClass.Name == "WorkGiver_RepairAtGantry").Worker;
                    Job job = giver.JobOnThing(officer, bay, true);
                    string jobName = job?.def.defName; // the game reuses finished jobs
                    if (job != null) { officer.jobs.StartJob(job, JobCondition.InterruptForced); }
                    for (int i = 0; job != null && i < 4000 && officer.CurJob == job; i++) { Find.TickManager.DoSingleTick(); }
                    Check(job != null && gear.RemainingCharges == want && errors.Count == errorsBefore, name + " is reloaded at the gantry with " + gear.AmmoDef.label, jobName + " " + gear.LabelRemaining);
                    foreach (Thing t in laid.Where(t => !t.Destroyed)) { t.Destroy(); }
                }
            }

            // Javelin on the left shoulder is there now; the weapon rack uses an arm and may stay with it, the two-sided modules may not
            Install("AvengerJavelin");
            Bay("AddOrReplaceModule", ThingMaker.MakeThing(ThingDef.Named("ROCA_Module_WeaponRack")));
            In();
            Check(Worn("AvengerJavelin") != null && Worn("WeaponRack") != null, "The Javelin launcher and the weapon rack fit together", Gear());
            Out();
            Install("AvengerLoaderArm");
            In();
            Check(Worn("AvengerJavelin") == null && Worn("AvengerLoaderArm") != null && Worn("WeaponRack") != null, "The loading arms push out the Javelin launcher, not the rack", Gear());
            Out();
            foreach (Thing t in CellRect.CenteredOn(post, 8).Cells.Where(c => c.InBounds(map)).SelectMany(c => c.GetThingList(map).ToList()).Where(t => t.def.defName.StartsWith("ROCA_Module_")).ToList()) { t.Destroy(); }
            bay.Destroy();
        }

        /// <summary>Combat Extended turrets are a class of their own.</summary>
        private static TurretTop TopOf(Building_Turret gun) => (TurretTop)(AccessTools.Property(gun.GetType(), "Top")?.GetValue(gun) ?? AccessTools.Field(gun.GetType(), "top").GetValue(gun));

        private static bool FiringRange(Map map, out IntVec3 middle)
        {
            CellFinder.TryFindRandomCellNear(map.Center, map, 60, c => CellRect.CenteredOn(c, 37, 7).Cells.All(o => o.InBounds(map) && o.GetRoof(map)?.isThickRoof != true && o.GetTerrain(map).affordances.Contains(TerrainAffordanceDefOf.Light)), out middle);
            if (!middle.IsValid || !CellRect.CenteredOn(middle, 37, 7).InBounds(map)) { Check(false, "Found room for a firing range"); return false; }
            foreach (IntVec3 c in CellRect.CenteredOn(middle, 37, 7).Cells)
            {
                map.fogGrid.Unfog(c);
                map.roofGrid.SetRoof(c, null);
                foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && t is not Pawn).ToList()) { t.Destroy(); }
            }
            return true;
        }

        /// <summary>The 66mm rocket without Combat Extended: thrown away after its shot, by a soldier and by the walker that carries one.</summary>
        private static IEnumerable<int> RocketSection(Map map)
        {
            Section("M72 rocket");
            Pawn small = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true, mustBeCapableOfViolence: true));
            small.apparel.DestroyAll();
            bool carries = EquipmentUtility.CanEquip(ThingMaker.MakeThing(ThingDef.Named("ROCA_M72Rocket")), small, out string whyNot);
            Check(carries && !EquipmentUtility.CanEquip(ThingMaker.MakeThing(ThingDef.Named("ROCA_M249SAW")), small), "An ordinary soldier can hold the rocket, but still not the M249", small.BodySize + ": " + whyNot);
            small.Destroy();
            if (ModsConfig.IsActive("CETeam.CombatExtended")) { yield break; }
            ThingDef rocket = ThingDef.Named("ROCA_M72Rocket");
            Info("M72 value " + rocket.BaseMarketValue + ", Kestrel " + ThingDef.Named("ROCA_Kestrel").BaseMarketValue);
            Check(rocket.BaseMarketValue < ThingDef.Named("ROCA_Kestrel").BaseMarketValue, "The M72 is cheaper than the Kestrel");
            if (!FiringRange(map, out IntVec3 middle)) { yield break; }
            foreach (string kind in new[] { "Colonist", "ROCA_Mech_MGWalker_AT" })
            {
                int before = errors.Count;
                Pawn shooter = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed(kind), Faction.OfPlayer, PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true, mustBeCapableOfViolence: true));
                GenSpawn.Spawn(shooter, middle + new IntVec3(-8, 0, 0), map);
                if (kind == "Colonist")
                {
                    shooter.equipment.DestroyAllEquipment();
                    shooter.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(rocket));
                }
                if (shooter.drafter != null) { shooter.drafter.Drafted = true; }
                Pawn target = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Thrumbo, null, PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true));
                GenSpawn.Spawn(target, middle + new IntVec3(8, 0, 0), map);
                target.stances.stunner.StunFor(6000, null, false);
                Thing tube = shooter.equipment.Primary;
                Check(tube?.def == rocket, kind + ": holds the M72");
                Check(shooter.TryGetAttackVerb(target).TryStartCastOn(target), kind + ": aims");
                bool flew = false;
                for (int i = 0; i < 900 && (i < 60 || !tube.Destroyed || map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Any()); i++)
                {
                    Find.TickManager.DoSingleTick();
                    flew |= map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Any(t => t.def.defName == "ROCA_Bullet_Rocket66mm");
                    if (i % 60 == 0) { yield return 1; }
                }
                Check(flew && tube.Destroyed && shooter.equipment.Primary == null, kind + ": the tube is thrown away after its shot", "flew " + flew + ", destroyed " + tube.Destroyed);
                // Empty-handed from here on.
                for (int i = 0; i < 300; i++) { Find.TickManager.DoSingleTick(); if (i % 60 == 0) { yield return 1; } }
                Check(errors.Count == before && !shooter.Dead, kind + ": carries on without it", string.Join(" | ", errors.Skip(before)));
                shooter.Destroy();
                target.Destroy();
            }
        }

        /// <summary>The T74: FFF's emplaced gun. In the pack or, from body size 1.1, in the hands; set up on its bipod from either.</summary>
        private static IEnumerable<int> MachineGunSection(Map map, Pawn officer)
        {
            Section("T74 machine gun");
            bool ce = ModsConfig.IsActive("CETeam.CombatExtended");
            ThingDef held = ThingDef.Named("ROCA_T74GPMG"), turret = ThingDef.Named("ROCA_Turret_T74GPMG"), bullet = ThingDef.Named(ce ? "Bullet_762x51mmNATO_FMJ" : "ROCA_Bullet_762mm");
            string IssuedBy(ThingDef d) => string.Join(",", ROCA_UnitTypeDef.Ordered.SelectMany(u => u.supplySlots.SelectMany(s => s.items.Where(x => x.thingDef == d).Select(x => u.defName + x.minCooperationLevel))));
            Check(IssuedBy(turret) == "ROCA_Unit_Guard4,ROCA_Unit_Weapons3" && IssuedBy(held) == "", "The weapons company and the garrison issue it", IssuedBy(turret) + " / " + IssuedBy(held));
            Check(DefDatabase<RecipeDef>.AllDefs.Count(r => r.ProducedThingDef == turret) == 1 && !DefDatabase<RecipeDef>.AllDefs.Any(r => r.ProducedThingDef == held), "One recipe, for the gun with its bipod");
            Thing old = DMCIssue.Make(held, 1, QualityCategory.Normal, null).Single();
            Check(old.GetInnerIfMinified()?.def == turret && old.def == held, "A request saved under the old gun is filled", old + " / " + old.GetInnerIfMinified());
            Thing gun = DMCIssue.Make(turret, 1, QualityCategory.Normal, null).Single();
            Check(gun is Fortified.MinifiedThingDeployable && gun.def == held, "It is issued folded", gun.GetType().Name);
            Check(gun.MarketValue > 200f && Mathf.Approximately(gun.GetStatValue(StatDefOf.Mass), 11f), "Its value and mass", gun.MarketValue + " / " + gun.GetStatValue(StatDefOf.Mass));
            if (!FiringRange(map, out IntVec3 middle)) { yield break; }
            IntVec3 post = middle + new IntVec3(-10, 0, 0), field = middle + new IntVec3(8, 0, 0);
            officer.jobs.StopAll();
            officer.Position = post;
            officer.Notify_Teleported();
            officer.drafter.Drafted = true;
            officer.equipment.DestroyAllEquipment();
            officer.apparel.WornApparel.Where(a => a.def.apparel.layers.Contains(ApparelLayerDefOf.Belt)).ToList().ForEach(a => a.Destroy());
            GenSpawn.Spawn(gun, post + new IntVec3(0, 0, 1), map);
            RaceProperties race = ThingDefOf.Human.race;
            float size = race.baseBodySize;
            Check(!EquipmentUtility.CanEquip(gun, officer, out string why) && why.Contains("1.1"), "An ordinary soldier cannot hold it", officer.BodySize + ": " + why);
            void PickUp(Thing t) => t.TryGetComp<Fortified.CompMinifyToInventory>().DoEffect(officer);
            Command_Target Button() { Select(officer); return officer.GetGizmos().OfType<Command_Target>().SingleOrDefault(c => c.defaultLabel == turret.label || c.defaultLabel == turret.LabelCap); }
            Building_Turret SetUp()
            {
                Button()?.action(post + IntVec3.East);
                Building_Turret b = (post + IntVec3.East).GetEdifice(map) as Building_Turret;
                Check(b?.def == turret && officer.CurJobDef == JobDefOf.ManTurret, "Set up, and the soldier mans it", b + " / " + officer.CurJobDef);
                return b;
            }
            int Loaded(object t)
            {
                object ammo = t is Building_Turret ? AccessTools.Property(t.GetType(), "CompAmmo").GetValue(t) : ((ThingWithComps)t).AllComps.First(c => c.GetType().Name == "CompAmmoUser");
                return (int)AccessTools.Property(ammo.GetType(), "CurMagCount").GetValue(ammo);
            }
            PickUp(gun);
            Check(officer.inventory.innerContainer.Contains(gun) && officer.equipment.Primary == null, "Picked up, it goes into the pack");
            Check(Button() is { Disabled: false }, "From the pack, it has a button to set it up");
            if (ce) { LayAmmo(map, ThingDef.Named("Ammo_762x51mmNATO_FMJ"), 400, post + new IntVec3(-1, 0, 1)); }
            Pawn raider = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed("Mech_CentipedeBlaster"), Faction.OfMechanoids, PawnGenerationContext.NonPlayer));
            raider.equipment?.DestroyAllEquipment();
            GenSpawn.Spawn(raider, field, map);
            raider.stances.stunner.StunFor(40000, null, false);
            HashSet<int> shots = new HashSet<int>();
            int first = -1;
            IEnumerable<int> Fire(string shot, Func<string> state)
            {
                bool shown = false;
                shots.Clear();
                first = -1;
                for (int i = 0; i < 6000 && (first < 0 || i < first + 120); i++)
                {
                    Find.TickManager.DoSingleTick();
                    foreach (Thing b in map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Where(b => b.def == bullet)) { if (shots.Add(b.thingIDNumber) && first < 0) { first = i; } }
                    if (!shown && shots.Count >= 3)
                    {
                        shown = true;
                        Find.Selector.ClearSelection();
                        Find.CameraDriver.SetRootPosAndSize(officer.DrawPos, 6f);
                        foreach (int w in Shot(shot, 0.1)) { yield return w; }
                    }
                    if (i % 60 == 0) { yield return 1; }
                }
                Check(shots.Count >= 8, shot + ": it fires", shots.Count + " rounds from tick " + first + ", " + state());
            }
            Building_Turret up = SetUp();
            if (up == null) { yield break; }
            foreach (int w in Fire("97a_T74_SetUp_Firing", () => officer.CurJobDef + ", target " + up.CurrentTarget)) { yield return w; }
            Find.CameraDriver.SetRootPosAndSize(up.DrawPos, 6f);
            foreach (KeyValuePair<string, IntVec3> aim in new Dictionary<string, IntVec3> { ["North"] = IntVec3.North, ["West"] = IntVec3.West })
            {
                TopOf(up).CurRotation = aim.Value.AngleFlat;
                foreach (int w in Shot("97b_T74_SetUp_" + aim.Key, 0.5)) { yield return w; }
            }
            officer.jobs.StopAll();
            race.baseBodySize = 1.1001f / officer.ageTracker.CurLifeStage.bodySizeFactor; // a young soldier is smaller
            int loaded = ce ? Loaded(up) : 0;
            PickUp(up);
            ThingWithComps inHands = officer.equipment.Primary;
            Check(!up.Spawned && inHands?.def == held && inHands is Fortified.MinifiedThingDeployable, "At body size 1.1, it is picked up into the hands", officer.BodySize + ": " + inHands);
            if (inHands != null)
            {
                if (ce) { Check(loaded > 0 && Loaded(inHands) == loaded, "The rounds stay in the gun", loaded + " / " + Loaded(inHands)); }
                officer.jobs.StartJob(JobMaker.MakeJob(JobDefOf.AttackStatic, raider), JobCondition.InterruptForced);
                foreach (int w in Fire("97c_T74_Held_Firing", () => officer.CurJobDef?.defName)) { yield return w; }
                officer.jobs.StopAll();
                officer.stances.CancelBusyStanceHard();
                up = SetUp();
                Check(up != null && officer.equipment.Primary == null, "Set up straight from the hands");
                up?.Destroy();
            }
            race.baseBodySize = size;
            if (!raider.Destroyed) { raider.Destroy(); }
            raider.Corpse?.Destroy();
            officer.drafter.Drafted = false;
        }

        /// <summary>The FN MAG: an ordinary gun that a soldier who cannot hold it carries in the pack and sets up. The emplacement keeps that same gun.</summary>
        private static IEnumerable<int> EmplacedGunSection(Map map, Pawn officer)
        {
            Section("FN MAG machine gun");
            bool ce = ModsConfig.IsActive("CETeam.CombatExtended");
            ThingDef gunDef = ThingDef.Named("ROCA_FNMAG"), turretDef = ThingDef.Named("ROCA_Turret_FNMAG"), bullet = ThingDef.Named(ce ? "Bullet_762x51mmNATO_FMJ" : "ROCA_Bullet_762mm");
            Check(!turretDef.BuildableByPlayer && !DefDatabase<RecipeDef>.AllDefs.Any(r => r.ProducedThingDef == turretDef), "The emplacement cannot be built or made on its own");
            if (!FiringRange(map, out IntVec3 middle)) { yield break; }
            IntVec3 post = middle + new IntVec3(-10, 0, 0), east = post + IntVec3.East, field = middle + new IntVec3(8, 0, 0);
            officer.jobs.StopAll();
            officer.Position = post;
            officer.Notify_Teleported();
            officer.drafter.Drafted = true;
            officer.equipment.DestroyAllEquipment();
            ThingWithComps gun = (ThingWithComps)ThingMaker.MakeThing(gunDef);
            gun.GetComp<CompQuality>().SetQuality(QualityCategory.Masterwork, null);
            gun.HitPoints = gun.MaxHitPoints / 2;
            GenSpawn.Spawn(gun, post + IntVec3.North, map);
            Check(!EquipmentUtility.CanEquip(gun, officer, out string why), "An ordinary soldier cannot hold it", officer.BodySize + ": " + why);
            CompUsable usable = gun.GetComp<CompUsable>();
            FloatMenuOption pick = usable.CompFloatMenuOptions(officer).Single();
            Check(!pick.Disabled, "On the ground, it can be picked up", pick.Label);
            pick.action();
            for (int i = 0; i < 600 && gun.Spawned; i++) { Find.TickManager.DoSingleTick(); }
            Check(officer.inventory.innerContainer.Contains(gun) && officer.equipment.Primary == null, "Picked up, it goes into the pack", gun.ParentHolder + "");
            officer.jobs.StopAll();
            officer.Position = post;
            officer.Notify_Teleported();
            List<Command_Target> Buttons() { Select(officer); return officer.GetGizmos().OfType<Command_Target>().Where(c => c.defaultLabel == "FFF.DeployableGun.SetUp".Translate(turretDef.label)).ToList(); }
            List<Command_Target> found = Buttons();
            Check(found.Count == 1 && !found[0].Disabled, "From the pack, it has one button to set it up", found.Count.ToString());
            if (found.Count == 0) { yield break; }
            Find.CameraDriver.SetRootPosAndSize(officer.DrawPos, 6f);
            foreach (int w in Shot("97d_FNMAG_Stowed", 0.5)) { yield return w; }
            officer.drafter.Drafted = false;
            Check(Buttons().Single().Disabled, "Not while undrafted");
            officer.drafter.Drafted = true;
            Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), east, map);
            Check(!gun.GetComp<Fortified.CompDeployableGun>().SetUp(east, officer) && officer.inventory.innerContainer.Contains(gun), "On a blocked cell, it stays in the pack");
            wall.Destroy();
            CompBiocodable code = gun.GetComp<CompBiocodable>();
            if (code != null)
            {
                Pawn other = map.mapPawns.FreeColonists.First(p => p != officer);
                code.CodeFor(other);
                Check(Buttons().Single().Disabled, "Not when it is coded for someone else");
                code.UnCode();
            }

            int Rounds(object t)
            {
                object ammo = t is Building_Turret ? AccessTools.Property(t.GetType(), "CompAmmo").GetValue(t) : ((ThingWithComps)t).AllComps.First(c => c.GetType().Name == "CompAmmoUser");
                return (int)AccessTools.Property(ammo.GetType(), "CurMagCount").GetValue(ammo);
            }
            if (ce)
            {
                object ammo = gun.AllComps.First(c => c.GetType().Name == "CompAmmoUser");
                AccessTools.Property(ammo.GetType(), "CurMagCount").SetValue(ammo, 37);
                // Combat Extended fills a turret that is first put down away from home
                Building_Turret full = (Building_Turret)ThingMaker.MakeThing(turretDef);
                object fullAmmo = AccessTools.Property(full.GetType(), "CompAmmo").GetValue(full);
                AccessTools.Property(fullAmmo.GetType(), "CurMagCount").SetValue(fullAmmo, 100);
                ThingWithComps empty = (ThingWithComps)ThingMaker.MakeThing(gunDef);
                object emptyAmmo = empty.AllComps.First(c => c.GetType().Name == "CompAmmoUser");
                AccessTools.Property(emptyAmmo.GetType(), "CurMagCount").SetValue(emptyAmmo, 0);
                full.GetComp<Fortified.CompEmplacedGun>().Hold(empty, officer);
                Check(Rounds(full) == 0, "An empty gun does not become a loaded emplacement", Rounds(full).ToString());
                LayAmmo(map, ThingDef.Named("Ammo_762x51mmNATO_FMJ"), 400, post + new IntVec3(-1, 0, 1));
            }
            Buttons().Single().action(east);
            Building_Turret up = east.GetEdifice(map) as Building_Turret;
            Check(up?.def == turretDef && !officer.inventory.innerContainer.Contains(gun) && !gun.Destroyed && officer.CurJobDef == JobDefOf.ManTurret, "Set up, and the soldier mans it", up + " / " + officer.CurJobDef);
            if (up == null) { yield break; }
            Check(up.HitPoints == up.MaxHitPoints / 2, "It is as worn as the gun", up.HitPoints + "/" + up.MaxHitPoints);
            if (ce) { Check(Rounds(up) == 37 && Rounds(gun) == 0, "The rounds move to the emplacement", Rounds(up) + " / " + Rounds(gun)); }

            Pawn raider = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed("Mech_CentipedeBlaster"), Faction.OfMechanoids, PawnGenerationContext.NonPlayer));
            raider.equipment?.DestroyAllEquipment();
            GenSpawn.Spawn(raider, field, map);
            raider.stances.stunner.StunFor(40000, null, false);
            HashSet<int> shots = new HashSet<int>();
            bool shown = false;
            for (int i = 0; i < 6000 && shots.Count < 11; i++)
            {
                Find.TickManager.DoSingleTick();
                foreach (Thing b in map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Where(b => b.def == bullet)) { shots.Add(b.thingIDNumber); }
                if (!shown && shots.Count >= 3)
                {
                    shown = true;
                    Find.Selector.ClearSelection();
                    Find.CameraDriver.SetRootPosAndSize(officer.DrawPos, 6f);
                    foreach (int w in Shot("97e_FNMAG_SetUp_Firing", 0.1)) { yield return w; }
                }
                if (i % 60 == 0) { yield return 1; }
            }
            Check(shots.Count >= 11, "It fires", shots.Count + " rounds, " + officer.CurJobDef + ", target " + up.CurrentTarget);
            if (!raider.Destroyed) { raider.Destroy(); }
            raider.Corpse?.Destroy();
            officer.jobs.StopAll();

            string path = Path.Combine(GenFilePaths.SaveDataFolderPath, "fnmag_roundtrip.xml");
            Scribe.saver.InitSaving(path, "test");
            Thing saved = up;
            Scribe_Deep.Look(ref saved, "turret");
            Scribe.saver.FinalizeSaving();
            string xml = File.ReadAllText(path);
            Check(xml.Contains("<gun Class=") || xml.Contains("<def>ROCA_FNMAG</def>"), "The gun is saved inside the emplacement");
            Check(xml.Contains("Masterwork"), "With its quality");
            Thing read = null;
            Scribe.loader.InitLoading(path);
            Scribe_Deep.Look(ref read, "turret");
            Scribe.loader.FinalizeLoading();
            ThingWithComps readGun = AccessTools.Field(typeof(Fortified.CompEmplacedGun), "gun").GetValue(read.TryGetComp<Fortified.CompEmplacedGun>()) as ThingWithComps;
            Check(readGun?.def == gunDef && readGun.TryGetQuality(out QualityCategory readQuality) && readQuality == QualityCategory.Masterwork, "Loaded again, it still holds that gun", readGun + "");

            int loaded = ce ? Rounds(up) : 0;
            up.GetComp<Fortified.CompEmplacedGun>().DoEffect(officer);
            Check(up.Destroyed && officer.inventory.innerContainer.Contains(gun), "Picked up again, the same gun is back in the pack", gun.ParentHolder + "");
            Check(gun.TryGetQuality(out QualityCategory q) && q == QualityCategory.Masterwork, "Its quality is unchanged", q.ToString());
            if (ce) { Check(Rounds(gun) == loaded, "The rounds stay in the gun", loaded + " / " + Rounds(gun)); }

            // someone who can hold it
            RaceProperties race = ThingDefOf.Human.race;
            float size = race.baseBodySize;
            race.baseBodySize = 1.2001f / officer.ageTracker.CurLifeStage.bodySizeFactor;
            Buttons().Single().action(east);
            up = east.GetEdifice(map) as Building_Turret;
            officer.jobs.StopAll();
            up?.GetComp<Fortified.CompEmplacedGun>().DoEffect(officer);
            Check(officer.equipment.Primary == gun, "At body size 1.2, it is picked up into the hands", officer.equipment.Primary + "");
            found = Buttons();
            Check(found.Count == 1, "From the hands, it has the button too", found.Count.ToString());
            found.FirstOrDefault()?.action(east);
            up = east.GetEdifice(map) as Building_Turret;
            Check(up?.def == turretDef && officer.equipment.Primary == null, "Set up straight from the hands");
            race.baseBodySize = size;
            officer.jobs.StopAll();
            up?.Destroy(DestroyMode.Deconstruct);
            Check(gun.Spawned && gun.Position.InHorDistOf(east, 3f), "Deconstructed, it leaves the gun", gun.ParentHolder + "");
            if (!gun.Destroyed) { gun.Destroy(); }
            officer.drafter.Drafted = false;
        }

        /// <summary>The mod's own weapon balance table: measures the support weapons on its firing range. Only without Combat Extended, and only when asked for.</summary>
        private static IEnumerable<int> BalanceSection(Map map, int seconds, string shot, params string[] weapons)
        {
            Section("Weapon balance table");
            if (!FiringRange(map, out IntVec3 _)) { yield break; }
            Dialog_WeaponBalance table = new Dialog_WeaponBalance();
            Find.WindowStack.Add(table);
            table.SelectOnly(e => weapons.Contains(e.def.defName));
            int pawns = map.mapPawns.AllPawnsSpawnedCount, things = map.listerThings.AllThings.Count(t => t.def.category == ThingCategory.Building);
            table.Measure(seconds);
            bool shown = false;
            while (table.Running)
            {
                yield return 1;
                if (!shown) { shown = true; foreach (int w in Shot(shot + "_Measuring", 1)) { yield return w; } }
            }
            List<WeaponBalanceEntry> rows = table.Entries.Where(e => e.measured != null).ToList();
            WeaponBalanceEntry reference = table.Entries.First(e => e.def.defName == WeaponBalanceEntry.ReferenceDef);
            Check(rows.Count == weapons.Union(new[] { reference.def.defName }).Count(), "Every weapon asked for is measured", rows.Count.ToString());
            Check(rows.All(e => e.measured.All(d => d > 0f)), "Every weapon hits something in every test");
            Check(map.listerThings.AllThings.Count(t => t.def.category == ThingCategory.Building) == things && Math.Abs(map.mapPawns.AllPawnsSpawnedCount - pawns) <= 5, "The range is cleared afterwards", pawns + " -> " + map.mapPawns.AllPawnsSpawnedCount);
            foreach (WeaponBalanceEntry e in rows)
            {
                Info("DPS " + e.def.defName + " | calculated " + string.Join(" / ", WeaponBalanceEntry.Distances.Select(d => e.Expected(d).ToString("0.0"))) + " | measured " + string.Join(" / ", e.measured.Select(m => m.ToString("0.0")))
                    + " | value " + e.value.ToString("0") + ", research " + e.research + ", supply " + e.supplyLevel + " | difficulty " + e.Difficulty.ToString("0") + ", strength " + e.Strength(reference).ToString("0") + ", worth " + e.Worth(reference).ToString("0"));
            }
            string csv = table.Export();
            Check(File.Exists(csv) && File.ReadAllLines(csv).Length > 20, "The table is written to a file", csv);
            foreach (int w in Shot(shot + "_Table", 1)) { yield return w; }
            table.Close();
        }

        /// <summary>The T91 grenade machine gun: issued by the weapons company, carried on the back, set up, fired in bursts and picked up again.</summary>
        private static IEnumerable<int> GrenadeGunSection(Map map, Pawn officer)
        {
            Section("T91 grenade machine gun");
            bool ce = ModsConfig.IsActive("CETeam.CombatExtended");
            ThingDef foldedDef = ThingDef.Named("ROCA_Apparel_T91GMG"), grenade = ThingDef.Named(ce ? "Bullet_40x53mmGrenade_HE" : "ROCA_Bullet_T91GMG");
            ROCA_UnitTypeDef unit = DefDatabase<ROCA_UnitTypeDef>.GetNamed("ROCA_Unit_Weapons");
            Check(unit.ItemsAt(5).Contains(foldedDef) && !unit.ItemsAt(4).Contains(foldedDef), "The weapons company issues it from level 5");
            Check(DefDatabase<ThingDef>.GetNamedSilentFail("ROCA_Module_AvengerGrenadeMG") == null, "The walker frame's grenade machine gun is gone");
            if (!FiringRange(map, out IntVec3 middle)) { yield break; }
            IntVec3 post = middle + new IntVec3(-10, 0, 0), field = middle + new IntVec3(8, 0, 0);
            officer.jobs.StopAll();
            officer.Position = post;
            officer.Notify_Teleported();
            officer.drafter.Drafted = true;
            officer.apparel.WornApparel.Where(a => a.def.apparel.layers.Contains(ApparelLayerDefOf.Belt)).ToList().ForEach(a => a.Destroy());
            Apparel_FoldedTurret folded = (Apparel_FoldedTurret)ThingMaker.MakeThing(foldedDef);
            officer.apparel.Wear(folded);
            Select(officer);
            Check(folded.GetStatValue(StatDefOf.Mass) < 35f, "One soldier can carry it", folded.GetStatValue(StatDefOf.Mass).ToString("0.#") + " kg");
            Command_Target button = officer.GetGizmos().OfType<Command_Target>().SingleOrDefault(c => c.defaultLabel == "ROCA_SetUpTurret".Translate(folded.TurretDef.label));
            Check(button is { Disabled: false }, "On the back, it has a button to set it up");
            if (button == null) { yield break; }
            Find.CameraDriver.SetRootPosAndSize(officer.DrawPos, 6f);
            foreach (int w in Shot("98a_T91GMG_Carried", 0.5)) { yield return w; }
            if (ce) { LayAmmo(map, ThingDef.Named("Ammo_40x53mmGrenade_HE"), 100, post + new IntVec3(-1, 0, 1)); }
            button.action(post + IntVec3.East);
            Building_Turret gun = (post + IntVec3.East).GetEdifice(map) as Building_Turret;
            Check(gun?.def == folded.TurretDef && folded.Destroyed && officer.CurJobDef == JobDefOf.ManTurret, "Set up, and the soldier mans it", gun + " / " + officer.CurJobDef);
            if (gun == null) { yield break; }
            // Large and without armour: heavy armour stops the grenades with Combat Extended.
            Pawn raider = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed("Elephant"), null, PawnGenerationContext.NonPlayer));
            GenSpawn.Spawn(raider, field, map);
            raider.mindState.mentalStateHandler.TryStartMentalState(MentalStateDefOf.ManhunterPermanent, forced: true);
            raider.stances.stunner.StunFor(20000, null, false);
            HashSet<int> shots = new HashSet<int>();
            bool shown = false;
            int first = -1, last = -1;
            for (int i = 0; i < 6000 && (first < 0 || i < first + 150); i++)
            {
                Find.TickManager.DoSingleTick();
                foreach (Thing b in map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Where(b => b.def == grenade))
                {
                    if (!shots.Add(b.thingIDNumber)) { continue; }
                    if (first < 0) { first = i; }
                    last = i;
                }
                if (!shown && shots.Count >= 3)
                {
                    shown = true;
                    Find.Selector.ClearSelection();
                    Find.CameraDriver.SetRootPosAndSize(gun.DrawPos, 6f);
                    foreach (int w in Shot("98b_T91GMG_Firing", 0.1)) { yield return w; }
                }
                if (i % 60 == 0) { yield return 1; }
            }
            Check(shots.Count == 5, "It fires a burst of five at an enemy by itself", shots.Count + " grenades, ticks " + first + "-" + last + ", " + gun.GetInspectString().Replace("\n", " | ") + ", job " + officer.CurJobDef + ", target " + gun.CurrentTarget);
            // A single burst can miss altogether.
            bool Hurt() => raider.Dead || raider.health.hediffSet.hediffs.OfType<Hediff_Injury>().Any();
            for (int i = 0; i < 2400 && !Hurt(); i++) { Find.TickManager.DoSingleTick(); if (i % 60 == 0) { yield return 1; } }
            Check(Hurt(), "The grenades hurt what they hit", raider.Dead ? "dead" : raider.health.summaryHealth.SummaryHealthPercent.ToStringPercent());
            if (!raider.Destroyed) { raider.Destroy(); }
            raider.Corpse?.Destroy();
            Find.CameraDriver.SetRootPosAndSize(gun.DrawPos, 6f);
            foreach (KeyValuePair<string, IntVec3> aim in new Dictionary<string, IntVec3> { ["North"] = IntVec3.North, ["West"] = IntVec3.West })
            {
                TopOf(gun).CurRotation = aim.Value.AngleFlat;
                foreach (int w in Shot("98c_T91GMG_" + aim.Key, 0.5)) { yield return w; }
            }
            officer.jobs.StopAll();
            gun.GetComp<CompFoldIntoApparel>().DoEffect(officer);
            Apparel_FoldedTurret again = officer.apparel.WornApparel.OfType<Apparel_FoldedTurret>().FirstOrDefault();
            Check(!gun.Spawned && again?.def == foldedDef, "Picked up, it is on the back again", again?.def.defName);
            again?.Destroy();
            officer.drafter.Drafted = false;
        }

        /// <summary>A maintenance bay with a clear range to its south, whatever ruins the map put there.</summary>
        private static Building PlaceGantry(Map map, out IntVec3 post)
        {
            ThingDef bayDef = ThingDef.Named("MF_Building_MaintenanceBay");
            CellFinder.TryFindRandomCellNear(map.Center, map, 60, c => CellRect.CenteredOn(c, 12).Cells.All(o => o.InBounds(map) && o.Standable(map) && !o.Roofed(map) && !o.Fogged(map))
                && (c + new IntVec3(0, 0, -24)).InBounds(map) && GenSight.LineOfSight(c + new IntVec3(0, 0, -7), c + new IntVec3(0, 0, -22), map), out post);
            if (!post.IsValid || !post.InBounds(map)) { post = map.Center; }
            // a range to fire down, whatever ruins the map put there
            foreach (Thing wall in new CellRect(post.x - 4, post.z - 24, 9, 34).ClipInsideMap(map).Cells.SelectMany(c => c.GetThingList(map).ToList()).Where(x => x.def.destroyable && (x.def.category == ThingCategory.Building || x.def.category == ThingCategory.Plant && x.def.blockWind)).Distinct().ToList()) { wall.Destroy(); }
            Building bay = (Building)GenSpawn.Spawn(ThingMaker.MakeThing(bayDef, GenStuff.DefaultStuffFor(bayDef)), post, map, Rot4.South);
            bay.SetFaction(Faction.OfPlayer);
            return bay;
        }

        /// <summary>The Avenger sent out without a pilot. Under Combat Extended also its magazine, buttons, gear tab, hitbox and handing it ammunition.</summary>
        private static IEnumerable<int> UnmannedAvengerSection(Map map, Pawn officer)
        {
            Section("Unmanned Avenger");
            bool ce = ModsConfig.IsActive("CETeam.CombatExtended");
            Building bay = PlaceGantry(map, out IntVec3 post);
            object Get(object o, string name) => AccessTools.Property(o.GetType(), name).GetValue(o);
            void Set(object o, string name, object value) => AccessTools.Property(o.GetType(), name).SetValue(o, value);
            ThingComp Comp(ThingWithComps t, string name) => t.AllComps.FirstOrDefault(c => c.GetType().Name == name);
            void Install(string name) { AccessTools.Method(bay.GetType(), "AddOrReplaceModule").Invoke(bay, new object[] { ThingMaker.MakeThing(ThingDef.Named("ROCA_Module_" + name)) }); TickFor(5); }
            officer.jobs.StopAll();
            officer.drafter.Drafted = false;

            Install("Avenger");
            Install("AvengerAutocannon");
            Apparel module = ((List<Apparel>)Get(bay, "DummyModules")).First(a => a.def.defName == "ROCA_Apparel_AvengerAutocannon");
            ThingWithComps gun = (ThingWithComps)Get(Comp(module, "CompModuleWeapon"), "Weapon");
            ThingComp magazine = Comp(gun, "CompAmmoUser");
            CompApparelReloadable uranium = module.GetComp<CompApparelReloadable>();
            int full = ce ? 80 : 20;
            int Rounds() => ce ? (int)Get(magazine, "CurMagCount") : uranium.RemainingCharges;
            void Load(int n) { if (ce) { Set(magazine, "CurMagCount", n); } else { AccessTools.Field(typeof(CompApparelVerbOwner_Charged), "remainingCharges").SetValue(uranium, n); } }
            Load(full);

            AcceptanceReport can = (AcceptanceReport)AccessTools.Method(bay.GetType(), "CanDeployUnmanned").Invoke(bay, null);
            Check(can.Accepted, "The gantry can send it out unmanned", can.Reason);
            MethodInfo deploy = AccessTools.Method(bay.GetType(), "Deploy");
            Pawn drone = (Pawn)deploy.Invoke(bay, new[] { Enum.Parse(deploy.GetParameters()[0].ParameterType, "Standby"), null, false });
            Check(drone != null && drone.Spawned && drone.equipment.Primary == gun, "It leaves with the autocannon in hand", drone?.equipment?.Primary?.def.defName);
            if (drone == null) { yield break; }
            ThingComp task = Comp(drone, "CompExosuitDrone");
            string Task() => Get(task, "Mode") + " " + Get(task, "ReturnReason");
            TickFor(200);
            Check(Task() == "Standby None" && Rounds() == full, "With a full magazine and no spare ammunition it stays out", Task() + ", " + Rounds());

            // a wall to shoot at, out of the officer's way
            IntVec3 spot = post + new IntVec3(0, 0, -7);
            drone.drafter.Drafted = true;
            drone.jobs.StopAll();
            drone.Position = spot;
            drone.Notify_Teleported();
            Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Plasteel), spot + new IntVec3(0, 0, -14), map);
            Select(drone);
            Find.CameraDriver.SetRootPosAndSize(drone.DrawPos + new Vector3(0f, 0f, -4f), 11f);

            if (ce)
            {
                List<string> buttons = drone.GetGizmos().Select(g => g.GetType().Name + ((g as Command)?.tutorTag is string t ? ":" + t : "")).ToList();
                Check(buttons.Count(b => b == "GizmoAmmoStatus") == 1 && buttons.Count(b => b.StartsWith("Command_Reload")) == 1, "It shows its magazine and a reload button, once", string.Join(", ", buttons));
                Check(buttons.Any(b => b.EndsWith("CE_AimModeToggle")), "It shows Combat Extended's aim modes");
                List<string> tabs = drone.GetInspectTabs().Select(t => t.GetType().Name).ToList();
                Check(tabs.Contains("ITab_Inventory") && !tabs.Contains("ITab_Pawn_Gear"), "Its gear tab is Combat Extended's", string.Join(", ", tabs));
                Vector2 body = (Vector2)AccessTools.Method(AccessTools.TypeByName("CombatExtended.CE_Utility"), "GetCollisionBodyFactors").Invoke(null, new object[] { drone });
                Check(body == new Vector2(0.5f, 1f), "It is as big a target as a pilot", body.ToString());
                InspectPaneUtility.OpenTab(drone.GetInspectTabs().First(t => t.GetType().Name == "ITab_Inventory").GetType());
                foreach (int w in Shot("78_UnmannedAvenger_Gear", 1)) { yield return w; }
                (MainButtonDefOf.Inspect.TabWindow as MainTabWindow_Inspect).CloseOpenTab();
            }

            // firing, under direct orders
            HashSet<int> shots = new HashSet<int>();
            bool began = gun.GetComp<CompEquippable>().PrimaryVerb.TryStartCastOn(wall);
            bool shown = false;
            for (int i = 0; i < 420; i++)
            {
                Find.TickManager.DoSingleTick();
                foreach (Thing b in map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Where(b => !b.def.defName.StartsWith("Fragment"))) { shots.Add(b.thingIDNumber); }
                if (!shown && shots.Count >= 3) { shown = true; foreach (int w in Shot("78_UnmannedAvenger_Firing", 0.1)) { yield return w; } }
            }
            Check(began && shots.Count == (ce ? 10 : 8) && Rounds() == full - (ce ? 10 : 1), "Drafted, it fires a burst from its magazine", shots.Count + " shots, " + Rounds() + " left, began " + began);
            drone.stances.CancelBusyStanceHard();

            if (ce)
            {
                // a colonist hands over ammunition through the float menu, and the drone loads it
                ThingDef ap = ThingDef.Named("Ammo_20x102mmNATO_AP");
                Load(0);
                officer.equipment.DestroyAllEquipment();
                officer.inventory.innerContainer.ClearAndDestroyContents();
                officer.Position = spot + new IntVec3(3, 0, 0);
                officer.Notify_Teleported();
                Thing rounds = ThingMaker.MakeThing(ap);
                rounds.stackCount = 100;
                officer.inventory.innerContainer.TryAdd(rounds);
                ThingComp pack = Comp(officer, "CompInventory"), hold = Comp(drone, "CompInventory");
                AccessTools.Method(pack.GetType(), "UpdateInventory").Invoke(pack, null);
                object[] fit = { rounds, 0, false, false };
                MethodInfo canFit = AccessTools.Method(hold.GetType(), "CanFitInInventory", new[] { typeof(Thing), typeof(int).MakeByRefType(), typeof(bool), typeof(bool) });
                canFit.Invoke(hold, fit);
                Info("The unmanned frame has room for " + fit[1] + " rounds of 100; weight " + Get(hold, "currentWeight") + " / " + Get(hold, "capacityWeight") + ", bulk " + Get(hold, "currentBulk") + " / " + Get(hold, "capacityBulk"));
                List<FloatMenuOption> menu = FloatMenuMakerMap.GetOptions(new List<Pawn> { officer }, drone.DrawPos, out _);
                string give = "CE_GiveAmmoToThing".Translate(drone.Name.ToStringShort);
                FloatMenuOption offer = menu.FirstOrDefault(o => o.Label == give);
                Check(offer != null && !offer.Disabled, "A colonist carrying its ammunition is offered to hand it over", string.Join(" | ", menu.Select(o => o.Label)));
                if (offer != null)
                {
                    offer.action();
                    FloatMenu amounts = Find.WindowStack.WindowOfType<FloatMenu>();
                    List<FloatMenuOption> choices = (List<FloatMenuOption>)AccessTools.Field(typeof(FloatMenu), "options").GetValue(amounts);
                    string offered = string.Join(" | ", choices.Select(o => o.Label));
                    choices.First().action?.Invoke();
                    Find.WindowStack.TryRemove(amounts, false);
                    for (int i = 0; i < 600 && drone.inventory.innerContainer.TotalStackCountOfDef(ap) == 0; i++) { Find.TickManager.DoSingleTick(); }
                    Check(drone.inventory.innerContainer.TotalStackCountOfDef(ap) == 100, "All 100 rounds go to the drone", offered + ", has " + drone.inventory.innerContainer.TotalStackCountOfDef(ap));
                }
                Set(magazine, "SelectedAmmo", ap);
                Command_Action reload = drone.GetGizmos().OfType<Command_Action>().FirstOrDefault(g => g.GetType().Name == "Command_Reload");
                reload?.action();
                int ticks = 0;
                for (; ticks < 3000 && Rounds() < full; ticks++) { Find.TickManager.DoSingleTick(); if (ticks % 200 == 0) { yield return 1; } }
                Check(Rounds() == full && drone.inventory.innerContainer.TotalStackCountOfDef(ap) == 20 && Get(magazine, "CurrentAmmo") == ap, "The reload button loads them", Rounds() + " " + Get(magazine, "CurrentAmmo") + " in " + ticks + " ticks, left " + drone.inventory.innerContainer.TotalStackCountOfDef(ap));
                Load(0);
                drone.drafter.Drafted = false;
                TickFor(130);
                Check(Task() == "Standby None", "An empty magazine with spare ammunition does not send it home", Task());
                foreach (Thing t in drone.inventory.innerContainer.ToList()) { t.Destroy(); }
                AccessTools.Method(hold.GetType(), "UpdateInventory").Invoke(hold, null);
            }
            Load(0);
            drone.drafter.Drafted = false;
            TickFor(70);
            Check(Task() == "Return Ammo", "With nothing left to fire it goes home", Task());
            for (int i = 0; i < 3000 && drone.Spawned; i++) { Find.TickManager.DoSingleTick(); if (i % 200 == 0) { yield return 1; } }
            Check(!drone.Spawned && ((List<Apparel>)Get(bay, "DummyModules")).Contains(module) && Get(Comp(module, "CompModuleWeapon"), "Weapon") == gun, "Home again, frame and gun are back on the gantry");

            // the modules whose weapon is a button on what it wears: the game only accepts orders for these from colonists
            foreach (string name in new[] { "AvengerRocketPod", "AvengerJavelin", "AvengerAirDefense" })
            {
                Install(name);
                Load(full);
                Apparel launcher = ((List<Apparel>)Get(bay, "DummyModules")).First(a => a.def.defName == "ROCA_Apparel_" + name);
                CompApparelVerbOwner_Charged charged = launcher.AllComps.OfType<CompApparelVerbOwner_Charged>().First();
                AccessTools.Field(typeof(CompApparelVerbOwner_Charged), "remainingCharges").SetValue(charged, charged.MaxCharges);
                drone = (Pawn)deploy.Invoke(bay, new[] { Enum.Parse(deploy.GetParameters()[0].ParameterType, "Standby"), null, false });
                if (drone == null) { Check(false, name + " goes out unmanned"); continue; }
                task = Comp(drone, "CompExosuitDrone");
                drone.drafter.Drafted = true;
                drone.jobs.StopAll();
                drone.Position = spot;
                drone.Notify_Teleported();
                TickFor(5);
                List<Gizmo> all = drone.GetGizmos().ToList();
                List<Command_VerbTarget> fire = launcher.GetWornGizmos().OfType<Command_VerbTarget>().ToList();
                Check(fire.Count > 0 && fire.All(c => !c.Disabled) && all.OfType<Command_VerbTarget>().Any(c => c.verb == fire[0].verb), name + ": the drone can be ordered to fire it", string.Join(" | ", fire.Select(c => c.Disabled + " " + c.disabledReason)));
                Check(!all.OfType<Command>().Any(c => c.defaultLabel != null && (c.defaultLabel == "WG_GetOff".Translate() || c.defaultLabel == "MF_FieldDismount".Translate())), name + ": no pilot buttons on the drone");
                if (name == "AvengerAirDefense")
                {
                    Command_Ability strafe = all.OfType<Command_Ability>().FirstOrDefault(c => c.Ability.def.defName == "ROCA_Ability_AvengerStrafe");
                    Check(strafe != null && !strafe.Disabled, "And the machine gun sweep", strafe == null ? "missing" : strafe.disabledReason);
                    if (strafe != null)
                    {
                        HashSet<int> bullets = new HashSet<int>();
                        IntVec3 at = spot + new IntVec3(0, 0, -14);
                        strafe.Ability.QueueCastingJob(at, at);
                        for (int i = 0; i < 400; i++)
                        {
                            Find.TickManager.DoSingleTick();
                            foreach (Thing b in map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Where(b => !b.def.defName.StartsWith("Fragment"))) { bullets.Add(b.thingIDNumber); }
                        }
                        Check(bullets.Count == 24 && strafe.Ability.OnCooldown, "Which fires 24 rounds", bullets.Count.ToString());
                    }
                }
                Select(drone);
                foreach (int w in Shot("78_Unmanned" + name, 0.5)) { yield return w; }
                bool rockets = name == "AvengerRocketPod";
                // rockets: three volleys at the ground, then one at the wall, which may fall before the last rocket and end the volley
                for (int volley = 0; fire.Count > 0 && volley < (rockets ? 4 : 1); volley++)
                {
                    bool atWall = volley == 3;
                    if (atWall && !wall.Spawned) { break; }
                    if (rockets) { AccessTools.Field(typeof(CompApparelVerbOwner_Charged), "remainingCharges").SetValue(charged, charged.MaxCharges); }
                    shots.Clear();
                    int before = charged.RemainingCharges, want = rockets ? 7 : 1;
                    // no shots of its own in the count
                    drone.drafter.FireAtWill = false;
                    // Combat Extended refuses to fire while a friend or an animal crosses the line of fire: order again, like a player would
                    for (int order = 0; order < 3 && shots.Count == 0; order++)
                    {
                        fire[0].verb.OrderForceTarget(atWall ? (LocalTargetInfo)wall : spot + new IntVec3(3, 0, -14));
                        for (int i = 0; i < 700; i++)
                        {
                            Find.TickManager.DoSingleTick();
                            foreach (Thing b in map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Where(b => !b.def.defName.StartsWith("Fragment"))) { shots.Add(b.thingIDNumber); }
                            if (shots.Count >= want || (atWall && !wall.Spawned)) { break; }
                        }
                    }
                    bool whole = shots.Count == want && charged.RemainingCharges == before - want;
                    Check(whole || (atWall && !wall.Spawned && shots.Count > 0), name + ": and it does" + (atWall ? ", at a wall" : ""), shots.Count + " shots, " + charged.RemainingCharges + " / " + before + ", wall " + (wall.Spawned ? wall.HitPoints.ToString() : "gone") + ", drafted " + drone.Drafted + ", job " + drone.CurJobDef);
                    TickFor(200);
                }
                if (name == "AvengerAirDefense")
                {
                    // enemy pods: the button the player presses, the menu behind it, and a pod that never lands
                    Fortified.CompManPortableSAM sam = launcher.GetComp<Fortified.CompManPortableSAM>();
                    Fortified.MapComponent_AirDefense air = map.GetComponent<Fortified.MapComponent_AirDefense>();
                    Check(Fortified.CompManPortableSAM.TerminalDefendersOn(map).Contains(sam), "The drone counts as a last line of defence against missiles");
                    Thing radar = ThingMaker.MakeThing(ThingDef.Named("ROCA_InfantrySearchRadar"));
                    radar.SetFaction(Faction.OfPlayer);
                    GenSpawn.Spawn(radar, spot + new IntVec3(3, 0, 1), map);
                    Fortified.CompBuiltInBattery battery = radar.TryGetComp<Fortified.CompBuiltInBattery>();
                    Faction enemy = Find.FactionManager.RandomEnemyFaction(allowNonHumanlike: false);
                    int fired = 0, downed = 0, landed = 0;
                    float chance = 0f;
                    string reason = "never offered";
                    for (int round = 0; round < 12 && downed == 0; round++)
                    {
                        battery.Stored = battery.Props.capacity;
                        AccessTools.Field(typeof(CompApparelVerbOwner_Charged), "remainingCharges").SetValue(sam, sam.MaxCharges);
                        for (int i = 0; i < 300 || (i < 900 && sam.OnCooldown); i++) { Find.TickManager.DoSingleTick(); }
                        Pawn raider = PawnGenerator.GeneratePawn(PawnKindDefOf.Drifter, enemy);
                        CellFinder.TryFindRandomCellNear(spot, map, 25, c => c.Standable(map) && !c.Roofed(map) && !c.Fogged(map) && c.DistanceTo(spot) > 14f, out IntVec3 dropSpot);
                        ActiveTransporterInfo info = new ActiveTransporterInfo { openDelay = 30, leaveSlag = false };
                        info.innerContainer.TryAdd(raider);
                        DropPodUtility.MakeDropPodAt(dropSpot, map, info);
                        Fortified.AirDefenseTarget target = sam.EngageableTargets(drone).FirstOrDefault();
                        Command_Action command = launcher.GetWornGizmos().OfType<Command_Action>().FirstOrDefault(g => g.defaultLabel == "FFF.ManPortableSAM.Fire".Translate());
                        if (command != null && !command.Disabled && target != null)
                        {
                            chance = sam.HitChance(drone, target, air.Waves[0].tickToImpact - Find.TickManager.TicksGame);
                            command.action();
                            FloatMenu menu = Find.WindowStack.WindowOfType<FloatMenu>();
                            ((List<FloatMenuOption>)AccessTools.Field(typeof(FloatMenu), "options").GetValue(menu))[0].action();
                            menu.Close(false);
                            int charges = sam.RemainingCharges;
                            for (int i = 0; i < 300 && sam.RemainingCharges == charges; i++) { Find.TickManager.DoSingleTick(); }
                            if (sam.RemainingCharges == charges - 1) { fired++; }
                            if (fired == 1 && round == 0) { TickFor(12); foreach (int w in Shot("79_UnmannedAvenger_Intercept", 0.1)) { yield return w; } }
                            for (int i = 0; i < 1500 && air.GetTarget(target.id) != null; i++) { Find.TickManager.DoSingleTick(); }
                        }
                        else { reason = command == null ? "no button" : command.disabledReason + ", target " + (target != null); }
                        for (int i = 0; i < 600 && !raider.Spawned; i++) { Find.TickManager.DoSingleTick(); }
                        if (raider.Spawned) { landed++; } else { downed++; }
                        if (!raider.Destroyed) { raider.Destroy(); }
                        yield return 1;
                    }
                    Check(fired > 0 && fired == downed + landed, "The drone can be ordered to shoot at enemy pods", fired + " fired" + (fired == 0 ? ", " + reason : ""));
                    Check(fired > 0 && downed > 0, "And brings one down", downed + " down, " + landed + " landed, hit chance " + chance.ToStringPercent());
                    radar.Destroy();
                }
                TickFor(300);
                drone.drafter.Drafted = false;
                AccessTools.Method(task.GetType(), "Recall").Invoke(task, null);
                for (int i = 0; i < 3000 && drone.Spawned; i++) { Find.TickManager.DoSingleTick(); if (i % 200 == 0) { yield return 1; } }
                Check(!drone.Spawned, name + ": it comes home when recalled", Task());
            }
            if (!wall.Destroyed) { wall.Destroy(); }
            Find.Selector.ClearSelection();
        }

        /// <summary>The game's own reload job, with the ammunition lying on the ground beside the pilot.</summary>
        private static IEnumerable<int> ReloadByPilot(Map map, Pawn pilot, CompApparelReloadable gear, int charges, IntVec3 spot)
        {
            pilot.jobs.StopAll();
            pilot.stances.CancelBusyStanceHard();
            pilot.Position = spot;
            pilot.Notify_Teleported();
            List<Thing> laid = LayAmmo(map, gear.AmmoDef, charges * gear.Props.ammoCountPerCharge, spot + new IntVec3(0, 0, -2));
            List<Thing> found = RimWorld.Utility.ReloadableUtility.FindEnoughAmmo(pilot, pilot.Position, gear, true);
            bool started = found != null;
            // Ordered as the float menu does: a job that is not player-forced is dropped when a stray fragment hits the pilot.
            if (started) { pilot.jobs.TryTakeOrderedJob(JobGiver_Reload.MakeReloadJob(gear, found)); }
            int ticks = 0;
            for (; started && ticks < 6000 && pilot.CurJobDef == JobDefOf.Reload; ticks++) { Find.TickManager.DoSingleTick(); if (ticks % 200 == 0) { yield return 1; } }
            Check(started && gear.RemainingCharges == charges && laid.All(t => t.Destroyed), "The pilot reloads " + charges + " with " + gear.AmmoDef.label, gear.LabelRemaining + " in " + ticks + " ticks");
            pilot.Position = spot; // it walked off to fetch them
            pilot.Notify_Teleported();
            foreach (Thing t in laid.Where(t => !t.Destroyed)) { t.Destroy(); }
        }

        private static List<Thing> LayAmmo(Map map, ThingDef def, int count, IntVec3 at)
        {
            List<Thing> laid = new List<Thing>();
            while (count > 0)
            {
                Thing t = ThingMaker.MakeThing(def);
                t.stackCount = Mathf.Min(count, def.stackLimit);
                count -= t.stackCount;
                GenPlace.TryPlaceThing(t, at, map, ThingPlaceMode.Near, out Thing placed);
                placed.SetForbidden(false, false);
                if (!laid.Contains(placed)) { laid.Add(placed); }
            }
            return laid;
        }

        private static (Command command, List<FloatMenuOption> options) CannonMenu(Apparel module)
        {
            Command c = module.GetWornGizmos().OfType<Command>().First(g => g.GetType().Name == "CommandActionWithOptions");
            return (c, (List<FloatMenuOption>)AccessTools.Field(c.GetType(), "options").GetValue(c));
        }

        /// <summary>The rocket pod's ripple, and the autocannon in the pilot's hands.</summary>
        private static IEnumerable<int> AvengerGuns(Map map, Pawn officer, Apparel module, string name, IntVec3 post, bool ce)
        {
            IntVec3 spot = post + new IntVec3(0, 0, -7), aim = spot + new IntVec3(0, 0, -14);
            HashSet<int> shots = new HashSet<int>();
            HashSet<string> kinds = new HashSet<string>();
            void Back()
            {
                officer.jobs.StopAll();
                officer.stances.CancelBusyStanceHard();
                officer.Position = spot;
                officer.Notify_Teleported();
                shots.Clear();
                kinds.Clear();
            }
            IEnumerable<int> Watch(int ticks, string shot, int at)
            {
                bool shown = shot == null;
                for (int i = 0; i < ticks; i++)
                {
                    Find.TickManager.DoSingleTick();
                    foreach (Thing b in map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Where(b => !b.def.defName.StartsWith("Fragment") && (b is Projectile v ? v.Launcher : AccessTools.Field(b.GetType(), "launcher")?.GetValue(b)) == officer)) { shots.Add(b.thingIDNumber); kinds.Add(b.def.defName); }
                    if (!shown && shots.Count >= at)
                    {
                        shown = true;
                        Find.CameraDriver.SetRootPosAndSize(officer.DrawPos + new Vector3(0f, 0f, -6f), 11f);
                        foreach (int w in Shot(shot, 0.1)) { yield return w; }
                    }
                }
            }
            string Seen() => shots.Count + " " + string.Join(", ", kinds);

            if (name == "AvengerRocketPod")
            {
                CompApparelReloadable pod = module.GetComp<CompApparelReloadable>();
                ThingDef round = ThingDef.Named("ROCA_M72Rocket");
                Check(pod.MaxCharges == 7 && pod.AmmoDef == round, "It holds 7 rockets, loaded with " + round.defName, pod.LabelRemaining + " " + pod.AmmoDef.defName);
                if (ce)
                {
                    ThingDef law = ThingDef.Named("CE_DisposableRocketLauncher");
                    Check(round.stackLimit == law.stackLimit && round.Verbs[0].verbClass == law.Verbs[0].verbClass && round.Verbs[0].defaultProjectile == law.Verbs[0].defaultProjectile && round.BaseMarketValue == law.BaseMarketValue
                        && DefDatabase<RecipeDef>.AllDefs.Count(d => d.products.Any(p => p.thingDef == round)) == 2, "The 66mm rocket is Combat Extended's M72 LAW", round.stackLimit + " " + round.Verbs[0].defaultProjectile.defName + ", value " + round.BaseMarketValue);
                }
                foreach (int load in new[] { 7, 3 })
                {
                    AccessTools.Field(typeof(CompApparelVerbOwner_Charged), "remainingCharges").SetValue(pod, 0);
                    foreach (int w in ReloadByPilot(map, officer, pod, load, spot)) { yield return w; }
                    Check(pod.RemainingCharges == load, "Reloading puts in " + load, pod.LabelRemaining);
                    Back();
                    Command_VerbTarget button = module.GetWornGizmos().OfType<Command_VerbTarget>().First();
                    if (!button.Disabled) { button.verb.OrderForceTarget(aim); }
                    bool began = officer.CurJob?.verbToUse == button.verb;
                    string state = "stance " + officer.stances.curStance + ", job " + officer.CurJobDef + ", drafted " + officer.Drafted + ", downed " + officer.Downed + ", can hit " + button.verb.CanHitTarget(aim);
                    foreach (int w in Watch(700, load == 7 ? "75_AvengerRockets" : null, 4)) { yield return w; }
                    Check(began && shots.Count == load && pod.RemainingCharges == 0, "One order fires all " + load, Seen() + ", left " + pod.LabelRemaining + ", began " + began + ", disabled " + button.Disabled + " " + button.disabledReason + ", " + state);
                }
            }
            else
            {
                Back();
                (Command _, List<FloatMenuOption> options) = CannonMenu(module);
                options.Last().action();
                Check(officer.equipment.Primary?.def.defName == "ROCA_Gun_T82AC", "The pilot takes the gun in hand", officer.equipment.Primary?.def.defName);
                ThingComp magazine = officer.equipment.Primary.AllComps.FirstOrDefault(c => c.GetType().Name == "CompAmmoUser");
                CompApparelReloadable uranium = module.GetComp<CompApparelReloadable>();
                object Mag(string p) => AccessTools.Property(magazine.GetType(), p).GetValue(magazine);
                void SetMag(string p, object v) => AccessTools.Property(magazine.GetType(), p).SetValue(magazine, v);
                if (ce)
                {
                    Check(uranium == null && magazine != null && (int)Mag("MagSize") == 80 && ((Def)Mag("CurAmmoSet")).defName == "AmmoSet_20x102mmNATO", "It has a Combat Extended magazine", magazine == null ? "none" : Mag("MagSize") + " " + Mag("CurAmmoSet"));
                    Check(!module.def.description.Contains("uranium") && !module.def.description.Contains("鈾"), "Its description does not mention uranium", module.def.description);
                    SetMag("CurMagCount", 0);
                    Back();
                    officer.equipment.PrimaryEq.PrimaryVerb.TryStartCastOn(aim);
                    foreach (int w in Watch(300, null, 0)) { yield return w; }
                    Check(shots.Count == 0 && officer.equipment.Primary?.def.defName == "ROCA_Gun_T82AC", "Empty, it does not fire and stays in hand", Seen() + ", " + officer.equipment.Primary);
                    foreach (string type in new[] { "HE", "AP" })
                    {
                        ThingDef round = ThingDef.Named("Ammo_20x102mmNATO_" + type);
                        Thing rounds = ThingMaker.MakeThing(round);
                        rounds.stackCount = 100;
                        officer.inventory.innerContainer.TryAdd(rounds);
                        AccessTools.Method(officer.AllComps.First(c => c.GetType().Name == "CompInventory").GetType(), "UpdateInventory").Invoke(officer.AllComps.First(c => c.GetType().Name == "CompInventory"), null);
                        Back();
                        SetMag("SelectedAmmo", round);
                        AccessTools.Method(magazine.GetType(), "TryStartReload").Invoke(magazine, null);
                        int ticks = 0;
                        for (; ticks < 3000 && !((int)Mag("CurMagCount") == 80 && Mag("CurrentAmmo") == round); ticks++) { Find.TickManager.DoSingleTick(); if (ticks % 200 == 0) { yield return 1; } }
                        Check((int)Mag("CurMagCount") == 80 && Mag("CurrentAmmo") == round && officer.inventory.innerContainer.TotalStackCountOfDef(round) == 20 && ((Def)Mag("CurAmmoProjectile")).defName == "Bullet_20x102mmNATO_" + type,
                            "The pilot loads 80 " + round.label + " from the inventory", Mag("CurMagCount") + " " + Mag("CurrentAmmo") + " in " + ticks + " ticks, left " + officer.inventory.innerContainer.TotalStackCountOfDef(round) + ", fires " + Mag("CurAmmoProjectile"));
                    }
                    Select(officer);
                    foreach (int w in Shot("77_AvengerAutocannon_Rounds", 0.5)) { yield return w; }
                }
                else
                {
                    Check(magazine == null, "It has no magazine of its own");
                }
                if (!ce) { Check(uranium?.AmmoDef == ThingDefOf.Uranium && uranium.MaxCharges == 20 && uranium.Props.ammoCountPerCharge == 2, "It is fed with uranium", uranium?.LabelRemaining);
                    AccessTools.Field(typeof(CompApparelVerbOwner_Charged), "remainingCharges").SetValue(uranium, 0);
                    Back();
                    officer.equipment.PrimaryEq.PrimaryVerb.TryStartCastOn(aim);
                    foreach (int w in Watch(300, null, 0)) { yield return w; }
                    Check(shots.Count == 0 && !officer.equipment.PrimaryEq.PrimaryVerb.Available(), "Empty, it does not fire", Seen());
                    foreach (int w in ReloadByPilot(map, officer, uranium, 20, spot)) { yield return w; }
                    Select(officer);
                    foreach (int w in Shot("77_AvengerAutocannon_Rounds", 0.5)) { yield return w; }
                }
                TickFor(5);
                foreach (Rot4 rot in new[] { Rot4.South, Rot4.East, Rot4.West })
                {
                    officer.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait_Combat), JobCondition.InterruptForced); // a weapon is only drawn while the pilot has a job
                    officer.Rotation = rot;
                    Find.CameraDriver.SetRootPosAndSize(officer.DrawPos, 6f);
                    foreach (int w in Shot("77_AvengerAutocannon_InHand_" + rot.ToStringWord(), 0.5)) { yield return w; }
                }
                Back();
                // a wall, not the ground: Combat Extended lets grass and bystanders hide a bare cell
                Verb gunVerb = officer.equipment.PrimaryEq.PrimaryVerb;
                string Reason(LocalTargetInfo at)
                {
                    MethodInfo ask = AccessTools.Method(gunVerb.GetType(), "CanHitTarget", new[] { typeof(LocalTargetInfo), typeof(string).MakeByRefType() });
                    object[] args = { at, null };
                    return ask == null ? gunVerb.CanHitTarget(at).ToString() : ask.Invoke(gunVerb, args) + " " + args[1];
                }
                string ground = Reason(aim);
                aim.GetFirstBuilding(map)?.Destroy();
                Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Plasteel), aim, map);
                string atWall = Reason(wall);
                bool began = gunVerb.TryStartCastOn(wall);
                foreach (int w in Watch(420, "77_AvengerAutocannon_Firing", 3)) { yield return w; }
                Check(began && shots.Count >= 5, "It fires a burst", Seen() + ", ground: " + ground + ", wall: " + atWall + ", state " + gunVerb.state + ", began " + began + (magazine == null ? "" : ", magazine " + AccessTools.Property(magazine.GetType(), "CurMagCount").GetValue(magazine) + " " + AccessTools.Property(magazine.GetType(), "CurrentAmmo").GetValue(magazine)) + ", " + officer.stances.curStance + ", job " + officer.CurJobDef);
                if (ce) { Check(shots.Count == 10 && kinds.SetEquals(new[] { "Bullet_20x102mmNATO_AP" }) && (int)Mag("CurMagCount") == 70, "A burst of ten uses ten rounds", Seen() + ", " + Mag("CurMagCount")); }
                else { Check(shots.Count == 8 && uranium.RemainingCharges == 19, "A whole burst uses one charge", Seen() + ", " + uranium.LabelRemaining); }
                Back();
                CannonMenu(module).options.First().action();
                Check(officer.equipment.Primary == null, "And puts it back on the frame", officer.equipment.Primary?.def.defName);
                if (ce)
                {
                    CannonMenu(module).options.Last().action();
                    Check(officer.equipment.Primary == magazine.parent && (int)Mag("CurMagCount") == 70, "Taken out again, it still has its rounds", officer.equipment.Primary + " " + Mag("CurMagCount"));
                    CannonMenu(module).options.First().action();
                    foreach (Thing t in officer.inventory.innerContainer.Where(t => t.def.defName.StartsWith("Ammo_20x102mm")).ToList()) { t.Destroy(); }
                }
            }
        }

        // ---------------------------------------------------------------- support units and the brigade

        /// <summary>The three support units at each size, the calls they give their commanders, saving, old saves, and the brigade's name.</summary>
        private static IEnumerable<int> FormationSection(Map map, Pawn officer, WorldComponent_DMC dmc)
        {
            Section("Support units and the brigade");
            void Coop(int n) => dmc.level = ROCA_CooperationLevelDef.Ordered.First(l => l.level == n);
            ROCA_EchelonDef platoon = EchelonOf("Platoon"), company = EchelonOf("Company"), battalion = EchelonOf("Battalion"), brigade = EchelonOf("Brigade");
            ROCA_CooperationLevelDef oldLevel = dmc.level;
            string oldName = Faction.OfPlayer.HasName ? Faction.OfPlayer.Name : null;
            Dictionary<Pawn, (ROCA_RankDef, ROCA_BranchDef)> ranks = ROCARankUtil.AllSoldiers().ToDictionary(p => p, p => (ROCARankUtil.GetRank(p), ROCARankUtil.GetBranch(p)));
            List<Pawn> men = ranks.Keys.ToList();
            foreach (Pawn p in men) { ROCARankUtil.SetRank(p, ROCARankUtil.LowestRank, null); }
            Pawn a = officer, b = SpawnFutureOfficer(map, officer.Position), c = SpawnFutureOfficer(map, officer.Position);
            string Reason(ROCA_EchelonDef e, int i, string u) => dmc.CanForm(e, i, UnitOf(u)).Reason;

            foreach (ROCA_UnitTypeDef u in ROCA_UnitTypeDef.Ordered)
            {
                Info(u.LabelCap + ": " + (u.formations.Count == 0 ? "no support units" : string.Join("; ", u.formations.Select(f => f.label + " = " + string.Join(", ", f.supports.Select(x => x.label))))));
            }
            Check(new[] { platoon, company, battalion }.All(e => ROCA_UnitTypeDef.Ordered.Count(u => u.FormationFor(e) != null) >= 3) && ROCA_UnitTypeDef.Ordered.Any(u => u.formations.Count == 0),
                "Some types give support, some do not; every size has at least three to choose from");

            // slots open one echelon above the unit's own size
            Coop(3);
            ResetFormation(dmc, platoon);
            Check(!dmc.SupportUnitsOpen(platoon) && !dmc.Form(platoon, 2, UnitOf("Infantry")), "A platoon has no support units");
            ResetFormation(dmc, company);
            Check(dmc.SupportUnitsOpen(platoon) && !dmc.SupportUnitsOpen(company), "A company has three more platoons");
            Check(!dmc.CanForm(platoon, 2, UnitOf("Mortar")).Accepted, "Refused without a company commander", Reason(platoon, 2, "Mortar"));
            Command(dmc, a, company, "FirstLieutenant", "Infantry");
            Check(dmc.Form(platoon, 2, UnitOf("Mortar")) && WorldComponent_DMC.PendingReorganization == null, "Filling an empty slot is immediate, whatever the commander's branch", dmc.SupportUnit(platoon, 2)?.Label);
            Check(dmc.Form(platoon, 3, UnitOf("Infantry")) && !dmc.CanForm(platoon, 4, UnitOf("AntiArmor")).Accepted, "An anti-armour platoon needs a battalion", Reason(platoon, 4, "AntiArmor"));
            Check(!dmc.Form(platoon, 4, UnitOf("AirDefense")), "Air defence gives no off-map support");
            Check(!dmc.IssueSlots(6, false).Concat(dmc.IssueSlots(6, true)).Any(x => UnitOf("Mortar").supplySlots.Contains(x.slot)), "A support unit adds no equipment");
            foreach (int w in UnitShot(officer, dmc, "54_DMC_Unit_Support", platoon, 2, null)) { yield return w; }

            // support calls
            ROCA_SupportDef mortar = DefDatabase<ROCA_SupportDef>.GetNamed("ROCA_Support_Mortar81"), smoke = DefDatabase<ROCA_SupportDef>.GetNamed("ROCA_Support_MortarSmoke");
            DMCSupportUnit second = dmc.SupportUnit(platoon, 2);
            Check(dmc.UnitSupports(a).Select(x => x.support.defName).SequenceEqual(new[] { "ROCA_Support_Mortar81", "ROCA_Support_MortarSmoke", "ROCA_Support_ReinforceTeam" }), "The company commander can call all of it", string.Join(", ", dmc.UnitSupports(a).Select(x => x.support.label)));
            Command(dmc, b, platoon, "Sergeant", null);
            Check(!dmc.UnitSupports(b).Any() && !dmc.UnitSupports(c).Any(), "The platoon leader and others cannot");
            Check(dmc.CanCallUnitSupport(a, second, mortar).Accepted && !dmc.CanCallUnitSupport(b, second, mortar).Accepted, "Checked when calling as well", dmc.CanCallUnitSupport(b, second, mortar).Reason);
            Check(ROCARankUtil.SupportCalls(a).Count(x => x.unit != null) == 3, "They are in the officer's support menu");
            int now = Find.TickManager.TicksGame;
            second.Notify_SupportUsed(mortar);
            float days = second.CooldownTicksLeft(mortar) / (float)GenDate.TicksPerDay;
            Check(Mathf.Abs(days - mortar.cooldownDays * 2f * WorldComponent_DMC.SupportCooldownFactor) < 0.01f && second.CooldownTicksLeft(smoke) == 0 && ROCARankUtil.RankHediff(a).CooldownTicksLeft(mortar) == 0,
                "A call uses the unit's own cooldown, twice the usual one", days.ToString("0.#") + " days");
            Check(!dmc.CanCallUnitSupport(a, second, mortar).Accepted, "Refused until it is over", dmc.CanCallUnitSupport(a, second, mortar).Reason);

            // changing a formed unit takes paperwork, during which it gives no support
            Check(dmc.Form(platoon, 2, UnitOf("Weapons")) && dmc.SupportUnit(platoon, 2).type == UnitOf("Mortar") && !dmc.CanCallUnitSupport(a, second, smoke).Accepted, "Reorganising a formed platoon: paperwork, and no support meanwhile", dmc.CanCallUnitSupport(a, second, smoke).Reason);
            Check(dmc.CanForm(platoon, 4, UnitOf("Infantry")).Accepted && !dmc.CanForm(platoon, 3, UnitOf("Weapons")).Accepted, "Empty slots can still be filled meanwhile", Reason(platoon, 3, "Weapons"));
            WorldComponent_DMC.PendingReorganization.Finish();
            Check(dmc.SupportUnit(platoon, 2).type == UnitOf("Weapons") && dmc.UnitType == UnitOf("Infantry"), "Finished, only that platoon has changed", dmc.SupportUnit(platoon, 2).Label);

            // a full brigade: 1 + 3 at every size
            Coop(5);
            AccessTools.Field(typeof(WorldComponent_DMC), "echelon").SetValue(dmc, brigade);
            Command(dmc, a, brigade, "Colonel", "Infantry");
            Command(dmc, b, battalion, "Captain", "Infantry");
            Command(dmc, c, company, "FirstLieutenant", "Infantry");
            string[] fill = { "Infantry", "Weapons", "Mortar" };
            foreach (ROCA_EchelonDef e in new[] { platoon, company, battalion })
            {
                for (int i = 2; i <= 4; i++) { if (dmc.SupportUnit(e, i) == null) { dmc.Form(e, i, UnitOf(fill[i - 2])); } }
            }
            Check(dmc.SupportUnits.Count == 9 && !dmc.CanForm(battalion, 5, UnitOf("Infantry")).Accepted, "A brigade has three support units at each of three sizes, no more", dmc.SupportUnits.Count + "");
            Check(dmc.SupportUnitsOpen(battalion) && !dmc.SupportUnitsOpen(brigade), "There is only one brigade");
            Check(dmc.UnitSupports(a).Select(x => x.unit).Distinct().Count() == 9 && dmc.UnitSupports(b).Select(x => x.unit).Distinct().Count() == 6 && dmc.UnitSupports(c).Select(x => x.unit).Distinct().Count() == 3,
                "Each commander calls on everything below their post", dmc.UnitSupports(a).Count() + " / " + dmc.UnitSupports(b).Count() + " / " + dmc.UnitSupports(c).Count() + " calls");

            // the name follows the main unit's type
            string template = WorldComponent_DMC.NewBrigadeTemplate();
            HashSet<string> tags = new HashSet<string>(ROCA_UnitTypeDef.Ordered.Where(u => !u.supportOnly).Select(u => u.brigadeTag));
            Check(tags.Count == ROCA_UnitTypeDef.Ordered.Count(u => !u.supportOnly), "Every type has its own name in a brigade", string.Join(", ", tags));
            dmc.NameBrigade(dmc.BrigadeName(template, dmc.UnitType), template);
            string asInfantry = Faction.OfPlayer.Name;
            Check(asInfantry.Contains(UnitOf("Infantry").brigadeTag) && !asInfantry.Contains("@"), "The brigade is named after its type", asInfantry);
            foreach (int w in UnitShot(officer, dmc, "41_DMC_Unit_Brigade", battalion, 4, null)) { yield return w; }
            Command(dmc, c, company, "FirstLieutenant", "Mortar");
            dmc.Form(company, 1, UnitOf("Mortar"));
            WorldComponent_DMC.PendingReorganization?.Finish();
            Check(dmc.UnitType == UnitOf("Mortar") && Faction.OfPlayer.Name == asInfantry.Replace(UnitOf("Infantry").brigadeTag, UnitOf("Mortar").brigadeTag), "Reorganised, the type in its name changes and the number stays", Faction.OfPlayer.Name);
            dmc.NameBrigade("Own Words", null);
            dmc.SetType(company, 1, UnitOf("Infantry"));
            Check(Faction.OfPlayer.Name == "Own Words", "A name the player typed is left alone");
            string plain = NameGenerator.GenerateName(Faction.OfPlayer.def.factionNameMaker);
            Info("Name before brigade: " + NameGenerator.GenerateName(DefDatabase<RulePackDef>.GetNamed("ROCA_PlayerFaction")) + "; from this scenario's faction: " + plain);
            Find.WindowStack.Add(new Dialog_NameBrigade(dmc));
            foreach (int w in Shot("55_DMC_NameBrigade")) { yield return w; }
            CloseAll<Dialog_NameBrigade>();

            // saving; a save from a mod that is gone; saves from before this feature
            string path = Path.Combine(GenFilePaths.SaveDataFolderPath, "formation_roundtrip.xml");
            List<DMCPost> posts = (List<DMCPost>)AccessTools.Field(typeof(WorldComponent_DMC), "posts").GetValue(dmc);
            List<DMCPost> kept = posts.ToList();
            dmc.SupportUnit(battalion, 4).Notify_SupportUsed(DefDatabase<ROCA_SupportDef>.GetNamed("ROCA_Support_Artillery155"));
            posts.Clear(); // a cross-reference to a pawn cannot resolve outside a full load
            Scribe.saver.InitSaving(path, "test");
            dmc.ExposeData();
            Scribe.saver.FinalizeSaving();
            posts.AddRange(kept);
            WorldComponent_DMC Load()
            {
                WorldComponent_DMC copy = new WorldComponent_DMC(Find.World);
                Scribe.loader.InitLoading(path);
                copy.ExposeData();
                Scribe.loader.FinalizeLoading();
                return copy;
            }
            int errorsBefore = errors.Count;
            string Units(WorldComponent_DMC d) => string.Join(", ", d.SupportUnits.Select(u => u.Label + " " + u.Formation.supports.Sum(u.CooldownTicksLeft)));
            WorldComponent_DMC loaded = Load();
            Check(loaded.Echelon == brigade && loaded.UnitType == dmc.UnitType && loaded.MainFormed && Units(loaded) == Units(dmc) && errors.Count == errorsBefore, "Units and their cooldowns survive saving", Units(loaded));
            string xml = File.ReadAllText(path);
            File.WriteAllText(path, xml.Replace("ROCA_Unit_Mortar", "ROCA_Unit_NotInstalled"));
            Check(Load().SupportUnits.All(u => u.type != UnitOf("Mortar")) && Load().SupportUnits.Count == 9 - dmc.SupportUnits.Count(u => u.type == UnitOf("Mortar")) && errors.Count == errorsBefore, "Units of a missing mod are dropped quietly");
            System.Xml.Linq.XDocument oldSave = System.Xml.Linq.XDocument.Parse(xml);
            foreach (string tag in new[] { "posts", "supportUnits", "mainFormed", "brigadeNameTemplate" }) { oldSave.Descendants(tag).ToList().ForEach(e => e.Remove()); }
            oldSave.Descendants("unitType").First().AddAfterSelf(new System.Xml.Linq.XElement("attachments", new System.Xml.Linq.XElement("li", "ROCA_Unit_Mortar"), new System.Xml.Linq.XElement("li", "ROCA_Unit_AirDefense"), new System.Xml.Linq.XElement("li", "ROCA_Unit_Weapons")));
            oldSave.Save(path);
            loaded = Load();
            Check(loaded.MainFormed && loaded.UnitType == dmc.UnitType && loaded.SupportUnits.Select(u => u.type).SequenceEqual(new[] { UnitOf("Mortar"), UnitOf("Weapons") }) && loaded.SupportUnits.All(u => u.size == platoon) && errors.Count == errorsBefore,
                "Attached platoons of an older save become support platoons", Units(loaded));
            foreach (string tag in new[] { "attachments", "unitType", "echelon" }) { oldSave.Descendants(tag).ToList().ForEach(e => e.Remove()); }
            oldSave.Save(path);
            loaded = Load();
            Check(loaded.Echelon == platoon && loaded.UnitType == UnitOf("Infantry") && !loaded.MainFormed && errors.Count == errorsBefore, "A save from before unit types starts as an unformed infantry platoon");
            File.Delete(path);

            // the whole game through a real save: commanders and a reorganisation under way
            Check(dmc.Form(platoon, 2, UnitOf("Mortar")), "A reorganisation is started for the save", dmc.CanForm(platoon, 2, UnitOf("Mortar")).Reason);
            string game = "ROCA_Formation";
            string gamePath = GenFilePaths.FilePathForSavedGame(game);
            GameDataSaveLoader.SaveGame(game);
            System.Xml.Linq.XDocument whole = System.Xml.Linq.XDocument.Load(gamePath);
            System.Xml.Linq.XElement saved = whole.Descendants("posts").First();
            Check(saved.Elements("li").Count() == 3 && saved.Descendants("commander").All(e => e.Value.StartsWith("Thing_")) && errors.Count == errorsBefore, "Commanders are written to a game save", string.Join(", ", saved.Descendants("commander").Select(e => e.Value)));
            System.Xml.Linq.XElement part = whole.Descendants("li").LastOrDefault(e => (string)e.Attribute("Class") == "ROCALogistic.QuestPart_ROCAReorganization");
            Check(part != null && part.Element("docs").Elements("li").Count() == platoon.reorganizeDocuments && part.Element("type").Value == "ROCA_Unit_Mortar", "So is the reorganisation under way", part?.ToString().Replace("\r", "").Replace("\n", "") ?? "no such quest part");
            File.Delete(gamePath);

            ResetFormation(dmc, platoon);
            AccessTools.Field(typeof(WorldComponent_DMC), "brigadeNameTemplate").SetValue(dmc, null);
            Faction.OfPlayer.Name = oldName;
            dmc.level = oldLevel;
            b.Destroy();
            c.Destroy();
            foreach (KeyValuePair<Pawn, (ROCA_RankDef, ROCA_BranchDef)> p in ranks) { ROCARankUtil.SetRank(p.Key, p.Value.Item1, p.Value.Item2); }
        }

        // ---------------------------------------------------------------- M3 wounded soldiers

        /// <summary>The wounded join as unarmed, ranked lodgers outside the colony's establishment, and are flown out as DMC soldiers when the stay is over; whoever is down has to be carried aboard.</summary>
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
                    Pawn down = pawns.Last();
                    HealthUtility.DamageLegsUntilIncapableOfMoving(down, allowBleedingWounds: false);
                    part.stayTicks = 0;
                    int start = Find.TickManager.TicksGame;
                    while (!quest.Historical && Find.TickManager.TicksGame - start < 600) { Find.TickManager.DoSingleTick(); }
                    Check(quest.State == QuestState.EndedSuccess, run + "the order succeeds", quest.State.ToString());
                    Check(pawns.All(p => p.Spawned && p.Faction == dmc.Faction && !p.IsColonist && !p.IsQuestLodger()), run + "everyone is back with the DMC and still on the map");
                    LordJob_ROCABoardTransport boarding = pawns.First(p => p != down).GetLord()?.LordJob as LordJob_ROCABoardTransport;
                    Check(boarding != null && pawns.Where(p => p != down).All(p => p.GetLord()?.LordJob == boarding), run + "those on their feet wait for the transport");
                    Check(gun.Spawned, run + "the colony's weapon stays behind");
                    ChoiceLetter pickup = Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().LastOrDefault(l => l.Label.ToString() == "ROCA_DMC_M3_PickupLabel".Translate().ToString());
                    Check(pickup != null && pickup.Text.ToString().Contains(down.LabelShort) && !pickup.Text.ToString().Contains("{") && !pickup.Text.ToString().Contains("ROCA_"), run + "a letter says who has to be carried", pickup?.Text.ToString().Replace("\n", " / "));
                    if (boarding == null) { yield break; }
                    Thing transport = boarding.Transport;
                    bool Gone(Pawn p) => p.MapHeld == null && !p.Dead && p.Faction == dmc.Faction;
                    ThingOwner aboard = transport.TryGetComp<CompTransporter>().innerContainer;
                    start = Find.TickManager.TicksGame;
                    while (pawns.Any(p => p != down && !aboard.Contains(p)) && Find.TickManager.TicksGame - start < 6000)
                    {
                        Find.TickManager.DoSingleTick();
                        if (Find.TickManager.TicksGame % 50 == 0) { yield return 1; }
                    }
                    Check(transport.Spawned && pawns.Where(p => p != down).All(aboard.Contains), run + "they board the transport, which waits for the one who is down", (Find.TickManager.TicksGame - start) + " ticks, " + aboard.Count + " aboard");
                    Check(down.Spawned && down.Downed, run + "whoever is down cannot board alone");
                    Find.Selector.ClearSelection();
                    Find.CameraDriver.SetRootPosAndSize(transport.DrawPos, 14f);
                    foreach (int w in Shot("19_Casualties_Transport")) { yield return w; }
                    Pawn carrier = map.mapPawns.FreeColonistsSpawned.First(p => !p.Downed && !p.IsQuestLodger() && p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation) && p.CanReach(down, PathEndMode.Touch, Danger.Deadly));
                    bool drafted = carrier.Drafted;
                    carrier.drafter.Drafted = true;
                    FloatMenuOption load = FloatMenuOptionProvider_LoadTransportPassenger.Option(down, transport, carrier);
                    Check(load != null && !load.Disabled, run + "a colonist can carry them aboard", load?.Label);
                    load?.action?.Invoke();
                    start = Find.TickManager.TicksGame;
                    while (!(pawns.All(Gone) && transport.Destroyed) && Find.TickManager.TicksGame - start < 8000)
                    {
                        Find.TickManager.DoSingleTick();
                        if (Find.TickManager.TicksGame % 50 == 0) { yield return 1; }
                    }
                    Check(pawns.All(Gone) && transport.Destroyed, run + "then it takes everyone away", (Find.TickManager.TicksGame - start) + " ticks, " + pawns.Count(Gone) + "/" + pawns.Count + " gone");
                    carrier.drafter.Drafted = drafted;
                    foreach (int w in LateForTransport(map, dmc, part)) { yield return w; }
                }
                else
                {
                    // An order from before the wounded joined: armed, unranked guests of the DMC.
                    // Set up right before the quest part's next check: healthy guests with nothing to hold them walk off the map.
                    while (Find.TickManager.TicksGame % 250 != 249) { Find.TickManager.DoSingleTick(); }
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
                    string left = "";
                    while (Find.TickManager.TicksGame - upgrade < 260)
                    {
                        Find.TickManager.DoSingleTick();
                        foreach (Pawn p in pawns.Where(p => !p.Spawned && !left.Contains(p.LabelShort)))
                        {
                            left += p.LabelShort + " off the map after " + (Find.TickManager.TicksGame - upgrade) + " ticks, dead " + p.Dead + "; ";
                        }
                    }
                    Check(quest.State == QuestState.Ongoing && pawns.All(p => p.IsFreeColonist && p.IsQuestLodger()
                            && p.equipment.Primary == null && ROCARankUtil.IsSoldier(p)),
                        "Old save: armed guests become unarmed, ranked lodgers", quest.State + "; " + left);
                    if (quest.Historical)
                    {
                        continue;
                    }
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

        /// <summary>A transport that has waited long enough leaves with whoever is aboard; the one left behind walks off once recovered.</summary>
        private static IEnumerable<int> LateForTransport(Map map, WorldComponent_DMC dmc, QuestPart_DMCLodgers part)
        {
            const string run = "Too late: ";
            List<Pawn> pawns = Enumerable.Range(0, 2).Select(_ => (Pawn)GenSpawn.Spawn(PawnGenerator.GeneratePawn(PawnKindDef.Named("ROCA_Gar_Reservist"), dmc.Faction, map.Tile),
                CellFinder.RandomClosewalkCellNear(map.mapPawns.FreeColonistsSpawned.First().Position, map, 6), map)).ToList();
            HealthUtility.DamageLegsUntilIncapableOfMoving(pawns[1], allowBleedingWounds: false);
            AccessTools.Method(typeof(QuestPart_DMCLodgers), "FlyOff").Invoke(part, new object[] { pawns, 3000 });
            Thing transport = (pawns[0].GetLord()?.LordJob as LordJob_ROCABoardTransport)?.Transport;
            Check(transport != null, run + "a transport is on its way");
            if (transport == null) { yield break; }
            int start = Find.TickManager.TicksGame;
            while (!(pawns[0].MapHeld == null && transport.Destroyed) && Find.TickManager.TicksGame - start < 6000)
            {
                Find.TickManager.DoSingleTick();
                if (Find.TickManager.TicksGame % 50 == 0) { yield return 1; }
            }
            Check(pawns[0].MapHeld == null && !pawns[0].Dead && transport.Destroyed, run + "it leaves with whoever is aboard", (Find.TickManager.TicksGame - start) + " ticks");
            Check(pawns[1].Spawned && pawns[1].Downed, run + "whoever is down is left behind");
            HealthUtility.HealNonPermanentInjuriesAndRestoreLegs(pawns[1]);
            start = Find.TickManager.TicksGame;
            while (pawns[1].Spawned && Find.TickManager.TicksGame - start < 15000)
            {
                Find.TickManager.DoSingleTick();
                if (Find.TickManager.TicksGame % 50 == 0) { yield return 1; }
            }
            Check(!pawns[1].Spawned && !pawns[1].Dead, run + "and walks off once recovered", (Find.TickManager.TicksGame - start) + " ticks");
        }

        /// <summary>The wounded ask to stay like vanilla's refugees: once each, only in a good mood; refused = lodger as before, accepted = a colony soldier who counts as a survivor.</summary>
        private static IEnumerable<int> CasualtyJoinSection(Map map, WorldComponent_DMC dmc)
        {
            Section("M3 casualties asking to stay");
            QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamed("ROCA_DMC_M3_Casualties");
            SimpleCurve curve = ROCA_DMCSettingsDef.Settings.casualtyJoinMtbDaysByMood;
            Check(curve.PointsCount == 2 && Mathf.Approximately(curve.Evaluate(0.5f), 60f) && Mathf.Approximately(curve.Evaluate(1f), 15f), "Mean days by mood load from XML");
            int errorsBefore = errors.Count;
            Quest quest = WorldComponent_DMCMissions.Get.IssueEvent(def, 5f);
            ChooseReward(quest, 0);
            quest.Accept(null);
            QuestPart_DMCCasualties part = quest.PartsListForReading.OfType<QuestPart_DMCCasualties>().Single();
            List<Pawn> pawns = part.affectedPawns.ToList();
            int landing = Find.TickManager.TicksGame;
            while (pawns.Any(p => !p.Spawned) && Find.TickManager.TicksGame - landing < 1500)
            {
                Find.TickManager.DoSingleTick();
                if (Find.TickManager.TicksGame % 50 == 0) { yield return 1; }
            }
            pawns.ForEach(p => HealthUtility.HealNonPermanentInjuriesAndRestoreLegs(p));
            List<ChoiceLetter_AcceptVisitors> Letters() => Find.LetterStack.LettersListForReading.OfType<ChoiceLetter_AcceptVisitors>().Where(l => l.quest == quest).ToList();
            void RunChecks(float mood, int ticks)
            {
                int start = Find.TickManager.TicksGame;
                while (Find.TickManager.TicksGame - start < ticks)
                {
                    pawns.ForEach(p => p.needs.mood.CurLevelPercentage = mood);
                    Find.TickManager.DoSingleTick();
                }
            }

            // Asking all but at once, so only the mood decides.
            SimpleCurve sure = new SimpleCurve { new CurvePoint(0.5f, 0.0001f), new CurvePoint(1f, 0.0001f) };
            ROCA_DMCSettingsDef.Settings.casualtyJoinMtbDaysByMood = sure;
            RunChecks(0.3f, 510);
            Check(Letters().Count == 0, "In a bad mood nobody asks", Letters().Count.ToString());
            RunChecks(0.9f, 510);
            Check(Letters().Count == pawns.Count, "In a good mood each of them asks once", Letters().Count + "/" + pawns.Count);
            string text = Letters()[0].Label + " | " + Letters()[0].title + " | " + Letters()[0].Text;
            Check(!text.Contains("ROCA_DMC") && !text.Contains("{") && !text.Contains("PAWN_"), "The request's text is resolved", text.Replace("\n", " / "));

            Pawn refused = pawns[0];
            Letters().Single(l => l.pawns.Contains(refused)).Choices.ElementAt(1).action();
            RunChecks(0.9f, 510);
            Check(refused.IsQuestLodger() && !Letters().Any(l => l.pawns.Contains(refused)), "Refused: stays a lodger and does not ask again");

            int soldiers = ROCARankUtil.ColonySoldierCount();
            Pawn accepted = pawns[1];
            accepted.ageTracker.AgeBiologicalTicks = 35L * GenDate.TicksPerYear;
            ROCA_RankDef rank = ROCARankUtil.GetRank(accepted);
            Letters().Single(l => l.pawns.Contains(accepted)).Choices.First().action();
            Check(accepted.IsFreeColonist && !accepted.IsQuestLodger() && accepted.GetExtraHomeFaction() == null && !accepted.apparel.AnyApparelLocked, "Accepted: a full colonist with an unlocked uniform");
            DMCServiceAge.Check();
            Check(ROCARankUtil.GetRank(accepted) == rank && ROCARankUtil.ColonySoldierCount() == soldiers + 1, "Accepted: keeps the rank past the age limit and counts as the colony's soldier");

            // The required number is only reached with the one taken on.
            part.required = pawns.Count;
            RunChecks(0.9f, 260);
            Check(quest.State == QuestState.Ongoing, "Whoever was taken on counts as a survivor", quest.State.ToString());
            part.stayTicks = 0;
            RunChecks(0.9f, 260);
            Check(quest.State == QuestState.EndedSuccess && accepted.Spawned && accepted.IsFreeColonist && refused.Faction == dmc.Faction && !refused.IsColonist, "The recruit stays, the rest return to the DMC", quest.State.ToString());
            Check(Letters().Count == 0, "Unanswered requests lapse when the stay is over");
            accepted.Destroy();

            // Everyone taken on: nothing left to wait for.
            quest = WorldComponent_DMCMissions.Get.IssueEvent(def, 5f);
            ChooseReward(quest, 0);
            quest.Accept(null);
            part = quest.PartsListForReading.OfType<QuestPart_DMCCasualties>().Single();
            pawns = part.affectedPawns.ToList();
            landing = Find.TickManager.TicksGame;
            while (pawns.Any(p => !p.Spawned) && Find.TickManager.TicksGame - landing < 1500)
            {
                Find.TickManager.DoSingleTick();
                if (Find.TickManager.TicksGame % 50 == 0) { yield return 1; }
            }
            pawns.ForEach(p => HealthUtility.HealNonPermanentInjuriesAndRestoreLegs(p));
            pawns.ForEach(part.AskToJoin);
            foreach (ChoiceLetter_AcceptVisitors l in Letters()) { l.Choices.First().action(); }
            Check(quest.State == QuestState.EndedSuccess && pawns.All(p => p.Spawned && p.IsFreeColonist && !p.IsQuestLodger()), "Everyone taken on: the order succeeds at once", quest.State.ToString());
            pawns.ForEach(p => p.Destroy());
            ROCA_DMCSettingsDef.Settings.casualtyJoinMtbDaysByMood = curve;
            Check(errors.Count == errorsBefore, "Asking to stay: no errors", string.Join(" | ", errors.Skip(errorsBefore)));
            yield return 5;
        }

        // ---------------------------------------------------------------- combat first aid

        /// <summary>The worst wound stops bleeding, stumps included, and the crush damage of an unskilled medic opens no new bleeding.</summary>
        private static IEnumerable<int> FirstAidSection(Map map)
        {
            Section("Combat first aid");
            int errorsBefore = errors.Count;
            Pawn NewPawn() => (Pawn)GenSpawn.Spawn(PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true, allowDowned: false)),
                CellFinder.RandomClosewalkCellNear(map.Center, map, 15), map);
            Pawn medic = NewPawn();
            medic.skills.GetSkill(SkillDefOf.Medicine).Level = 0;
            AbilityDef def = DefDatabase<AbilityDef>.GetNamed("ROCA_Ability_CombatFirstAid");
            medic.abilities.GainAbility(def);
            CompAbilityEffect_CombatFirstAid aid = medic.abilities.GetAbility(def).CompOfType<CompAbilityEffect_CombatFirstAid>();
            Check(aid.Props.crushDamage?.defName == "ROCA_FirstAidCrush", "The crush damage loads from XML", aid.Props.crushDamage?.defName);
            foreach (string wound in new[] { "gunshots", "lost arm" })
            {
                int runs = 0, stopped = 0, noNew = 0, hurt = 0, died = 0;
                for (int i = 0; i < 40; i++)
                {
                    Pawn patient = NewPawn();
                    patient.health.hediffSet.hediffs.Clear();
                    patient.health.hediffSet.DirtyCache();
                    patient.apparel.DestroyAll();
                    BodyPartRecord arm = patient.RaceProps.body.AllParts.First(p => p.def == BodyPartDefOf.Shoulder).GetDirectChildParts().First(p => p.def.defName == "Arm");
                    if (wound == "gunshots")
                    {
                        foreach (float severity in new[] { 9f, 4f })
                        {
                            Hediff shot = HediffMaker.MakeHediff(HediffDef.Named("Gunshot"), patient, severity > 5f ? arm : patient.RaceProps.body.corePart);
                            shot.Severity = severity;
                            patient.health.AddHediff(shot);
                        }
                    }
                    else
                    {
                        Hediff_MissingPart stump = (Hediff_MissingPart)HediffMaker.MakeHediff(HediffDefOf.MissingBodyPart, patient, arm);
                        stump.lastInjury = HediffDef.Named("Gunshot");
                        stump.IsFresh = true;
                        patient.health.AddHediff(stump, arm);
                    }
                    List<Hediff> bleeding = patient.health.hediffSet.hediffs.Where(h => h.Bleeding).ToList();
                    if (bleeding.Count == 0 || !aid.Valid(new LocalTargetInfo(patient))) { patient.Destroy(); continue; }
                    runs++;
                    Hediff worst = bleeding.MaxBy(h => h.BleedRate);
                    float before = patient.health.hediffSet.BleedRateTotal, worstRate = worst.BleedRate;
                    float health = patient.health.summaryHealth.SummaryHealthPercent;
                    aid.Apply(patient, patient);
                    if (patient.Dead) { died++; }
                    if (!worst.Bleeding) { stopped++; }
                    if (patient.health.hediffSet.hediffs.Where(h => h.Bleeding).All(bleeding.Contains) && patient.health.hediffSet.BleedRateTotal <= before * 0.999f) { noNew++; }
                    if (patient.health.hediffSet.hediffs.Any(h => h.def.defName == "Bruise" || h.def.defName == "Crack" || h is Hediff_MissingPart && !bleeding.Contains(h))) { hurt++; }
                    (patient.Corpse ?? (Thing)patient).Destroy();
                    if (i % 10 == 9) { yield return 1; }
                }
                Check(runs == 40, wound + ": the patients bleed", runs.ToString());
                Check(stopped == runs, wound + ": the worst wound stops bleeding", stopped + "/" + runs);
                Check(noNew == runs, wound + ": an unskilled medic opens no new bleeding", noNew + "/" + runs + ", died " + died);
                Check(hurt > runs / 2, wound + ": the crush damage remains", hurt + "/" + runs);
            }
            medic.Destroy();
            Check(errors.Count == errorsBefore, "Combat first aid: no errors", string.Join(" | ", errors.Skip(errorsBefore)));
            yield return 5;
        }

        // ---------------------------------------------------------------- M11 pilot rescue

        /// <summary>Directions and stars by threat points; then on a real site map: nobody there, no pursuers from afar, pursuers from every edge once close; aboard the transport or home alive = success, dead = failure.</summary>
        private static IEnumerable<int> PilotRescueSection(Map home, WorldComponent_DMC dmc)
        {
            Section("M11 pilot rescue");
            QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamed("ROCA_DMC_M11_PilotRescue");
            Faction plan = Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);
            Info("Smallest NORIMCO group: " + plan.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, null) + " points");
            HashSet<BackstoryDef> pilotStories = DefDatabase<BackstoryDef>.AllDefs.Where(b => b.spawnCategories.Contains("ROCA_Pilot")).ToHashSet();
            List<Pawn> Sample(string kind) => Enumerable.Range(0, 40).Select(_ => PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDef.Named(kind), dmc.Faction, PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true))).ToList();
            List<Pawn> pilots = Sample("ROCA_Gar_Pilot");
            Check(pilotStories.Count == 5 && pilots.All(p => pilotStories.Contains(p.story.Adulthood)) && pilots.Select(p => p.story.Adulthood).Distinct().Count() == 5, "Pilots: always one of the five pilot backstories, all five occur",
                string.Join(", ", pilots.GroupBy(p => p.story.Adulthood.defName).Select(g => g.Key + " x" + g.Count())));
            Check(pilots.All(p => p.story.Childhood.spawnCategories.Contains("ROCA_Military") && p.ageTracker.AgeBiologicalYears >= 24), "Pilots: a military childhood, at least 24 years old");
            Check(!new[] { "ROCA_Gar_Officer", "ROCA_Gar_Reservist" }.SelectMany(Sample).Any(p => pilotStories.Contains(p.story.Adulthood)), "Pilot backstories: nobody else gets one");
            foreach (Pawn p in pilots.GroupBy(p => p.story.Adulthood).Select(g => g.First()))
            {
                string story = p.story.Adulthood.FullDescriptionFor(p).Resolve();
                Check(!story.Contains("[") && !story.Contains("PAWN_"), p.story.Adulthood.defName + ": text resolved", p.story.TitleShort + ": " + story.Replace("\n", " / "));
            }
            pilots.ForEach(QuestPart_DMCPilotRescue.BreakLegs);
            Check(pilots.All(p => p.Downed && !p.Dead && p.health.hediffSet.BleedRateTotal <= 0f && p.health.capacities.GetLevel(PawnCapacityDefOf.Moving) < 0.1f), "Pilots: broken legs keep all of them down, alive and not bleeding",
                "best moving " + pilots.Max(p => p.health.capacities.GetLevel(PawnCapacityDefOf.Moving)).ToStringPercent());
            HashSet<int> seen = new HashSet<int>();
            foreach (float points in new[] { 150f, 1200f, 2500f, 9000f })
            {
                Slate slate = new Slate();
                slate.Set("points", points);
                slate.Set("map", home);
                Quest q = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
                QuestPart_DMCPilotRescue p = q.PartsListForReading.OfType<QuestPart_DMCPilotRescue>().Single();
                seen.Add(p.directions);
                string text = q.description.RawText ?? "";
                Check(q.challengeRating == Math.Min(p.directions, 3) && !text.Contains("[") && !text.Contains("ERR"), "Points " + points + ": stars follow the directions, text resolved",
                    p.directions + " directions, " + q.challengeRating + " stars, " + p.points.ToString("0") + " points");
                q.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
            }
            Check(seen.SetEquals(new[] { 1, 2, 3, 4 }), "One to four directions occur", string.Join(", ", seen));

            foreach (string run in new[] { "Rescued", "Carried home", "Killed", "Left behind" })
            {
                int errorsBefore = errors.Count;
                Quest quest = WorldComponent_DMCMissions.Get.IssueEvent(def, 5f);
                Check(quest != null, run + ": the order is issued");
                if (quest == null) { yield break; }
                ChooseReward(quest, 0);
                quest.Accept(null);
                QuestPart_DMCPilotRescue part = quest.PartsListForReading.OfType<QuestPart_DMCPilotRescue>().Single();
                if (run == "Rescued")
                {
                    Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Quests);
                    ((MainTabWindow_Quests)MainButtonDefOf.Quests.TabWindow).Select(quest);
                    foreach (int w in Shot("87_Pilot_Quest")) { yield return w; }
                    Find.MainTabsRoot.EscapeCurrentTab(false);
                }
                part.directions = 4;
                part.points = 2400f;
                Check(part.site != null && Find.WorldObjects.Contains(part.site), run + ": the site is on the world map");
                Map site = GetOrGenerateMapUtility.GetOrGenerateMap(part.site.Tile, new IntVec3(120, 1, 120), null);
                Pawn scout = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true));
                CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(site) && !c.Fogged(site), site, CellFinder.EdgeRoadChance_Ignore, out IntVec3 entry);
                GenSpawn.Spawn(scout, entry, site);
                scout.drafter.Drafted = true;
                TickFor(120);
                yield return 1;
                Pawn pilot = part.Pilot;
                Check(pilot != null && pilot.Spawned && pilot.Map == site && pilot.Downed && !pilot.Dead && pilot.health.hediffSet.BleedRateTotal <= 0f, run + ": the pilot lies on the site, downed and not bleeding", pilot?.Position.ToString());
                if (pilot == null) { yield break; }
                Thing wreck = site.listerThings.ThingsOfDef(ROCA_Crash_DefOf.ROCA_CrashedTransport_A).Concat(site.listerThings.ThingsOfDef(ROCA_Crash_DefOf.ROCA_CrashedTransport_B)).SingleOrDefault();
                Check(wreck != null && wreck.Position.InHorDistOf(pilot.Position, 23f) && !wreck.TryGetComp<CompFlightRecorder>().hasRecorder, run + ": the crashed aircraft lies nearby", wreck?.def.defName + ", " + wreck?.Position.DistanceTo(pilot.Position).ToString("0") + " cells off");
                Check(pilot.Faction == dmc.Faction && pilot.equipment.Primary == null && pilot.apparel.WornApparel.Select(a => a.def.defName).Where(n => n != "Apparel_ClothMask").OrderBy(n => n).SequenceEqual(new[] { "ROCA_Apparel_FlightHelmetOxygen", "ROCA_Apparel_FlightSuit" }),
                    run + ": a DMC pilot in flight gear, unarmed", string.Join(", ", pilot.apparel.WornApparel.Select(a => a.def.defName)));
                TickFor(600);
                Check(!part.Triggered && site.mapPawns.SpawnedPawnsInFaction(plan).Count == 0, run + ": nobody comes while we stay away", "scout " + scout.Position.DistanceTo(pilot.Position).ToString("0") + " cells off");

                if (run == "Left behind")
                {
                    scout.DeSpawn();
                    Current.Game.DeinitAndRemoveMap(site, false);
                    if (!part.site.Destroyed) { part.site.Destroy(); }
                    TickFor(90);
                    Check(quest.State == QuestState.EndedFailed, run + ": leaving without the pilot fails", quest.State.ToString());
                    Check(errors.Count == errorsBefore, run + ": no errors", string.Join(" | ", errors.Skip(errorsBefore)));
                    continue;
                }

                CellFinder.TryFindRandomCellNear(pilot.Position, site, 6, c => c.Standable(site) && c != pilot.Position, out IntVec3 close);
                scout.DeSpawn();
                GenSpawn.Spawn(scout, close, site);
                scout.drafter.Drafted = true;
                // Watching who arrives where, not the fight itself.
                scout.health.AddHediff(HediffDefOf.Anesthetic);
                TickFor(35);
                List<Rot4> edges = part.PendingEdges.ToList();
                Check(part.Triggered && edges.Count >= 1 && edges.Distinct().Count() == edges.Count, run + ": getting close triggers the pursuit", string.Join(", ", edges.Select(e => e.ToStringHuman())));
                Check(pilot.IsFreeColonist && pilot.IsQuestLodger() && pilot.GetExtraHomeFaction() == dmc.Faction && pilot.Downed, run + ": the pilot joins us for the time being");
                Check(ROCARankUtil.GetRank(pilot)?.track == ROCARankTrack.Officer, run + ": the pilot is an officer", ROCARankUtil.GetRank(pilot)?.defName);
                Check(Find.LetterStack.LettersListForReading.Any(l => l.def == LetterDefOf.ThreatBig && l.Label.ToString() == "ROCA_DMC_M11_PursuitLabel".Translate().ToString()), run + ": a threat letter names the directions");
                if (run == "Rescued")
                {
                    Current.Game.CurrentMap = site;
                    Find.CameraDriver.SetRootPosAndSize(pilot.DrawPos, 9f);
                    foreach (int w in Shot("87_Pilot_Found")) { yield return w; }
                }
                foreach (Rot4 edge in edges)
                {
                    HashSet<Pawn> before = site.mapPawns.SpawnedPawnsInFaction(plan).ToHashSet();
                    int left = part.PendingEdges.Count;
                    int start = Find.TickManager.TicksGame;
                    while (part.PendingEdges.Count == left && Find.TickManager.TicksGame - start < 900) { Find.TickManager.DoSingleTick(); }
                    List<Pawn> group = site.mapPawns.SpawnedPawnsInFaction(plan).Where(p => !before.Contains(p)).ToList();
                    bool AtEdge(IntVec3 c) => (edge == Rot4.North ? site.Size.z - 1 - c.z : edge == Rot4.South ? c.z : edge == Rot4.East ? site.Size.x - 1 - c.x : c.x) <= 12;
                    Check(group.Count > 0 && group.All(p => AtEdge(p.Position)), run + ": pursuers enter from the " + edge, group.Count + " machines after " + (Find.TickManager.TicksGame - start) + " ticks");
                    Check(group.All(p => p.GetLord()?.LordJob is LordJob_AssaultColony), run + ": they attack");
                    yield return 1;
                }
                if (run == "Rescued")
                {
                    Find.CameraDriver.SetRootPosAndSize(site.Center.ToVector3Shifted(), 60f);
                    foreach (int w in Shot("87_Pilot_Pursuers")) { yield return w; }
                    System.Xml.XmlDocument saved = null;
                    try { saved = new System.Xml.XmlDocument(); saved.LoadXml(Scribe.saver.DebugOutputFor(part)); }
                    catch (Exception ex) { Check(false, run + ": the quest part saves", ex.Message); }
                    Check(saved != null && saved.InnerXml.Contains("<triggered>True</triggered>") && saved.InnerXml.Contains("<pilot>"), run + ": the quest part saves its state");
                    float front = dmc.front;
                    int merit = dmc.merit;
                    Check(ParseHelper.HandlesType(typeof(Rot4)), run + ": the pending directions can be loaded");
                    foreach (Pawn p in site.mapPawns.SpawnedPawnsInFaction(plan).ToList()) { p.Destroy(); }
                    scout.health.RemoveHediff(scout.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.Anesthetic));
                    TickFor(60);
                    Check(!CaravanFormingUtility.AllSendablePawns(site, true, true, true, true).Contains(pilot), run + ": vanilla leaves the pilot out of a reformed caravan", "exit grid " + site.exitMapGrid.MapUsesExitGrid);

                    // An order from a save made before transports: nothing scheduled yet.
                    int planned = part.pickup.landTick;
                    Check(planned > Find.TickManager.TicksGame && part.Transport == null && !part.ExpiryInfoPart.NullOrEmpty(), run + ": a transport is on its way", part.ExpiryInfoPart);
                    part.pickup.landTick = -1;
                    TickFor(35);
                    Check(part.pickup.landTick > Find.TickManager.TicksGame, run + ": an order from an older save gets a transport too");
                    part.pickup.landTick = planned;

                    for (int flight = 0; flight < 2; flight++)
                    {
                        int from = Find.TickManager.TicksGame;
                        for (int t = 0; t < 70 && part.Transport?.Spawned != true; t++) { TickFor(100); yield return 1; }
                        Thing ship = part.Transport;
                        Check(ship != null && ship.Spawned && ship.Map == site && ship.Position.InHorDistOf(pilot.Position, 45f), run + ": transport " + (flight + 1) + " lands near the pilot",
                            (Find.TickManager.TicksGame - from) + " ticks, " + ship?.Position.DistanceTo(pilot.Position).ToString("0") + " cells off");
                        if (ship == null || !ship.Spawned) { yield break; }
                        if (flight == 0)
                        {
                            ship.Destroy(DestroyMode.KillFinalize);
                            TickFor(35);
                            Check(quest.State == QuestState.Ongoing && part.pickup.landTick > Find.TickManager.TicksGame, run + ": losing the transport brings another");
                        }
                    }
                    Thing transport = part.Transport;
                    TickFor(300);
                    Check(quest.State == QuestState.Ongoing && transport.Spawned, run + ": the transport waits for the pilot", transport.GetInspectString().Replace("\n", " / "));
                    Check(part.AlertReport.active && !part.AlertLabel.Contains("ROCA_") && !part.AlertExplanation.Contains("{"), run + ": an alert says so", part.AlertLabel + ": " + part.AlertExplanation.Replace("\n", " / "));
                    System.Xml.XmlDocument waiting = new System.Xml.XmlDocument();
                    waiting.LoadXml(Scribe.saver.DebugOutputFor(part));
                    Check(waiting.InnerXml.Contains("<transport>" + transport.GetUniqueLoadID() + "</transport>"), run + ": the waiting transport is saved");
                    scout.drafter.Drafted = true;
                    string load = "ROCA_LoadPassenger".Translate(pilot.Named("PAWN"), transport.Named("TRANSPORT"));
                    FloatMenuOption OptionOn(Thing t) => FloatMenuMakerMap.GetOptions(new List<Pawn> { scout }, t.DrawPos, out _).FirstOrDefault(o => o.Label.StartsWith(load) && !o.Disabled);
                    FloatMenuOption onPilot = OptionOn(pilot);
                    Check(onPilot != null && OptionOn(transport) != null, run + ": right-clicking the pilot or the transport offers to load the pilot", load);
                    Find.CameraDriver.SetRootPosAndSize(transport.DrawPos, 14f);
                    foreach (int w in Shot("87_Pilot_Transport")) { yield return w; }
                    if (onPilot == null) { yield break; }
                    Check(TakeOffButton(transport)?.Disabled == true, run + ": it cannot take off without the pilot", TakeOffButton(transport)?.disabledReason?.Replace("\n", " / "));
                    // One of ours who cannot walk either.
                    Pawn buddy = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true));
                    GenSpawn.Spawn(buddy, CellFinder.RandomClosewalkCellNear(scout.Position, site, 4), site);
                    QuestPart_DMCPilotRescue.BreakLegs(buddy);
                    onPilot.action();
                    CompTransporter hold = transport.TryGetComp<CompTransporter>();
                    for (int t = 0; t < 300 && !hold.innerContainer.Contains(pilot); t++) { TickFor(10); }
                    string loadBuddy = "ROCA_LoadPassenger".Translate(buddy.Named("PAWN"), transport.Named("TRANSPORT"));
                    FloatMenuOption onBuddy = FloatMenuMakerMap.GetOptions(new List<Pawn> { scout }, transport.DrawPos, out _).FirstOrDefault(o => o.Label.StartsWith(loadBuddy) && !o.Disabled);
                    Check(buddy.Downed && onBuddy != null, run + ": a downed colonist can be carried aboard too", loadBuddy);
                    onBuddy?.action();
                    for (int t = 0; t < 300 && !hold.innerContainer.Contains(buddy); t++) { TickFor(10); }
                    TickFor(300);
                    Check(quest.State == QuestState.Ongoing && transport.Spawned && hold.innerContainer.Contains(pilot) && hold.innerContainer.Contains(buddy), run + ": both are aboard, and it waits for the order to take off", string.Join(", ", hold.innerContainer.Select(t => t.LabelShort)));
                    Check(TakeOffButton(transport)?.Disabled == false, run + ": now it can");
                    Find.Selector.ClearSelection();
                    Find.Selector.Select(transport, false, false);
                    foreach (int w in Shot("87_Pilot_Aboard")) { yield return w; }
                    Find.Selector.ClearSelection();
                    TakeOffButton(transport)?.action();
                    for (int t = 0; t < 30 && quest.State == QuestState.Ongoing; t++) { TickFor(10); }
                    Check(quest.State == QuestState.EndedSuccess, run + ": taking off with the pilot aboard succeeds", quest.State.ToString());
                    TickFor(20);
                    foreach (int w in Shot("87_Pilot_Takeoff")) { yield return w; }
                    int took = Find.TickManager.TicksGame;
                    bool pilotSeen = false;
                    for (int t = 0; t < 1500 && !transport.Destroyed; t++) { TickFor(20); pilotSeen |= pilot.Spawned; if (t % 5 == 0) { yield return 1; } }
                    Check(buddy.Spawned && buddy.Map == home, run + ": the colonist is set down at home", (Find.TickManager.TicksGame - took) + " ticks, " + buddy.MapHeld);
                    for (int t = 0; t < 30; t++) { TickFor(20); pilotSeen |= pilot.Spawned; } // while it climbs away
                    Check(!pilotSeen && !pilot.Dead && pilot.MapHeld == null && pilot.Faction == dmc.Faction && transport.Destroyed, run + ": the pilot is back with the DMC, the transport gone", "set down " + pilotSeen + ", dead " + pilot.Dead + ", on " + pilot.MapHeld + ", " + pilot.Faction?.Name + ", transport gone " + transport.Destroyed);
                    if (!buddy.Destroyed) { buddy.Destroy(); }
                    Check(Find.Maps.Contains(site) && scout.Spawned && scout.Map == site, run + ": our people are still on the site");
                    Check(dmc.front > front && dmc.merit > merit, run + ": front and merit are credited", (dmc.front - front) + " / " + (dmc.merit - merit));
                }
                else if (run == "Carried home")
                {
                    float front = dmc.front;
                    int merit = dmc.merit;
                    scout.health.RemoveHediff(scout.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.Anesthetic));
                    Caravan caravan = CaravanExitMapUtility.ExitMapAndCreateCaravan(new[] { scout, pilot }, Faction.OfPlayer, site.Tile, site.Tile, PlanetTile.Invalid, false);
                    TickFor(120);
                    Check(quest.State == QuestState.Ongoing && pilot.IsCaravanMember(), run + ": the order goes on while the pilot travels with a caravan", quest.State.ToString());
                    CaravanEnterMapUtility.Enter(caravan, home, CaravanEnterMode.Edge, CaravanDropInventoryMode.DoNotDrop);
                    TickFor(35);
                    Check(quest.State == QuestState.EndedSuccess, run + ": bringing the pilot home succeeds", quest.State.ToString());
                    Check(!pilot.Spawned && pilot.Faction == dmc.Faction, run + ": the medevac takes the pilot back to the DMC");
                    Check(dmc.front > front && dmc.merit > merit, run + ": front and merit are credited", (dmc.front - front) + " / " + (dmc.merit - merit));
                }
                else
                {
                    pilot.Kill(null);
                    TickFor(35);
                    Check(quest.State == QuestState.EndedFailed, run + ": the pilot's death fails the order", quest.State.ToString());
                }
                Check(errors.Count == errorsBefore, run + ": no errors", string.Join(" | ", errors.Skip(errorsBefore)));
                Current.Game.CurrentMap = home;
                if (Find.Maps.Contains(site)) { Current.Game.DeinitAndRemoveMap(site, false); }
                yield return 5;
            }
        }

        // ---------------------------------------------------------------- M12 black box

        private static Command_Action TakeOffButton(Thing transport) =>
            transport.GetGizmos().OfType<Command_Action>().SingleOrDefault(g => g.defaultLabel == "ROCA_RideHome_Send".Translate().ToString());

        /// <summary>M12: the wreck with its recorder and a search team, taking the recorder out brings the second one and then the transport; aboard it, or home with a caravan = success; destroyed or left behind = failure.</summary>
        private static IEnumerable<int> BlackBoxSection(Map home, WorldComponent_DMC dmc)
        {
            Section("M12 black box");
            QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamed("ROCA_DMC_M12_BlackBox");
            Faction plan = Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);
            ThingDef[] kinds = { ROCA_Crash_DefOf.ROCA_CrashedTransport_A, ROCA_Crash_DefOf.ROCA_CrashedTransport_B };
            ThingDef whole = ROCATransports.Def.shipThing;
            Check(kinds.All(k => new[] { "_north", "_south", "_east" }.All(s => ContentFinder<Texture2D>.Get(k.graphicData.texPath + s, false) != null)) && kinds[0].graphicData.texPath != kinds[1].graphicData.texPath, "Wrecks: all six pictures load");
            Check(kinds.All(k => k.size == whole.size && k.graphicData.drawSize == whole.graphicData.drawSize && !k.building.claimable && k.preventSkyfallersLandingOn), "Wrecks: as large as the transport, cannot be claimed");
            Check(ROCA_Crash_DefOf.ROCA_DMC_FlightRecorder.graphic != BaseContent.BadGraphic, "Flight recorder: the picture loads");

            if (CellFinder.TryFindRandomCellNear(home.Center, home, 100, c => CellRect.CenteredOn(c, 31, 17).Cells.All(x => x.InBounds(home) && !x.Fogged(home) && !x.GetTerrain(home).IsWater), out IntVec3 center))
            {
                foreach (IntVec3 c in CellRect.CenteredOn(center, 31, 17).Cells)
                {
                    foreach (Thing t in c.GetThingList(home).Where(t => t.def.destroyable && t is not Pawn).ToList()) { t.Destroy(); }
                    home.roofGrid.SetRoof(c, null);
                }
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + 12f - GenLocalDate.HourFloat(home)) % 24f * GenDate.TicksPerHour));
                List<Thing> row = new List<Thing>();
                for (int k = 0; k < 2; k++)
                {
                    for (int r = 0; r < 4; r++) { row.Add(GenSpawn.Spawn(kinds[k], center + new IntVec3(-11 + r * 7, 0, k == 0 ? 4 : -4), home, new Rot4(r))); }
                }
                Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 11f);
                foreach (int w in Shot("88_BlackBox_Wrecks")) { yield return w; }
                Check(row.All(t => t.TryGetComp<CompFlightRecorder>().CompInspectStringExtra() == null), "Wrecks: an ordinary one has no recorder");
                row.ForEach(t => t.Destroy());
            }

            foreach (string run in new[] { "Recovered", "In a pack", "Blown up", "Left behind", "Destroyed" })
            {
                int errorsBefore = errors.Count;
                Quest quest = WorldComponent_DMCMissions.Get.IssueEvent(def, 5f);
                Check(quest != null, run + ": the order is issued");
                if (quest == null) { yield break; }
                string text = quest.name + "\n" + quest.description.Resolve();
                Check(!text.Contains("[") && !text.Contains("ERR"), run + ": the text resolves", text.Replace("\n", " / "));
                ChooseReward(quest, 0);
                quest.Accept(null);
                QuestPart_DMCBlackBox part = quest.PartsListForReading.OfType<QuestPart_DMCBlackBox>().Single();
                if (run == "Recovered")
                {
                    Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Quests, playSound: false);
                    ((MainTabWindow_Quests)MainButtonDefOf.Quests.TabWindow).Select(quest);
                    foreach (int w in Shot("88_BlackBox_Quest")) { yield return w; }
                    Find.MainTabsRoot.EscapeCurrentTab(false);
                }
                Check(part.site != null && Find.WorldObjects.Contains(part.site), run + ": the site is on the world map");
                Map site = GetOrGenerateMapUtility.GetOrGenerateMap(part.site.Tile, new IntVec3(120, 1, 120), null);
                Pawn scout = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true, mustBeCapableOfViolence: true));
                CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(site) && !c.Fogged(site), site, CellFinder.EdgeRoadChance_Ignore, out IntVec3 entry);
                GenSpawn.Spawn(scout, entry, site);
                scout.drafter.Drafted = true;
                List<Pawn> guards = site.mapPawns.SpawnedPawnsInFaction(plan).ToList();
                TickFor(120);
                yield return 1;
                Thing wreck = part.Wreck;
                Check(wreck != null && wreck.Spawned && kinds.Contains(wreck.def) && wreck.TryGetComp<CompFlightRecorder>().hasRecorder, run + ": the wreck holds the recorder", wreck?.def.defName + " " + wreck?.Rotation.ToStringHuman() + " " + wreck?.Position);
                Check(guards.Count > 0, run + ": a search team is there", guards.Count + " machines, nearest " + guards.Select(g => g.Position.DistanceTo(site.Center)).DefaultIfEmpty(-1f).Min().ToString("0") + " cells from the middle");
                if (wreck == null) { yield break; }
                Current.Game.CurrentMap = site;
                if (run == "Recovered")
                {
                    Find.CameraDriver.SetRootPosAndSize(wreck.DrawPos, 16f);
                    foreach (int w in Shot("88_BlackBox_Site")) { yield return w; }
                }
                foreach (Pawn g in site.mapPawns.SpawnedPawnsInFaction(plan).ToList()) { g.Destroy(); }

                if (run == "Left behind")
                {
                    scout.DeSpawn();
                    Current.Game.CurrentMap = home;
                    Current.Game.DeinitAndRemoveMap(site, false);
                    if (!part.site.Destroyed) { part.site.Destroy(); }
                    TickFor(90);
                    Check(quest.State == QuestState.EndedFailed, run + ": leaving without the recorder fails", quest.State.ToString());
                    Check(errors.Count == errorsBefore, run + ": no errors", string.Join(" | ", errors.Skip(errorsBefore)));
                    continue;
                }

                if (run == "Recovered")
                {
                    string label = "ROCA_FlightRecorder_Remove".Translate();
                    FloatMenuOption option = wreck.TryGetComp<CompFlightRecorder>().CompFloatMenuOptions(scout).SingleOrDefault();
                    Check(option != null && !option.Disabled && option.Label.StartsWith(label), run + ": right-clicking the wreck offers to remove it", option?.Label);
                    Check(FloatMenuMakerMap.GetOptions(new List<Pawn> { scout }, wreck.DrawPos, out _).Any(o => o.Label.StartsWith(label)), run + ": also for someone drafted");
                    if (option?.action == null) { yield break; }
                    option.action();
                    int from = Find.TickManager.TicksGame;
                    while (scout.CurJobDef == ROCA_Crash_DefOf.ROCA_RemoveFlightRecorder && !(scout.jobs.curDriver.CurToilIndex > 0) && Find.TickManager.TicksGame - from < 6000) { Find.TickManager.DoSingleTick(); }
                    TickFor(200);
                    Find.CameraDriver.SetRootPosAndSize(wreck.DrawPos, 12f);
                    foreach (int w in Shot("88_BlackBox_Removing")) { yield return w; }
                    from = Find.TickManager.TicksGame;
                    while (part.Recorder == null && Find.TickManager.TicksGame - from < 9000)
                    {
                        Find.TickManager.DoSingleTick();
                        if (Find.TickManager.TicksGame % 50 == 0) { yield return 1; }
                    }
                    Check(wreck.Spawned && !wreck.TryGetComp<CompFlightRecorder>().CompFloatMenuOptions(scout).Any(), run + ": it can only be taken once", (Find.TickManager.TicksGame - from) + " ticks");
                }
                else
                {
                    wreck.Destroy(DestroyMode.KillFinalize);
                }
                Thing recorder = part.Recorder;
                Check(recorder != null && recorder.Spawned && recorder.def == ROCA_Crash_DefOf.ROCA_DMC_FlightRecorder, run + ": the recorder lies on the ground", recorder?.Position.ToString());
                if (recorder == null) { yield break; }
                ChoiceLetter letter = Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().LastOrDefault(l => l.Label.ToString() == "ROCA_DMC_M12_RemovedLabel".Translate().ToString());
                Check(letter != null && !letter.Text.ToString().Contains("{") && !letter.Text.ToString().Contains("ROCA_"), run + ": a letter warns of the second team and announces the transport", letter?.Text.ToString().Replace("\n", " / "));

                if (run == "Destroyed")
                {
                    recorder.Destroy(DestroyMode.KillFinalize);
                    TickFor(90);
                    Check(quest.State == QuestState.EndedFailed, run + ": losing the recorder fails the order", quest.State.ToString());
                }
                else
                {
                    Check(site.mapPawns.SpawnedPawnsInFaction(plan).Count == 0, run + ": the second team is not there yet");
                    for (int i = 0; i < 40 && site.mapPawns.SpawnedPawnsInFaction(plan).Count == 0; i++) { TickFor(100); yield return 1; }
                    Check(site.mapPawns.SpawnedPawnsInFaction(plan).Count > 0, run + ": the second search team arrives", site.mapPawns.SpawnedPawnsInFaction(plan).Count + " machines");
                    if (run == "Recovered" || run == "In a pack")
                    {
                        foreach (Pawn g in site.mapPawns.SpawnedPawnsInFaction(plan).ToList()) { g.Destroy(); }
                        Check(part.Transport == null && !part.ExpiryInfoPart.NullOrEmpty(), run + ": the transport is still on its way when they come", part.ExpiryInfoPart);
                        for (int t = 0; t < 70 && part.Transport?.Spawned != true; t++) { TickFor(100); yield return 1; }
                        Thing ship = part.Transport;
                        Check(ship != null && ship.Spawned && ship.Map == site && ship.Position.InHorDistOf(recorder.Position, 45f), run + ": the transport lands near the recorder", ship?.Position.DistanceTo(recorder.Position).ToString("0") + " cells off");
                        if (ship == null || !ship.Spawned) { yield break; }
                        ChoiceLetter arrived = Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().LastOrDefault(l => l.Label.ToString() == "ROCA_DMC_M12_TransportLabel".Translate().ToString());
                        Check(arrived != null && !arrived.Text.ToString().Contains("{") && !arrived.Text.ToString().Contains("ROCA_"), run + ": a letter says so", arrived?.Text.ToString().Replace("\n", " / "));
                        TickFor(60);
                        Check(part.AlertReport.active && !part.AlertLabel.Contains("ROCA_"), run + ": so does an alert", part.AlertLabel);
                        Check(TakeOffButton(ship)?.Disabled == true, run + ": it cannot take off without the recorder", TakeOffButton(ship)?.disabledReason?.Replace("\n", " / "));
                        CompTransporter hold = ship.TryGetComp<CompTransporter>();
                        Thing steel = null;
                        if (run == "Recovered")
                        {
                            scout.drafter.Drafted = true;
                            string loadIt = "ROCA_LoadCargo".Translate(recorder.LabelNoCount, ship.Label);
                            FloatMenuOption OnThing(Thing t) => FloatMenuMakerMap.GetOptions(new List<Pawn> { scout }, t.DrawPos, out _).FirstOrDefault(o => o.Label.StartsWith(loadIt) && !o.Disabled);
                            FloatMenuOption onRecorder = OnThing(recorder);
                            Check(onRecorder != null && OnThing(ship) != null, run + ": right-clicking the recorder or the transport offers to load it", loadIt);
                            if (onRecorder == null) { yield break; }
                            onRecorder.action();
                            for (int t = 0; t < 500 && !hold.innerContainer.Contains(recorder); t++) { TickFor(10); }
                            steel = ThingMaker.MakeThing(ThingDefOf.Steel);
                            steel.stackCount = 40;
                            Check(ship.TryGetComp<CompShuttle>().IsAllowed(steel), run + ": goods may come along");
                            hold.innerContainer.TryAdd(steel);
                            TickFor(300);
                            Check(quest.State == QuestState.Ongoing && ship.Spawned && hold.innerContainer.Contains(recorder) && TakeOffButton(ship)?.Disabled == false, run + ": with the recorder aboard it waits for the rest of us", scout.CurJobDef?.defName);
                            Find.Selector.ClearSelection();
                            Find.Selector.Select(ship, false, false);
                            Find.CameraDriver.SetRootPosAndSize(ship.DrawPos, 14f);
                            foreach (int w in Shot("88_BlackBox_Transport")) { yield return w; }
                            Find.Selector.ClearSelection();
                        }
                        else
                        {
                            recorder.DeSpawn();
                            scout.inventory.innerContainer.TryAdd(recorder);
                        }
                        GameDataSaveLoader.SaveGame("ROCA_AutoTest_BlackBox");
                        string saved = System.IO.File.ReadAllText(GenFilePaths.FilePathForSavedGame("ROCA_AutoTest_BlackBox"));
                        Check(saved.Contains("<recorder>" + recorder.GetUniqueLoadID() + "</recorder>") && (wreck.Destroyed || saved.Contains("<wreck>" + wreck.GetUniqueLoadID() + "</wreck>")), run + ": the order is saved with its wreck and recorder");
                        Check(saved.Contains("<transport>" + ship.GetUniqueLoadID() + "</transport>") && saved.Contains("<def>ROCA_WaitForRideHome</def>"), run + ": and its waiting transport");
                        float frontBefore = dmc.front;
                        int meritBefore = dmc.merit;
                        FloatMenuOption board = ship.TryGetComp<CompShuttle>().CompFloatMenuOptions(scout).SingleOrDefault();
                        Check(board?.action != null, run + ": colonists may board", board?.Label);
                        if (board?.action == null) { yield break; }
                        board.action();
                        for (int t = 0; t < 500 && quest.State == QuestState.Ongoing; t++) { TickFor(10); }
                        Check(quest.State == QuestState.EndedSuccess && recorder.Destroyed, run + ": it takes off by itself with the last of us aboard, and the order is complete", quest.State.ToString());
                        Check(dmc.front > frontBefore && dmc.merit > meritBefore, run + ": front and merit are credited", (dmc.front - frontBefore) + " / " + (dmc.merit - meritBefore));
                        int took = Find.TickManager.TicksGame;
                        Current.Game.CurrentMap = home;
                        for (int t = 0; t < 1500 && !(scout.Spawned && scout.Map == home); t++) { TickFor(20); if (t % 5 == 0) { yield return 1; } }
                        Check(scout.Spawned && scout.Map == home, run + ": the colonist is set down at home", (Find.TickManager.TicksGame - took) + " ticks, " + scout.MapHeld);
                        if (run == "Recovered")
                        {
                            Find.CameraDriver.SetRootPosAndSize(ship.DrawPos, 14f);
                            foreach (int w in Shot("88_BlackBox_Home")) { yield return w; }
                        }
                        for (int t = 0; t < 100 && !ship.Destroyed; t++) { TickFor(20); }
                        Check(ship.Destroyed && !scout.Dead, run + ": the transport leaves again");
                        if (steel != null) { Check(steel.Destroyed || steel.MapHeld == home, run + ": the steel came along", steel.MapHeld?.ToString()); }
                        TickFor(120);
                        Check(!Find.Maps.Contains(site) && !Find.WorldObjects.Contains(part.site), run + ": the empty site is closed");
                        Check(errors.Count == errorsBefore, run + ": no errors", string.Join(" | ", errors.Skip(errorsBefore)));
                        if (Find.Maps.Contains(site)) { Current.Game.DeinitAndRemoveMap(site, false); }
                        yield return 5;
                        continue;
                    }
                    foreach (Pawn g in site.mapPawns.SpawnedPawnsInFaction(plan).ToList()) { g.Destroy(); }
                    float front = dmc.front;
                    int merit = dmc.merit;
                    recorder.DeSpawn();
                    scout.inventory.innerContainer.TryAdd(recorder);
                    Caravan caravan = CaravanExitMapUtility.ExitMapAndCreateCaravan(new[] { scout }, Faction.OfPlayer, site.Tile, site.Tile, PlanetTile.Invalid, false);
                    Current.Game.CurrentMap = home;
                    Current.Game.DeinitAndRemoveMap(site, false);
                    if (!part.site.Destroyed) { part.site.Destroy(); }
                    TickFor(180);
                    Check(quest.State == QuestState.Ongoing, run + ": the order goes on while the recorder travels with a caravan", quest.State.ToString());
                    CaravanEnterMapUtility.Enter(caravan, home, CaravanEnterMode.Edge, CaravanDropInventoryMode.DoNotDrop);
                    TickFor(90);
                    Check(quest.State == QuestState.EndedSuccess && recorder.Destroyed, run + ": bringing it home succeeds and the courier takes it", quest.State.ToString());
                    Check(dmc.front > front && dmc.merit > merit, run + ": front and merit are credited", (dmc.front - front) + " / " + (dmc.merit - merit));
                }
                Check(errors.Count == errorsBefore, run + ": no errors", string.Join(" | ", errors.Skip(errorsBefore)));
                Current.Game.CurrentMap = home;
                if (Find.Maps.Contains(site)) { Current.Game.DeinitAndRemoveMap(site, false); }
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
            Check(allowed.Count >= 7 && allowed.All(d => d.IsApparel && d.defName.StartsWith("ROCA_")), "Locker: allows only ROCA uniforms and caps by default", allowed.Count.ToString());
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
                foreach (string name in new[] { "ROCA_Apparel_FieldUniform", "ROCA_Apparel_FieldCap" })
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

        /// <summary>The statue and the bust: four sides, several materials, painted, damaged, packed up, and in the build menu.</summary>
        private static IEnumerable<int> StatueSection(Map map, Pawn officer)
        {
            Section("Statues");
            ThingDef statue = ThingDef.Named("ROCA_Statue_ChiangKaiShek"), bust = ThingDef.Named("ROCA_Bust_ChiangKaiShek");
            ThingDef[] stuffs = new[] { "Steel", "BlocksMarble", "BlocksGranite", "Gold" }.Select(ThingDef.Named).ToArray();
            foreach (ThingDef d in new[] { statue, bust })
            {
                Check(new[] { "_south", "_east", "_north", "_southm", "_eastm", "_northm" }.All(s => ContentFinder<Texture2D>.Get(d.graphicData.texPath + s, false) != null) && d.uiIcon != BaseContent.BadTex, d.defName + ": pictures and masks load");
                Check(d.Minifiable && d.building.paintable && d.rotatable && d.BuildableByPlayer && stuffs.All(s => GenStuff.AllowedStuffsFor(d).Contains(s)), d.defName + ": buildable, rotatable, paintable, can be uninstalled");
                Check(!d.label.StartsWith("ROCA_") && !d.description.Contains("ROCA_"), d.defName + ": " + d.label, d.description);
            }
            Check(ContentFinder<Texture2D>.Get(statue.graphicData.texPath + "_west", false) != null, "The statue has its own west picture: the cane stays on his right");

            CellRect Area(IntVec3 c) => CellRect.CenteredOn(c, 21, 13);
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 100, c => Area(c).Cells.All(x => x.InBounds(map) && !x.Fogged(map)), out IntVec3 center))
            {
                Check(false, "Statues: found room");
                yield break;
            }
            foreach (IntVec3 c in Area(center).Cells)
            {
                foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && t is not Pawn).ToList()) { t.Destroy(); }
                map.roofGrid.SetRoof(c, null);
                map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete);
            }
            Building Place(ThingDef def, ThingDef stuff, int x, int z, Rot4 rot)
            {
                Building b = (Building)GenSpawn.Spawn(ThingMaker.MakeThing(def, stuff), center + new IntVec3(x, 0, z), map, rot);
                b.SetFaction(Faction.OfPlayer);
                b.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
                return b;
            }
            Rot4[] sides = { Rot4.South, Rot4.East, Rot4.North, Rot4.West };
            for (int i = 0; i < 4; i++)
            {
                Place(statue, stuffs[0], -9 + i * 2, 2, sides[i]);
                Place(bust, stuffs[0], -9 + i * 2, -1, sides[i]);
                Place(statue, stuffs[i], i * 2, 2, Rot4.South);
                Place(bust, stuffs[i], i * 2, -1, Rot4.South);
            }
            // Painted, beside vanilla's large and small sculptures and a colonist for scale.
            ColorDef green = DefDatabase<ColorDef>.AllDefs.Where(c => c.colorType == ColorType.Structure).OrderByDescending(c => c.color.g - c.color.r - c.color.b).First();
            Building painted = Place(statue, stuffs[1], 8, 2, Rot4.South), small = Place(bust, stuffs[1], 8, -1, Rot4.South);
            painted.ChangePaint(green);
            small.ChangePaint(green);
            Check(painted.DrawColor == green.color, "The statue takes paint", green.label);
            Place(ThingDef.Named("SculptureLarge"), stuffs[1], -9, -4, Rot4.South);
            Place(ThingDef.Named("SculptureSmall"), stuffs[1], -7, -4, Rot4.South);
            if (ModsConfig.OdysseyActive)
            {
                // Vanilla's own statue of a person, to compare the faces.
                GenSpawn.Spawn(CompStatue.GenerateSpecificStatue(officer, officer), center + new IntVec3(-3, 0, -4), map);
            }
            officer.Position = center + new IntVec3(-5, 0, -4);
            officer.Notify_Teleported();
            Thing packed = GenSpawn.Spawn(Place(statue, stuffs[0], 0, -4, Rot4.South).MakeMinified(), center + new IntVec3(0, 0, -4), map);
            Check(packed is MinifiedThing, "The statue can be packed up");
            GenSpawn.Spawn(Place(bust, stuffs[0], 2, -4, Rot4.South).MakeMinified(), center + new IntVec3(2, 0, -4), map);
            GenConstruct.PlaceBlueprintForBuild(statue, center + new IntVec3(4, 0, -4), map, Rot4.South, Faction.OfPlayer, stuffs[0]);
            GenConstruct.PlaceBlueprintForBuild(bust, center + new IntVec3(6, 0, -4), map, Rot4.South, Faction.OfPlayer, stuffs[0]);
            Building worn = Place(statue, stuffs[1], 8, -4, Rot4.South);
            worn.HitPoints = worn.MaxHitPoints / 10;
            map.mapDrawer.MapMeshDirty(worn.Position, MapMeshFlagDefOf.BuildingsDamage);
            Info("Beauty (steel, normal): statue " + painted.GetStatValue(StatDefOf.Beauty) + " in marble, bust " + small.GetStatValue(StatDefOf.Beauty) + " in marble; value " + painted.MarketValue.ToString("0") + " / " + small.MarketValue.ToString("0"));

            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + 13f - GenLocalDate.HourFloat(map)) % 24f * GenDate.TicksPerHour));
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 11f);
            foreach (int w in Shot("78_Statues")) { yield return w; }
            Select(painted);
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 24f);
            foreach (int w in Shot("78b_Statues_Far")) { yield return w; }

            // The great bronze: 3x3, always bronze-coloured.
            Find.Selector.ClearSelection();
            ThingDef great = ThingDef.Named("ROCA_Memorial_ChiangKaiShek");
            Check(new[] { "_south", "_east", "_north", "_southm", "_eastm", "_northm" }.All(s => ContentFinder<Texture2D>.Get(great.graphicData.texPath + s, false) != null) && great.uiIcon != BaseContent.BadTex, great.defName + ": pictures and masks load");
            Check(great.size == new IntVec2(3, 3) && great.building.paintable && great.rotatable && great.BuildableByPlayer && !great.MadeFromStuff && !great.Minifiable, great.defName + ": 3x3, buildable, rotatable, paintable");
            Check(!great.label.StartsWith("ROCA_") && !great.description.Contains("ROCA_"), great.defName + ": " + great.label, great.description);
            foreach (Thing t in Area(center).Cells.SelectMany(c => c.GetThingList(map)).Where(t => t is not Pawn).Distinct().ToList()) { t.Destroy(); }
            for (int i = 0; i < 4; i++) { Place(great, null, -8 + i * 4, 2, sides[i]); }
            Building greatPainted = Place(great, null, 8, 2, Rot4.South), greatWorn = Place(great, null, 0, -3, Rot4.South);
            greatPainted.ChangePaint(green);
            Check(greatPainted.DrawColor == green.color, "The great bronze takes paint", green.label);
            greatWorn.HitPoints = greatWorn.MaxHitPoints / 10;
            map.mapDrawer.MapMeshDirty(greatWorn.Position, MapMeshFlagDefOf.BuildingsDamage);
            Place(ThingDef.Named("SteleGrand"), stuffs[2], -8, -3, Rot4.South);
            Place(statue, stuffs[0], -5, -4, Rot4.South);
            officer.Position = center + new IntVec3(-3, 0, -4);
            officer.Notify_Teleported();
            GenConstruct.PlaceBlueprintForBuild(great, center + new IntVec3(4, 0, -3), map, Rot4.South, Faction.OfPlayer, null);
            Info("Great bronze: beauty " + greatPainted.GetStatValue(StatDefOf.Beauty) + ", value " + greatPainted.MarketValue.ToString("0"));
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 11f);
            foreach (int w in Shot("78d_Statue_Great")) { yield return w; }

            Find.Selector.ClearSelection();
            Find.DesignatorManager.Select(new Designator_Build(great));
            Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Architect);
            MainTabWindow_Architect architect = (MainTabWindow_Architect)MainButtonDefOf.Architect.TabWindow;
            architect.selectedDesPanel = Field<List<ArchitectCategoryTab>>(architect, "desPanelsCached")?.FirstOrDefault(d => d.def == statue.designationCategory);
            foreach (int w in Shot("78c_Statues_BuildMenu")) { yield return w; }
            Find.DesignatorManager.Deselect();
            Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
        }

        /// <summary>A statue moved whole with a hand pallet jack, from where it stands to another cell.</summary>
        private static IEnumerable<int> MoveByJack(Map map, Pawn officer, Building statue, IntVec3 to, string shot)
        {
            CompRelocatable move = statue.GetComp<CompRelocatable>();
            MapComponent_RelocationTransit transit = map.GetComponent<MapComponent_RelocationTransit>();
            WorkGiver_Scanner giver = (WorkGiver_Scanner)DefDatabase<WorkGiverDef>.AllDefs.First(d => d.giverClass == typeof(WorkGiver_Relocate)).Worker;
            Check(move != null && move.CanRelocateNow(out string why), statue.def.defName + ": can be moved whole");
            List<Thing> others = map.listerThings.ThingsOfDef(ThingDef.Named("ROCA_PalletJack")).ToList();
            foreach (Thing t in others) { t.Destroy(); }
            Building jack = (Building)GenSpawn.Spawn(ThingMaker.MakeThing(ThingDef.Named("ROCA_PalletJack")), to + new IntVec3(0, 0, -5), map, Rot4.East);
            jack.SetFaction(Faction.OfPlayer);
            Check(move.CanPlaceAt(to, Rot4.South, map).Accepted, statue.def.defName + ": may be set down on bare ground", move.CanPlaceAt(to, Rot4.South, map).Reason);
            move.SetOrder(to, Rot4.South);
            Check(TowCartFinder.Decide(officer, move, out CompTowCart cart) == TowCartDecision.UseCart && cart?.parent == jack, statue.def.defName + ": the pallet jack is used for it");
            officer.jobs.TryTakeOrderedJob(giver.JobOnThing(officer, statue), JobTag.Misc);
            int start = Find.TickManager.TicksGame, carried = 0;
            bool jackUsed = false;
            while (Find.TickManager.TicksGame - start < 9000 && !(statue.Spawned && statue.Position == to))
            {
                Find.TickManager.DoSingleTick();
                if (transit.IsCarrying(statue) && transit.EntryFor(statue).carrier is Pawn puller && ++carried == 90)
                {
                    jackUsed = !jack.Spawned;
                    for (int i = 0; i < 60 && !statue.Spawned; i++)
                    {
                        Find.CameraDriver.SetRootPosAndSize(puller.Position.ToVector3Shifted(), 7f);
                        Find.TickManager.DoSingleTick();
                        puller.Drawer.tweener.ResetTweenedPosToRoot();
                        yield return 1;
                    }
                    CloseAll<Dialog_GiveName>();
                    foreach (int w in Shot(shot)) { yield return w; }
                }
            }
            Check(statue.Spawned && statue.Position == to && jackUsed, statue.def.defName + ": it was moved on the jack", (Find.TickManager.TicksGame - start) + " ticks");
            for (int i = 0; i < 100 && !jack.Spawned; i++) { TickFor(60); }
            if (!jack.Destroyed) { jack.Destroy(); }
        }

        /// <summary>
        /// The great bronze of the Anomaly DLC: it falls, its activity rises, study unlocks the call for reinforcements,
        /// and both damage and neglect make it send living bronzes against the colony, while it stays where it is.
        /// </summary>
        private static IEnumerable<int> BronzeSection(Map map, Pawn officer)
        {
            Section("Living bronze (Anomaly)");
            ThingDef bronzeDef = ThingDef.Named("ROCA_AwakeningBronze");
            PawnKindDef guard = PawnKindDef.Named("ROCA_LivingBronze");
            foreach (PawnKindDef k in new[] { guard, PawnKindDef.Named("ROCA_LivingBronze_Ally") })
            {
                GraphicData g = k.lifeStages[0].bodyGraphicData;
                Check(new[] { "_south", "_east", "_north" }.All(x => ContentFinder<Texture2D>.Get(g.texPath + x, false) != null && ContentFinder<Texture2D>.Get(g.maskPath + x, false) != null), k.defName + ": pictures and masks load");
            }
            Check(ContentFinder<Texture2D>.Get(bronzeDef.graphicData.texPath + "_m", false) != null, "The glow mask loads");
            Check(DefDatabase<EntityCodexEntryDef>.GetNamed("ROCA_LivingBronze").linkedThings.Count == 2, "It has an entry in the entity codex");

            // A clear field, away from the edge.
            CellRect Area(IntVec3 c) => CellRect.CenteredOn(c, 33, 25);
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 100, c => Area(c).ExpandedBy(3).Cells.All(x => x.InBounds(map) && !x.Fogged(map)), out IntVec3 center))
            {
                Check(false, "Living bronze: found room");
                yield break;
            }
            foreach (IntVec3 c in Area(center).Cells)
            {
                foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && t is not Pawn).ToList()) { t.Destroy(); }
                map.roofGrid.SetRoof(c, null);
                map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete);
            }
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + 11f - GenLocalDate.HourFloat(map)) % 24f * GenDate.TicksPerHour));

            // The incident: a skyfaller with the bronze in it, which lands with a letter.
            IncidentDef arrival = DefDatabase<IncidentDef>.GetNamed("ROCA_GreatBronzeArrival");
            Check(arrival.minAnomalyThreatLevel == 1 && arrival.earliestDay == 50 && arrival.targetTags.Contains(IncidentTargetTagDefOf.Map_PlayerHome), "The incident follows vanilla's obelisks", "from day " + arrival.earliestDay + ", chance " + arrival.baseChance);
            Check(arrival.Worker.TryExecute(new IncidentParms { target = map, forced = true }), "The incident fires");
            Skyfaller falling = map.listerThings.AllThings.OfType<Skyfaller>().FirstOrDefault(x => x.def.defName == "ROCA_AwakeningBronzeIncoming");
            Check(falling != null, "A bronze is falling");
            TickFor(766);
            Find.CameraDriver.SetRootPosAndSize(falling.Position.ToVector3Shifted() + new Vector3(0f, 0f, 3f), 14f);
            foreach (int w in Shot("79a_Bronze_Falling")) { yield return w; }
            int letters = Find.LetterStack.LettersListForReading.Count;
            TickFor(40);
            Building landed = map.listerThings.ThingsOfDef(bronzeDef).OfType<Building>().FirstOrDefault();
            Check(landed != null && Find.LetterStack.LettersListForReading.Any(l => l.Label.ToString().Contains(arrival.letterLabel)), "It has landed, with a letter", arrival.letterLabel);
            landed?.Destroy();

            // Study: the call opens only when all of it is done.
            Building Put(IntVec3 at) => (Building)GenSpawn.Spawn(ThingMaker.MakeThing(bronzeDef), at, map);
            Building bronze = Put(center);
            CompActivity activity = bronze.GetComp<CompActivity>();
            CompLivingBronze living = bronze.GetComp<CompLivingBronze>();
            CompBronzeSummonInteractor call = bronze.GetComp<CompBronzeSummonInteractor>();
            CompStudyUnlocks study = bronze.GetComp<CompStudyUnlocks>();
            Check(!living.StudyFinished && activity.IsDormant && activity.Props.Worker.GetChangeRatePerDay(bronze) > 0f, "Left alone, its activity rises", activity.Props.Worker.GetChangeRatePerDay(bronze).ToStringPercent() + " a day from " + activity.ActivityLevel.ToStringPercent());
            officer.Position = center + new IntVec3(4, 0, -4);
            officer.Notify_Teleported();
            officer.drafter.Drafted = false;
            for (int i = 0; i < 3; i++)
            {
                Check(!call.CanInteract(officer).Accepted && !call.CompGetGizmosExtra().Any(), "No call for reinforcements with " + i + " of 3 notes");
                AccessTools.Method(typeof(CompStudyUnlocks), "RegisterStudyLevel").Invoke(study, new object[] { officer, i });
            }
            Check(living.StudyFinished && call.CompGetGizmosExtra().Any() && call.CanInteract(officer).Reason == "ROCA_BronzeNoEnemies".Translate().RawText, "Studied in full: the call is there, but not without enemies", call.CanInteract(officer).Reason);
            Check(bronze.GetComps<CompInteractable>().ToList()[1] is CompObeliskDeactivationInteractor, "Vanilla's deactivation job finds its part");
            activity.SetActivity(0.6f);
            Check(!bronze.DeconstructibleBy(Faction.OfPlayer).Accepted || DebugSettings.godMode, "It cannot simply be deconstructed", "god mode " + DebugSettings.godMode);
            Select(bronze);
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 11f);
            foreach (int w in Shot("79b_Bronze_Studied")) { yield return w; }
            activity.SetActivity(0.1f);

            // The officer walks up and calls, with raiders on the map.
            List<Pawn> raiders = new List<Pawn>();
            for (int i = 0; i < 3; i++)
            {
                Pawn raider = PawnGenerator.GeneratePawn(PawnKindDefOf.Pirate, Find.FactionManager.FirstFactionOfDef(FactionDefOf.Pirate) ?? Find.FactionManager.RandomEnemyFaction());
                raider.equipment.DestroyAllEquipment();
                GenSpawn.Spawn(raider, center + new IntVec3(14, 0, -6 + i * 4), map);
                raider.stances.stunner.StunFor(100000, null, addBattleLog: false, showMote: false);
                raiders.Add(raider);
            }
            Check(call.CanInteract(officer).Accepted, "With raiders on the map reinforcements can be called", call.CanInteract(officer).Reason);
            call.OrderForceTarget(officer);
            Check(officer.CurJobDef == JobDefOf.InteractThing, "The officer goes to call", officer.CurJobDef?.defName);
            List<Pawn> Allies() => map.mapPawns.AllPawnsSpawned.Where(p => p.Faction == Faction.OfPlayer && p.TryGetComp<CompLivingBronzeBody>() != null).ToList();
            for (int i = 0; i < 40 && Allies().Count == 0; i++) { TickFor(30); }
            List<Pawn> allies = Allies();
            Check(allies.Count >= 2 && call.OnCooldown && !call.CanInteract(officer).Accepted, "Reinforcements came, and the call is on cooldown", allies.Count + " bronzes: " + string.Join(", ", allies.GroupBy(p => p.kindDef.defName).Select(g => g.Key + " x" + g.Count())));
            Check(allies.All(p => !p.HostileTo(Faction.OfPlayer) && raiders.All(e => p.HostileTo(e))), "They are on our side");
            if (allies.Count == 0) { yield break; }
            Select(allies[0]);
            Info("Inspect: " + allies[0].GetInspectString().Replace("\n", " | "));
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 13f);
            TickFor(90);
            foreach (int w in Shot("79c_Bronze_Allies")) { yield return w; }
            for (int i = 0; i < 150 && raiders.Any(e => !e.Dead && !e.Downed); i++) { TickFor(60); }
            Check(raiders.All(e => e.Dead || e.Downed), "They fight the raiders by themselves", string.Join(", ", raiders.Select(e => e.Dead ? "dead" : e.Downed ? "down" : "standing")));
            ThingDef smallDef = ThingDef.Named("ROCA_Statue_ChiangKaiShek");
            CompProperties_LivingBronzeBody bodyProps = guard.race.GetCompProperties<CompProperties_LivingBronzeBody>();
            float chance = bodyProps.remainsChance;
            Check(chance > 0f && chance < 1f && bodyProps.remains == smallDef, "Some of them may stay as the standing statue", chance.ToStringPercent());
            bodyProps.remainsChance = 1f;
            int before = Allies().Count;
            for (int i = 0; i < 20 && GenHostility.AnyHostileActiveThreatToPlayer(map); i++) { TickFor(60); }
            Check(!GenHostility.AnyHostileActiveThreatToPlayer(map), "No enemies are left on the map");
            Check(Allies().Count == before && before > 0, "They do not vanish the moment the last enemy falls", before + " still here");
            TickFor(720);
            List<Building> small = map.listerThings.ThingsOfDef(smallDef).OfType<Building>().ToList();
            Check(Allies().Count == 0 && small.Count == before && small.All(b => b.Faction == Faction.OfPlayer && b.TryGetComp<CompQuality>() != null && b.PaintColorDef == bodyProps.remainsPaint && b.DrawColor == bodyProps.remainsPaint.color), "With nobody left to fight they are gone; here each stayed as a bronze-coloured standing statue", small.Count + " statues, " + small.FirstOrDefault()?.Label);
            bodyProps.remainsChance = 0f;
            List<Pawn> more = new List<Pawn>();
            for (int i = 0; i < 2; i++)
            {
                Pawn p = PawnGenerator.GeneratePawn(PawnKindDef.Named("ROCA_LivingBronze_Ally"), Faction.OfPlayer);
                GenSpawn.Spawn(p, center + new IntVec3(-4 - i * 2, 0, -4), map);
                p.GetComp<CompLivingBronzeBody>().StayUntil(Find.TickManager.TicksGame + 30000);
                more.Add(p);
            }
            allies = more;
            int shards = map.listerThings.ThingsOfDef(ThingDefOf.Shard).Count;
            allies[0].Kill(null);
            Check(map.listerThings.ThingsOfDef(ThingDefOf.Shard).Count == shards && allies[0].Corpse == null, "A fallen ally leaves no shard and no corpse");
            foreach (Pawn p in Allies()) { p.GetComp<CompLivingBronzeBody>().StayUntil(Find.TickManager.TicksGame + 5); }
            TickFor(70);
            Check(Allies().Count == 0 && bronze.Spawned && map.listerThings.ThingsOfDef(smallDef).Count == small.Count, "The rest teleports away, also when its time is up, and the great bronze stays");
            bodyProps.remainsChance = chance;
            foreach (int w in MoveByJack(map, officer, small[0], center + new IntVec3(-9, 0, 2), "79f_Bronze_PalletJack")) { yield return w; }
            foreach (Building b in small) { b.Destroy(); }
            Building standing = (Building)GenSpawn.Spawn(ThingMaker.MakeThing(ThingDef.Named("ROCA_Statue_ChiangKaiShek"), ThingDefOf.Steel), center + new IntVec3(-9, 0, 9), map, Rot4.South);
            standing.SetFaction(Faction.OfPlayer);
            Check(standing.Graphic is Graphic_MultiUpright, "A statue stays upright on a cart", standing.Graphic.GetType().Name);
            foreach (int w in MoveByJack(map, officer, standing, center + new IntVec3(-9, 0, -5), "79g_Statue_PalletJack_South")) { yield return w; }
            standing.Destroy();
            foreach (Pawn e in raiders.Where(e => !e.Destroyed)) { e.Destroy(); }

            // Damage: attacked until it awakens.
            bool Hostile(Pawn p) => p.Faction == Faction.OfEntities && p.TryGetComp<CompLivingBronzeBody>() != null;
            letters = Find.LetterStack.LettersListForReading.Count;
            float dealt = 0f;
            while (!living.Activated && !bronze.Destroyed && dealt < 20000f)
            {
                bronze.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 50f, 0f, -1f, officer));
                dealt += 50f;
            }
            Check(living.Activated && bronze.Spawned && Find.LetterStack.LettersListForReading.Count > letters, "Attacked, it awakens before it breaks", dealt + " damage, " + bronze.HitPoints + " of " + bronze.MaxHitPoints + " left");
            int due = Field<int>(living, "guardsLeft");
            Thing saved = bronze, loaded = null;
            string path = Path.Combine(GenFilePaths.SaveDataFolderPath, "bronze_roundtrip.xml");
            Scribe.saver.InitSaving(path, "test");
            Scribe_Deep.Look(ref saved, "t");
            Scribe.saver.FinalizeSaving();
            Scribe.loader.InitLoading(path);
            Scribe_Deep.Look(ref loaded, "t");
            Scribe.loader.FinalizeLoading();
            File.Delete(path);
            CompLivingBronze again = loaded.TryGetComp<CompLivingBronze>();
            Check(again.Activated && again.StudyFinished && Field<int>(again, "guardsLeft") == due, "A save keeps the awakening and the study", Field<int>(again, "guardsLeft") + " to come");
            officer.Position = center + new IntVec3(-15, 0, -10);
            officer.Notify_Teleported();
            for (int i = 0; i < 40 && !map.mapPawns.AllPawnsSpawned.Any(Hostile); i++) { TickFor(10); }
            Check(bronze.Spawned && map.mapPawns.AllPawnsSpawned.Any(Hostile), "Smaller bronzes appear first", due + " due at " + StorytellerUtility.DefaultThreatPointsNow(map).ToString("0") + " points");
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 13f);
            foreach (int w in Shot("79d_Bronze_Awakening")) { yield return w; }
            List<Pawn> attackers = null;
            for (int i = 0; i < 200 && living.Activated; i++) { TickFor(10); }
            attackers = map.mapPawns.AllPawnsSpawned.Where(Hostile).ToList();
            Check(bronze.Spawned && !living.Activated && activity.IsDormant && activity.ActivityLevel < 0.05f && attackers.Count == due, "All are out: the great bronze stays and its activity starts over", attackers.Count + " bronzes, activity " + activity.ActivityLevel.ToStringPercent());
            Check(attackers.All(p => p.GetLord()?.LordJob is LordJob_AssaultColony && p.HostileTo(Faction.OfPlayer)) && attackers.Select(p => p.GetLord()).Distinct().Count() == 1, "They attack the colony together");
            IntVec3 from = attackers[0].Position;
            TickFor(150);
            foreach (int w in Shot("79e_Bronze_Attack")) { yield return w; }
            Check(attackers[0].Position != from, "They walk", attackers[0].CurJobDef?.defName);
            attackers[0].Position = officer.Position + IntVec3.East * 2;
            attackers[0].Notify_Teleported();
            float health = officer.health.summaryHealth.SummaryHealthPercent;
            officer.stances.stunner.StunFor(900, null, addBattleLog: false, showMote: false);
            for (int i = 0; i < 30 && officer.health.summaryHealth.SummaryHealthPercent >= health && !officer.Dead; i++) { TickFor(30); }
            Check(officer.Dead || officer.health.summaryHealth.SummaryHealthPercent < health, "A living bronze hits a colonist", officer.health.summaryHealth.SummaryHealthPercent.ToStringPercent());
            foreach (Pawn p in map.mapPawns.AllPawnsSpawned.Where(Hostile).ToList()) { p.Destroy(); }

            // Neglect: activity fills up by itself, and the same bronze awakens a second time.
            activity.SetActivity(0.999f);
            for (int i = 0; i < 60 && !living.Activated; i++) { TickFor(10); }
            Check(living.Activated, "Neglected, the same bronze awakens again");
            TickFor(200);
            Check(!map.mapPawns.AllPawnsSpawned.Any(Hostile), "It warms up again before anyone comes");
            for (int i = 0; i < 200 && living.Activated; i++) { TickFor(10); }
            Check(bronze.Spawned && !living.Activated && map.mapPawns.AllPawnsSpawned.Count(Hostile) >= 2, "And sends another group");
            foreach (Pawn p in map.mapPawns.AllPawnsSpawned.Where(Hostile).ToList()) { p.Destroy(); }
            bronze.Destroy();

            // Deactivated: nothing more to call and nothing to fear.
            Building off = Put(center);
            off.GetComp<CompActivity>().Deactivate();
            off.GetComp<CompActivity>().SetActivity(1f);
            TickFor(300);
            Check(off.Spawned && !off.GetComp<CompLivingBronze>().Activated && !off.GetComp<CompBronzeSummonInteractor>().CanInteract(officer).Accepted, "Deactivated, it stays a statue");
            off.Destroy();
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
            ThingDef[] outfit = { DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_FieldUniform"), DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_TacVest"), pouch };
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

        /// <summary>Every gun with its own art: held by a drafted colonist, and lying on the ground to the right.</summary>
        private static IEnumerable<int> GunArtSection(Map map)
        {
            Section("Gun art");
            string[] guns =
            {
                "ROCA_T91AR", "ROCA_T91AR_Bayonet", "ROCA_T91AR_UBGL", "ROCA_T91SAR",
                "ROCA_T65AR", "ROCA_T65AR_Bayonet", "ROCA_XT98SR", "ROCA_T93K1SR",
                "ROCA_XT107SMG", "ROCA_T75K2HG", "ROCA_M72Rocket",
                "ROCA_T57R", "ROCA_T77SMG", "ROCA_Kestrel", "ROCA_KestrelII", "ROCA_XT68AR",
            };
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 100, c => CellRect.CenteredOn(c, 19, 9).Cells.All(x => x.InBounds(map) && !x.Fogged(map)), out IntVec3 center))
            {
                Check(false, "Guns: found room");
                yield break;
            }
            foreach (IntVec3 c in CellRect.CenteredOn(center, 19, 9).Cells)
            {
                foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && t is not Pawn).ToList()) { t.Destroy(); }
            }
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + 12f - GenLocalDate.HourFloat(map)) % 24f * GenDate.TicksPerHour));
            // T57 and T77 in the supply requisition: who gets them, and from which cooperation level.
            string IssuedBy(string gun) => string.Join(",", ROCA_UnitTypeDef.Ordered.SelectMany(u => u.supplySlots.SelectMany(s => s.items.Where(x => x.thingDef.defName == gun).Select(x => u.defName + "/" + s.key + x.minCooperationLevel))));
            Check(IssuedBy("ROCA_T57R") == "ROCA_Unit_Infantry/Rifle3,ROCA_Unit_Recon/Rifle2,ROCA_Unit_Guard/Rifle3", "Guns: the T57 is issued to infantry, garrison and reconnaissance", IssuedBy("ROCA_T57R"));
            Check(IssuedBy("ROCA_T77SMG") == "ROCA_Unit_Mortar/Rifle3,ROCA_Unit_MilitaryPolice/Rifle4", "Guns: the T77 is issued to mortar crews and military police", IssuedBy("ROCA_T77SMG"));
            Check(IssuedBy("ROCA_XT68AR") == "ROCA_Unit_SpecialForces/Rifle5", "Guns: the XT68 is issued to special forces", IssuedBy("ROCA_XT68AR"));
            List<Thing> placed = new List<Thing>();
            for (int i = 0; i < guns.Length; i++)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamed(guns[i]);
                Check(ContentFinder<Texture2D>.Get(def.graphicData.texPath, false) != null, "Guns: " + guns[i] + " texture loads", def.graphicData.texPath);
                Check(def.Verbs[0].defaultProjectile != null && DefDatabase<RecipeDef>.AllDefs.Any(r => r.ProducedThingDef == def), "Guns: " + guns[i] + " has a projectile and a recipe");
                int col = i % 4, row = i / 4;
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer, mustBeCapableOfViolence: true));
                p.equipment.DestroyAllEquipment();
                p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(def));
                GenSpawn.Spawn(p, center + new IntVec3(-8 + col * 2, 0, 3 - row * 2), map);
                p.playerSettings.hostilityResponse = HostilityResponseMode.Ignore;
                p.drafter.Drafted = true;
                placed.Add(p);
                placed.Add(GenSpawn.Spawn(ThingMaker.MakeThing(def), center + new IntVec3(1 + col * 2, 0, 3 - row * 2), map));
            }
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 6f);
            foreach (int w in Shot("26_Guns")) { yield return w; }
            foreach (Thing t in placed.Where(t => !t.Destroyed)) { t.Destroy(); }
        }

        /// <summary>The liaison transport beside the vanilla imperial shuttle, then landing and taking off with its fans turning.</summary>
        private static IEnumerable<int> TransportArtSection(Map map)
        {
            Section("Liaison transport art");
            TransportShipDef shipDef = DefDatabase<TransportShipDef>.GetNamed("ROCA_Ship_LiaisonTransport");
            string parked = shipDef.shipThing.graphicData.texPath, flying = shipDef.arrivingSkyfaller.graphicData.texPath;
            Check(new[] { parked, flying }.All(t => new[] { "_north", "_south", "_east" }.All(s => ContentFinder<Texture2D>.Get(t + s, false) != null)) && parked != flying && shipDef.leavingSkyfaller.graphicData.texPath == flying,
                "Transport: standing and flying pictures load", parked + ", " + flying);
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 100, c => CellRect.CenteredOn(c, 27, 17).Cells.All(x => x.InBounds(map) && !x.Fogged(map)), out IntVec3 center))
            {
                Check(false, "Transport: found room");
                yield break;
            }
            foreach (IntVec3 c in CellRect.CenteredOn(center, 27, 17).Cells)
            {
                foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && t is not Pawn).ToList()) { t.Destroy(); }
                map.roofGrid.SetRoof(c, null);
            }
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + 12f - GenLocalDate.HourFloat(map)) % 24f * GenDate.TicksPerHour));
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 9f);
            List<Thing> placed = new List<Thing>();
            ThingDef imperial = DefDatabase<ThingDef>.GetNamedSilentFail("Shuttle");
            if (imperial != null) { placed.Add(GenSpawn.Spawn(ThingMaker.MakeThing(imperial), center + new IntVec3(6, 0, 0), map)); }
            Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer));
            GenSpawn.Spawn(p, center + new IntVec3(0, 0, -2), map);
            p.drafter.Drafted = true;
            placed.Add(p);

            TransportShip ship = TransportShipMaker.MakeTransportShip(shipDef, null, null);
            ship.shipThing.Rotation = Rot4.East;
            ship.AddJob(ShipJobMaker.MakeShipJob(ShipJobDefOf.WaitForever));
            ship.ArriveAt(center + new IntVec3(-6, 0, 0), map.Parent);
            ship.Start();
            Skyfaller Falling(ThingDef def) => map.listerThings.ThingsOfDef(def).OfType<Skyfaller>().FirstOrDefault();
            Skyfaller arriving = Falling(shipDef.arrivingSkyfaller);
            Check(arriving != null, "Transport: it flies in");
            for (int i = 0; i < 600 && arriving != null && arriving.Spawned && arriving.ticksToImpact > 25; i++) { TickFor(1); }
            foreach (int w in Shot("26a_Transport_Landing")) { yield return w; }
            for (int i = 0; i < 600 && !ship.shipThing.Spawned; i++) { TickFor(1); }
            TickFor(60);
            Check(ship.shipThing.Spawned, "Transport: it stands on the ground");
            foreach (int w in Shot("26b_Transport_Parked")) { yield return w; }
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 24f);
            foreach (int w in Shot("26c_Transport_Far")) { yield return w; }
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 9f);
            Find.Selector.Select(ship.shipThing);
            foreach (int w in Shot("26d_Transport_Selected")) { yield return w; }
            Find.Selector.ClearSelection();
            ship.ForceJob(ShipJobDefOf.FlyAway);
            for (int i = 0; i < 300 && Falling(shipDef.leavingSkyfaller) == null; i++) { TickFor(1); }
            Check(Falling(shipDef.leavingSkyfaller) != null, "Transport: it takes off");
            TickFor(18);
            foreach (int w in Shot("26e_Transport_Takeoff")) { yield return w; }
            TickFor(600);
            Check(ship.shipThing.Destroyed || !ship.shipThing.Spawned, "Transport: it is gone");
            foreach (Thing t in placed.Where(t => !t.Destroyed)) { t.Destroy(); }
            placed.Clear();

            // One transport from each side, all at once: each flies in and out the way it faces.
            Rot4[] sides = { Rot4.North, Rot4.South, Rot4.East, Rot4.West };
            int[] at = { -11, -5, 2, 10 };
            List<TransportShip> ships = new List<TransportShip>();
            for (int i = 0; i < sides.Length; i++)
            {
                TransportShip turned = TransportShipMaker.MakeTransportShip(shipDef, null, null);
                turned.shipThing.Rotation = sides[i];
                turned.AddJob(ShipJobMaker.MakeShipJob(ShipJobDefOf.WaitForever));
                turned.ArriveAt(center + new IntVec3(at[i], 0, 0), map.Parent);
                ships.Add(turned);
            }
            // How far the ship is ahead of (+) or behind (-) its landing spot, and how far off to the side.
            (float ahead, float aside) Away(Skyfaller s)
            {
                Vector3 d = s.DrawPos - s.Position.ToVector3Shifted(), f = s.Rotation.FacingCell.ToVector3();
                return (d.x * f.x + d.z * f.z, Mathf.Abs(d.x * f.z - d.z * f.x));
            }
            string Where(List<Skyfaller> all) => string.Join(" ", all.Select(s => s.Rotation.ToStringHuman() + Away(s)));
            List<Skyfaller> All(ThingDef def) => map.listerThings.ThingsOfDef(def).OfType<Skyfaller>().ToList();
            List<Skyfaller> down = All(shipDef.arrivingSkyfaller);
            Check(down.Count == 4 && down.Select(s => s.Rotation).ToHashSet().SetEquals(sides) && down.All(s => Away(s).ahead < -5f && (s.Rotation.IsHorizontal || Away(s).aside < 0.1f)), "Transport: each flies in from behind", Where(down));
            // They would land after 200 to 250 ticks: side by side for the picture.
            int together = down.Min(s => s.ticksToImpact);
            foreach (Skyfaller s in down) { s.ticksToImpact = together; }
            for (int i = 0; i < 600 && down.Any(s => s.Spawned && s.ticksToImpact > 25); i++) { TickFor(1); }
            foreach (int w in Shot("26f_Transport_RotationsLanding")) { yield return w; }
            for (int i = 0; i < 600 && ships.Any(s => !s.shipThing.Spawned); i++) { TickFor(1); }
            TickFor(60);
            for (int i = 0; i < sides.Length; i++)
            {
                Thing t = ships[i].shipThing;
                CellRect rect = t.Spawned ? t.OccupiedRect() : CellRect.Empty;
                Check(t.Spawned && t.Rotation == sides[i] && t.Position == center + new IntVec3(at[i], 0, 0) && rect.Width == (sides[i].IsHorizontal ? 5 : 3) && rect.Height == (sides[i].IsHorizontal ? 3 : 5),
                    "Transport: stands facing " + sides[i].ToStringHuman(), t.Rotation.ToStringHuman() + " " + rect);
            }
            foreach (int w in Shot("26g_Transport_Rotations")) { yield return w; }
            foreach (TransportShip s in ships) { s.ForceJob(ShipJobDefOf.FlyAway); }
            for (int i = 0; i < 300 && All(shipDef.leavingSkyfaller).Count < 4; i++) { TickFor(1); }
            List<Skyfaller> up = All(shipDef.leavingSkyfaller);
            // It lifts off slowly: give it time to get clear, but not to leave the map.
            for (int i = 0; i < 200 && up.Any(s => s.Spawned && Away(s).ahead < 3f); i++) { TickFor(1); yield return 1; }
            foreach (int w in Shot("26h_Transport_RotationsTakeoff")) { yield return w; }
            Check(up.Count == 4 && up.Select(s => s.Rotation).ToHashSet().SetEquals(sides) && up.All(s => Away(s).ahead > 3f && Away(s).aside < Away(s).ahead), "Transport: each leaves the way it faces", Where(up));
            TickFor(600);
            Check(ships.All(s => s.shipThing.Destroyed || !s.shipThing.Spawned), "Transport: all four are gone");

            // The landing spots the quests ask for: free ground under the turned ship, and every direction gets used.
            HashSet<Rot4> used = new HashSet<Rot4>();
            List<string> blocked = new List<string>();
            for (int i = 0; i < 24; i++)
            {
                IntVec3 cell = ROCALandingSpots.Find(map, shipDef.shipThing.Size, IntVec3.Invalid, out Rot4 facing);
                used.Add(facing);
                CellRect rect = GenAdj.OccupiedRect(cell, facing, shipDef.shipThing.Size);
                if (!rect.InBounds(map) || rect.Cells.Any(c => c.GetEdifice(map) != null || c.Roofed(map) || c.GetThingList(map).Any(t => t.def.category == ThingCategory.Item))) { blocked.Add(cell + " " + facing.ToStringHuman()); }
            }
            Check(blocked.Count == 0, "Transport: landing spots are free under the turned ship", string.Join("; ", blocked));
            Check(used.Count == 4, "Transport: it may land facing any side", string.Join(", ", used.Select(u => u.ToStringHuman())));
        }

        /// <summary>The blue canteen version of the liaison transport: lands, stands and leaves in all four directions, beside the green one.</summary>
        private static IEnumerable<int> CanteenArtSection(Map map)
        {
            Section("Canteen transport art");
            TransportShipDef canteen = DefDatabase<TransportShipDef>.GetNamed("ROCA_Ship_CanteenTransport"), liaison = DefDatabase<TransportShipDef>.GetNamed("ROCA_Ship_LiaisonTransport");
            string parked = canteen.shipThing.graphicData.texPath, flying = canteen.arrivingSkyfaller.graphicData.texPath;
            Check(new[] { parked, flying }.All(t => new[] { "_north", "_south", "_east" }.All(s => ContentFinder<Texture2D>.Get(t + s, false) != null)) && parked != flying && canteen.leavingSkyfaller.graphicData.texPath == flying,
                "Canteen: standing and flying pictures load", parked + ", " + flying);
            Check(liaison.shipThing.graphicData.texPath != parked && liaison.arrivingSkyfaller.graphicData.texPath != flying, "Canteen: the liaison transport keeps its own pictures", liaison.shipThing.graphicData.texPath);
            Check(canteen.shipThing.GetCompProperties<CompProperties_Shuttle>().shipDef == canteen && canteen.shipThing.comps.Count == liaison.shipThing.comps.Count && canteen.shipThing.size == liaison.shipThing.size
                && canteen.arrivingSkyfaller.thingClass == typeof(LiaisonTransportIncoming) && canteen.leavingSkyfaller.thingClass == typeof(LiaisonTransportLeaving) && canteen.worldObject != liaison.worldObject,
                "Canteen: otherwise the same aircraft, and it flies on as itself", string.Join(", ", canteen.shipThing.comps.Select(c => c.GetType().Name)));
            Check(canteen.shipThing.label != liaison.shipThing.label && canteen.shipThing.description != liaison.shipThing.description && canteen.worldObject.description != liaison.worldObject.description, "Canteen: has its own texts", canteen.shipThing.LabelCap + ": " + canteen.shipThing.description);
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 100, c => CellRect.CenteredOn(c, 35, 17).Cells.All(x => x.InBounds(map) && !x.Fogged(map)), out IntVec3 center))
            {
                Check(false, "Canteen: found room");
                yield break;
            }
            foreach (IntVec3 c in CellRect.CenteredOn(center, 35, 17).Cells)
            {
                foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && t is not Pawn).ToList()) { t.Destroy(); }
                map.roofGrid.SetRoof(c, null);
            }
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + 12f - GenLocalDate.HourFloat(map)) % 24f * GenDate.TicksPerHour));
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 9f);
            Rot4[] sides = { Rot4.North, Rot4.South, Rot4.East, Rot4.West };
            int[] at = { -11, -5, 2, 10 };
            List<TransportShip> ships = new List<TransportShip>();
            for (int i = 0; i < sides.Length; i++)
            {
                TransportShip ship = TransportShipMaker.MakeTransportShip(canteen, null, null);
                ship.shipThing.Rotation = sides[i];
                ship.AddJob(ShipJobMaker.MakeShipJob(ShipJobDefOf.WaitForever));
                ship.ArriveAt(center + new IntVec3(at[i], 0, 0), map.Parent);
                ships.Add(ship);
            }
            List<Skyfaller> All(ThingDef def) => map.listerThings.ThingsOfDef(def).OfType<Skyfaller>().ToList();
            List<Skyfaller> down = All(canteen.arrivingSkyfaller);
            Check(down.Count == 4, "Canteen: four fly in", down.Count.ToString());
            foreach (Skyfaller s in down) { s.ticksToImpact = 200; }
            for (int i = 0; i < 600 && down.Any(s => s.Spawned && s.ticksToImpact > 25); i++) { TickFor(1); }
            foreach (int w in Shot("26i_Canteen_Landing")) { yield return w; }
            for (int i = 0; i < 600 && ships.Any(s => !s.shipThing.Spawned); i++) { TickFor(1); }
            TickFor(60);
            Check(ships.Select((s, i) => s.shipThing.Spawned && s.shipThing.Rotation == sides[i]).All(b => b), "Canteen: all stand the way they were sent");
            foreach (int w in Shot("26j_Canteen_Parked")) { yield return w; }
            Find.CameraDriver.SetRootPosAndSize((center + new IntVec3(5, 0, 0)).ToVector3Shifted(), 6f);
            Pawn customer = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer));
            GenSpawn.Spawn(customer, center + new IntVec3(3, 0, -2), map);
            customer.drafter.Drafted = true;
            foreach (int w in Shot("26k_Canteen_Close")) { yield return w; }
            customer.Destroy();
            foreach (TransportShip s in ships) { s.ForceJob(ShipJobDefOf.FlyAway); }
            for (int i = 0; i < 300 && All(canteen.leavingSkyfaller).Count < 4; i++) { TickFor(1); }
            Check(All(canteen.leavingSkyfaller).Count == 4, "Canteen: all four take off");
            TickFor(600);
            Check(ships.All(s => s.shipThing.Destroyed || !s.shipThing.Spawned), "Canteen: all four are gone");
        }

        /// <summary>The canteen transport as a visiting trader: when it comes, what the menu offers, buying and selling, saving, leaving, being shot down.</summary>
        private static IEnumerable<int> CanteenTradeSection(Map map, Pawn officer)
        {
            Section("Canteen transport visit");
            IncidentDef visit = DefDatabase<IncidentDef>.GetNamed("ROCA_CanteenArrival");
            TransportShipDef def = DefDatabase<TransportShipDef>.GetNamed("ROCA_Ship_CanteenTransport");
            IncidentParms parms = StorytellerUtility.DefaultParmsNow(visit.category, map);
            parms.forced = true; // skips the storyteller's day and refire limits, not the worker's own conditions
            bool CanCome() { TickFor(1); return visit.Worker.CanFireNow(parms); } // the answer is kept for the tick
            Thing Ship() => map.listerThings.ThingsOfDef(def.shipThing).FirstOrDefault();
            bool Land() { for (int i = 0; i < 1500 && Ship() == null; i++) { TickFor(1); } TickFor(5); return Ship() != null; }
            int OnMap(ThingDef d) => map.listerThings.ThingsOfDef(d).Sum(t => t.stackCount);

            Check(visit.category.defName == "FactionArrival" && visit.baseChance > 0f && visit.TargetAllowed(map), "Visit: the storyteller can pick it for a colony", visit.baseChance + ", from day " + visit.earliestDay + ", every " + visit.minRefireDays + " days at most");
            Check(CanCome(), "Visit: it can come in peace");
            Pawn raider = PawnGenerator.GeneratePawn(PawnKindDefOf.Pirate, Find.FactionManager.FirstFactionOfDef(FactionDefOf.Pirate) ?? Find.FactionManager.RandomEnemyFaction());
            GenSpawn.Spawn(raider, CellFinder.RandomClosewalkCellNear(officer.Position, map, 25, c => !c.Fogged(map)), map);
            Check(!CanCome(), "Visit: it stays away while enemies are about", "pirates in this world: " + (Find.FactionManager.FirstFactionOfDef(FactionDefOf.Pirate) != null) + ", raider of " + (raider.Faction?.def.defName ?? "no faction"));
            raider.Destroy();
            Check(CanCome(), "Visit: it can come once they are gone");

            officer.jobs.StopAll();
            officer.drafter.Drafted = false;
            Thing silver = ThingMaker.MakeThing(ThingDefOf.Silver);
            silver.stackCount = 400;
            GenPlace.TryPlaceThing(silver, officer.Position, map, ThingPlaceMode.Near);
            Thing chocolate = ThingMaker.MakeThing(ThingDefOf.Chocolate);
            chocolate.stackCount = 10;
            GenPlace.TryPlaceThing(chocolate, officer.Position, map, ThingPlaceMode.Near);
            foreach (IntVec3 c in GenRadial.RadialCellsAround(officer.Position, 8f, true).Where(c => c.InBounds(map))) { map.areaManager.Home[c] = true; }
            map.wealthWatcher.ForceRecount();
            float wealth = map.wealthWatcher.WealthItems;

            int letters = Find.LetterStack.LettersListForReading.Count;
            Check(visit.Worker.TryExecute(parms), "Visit: it comes");
            Letter letter = Find.LetterStack.LettersListForReading.LastOrDefault();
            Check(Find.LetterStack.LettersListForReading.Count == letters + 1 && letter is ChoiceLetter { Text: var body } && !body.RawText.Contains("{"), "Visit: a letter announces it", (letter as ChoiceLetter)?.Label.RawText + ": " + (letter as ChoiceLetter)?.Text.RawText.Replace("\n", " / "));
            Check(!CanCome(), "Visit: no second one while the first is on its way");
            Check(Land(), "Visit: it lands");
            Thing canteen = Ship();
            if (canteen == null) { yield break; }
            CompROCACanteen comp = canteen.TryGetComp<CompROCACanteen>();
            TransportShip ship = comp.shipParent;
            Check(canteen.TryGetComp<CompShuttle>() == comp && ship?.ShuttleComp == comp && ship.TransporterComp is CompROCACanteenHold, "Visit: the ship finds its own comps");
            Check(ship.curJob is ShipJob_WaitTime { duration: 30000 } && comp.CanTradeNow, "Visit: open for twelve hours", canteen.GetInspectString().Replace("\n", " / "));
            Check(!CanCome(), "Visit: no second one while the first is here");
            List<ThingDef> want = comp.TraderKind.stockGenerators.Select(g => DefDatabase<ThingDef>.AllDefs.Single(g.HandlesThingDef)).ToList();
            Check(want.All(d => comp.Goods.Any(g => g.def == d)) && comp.Goods.Where(g => g.def != ThingDefOf.Silver).All(g => g.def.IsIngestible || g.def == ThingDefOf.Chemfuel || g.def == ThingDefOf.MedicineIndustrial) && want.Contains(ThingDefOf.Chemfuel) && want.Contains(ThingDefOf.MedicineIndustrial), "Visit: food, drink, chemfuel and medicine aboard", string.Join(", ", comp.Goods.Select(g => g.LabelCap)));
            map.wealthWatcher.ForceRecount();
            Check(Math.Abs(map.wealthWatcher.WealthItems - wealth) < 1f, "Visit: its goods do not count as ours", wealth + " -> " + map.wealthWatcher.WealthItems);
            Check(!canteen.GetGizmos().OfType<Command>().Any(g => g.defaultLabel == "CommandSendShuttle".Translate() || g is Command_LoadToTransporter) && canteen.def.inspectorTabs.NullOrEmpty(), "Visit: no loading or launching", string.Join(", ", canteen.GetGizmos().OfType<Command>().Select(g => g.defaultLabel)));

            Find.CameraDriver.SetRootPosAndSize(canteen.DrawPos, 9f);
            CloseAll<Dialog_NodeTree>();
            Find.Selector.ClearSelection();
            Find.Selector.Select(canteen, false, false);
            foreach (int w in Shot("26l_Canteen_Open")) { yield return w; }
            Find.Selector.ClearSelection();

            string trade = "TradeWith".Translate(canteen.LabelShort), board = "EnterShuttle".Translate();
            List<FloatMenuOption> menu = FloatMenuMakerMap.GetOptions(new List<Pawn> { officer }, canteen.DrawPos, out _);
            FloatMenuOption offer = menu.FirstOrDefault(o => o.Label.StartsWith(trade));
            Check(offer is { Disabled: false } && !menu.Any(o => o.Label.StartsWith(board)), "Visit: the menu offers to trade, not to board", string.Join(", ", menu.Select(o => o.Label)));
            for (int i = 0; i < 80; i++)
            {
                Pawn silent = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
                if (!silent.skills.GetSkill(SkillDefOf.Social).TotallyDisabled) { silent.Destroy(); continue; }
                GenSpawn.Spawn(silent, officer.Position, map);
                FloatMenuOption refused = comp.CompFloatMenuOptions(silent).Single();
                Check(refused.Disabled && refused.Label.StartsWith("CannotTrade".Translate().RawText), "Visit: someone who cannot talk to people cannot trade", refused.Label);
                silent.Destroy();
                break;
            }
            offer?.action();
            Check(officer.CurJobDef == ROCA_Canteen_DefOf.ROCA_TradeWithCanteen, "Visit: the officer walks over", officer.CurJob?.GetReport(officer));
            for (int i = 0; i < 6000 && Find.WindowStack.WindowOfType<Dialog_Trade>() == null; i++) { TickFor(1); }
            Dialog_Trade dialog = Find.WindowStack.WindowOfType<Dialog_Trade>();
            Check(dialog != null && officer.Position.AdjacentTo8WayOrInside(canteen), "Visit: the trade screen opens at the counter");
            if (dialog != null)
            {
                Tradeable Row(ThingDef d) => TradeSession.deal.AllTradeables.First(t => t.ThingDef == d);
                Row(ThingDefOf.MealFine).AdjustTo(3);
                Row(ThingDefOf.Beer).AdjustTo(5);
                Row(ThingDefOf.Chemfuel).AdjustTo(20);
                Row(ThingDefOf.MedicineIndustrial).AdjustTo(2);
                Row(ThingDefOf.Chocolate).AdjustTo(-4);
                TradeSession.deal.UpdateCurrencyCount();
                foreach (int w in Shot("26m_Canteen_Trade")) { yield return w; }
                int ours = OnMap(ThingDefOf.Silver), theirs = comp.Goods.Where(g => g.def == ThingDefOf.Silver).Sum(g => g.stackCount), meals = OnMap(ThingDefOf.MealFine), beer = OnMap(ThingDefOf.Beer), sweets = OnMap(ThingDefOf.Chocolate), fuel = OnMap(ThingDefOf.Chemfuel), medicine = OnMap(ThingDefOf.MedicineIndustrial);
                int price = -TradeSession.deal.CurrencyTradeable.CountToTransfer;
                bool done = TradeSession.deal.TryExecute(out bool traded);
                Check(done && traded && price > 0 && OnMap(ThingDefOf.Silver) == ours - price && comp.Goods.Where(g => g.def == ThingDefOf.Silver).Sum(g => g.stackCount) == theirs + price, "Visit: the silver changes hands", price + " silver");
                Check(OnMap(ThingDefOf.MealFine) == meals + 3 && OnMap(ThingDefOf.Beer) == beer + 5 && OnMap(ThingDefOf.Chocolate) == sweets - 4, "Visit: so do the goods, both ways", OnMap(ThingDefOf.MealFine) + " meals, " + OnMap(ThingDefOf.Beer) + " beer, " + OnMap(ThingDefOf.Chocolate) + " chocolate");
                Check(OnMap(ThingDefOf.Chemfuel) == fuel + 20 && OnMap(ThingDefOf.MedicineIndustrial) == medicine + 2, "Visit: chemfuel and medicine can be bought", OnMap(ThingDefOf.Chemfuel) + " chemfuel, " + OnMap(ThingDefOf.MedicineIndustrial) + " medicine");
                Check(map.listerThings.ThingsOfDef(ThingDefOf.MealFine).Any(t => t.Position.InHorDistOf(officer.Position, 4f)), "Visit: handed over beside the customer");
                CloseAll<Dialog_Trade>();
            }

            string path = Path.Combine(GenFilePaths.SaveDataFolderPath, "canteen_roundtrip.xml");
            string Goods(CompROCACanteen c) => string.Join(", ", c.Goods.Select(g => g.def.defName + " " + g.stackCount));
            Thing thing = canteen;
            TransportShip craft = ship;
            Scribe.saver.InitSaving(path, "test");
            Scribe_Deep.Look(ref thing, "canteen");
            Scribe_Deep.Look(ref craft, "ship");
            Scribe.saver.FinalizeSaving();
            Thing readThing = null;
            TransportShip readCraft = null;
            Scribe.loader.InitLoading(path);
            Scribe_Deep.Look(ref readThing, "canteen");
            Scribe_Deep.Look(ref readCraft, "ship");
            Scribe.loader.FinalizeLoading();
            CompROCACanteen read = readThing.TryGetComp<CompROCACanteen>();
            Check(Goods(read) == Goods(comp) && read.RandomPriceFactorSeed == comp.RandomPriceFactorSeed && comp.RandomPriceFactorSeed > 0 && read.shipParent == readCraft && readCraft.curJob is ShipJob_WaitTime, "Visit: saved and loaded with its goods and prices", Goods(read));

            ((ShipJob_WaitTime)ship.curJob).duration = 10; // its time is up
            TickFor(30);
            Check(Ship() == null && map.listerThings.ThingsOfDef(def.leavingSkyfaller).Count == 1, "Visit: it takes off when its time is up");
            TickFor(600);
            Check(canteen.Destroyed && !comp.Goods.Any() && !comp.CanTradeNow, "Visit: it is gone with its goods");

            Check(CanCome() && visit.Worker.TryExecute(parms) && Land(), "Visit: another one comes later");
            int food = OnMap(ThingDefOf.Chocolate) + OnMap(ThingDefOf.Beer);
            Ship()?.Kill();
            TickFor(5);
            Check(Ship() == null && OnMap(ThingDefOf.Chocolate) + OnMap(ThingDefOf.Beer) == food, "Visit: shot up, its goods burn with it");
        }

        /// <summary>Gear worn on the back: five body types (columns) in four rotations (rows), over the BDU and the vest.</summary>
        /// <summary>The danger labels on storage cargo do what they say, and the liquid cargo in all directions.</summary>
        private static IEnumerable<int> HazardSection(Map map)
        {
            Section("Dangerous storage cargo");
            ThingDef Crate(string name) => ThingDef.Named("ROCA_StorageCrate_" + name);
            QuestScriptDef garrisonQuest = DefDatabase<QuestScriptDef>.GetNamed("ROCA_Garrison_LongStorage");
            QuestNode_Root_ROCALongStorage root = (QuestNode_Root_ROCALongStorage)garrisonQuest.root;
            string Labels(string kind) => string.Join(";", root.containerDefs.Where(d => d.GetCompProperties<CompProperties_ROCAStoredCargo>().cargoKind == kind)
                .Select(d => string.Join("+", CompROCACargoHazards.For(d)?.hazards ?? new List<ROCACargoHazard>())).Distinct());
            foreach ((string kind, string want) in new[] { ("general", ""), ("gun", ""), ("ammo", "Explosive"), ("missile", "Flammable+Explosive"), ("instrument", "Corrodible"), ("fuel", "Flammable+Explosive"), ("chemical", "Toxic+Corrodible") })
            {
                Check(Labels(kind) == want, "Labels of " + kind + " cargo", Labels(kind));
            }
            List<ThingDef> crates = root.containerDefs;
            WorldComponent_ROCAStorage progress = WorldComponent_ROCAStorage.Get;
            (bool certified, bool dangerous) progressBefore = (progress.certified, progress.keptDangerous);
            progress.certified = progress.keptDangerous = true;
            foreach (string name in new[] { "Gun_Tiny", "Fuel_Tiny", "Chemical_Large" })
            {
                root.containerDefs = new List<ThingDef> { Crate(name) };
                try
                {
                    Slate slate = new Slate();
                    slate.Set("points", 900f);
                    slate.Set("map", map);
                    string text = QuestGen.Generate(garrisonQuest, slate).description.RawText, note = CompROCACargoHazards.Note(Crate(name));
                    Check(name == "Gun_Tiny" ? note.Length == 0 && !text.Contains("ROCA_Hazard_Note".Translate().RawText) : note.Length > 0 && text.Contains(note), "The order names the dangers: " + name, note.Replace("\n", " / "));
                }
                finally
                {
                    root.containerDefs = crates;
                }
            }
            (progress.certified, progress.keptDangerous) = progressBefore;

            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 100, c => CellRect.CenteredOn(c, 34, 24).Cells.All(x => x.InBounds(map) && !x.Fogged(map)), out IntVec3 center))
            {
                Check(false, "Hazards: found room");
                yield break;
            }
            CellRect area = CellRect.CenteredOn(center, 34, 24);
            void Clean()
            {
                foreach (IntVec3 c in area.Cells)
                {
                    foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && t is not Pawn).ToList()) { if (!t.Destroyed) { t.Destroy(); } }
                    map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete);
                    map.roofGrid.SetRoof(c, null);
                }
                map.gasGrid.Debug_ClearAll();
            }
            Thing Put(ThingDef d, IntVec3 at, Rot4 rot, ThingDef stuff = null)
            {
                Thing t = GenSpawn.Spawn(ThingMaker.MakeThing(d, stuff), at, map, rot);
                t.SetFaction(Faction.OfPlayer);
                return t;
            }
            int GasTotal() => area.Cells.Sum(c => c.GasDensity(map, GasType.ToxGas));
            int Fires() => area.Cells.Count(c => c.ContainsStaticFire(map));
            Clean();
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + 12f - GenLocalDate.HourFloat(map)) % 24f * GenDate.TicksPerHour));
            map.weatherManager.curWeather = WeatherDefOf.Clear;

            // Pictures: fuel in the upper rows, chemicals in the lower ones.
            Rot4[] rotations = { Rot4.South, Rot4.East, Rot4.North, Rot4.West };
            int z = center.z + 8;
            foreach (string kind in new[] { "Fuel", "Chemical" })
            {
                foreach (string[] sizes in new[] { new[] { "Tiny", "Small", "Medium" }, new[] { "Large" } })
                {
                    int x = center.x - 13;
                    foreach (Rot4 rot in rotations)
                    {
                        foreach (string size in sizes)
                        {
                            ThingDef d = Crate(kind + "_" + size);
                            IntVec2 s = rot.IsHorizontal ? d.size.Rotated() : d.size;
                            CellRect rect = new CellRect(x, z, s.x, s.z);
                            Put(d, rect.Cells.First(c => GenAdj.OccupiedRect(c, rot, d.size) == rect), rot);
                            x += s.x + (sizes.Length == 1 ? 3 : 0);
                        }
                        x += 1;
                    }
                    z -= sizes.Length == 1 ? 4 : 5;
                }
            }
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 13f);
            foreach (int w in Shot("91b_Liquids")) { yield return w; }
            Clean();

            // A closed room whose temperature the test sets.
            CellRect outer = CellRect.CenteredOn(center, 4);
            foreach (IntVec3 c in outer.EdgeCells) { Put(ThingDefOf.Wall, c, Rot4.North, ThingDefOf.Steel); }
            foreach (IntVec3 c in outer.Cells) { map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed); }
            map.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();
            void Hours(int hours, float temperature)
            {
                for (int i = 0; i < hours * 10; i++)
                {
                    center.GetRoom(map).Temperature = temperature;
                    TickFor(250);
                }
            }
            Thing chemical = Put(Crate("Chemical_Medium"), center, Rot4.South), instrument = Put(Crate("Instrument_Tiny"), center + new IntVec3(-2, 0, 0), Rot4.South), gun = Put(Crate("Gun_Tiny"), center + new IntVec3(3, 0, 0), Rot4.South);
            Hours(6, 18f);
            Check(chemical.HitPoints == chemical.MaxHitPoints && instrument.HitPoints == instrument.MaxHitPoints && GasTotal() == 0, "Below 20 C: nothing corrodes and nothing leaks", chemical.HitPoints + "/" + chemical.MaxHitPoints + ", gas " + GasTotal());
            Hours(10, 30f);
            Check(Math.Abs(chemical.MaxHitPoints - chemical.HitPoints - 35) <= 5 && Math.Abs(instrument.MaxHitPoints - instrument.HitPoints - 15) <= 3 && gun.HitPoints == gun.MaxHitPoints, "Above 20 C: 1% of the hit points an hour, corrodible cargo only",
                chemical.HitPoints + "/" + chemical.MaxHitPoints + ", " + instrument.HitPoints + "/" + instrument.MaxHitPoints + ", gun " + gun.HitPoints + "/" + gun.MaxHitPoints);
            Check(chemical.TryGetComp<CompROCAStoredCargo>().integrity == 1f, "Corrosion leaves the cargo integrity alone");
            Check(GasTotal() > 0, "A damaged chemical crate leaks tox gas", GasTotal().ToString());
            string inspect = chemical.GetInspectString();
            Check(new[] { "ROCA_Hazard_Leaking".Translate().RawText, "ROCA_Hazard_Toxic".Translate().RawText }.All(inspect.Contains) && !inspect.Contains("\n\n"), "The inspect pane tells what is wrong", inspect.Replace("\n", " / "));
            Find.Selector.ClearSelection();
            Find.Selector.Select(chemical, false, false);
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 8f);
            foreach (int w in Shot("91c_Leaking")) { yield return w; }
            Find.Selector.ClearSelection();
            int before = GasTotal();
            chemical.Kill();
            Check(GasTotal() > before + 1000, "Destroying it releases the rest", before + " -> " + GasTotal());
            Clean();
            map.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();

            // Fire: the same hits on fuel and on rifles, on bare concrete.
            Thing fuel = Put(Crate("Fuel_Large"), center, Rot4.South), rifles = Put(Crate("Gun_Medium"), center + new IntVec3(10, 0, 0), Rot4.South);
            for (int i = 0; i < 40; i++)
            {
                fuel.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 2f));
                rifles.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 2f));
            }
            Check(fuel.IsBurning() && !rifles.IsBurning(), "Hits set fuel on fire, but not rifles", "fires " + Fires());
            Check(area.Cells.Any(c => c.GetFirstThing(map, ThingDefOf.Filth_Fuel) != null), "A hit fuel tank spills fuel");
            int firesBefore = Fires();
            // Neither rain nor colonists may put the fire out: they fight fires in the home area.
            foreach (IntVec3 c in area.Cells) { map.areaManager.Home[c] = false; }
            map.weatherManager.curWeather = map.weatherManager.lastWeather = WeatherDefOf.Clear;
            map.weatherDecider.DisableRainFor(GenDate.TicksPerDay);
            bool spread = false;
            List<string> course = new List<string>();
            for (int i = 0; i < 25; i++)
            {
                TickFor(60);
                spread |= !fuel.Destroyed && area.Cells.Any(c => c.ContainsStaticFire(map) && !fuel.OccupiedRect().Contains(c));
                course.Add(Fires() + (map.mapPawns.AllPawnsSpawned.Count(p => p.CurJobDef == JobDefOf.BeatFire) is int n && n > 0 ? " (" + n + " firefighters)" : ""));
            }
            Check(spread || fuel.Destroyed, "The fire spreads over bare concrete", firesBefore + " -> " + string.Join(", ", course) + "; home area " + map.areaManager.Home[fuel.Position]);
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 11f);
            foreach (int w in Shot("91d_Fire")) { yield return w; }
            Clean();

            // Explosion: never at half or above, sooner or later below it.
            Thing ammo = Put(Crate("Ammo_Medium"), center, Rot4.South);
            CompROCACargoHazards hazards = ammo.TryGetComp<CompROCACargoHazards>();
            CompExplosive explosive = ammo.TryGetComp<CompExplosive>();
            ammo.TakeDamage(new DamageInfo(DamageDefOf.Bullet, ammo.MaxHitPoints * 0.4f));
            for (int i = 0; i < 2000; i++) { hazards.Check(); }
            Check(!hazards.Unstable && !explosive.wickStarted, "At 60% hit points ammunition is still safe", ammo.HitPoints + "/" + ammo.MaxHitPoints);
            ammo.HitPoints = Mathf.RoundToInt(ammo.MaxHitPoints * 0.4f);
            int checks = 0;
            while (!explosive.wickStarted && checks < 5000) { hazards.Check(); checks++; }
            Check(hazards.Unstable && explosive.wickStarted, "Below 50% it goes off sooner or later", (checks / 10f).ToString("0.#") + " hours");
            Thing bystander = Put(Crate("Gun_Medium"), center + new IntVec3(3, 0, 0), Rot4.South);
            TickFor(400);
            Check(ammo.Destroyed && (bystander.Destroyed || bystander.HitPoints < bystander.MaxHitPoints), "The explosion destroys it and hurts what stands next to it", bystander.HitPoints + "/" + bystander.MaxHitPoints);
            Clean();
            // Leave no fire, gas or fallen pieces behind for the sections after this one.
            foreach (Thing t in map.listerThings.ThingsOfDef(ThingDefOf.Fire).ToList()) { t.Destroy(); }
        }

        /// <summary>The game's colour grid closes when the mouse is not near it; this one stays in the middle of the screen.</summary>
        private class PinnedGrid : Window
        {
            private readonly List<FloatMenuGridOption> options;
            private int Across => Mathf.CeilToInt(Mathf.Sqrt(options.Count));
            public PinnedGrid(List<FloatMenuGridOption> options) { this.options = options; layer = WindowLayer.Super; }
            public override Vector2 InitialSize => new Vector2(Across * 34f + 36f, Across * 34f + 36f);
            public override void DoWindowContents(Rect rect)
            {
                for (int i = 0; i < options.Count; i++) { options[i].OnGUI(new Rect(i % Across * 33f, i / Across * 33f, 34f, 34f)); }
            }
        }

        /// <summary>Credit toward the time in rank: the cap, every source, leaving early for a course, and the in-service course.</summary>
        private static IEnumerable<int> CreditSection(Map map, Pawn officer, Pawn soldier, WorldComponent_DMC dmc)
        {
            Section("Time in rank credit");
            const int Day = GenDate.TicksPerDay;
            ROCA_RankDef Rank(string n) => DefDatabase<ROCA_RankDef>.GetNamed("ROCA_Rank_" + n);
            ROCA_RankDef oldRank = ROCARankUtil.GetRank(soldier), oldOfficerRank = ROCARankUtil.GetRank(officer);
            ROCA_BranchDef oldBranch = ROCARankUtil.GetBranch(soldier), oldOfficerBranch = ROCARankUtil.GetBranch(officer);
            Hediff_ROCARank h = null;
            void Set(string rank, float served, float credit)
            {
                ROCARankUtil.Discharge(soldier);
                ROCARankUtil.SetRank(soldier, Rank(rank), null);
                h = ROCARankUtil.RankHediff(soldier);
                h.tickRankAchieved = Find.TickManager.TicksGame - Mathf.RoundToInt(served * Day);
                h.creditTicks = Mathf.RoundToInt(credit * Day);
            }
            void Missing(string from, string to, float served, float credit, float expected, string what)
            {
                Set(from, served, credit);
                float missing = ROCATimeInRank.DaysMissing(h, Rank(to));
                Check(Mathf.Abs(missing - expected) < 0.01f, what, from + " > " + to + ", served " + served + ", credit " + credit + ": " + missing + " days missing");
            }
            Missing("Corporal", "Sergeant", 20f, 0f, 40f, "Without credit the full standard applies");
            Missing("Corporal", "Sergeant", 20f, 12f, 28f, "Credit counts day for day");
            Missing("Corporal", "Sergeant", 19f, 500f, 1f, "Credit never covers more than two thirds");
            Missing("Corporal", "Sergeant", 20f, 500f, 0f, "One third served and full credit is enough");
            Missing("PFC", "Corporal", 20f, 0f, 15f, "A soldier may leave for a course early: its days count twice");
            Missing("PFC", "Corporal", 10f, 500f, 0f, "With full credit the course itself completes the last third");
            Missing("PFC", "Corporal", 9f, 500f, 1f, "but not a day earlier");
            Set("Corporal", 32.7f, 12.4f);
            Info("Text: " + h.TimeInRankText);
            Check(h.TimeInRankText.Contains("32") && h.TimeInRankText.Contains("12") && h.TimeInRankText.Contains("60") && !h.TimeInRankText.Contains("ROCA_"), "The text shows served, credited and standard", h.TimeInRankText);
            string blocker = ROCARankUtil.PromotionBlockers(soldier, Rank("Sergeant"), null).FirstOrDefault(b => b.Contains("60"));
            Check(blocker != null && blocker.Contains("15") && !blocker.Contains("ROCA_"), "The blocker says how many days are missing", blocker);
            Set("PFC", 20f, 0f);
            blocker = ROCARankUtil.PromotionBlockers(soldier, Rank("Corporal"), null).FirstOrDefault(b => b.Contains("45"));
            Check(blocker != null && blocker.Contains("15"), "For a course it says when the soldier may leave", blocker);
            Set("PFC", 35f, 0f);
            Check(ROCARankUtil.PromotionBlockers(soldier, Rank("Corporal"), null).All(b => !b.Contains("45")), "Ten days before the standard is met time in rank no longer stands in the way");
            Set("StaffSergeant", 5f, 20f);
            Info("Two ways up: " + h.TimeInRankText);
            Set("Corporal", 10f, 10f);
            foreach (int w in OpenServiceTab(soldier)) { yield return w; }
            foreach (int w in Shot("110_Credit_ServiceTab")) { yield return w; }
            CloseInspectTab();
            h.refresherTaken = true;
            ROCARankUtil.SetRank(soldier, Rank("Sergeant"), null);
            Check(h.creditTicks == 0 && !h.refresherTaken && h.tickRankAchieved == Find.TickManager.TicksGame, "A promotion starts everything from zero");

            // ---- giving
            float Credit() => h.creditTicks / (float)Day;
            Set("Corporal", 0f, 0f);
            Check(ROCATimeInRank.Give(new[] { soldier }, 5f, "test").Count == 1 && Credit() == 5f, "Credit is given");
            h.creditTicks = 40 * Day;
            Check(ROCATimeInRank.Give(new[] { soldier }, 5f, "test").Count == 0, "Nothing is announced for a soldier it no longer helps");
            Set("GeneralFirstClass", 0f, 0f);
            Check(ROCATimeInRank.Give(new[] { soldier }, 5f, "test").Count == 0 && !h.TimeInRankText.Contains("ROCA_"), "nor for the highest rank", h.TimeInRankText);
            Set("Corporal", 0f, 0f);
            dmc.collapsed = true;
            Check(ROCATimeInRank.Give(new[] { soldier }, 5f, "test").Count == 0 && Credit() == 0f, "No credit after the command has collapsed");
            Check(!ROCAOfficerTrainingUtil.CanRequestRefresher(soldier).Accepted, "and no in-service course", ROCAOfficerTrainingUtil.CanRequestRefresher(soldier).Reason);
            dmc.collapsed = false;

            // ---- kills
            Faction norimco = ROCABossgroups.EnemyFaction;
            foreach ((string kind, float days) in new[] { ("ROCA_Mech_ArmouredWalker", 2f), ("ROCA_Mech_FieldCommandVehicle", 3f), ("ROCA_Mech_Type59Tank", 4f), ("ROCA_Mech_Type59Command", 10f), ("ROCA_Mech_MGWalker", 0f) })
            {
                Set("Corporal", 0f, 0f);
                Pawn enemy = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed(kind), norimco, PawnGenerationContext.NonPlayer));
                GenSpawn.Spawn(enemy, CellFinder.RandomClosewalkCellNear(soldier.Position, map, 8), map);
                enemy.Kill(new DamageInfo(DamageDefOf.Bullet, 999f, 9f, -1f, soldier));
                Check(enemy.Dead && Credit() == days, "Destroying a " + kind + " is worth " + days + " days", Credit().ToString());
                enemy.Corpse?.Destroy();
            }
            Find.BossgroupManager.DebugResetDefeatedPawns();

            // ---- missions
            WorldComponent_DMCMissions missions = WorldComponent_DMCMissions.Get;
            Quest Issue(string def)
            {
                Quest q = missions.IssueEvent(DefDatabase<QuestScriptDef>.GetNamed(def), 5f);
                if (q == null) { return null; }
                ChooseReward(q, 0);
                q.Accept(officer);
                return q;
            }
            Set("Corporal", 0f, 0f);
            Quest home = Issue("ROCA_DMC_M1_DelayingAction");
            Check(home != null, "A mission at home is issued");
            home?.End(QuestEndOutcome.Success, false, false);
            Check(Credit() == 3f, "A tier 1 mission at home credits the soldiers there with 3 days", Credit().ToString());
            Quest failed = Issue("ROCA_DMC_M1_DelayingAction");
            failed?.End(QuestEndOutcome.Fail, false, false);
            Check(Credit() == 3f, "A failed mission credits nothing");
            Hediff_ROCARank officerRecord = ROCARankUtil.RankHediff(officer);
            officerRecord.creditTicks = 0;
            Quest away = Issue("ROCA_DMC_M1_DelayingAction");
            missions.Notify_Participants(away, new[] { soldier });
            away.End(QuestEndOutcome.Success, false, false);
            Check(Credit() == 6f && officerRecord.creditTicks == 0, "A mission away from home credits only those who took part");
            // A real map of its own: soldiers are remembered although they have left it when the quest ends.
            Quest site = Issue("ROCA_DMC_M8_StrongholdAssault");
            Site world = site?.QuestLookTargets.Select(t => t.WorldObject).OfType<Site>().FirstOrDefault();
            Check(world != null, "A mission with a map of its own is issued");
            if (world != null)
            {
                IntVec3 origin = soldier.Position;
                Map field = GetOrGenerateMapUtility.GetOrGenerateMap(world.Tile, new IntVec3(100, 1, 100), null);
                yield return 5;
                soldier.DeSpawn();
                GenSpawn.Spawn(soldier, CellFinder.RandomEdgeCell(field), field);
                TickFor(GenDate.TicksPerHour + 1);
                soldier.DeSpawn();
                GenSpawn.Spawn(soldier, origin, map);
                float before = Credit();
                site.End(QuestEndOutcome.Success, false, false);
                Check(Credit() == before + 9f && officerRecord.creditTicks == 0, "A tier 4 mission credits whoever was on its map with 9 days", before + " > " + Credit());
                if (Find.Maps.Contains(field)) { Current.Game.DeinitAndRemoveMap(field, false); }
                Current.Game.CurrentMap = map;
            }

            // ---- loan: tier 3 plus the days away
            Set("Corporal", 0f, 0f);
            QuestScriptDef loanDef = DefDatabase<QuestScriptDef>.GetNamed("ROCA_DMC_M6_PersonnelLoan");
            QuestNode_Root_DMCPersonnelLoan loanRoot = (QuestNode_Root_DMCPersonnelLoan)loanDef.root;
            (float death, float injury, IntRange count) loanSaved = (loanRoot.deathChance, loanRoot.injuryChance, loanRoot.count);
            (loanRoot.deathChance, loanRoot.injuryChance) = (0f, 0f);
            Quest loan = missions.IssueEvent(loanDef, 5f);
            if (loan == null)
            {
                Info("The loan of personnel cannot run with this squad");
            }
            else
            {
                QuestPart_DMCPersonnelLoan part = loan.PartsListForReading.OfType<QuestPart_DMCPersonnelLoan>().Single();
                part.pawns = new List<Pawn> { soldier };
                ChooseReward(loan, 0);
                loan.Accept(officer);
                Check(soldier.Spawned && part.Transport != null && loan.State == QuestState.Ongoing, "A transport comes for the loaned soldier");
                for (int i = 0; i < 40 && part.Transport?.Spawned != true; i++) { TickFor(50); yield return 1; }
                Thing pickup = part.Transport;
                Check(pickup?.Spawned == true && part.AlertReport.active && !part.AlertExplanation.Contains("{") && !part.DescriptionPart.Contains("ROCA_"), "It lands and an alert says who has to board", part.AlertLabel + ": " + part.AlertExplanation.Replace("\n", " / ") + " | " + part.DescriptionPart);
                pickup?.Destroy(DestroyMode.KillFinalize);
                TickFor(260);
                Check(loan.State == QuestState.Ongoing && part.Transport != null && part.Transport != pickup, "Losing it brings another", loan.State.ToString());
                for (int i = 0; i < 40 && part.Transport?.Spawned != true; i++) { TickFor(50); yield return 1; }
                pickup = part.Transport;
                for (int i = 0; i < 80 && soldier.MapHeld != null; i++)
                {
                    if (soldier.Spawned && pickup.Spawned && soldier.CurJobDef != JobDefOf.EnterTransporter)
                    {
                        ROCATransports.OpenForBoarding(pickup);
                        soldier.jobs.StartJob(JobMaker.MakeJob(JobDefOf.EnterTransporter, pickup), Verse.AI.JobCondition.InterruptForced);
                    }
                    TickFor(100);
                    yield return 1;
                }
                Check(soldier.MapHeld == null && !soldier.Dead && loan.State == QuestState.Ongoing, "The loaned soldier boards and leaves", loan.State.ToString());
                officerRecord.creditTicks = 0;
                part.loanTicks = Day / 4;
                bool flownBack = false;
                for (int i = 0; i < 400 && !soldier.Spawned; i++)
                {
                    TickFor(50);
                    flownBack |= map.listerThings.ThingsOfDef(ROCATransports.Def.shipThing).Any(t => t.TryGetComp<CompTransporter>().innerContainer.Contains(soldier) || soldier.Spawned && t.Position.InHorDistOf(soldier.Position, 8f));
                    yield return 1;
                }
                float expected = part.loanTicks / (float)Day + 7f;
                Check(soldier.Spawned && flownBack, "A transport brings the soldier back");
                Check(loan.State == QuestState.EndedSuccess && Mathf.Abs(Credit() - expected) < 0.01f && officerRecord.creditTicks == 0, "A soldier on loan is credited with the days away and with the mission", Credit() + "/" + expected + ", " + loan.State);
            }
            (loanRoot.deathChance, loanRoot.injuryChance, loanRoot.count) = loanSaved;

            // ---- in-service course
            Faction garrison = QuestNode_Root_ROCAOfficerTraining.Config.Command;
            if (garrison.HostileTo(Faction.OfPlayer)) { garrison.TryAffectGoodwillWith(Faction.OfPlayer, 200, false, false); }
            Set("PFC", 0f, 0f);
            Check(!ROCAOfficerTrainingUtil.CanRequestRefresher(soldier).Accepted, "No in-service course below corporal", ROCAOfficerTrainingUtil.CanRequestRefresher(soldier).Reason);
            Set("Corporal", 60f, 0f);
            Check(!ROCAOfficerTrainingUtil.CanRequestRefresher(soldier).Accepted, "nor when the time is already served", ROCAOfficerTrainingUtil.CanRequestRefresher(soldier).Reason);
            Set("Corporal", 5f, 0f);
            Check(ROCAOfficerTrainingUtil.CanRequestRefresher(soldier).Accepted, "A corporal may attend", ROCAOfficerTrainingUtil.CanRequestRefresher(soldier).Reason);
            AccessTools.Method(typeof(ROCARankUtil), "OpenPromotionMenu").Invoke(null, new object[] { soldier, null });
            yield return 5;
            FloatMenu menu = Find.WindowStack.WindowOfType<FloatMenu>();
            Check(FloatMenuOptions(menu).Any(o => o.Label == "ROCA_Refresher_MenuLabel".Translate().ToString() && !o.Disabled), "The course is offered in the soldier's promotion menu", string.Join(" | ", FloatMenuOptions(menu).Select(o => o.Label)));
            foreach (int w in Shot("111_Refresher_Menu")) { yield return w; }
            CloseAll<FloatMenu>();
            ROCAOfficerTrainingUtil.RequestRefresher(soldier);
            Quest quest = ROCAOfficerTrainingUtil.GetActiveTraining(soldier);
            Check(quest != null, "The course order arrives");
            if (quest != null)
            {
                string text = quest.name + "\n" + quest.description.Resolve();
                Check(!text.Contains("[") && !text.Contains("ROCA_"), "Its text resolves", text.Replace("\n", " / "));
                Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Quests, playSound: false);
                (MainButtonDefOf.Quests.TabWindow as MainTabWindow_Quests)?.Select(quest);
                foreach (int w in Shot("112_Refresher_Quest")) { yield return w; }
                Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
                quest.Accept(soldier);
                Thing shuttle = quest.PartsListForReading.OfType<QuestPart_ROCATrainingShuttle>().First().shuttle;
                for (int i = 0; i < 40 && !shuttle.Spawned; i++) { TickFor(100); yield return 1; }
                QuestPart_LendColonistsToFaction lend = quest.PartsListForReading.OfType<QuestPart_LendColonistsToFaction>().First();
                QuestPart_Delay course = quest.PartsListForReading.OfType<QuestPart_Delay>().First(d => d.expiryInfoPart == "ROCA_Training_CourseInfo".Translate());
                int days = course.delayTicks / Day;
                for (int i = 0; i < 80 && lend.State != QuestPartState.Enabled; i++)
                {
                    if (soldier.Spawned && shuttle.Spawned && soldier.CurJobDef != JobDefOf.EnterTransporter)
                    {
                        soldier.jobs.StartJob(JobMaker.MakeJob(JobDefOf.EnterTransporter, shuttle), Verse.AI.JobCondition.InterruptForced);
                    }
                    TickFor(100);
                    yield return 1;
                }
                Check(days >= 8 && days <= 12 && lend.LentColonistsListForReading.Contains(soldier), "The soldier leaves for 8 to 12 days", days.ToString());
                h.creditTicks = 7 * Day;
                GameDataSaveLoader.SaveGame("ROCA_AutoTest_Credit");
                string saved = System.IO.File.ReadAllText(GenFilePaths.FilePathForSavedGame("ROCA_AutoTest_Credit"));
                Check(saved.Contains("<rocaCreditTicks>" + 7 * Day + "</rocaCreditTicks>") && saved.Contains("<refresherDays>" + days + "</refresherDays>"), "Credit and course are written to the save");
                h.creditTicks = 0;
                int traits = soldier.story.traits.allTraits.Count;
                course.delayTicks = 300;
                for (int i = 0; i < 40 && !(quest.State != QuestState.Ongoing && soldier.Spawned); i++) { TickFor(100); yield return 1; }
                Check(quest.State == QuestState.EndedSuccess && soldier.Spawned, "The soldier comes back", quest.State.ToString());
                Check(ROCARankUtil.GetRank(soldier) == Rank("Corporal") && Credit() == days && h.refresherTaken && soldier.story.traits.allTraits.Count == traits, "with the days credited, the same rank and nothing else changed", Credit() + "/" + days);
                ChoiceLetter letter = Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().LastOrDefault(l => l.def == LetterDefOf.PositiveEvent);
                Check(letter != null && !letter.Text.ToString().Contains("[") && !letter.Text.ToString().Contains("ROCA_") && letter.Text.ToString().Contains(days.ToString()), "The letter says so", letter?.Text.ToString().Replace("\n", " / "));
                Check(!ROCAOfficerTrainingUtil.CanRequestRefresher(soldier).Accepted, "Only once in each rank", ROCAOfficerTrainingUtil.CanRequestRefresher(soldier).Reason);
            }
            ROCARankUtil.Discharge(soldier);
            ROCARankUtil.SetRank(soldier, oldRank, oldBranch);
            ROCARankUtil.SetRank(officer, oldOfficerRank, oldOfficerBranch);
        }

        /// <summary>How the stages tie in with the command: cooperation levels, the situation line, M10, older saves, no Biotech.</summary>
        private static IEnumerable<int> CampaignSection(Map map, Pawn officer, Pawn nco, WorldComponent_DMC dmc)
        {
            Section("Campaign stages and the command");
            WorldComponent_DMCMissions missions = WorldComponent_DMCMissions.Get;
            Dictionary<ResearchProjectDef, float> progress = Field<Dictionary<ResearchProjectDef, float>>(Find.ResearchManager, "progress");
            Dictionary<ResearchProjectDef, float> kept = new Dictionary<ResearchProjectDef, float>(progress);
            (ROCA_CooperationLevelDef level, int merit, float front) keptDmc = (dmc.level, dmc.merit, dmc.front);
            (ROCA_RankDef rank, ROCA_BranchDef branch) keptOfficer = (ROCARankUtil.GetRank(officer), ROCARankUtil.GetBranch(officer)), keptNco = (ROCARankUtil.GetRank(nco), null);
            ROCA_CooperationLevelDef Level(int n) => ROCA_CooperationLevelDef.Ordered.Single(l => l.level == n);
            ResearchProjectDef Project(string n) => DefDatabase<ResearchProjectDef>.GetNamed("ROCA_" + n);
            void Research(string n, bool done) => progress[Project(n)] = done ? Project(n).Cost : 0f;
            void Forget()
            {
                foreach (BossgroupDef g in ROCABossgroups.All) { Find.AnalysisManager.RemoveAnalysisDetails(g.rewardDef.GetCompProperties<CompProperties_CompAnalyzableUnlockResearch>().analysisID); }
            }
            Check(ROCABossgroups.All.Count == 3, "Three boss groups", ROCABossgroups.All.Count.ToString());

            // ---- cooperation levels
            Forget();
            dmc.merit = 9999;
            dmc.front = 900f;
            ROCARankUtil.SetRank(nco, DefDatabase<ROCA_RankDef>.GetNamed("ROCA_Rank_Sergeant"), null);
            ROCARankUtil.SetRank(officer, DefDatabase<ROCA_RankDef>.GetNamed("ROCA_Rank_Major"), keptOfficer.branch);
            foreach ((int from, int stage) in new[] { (2, 1), (4, 2) })
            {
                dmc.level = Level(from);
                ThingDef intel = ROCABossgroups.OfStage(stage).rewardDef;
                AcceptanceReport can = dmc.CanRequestLevelUp();
                Check(!can.Accepted && can.Reason.Contains(intel.label), "Cooperation level " + (from + 1) + " needs the intelligence of stage " + stage, can.Reason);
                ROCABossgroups.MarkAnalyzed(intel);
                Check(dmc.CanRequestLevelUp().Accepted, "and can be requested once it is analyzed", dmc.CanRequestLevelUp().Reason);
            }
            foreach (int free in new[] { 1, 3, 5 }) { Check(Level(free + 1).requiredIntel == null, "Level " + (free + 1) + " needs none"); }
            dmc.level = Level(4);
            Forget();
            Check(dmc.level == Level(4), "A level already reached is kept");

            // ---- the line on the situation tab, step by step
            foreach (string n in new[] { "FieldComms", "SignalDeception", "StrategicDeception", "CommandNetwork" }) { Research(n, false); }
            List<BossgroupDef> beaten = Field<List<BossgroupDef>>(WorldComponent_ROCAProgression.Get, "beaten");
            List<BossgroupDef> keptBeaten = beaten.ToList();
            beaten.Clear();
            List<string> steps = new List<string>();
            void Step() => steps.Add(ROCABossgroups.StageLabel + ": " + ROCABossgroups.NextStep);
            foreach (BossgroupDef g in ROCABossgroups.All)
            {
                Step();
                progress[ROCABossgroups.Ext(g).research] = ROCABossgroups.Ext(g).research.Cost;
                Step();
                beaten.Add(g);
                Step();
                ROCABossgroups.MarkAnalyzed(g.rewardDef);
            }
            Step();
            Research("CommandNetwork", true);
            Step();
            dmc.level = Level(5);
            Step();
            foreach (string s in steps) { Info(s); }
            Check(steps.Distinct().Count() == 12 && steps.All(s => !s.Contains("ROCA_") && !s.Contains("{")), "Every step has its own text", steps.Distinct().Count().ToString());
            Dialog_DMC window = new Dialog_DMC(officer);
            Find.WindowStack.Add(window);
            DmcTabField.SetValue(window, Enum.Parse(DmcTabField.FieldType, "Front"));
            foreach (int w in Shot("113_Campaign_Situation")) { yield return w; }
            DmcTabField.SetValue(window, Enum.Parse(DmcTabField.FieldType, "Cooperation"));
            foreach (int w in Shot("114_Campaign_Cooperation")) { yield return w; }
            CloseAll<Dialog_DMC>();

            // ---- M10
            QuestScriptDef m10 = DefDatabase<QuestScriptDef>.GetNamed("ROCA_DMC_M10_Decapitation");
            Dictionary<QuestScriptDef, int> next = Field<Dictionary<QuestScriptDef, int>>(missions, "directNextTick");
            next.Remove(m10); // the reward section declines it, which holds it back for its retry time
            System.Reflection.MethodInfo eligible = AccessTools.Method(typeof(WorldComponent_DMCMissions), "Eligible");
            bool Drawn() => ((IEnumerable<QuestScriptDef>)eligible.Invoke(null, new object[] { dmc, map })).Contains(m10);
            Quest Ordered()
            {
                TickFor(GenDate.TicksPerHour + 1);
                DMCMissionRecord rec = missions.Records.FirstOrDefault(r => r.def == m10);
                return rec == null ? null : WorldComponent_DMCMissions.QuestById(rec.questId);
            }
            dmc.level = Level(6);
            Research("CommandNetwork", false);
            Check(!Drawn(), "M10 is not drawn before the last research");
            Research("CommandNetwork", true);
            Check(Drawn(), "At level 6 it is in the usual draw");
            Check(Ordered() == null, "and is not ordered directly");
            dmc.level = Level(5);
            Check(!Drawn(), "At level 5 it is not drawn");
            Research("CommandNetwork", false);
            Check(Ordered() == null, "nor ordered before the last research");
            Research("CommandNetwork", true);
            dmc.level = Level(4);
            Check(Ordered() == null, "nor at level 4");
            dmc.level = Level(5);
            Quest quest = Ordered();
            Check(quest != null && quest.State == QuestState.NotYetAccepted, "With both it is ordered at once", quest?.name);
            if (quest != null)
            {
                int Wait() => Mathf.RoundToInt((next.TryGetValue(m10, 0) - Find.TickManager.TicksGame) / (float)GenDate.TicksPerDay);
                Ordered();
                Check(missions.Records.Count(r => r.def == m10) == 1, "only once");
                quest.acceptanceExpireTick = Find.TickManager.TicksGame + 10;
                Quest again = Ordered();
                Check(quest.State == QuestState.EndedOfferExpired && again == null && Wait() == 15, "When the offer lapses it comes back after 15 days", quest.State + ", " + Wait());
                next[m10] = 0;
                quest = Ordered();
                ChooseReward(quest, 0);
                quest.Accept(officer);
                quest.End(QuestEndOutcome.Fail, false, false);
                Check(Ordered() == null && Wait() == 15, "The same after a failure", Wait().ToString());
                next[m10] = 0;
                quest = Ordered();
                ChooseReward(quest, 0);
                quest.Accept(officer);
                quest.End(QuestEndOutcome.Success, false, false);
                Check(missions.DirectOrderDone(m10) && Ordered() == null, "Once it has succeeded it is not ordered again");
                Check(ROCABossgroups.NextStep == "ROCA_Stage_Done".Translate().ToString(), "and the campaign is won", ROCABossgroups.NextStep);
                next.Clear();
            }

            // ---- lapsed offers leave the list of issued orders
            next[m10] = int.MaxValue; // M10 would be ordered directly in the meantime
            Quest Order(string name) => missions.IssueEvent(DefDatabase<QuestScriptDef>.GetNamed(name), 5f);
            Quest running = Order("ROCA_DMC_M3_Casualties");
            Quest offered = Order("ROCA_DMC_M3_Casualties");
            Quest lapsed = Order("ROCA_DMC_M11_PilotRescue");
            Quest emergency = Order("ROCA_DMC_E1_EmergencyRelief");
            Quest oldEmergency = Order("ROCA_DMC_E1_EmergencyRelief");
            Check(new[] { running, offered, lapsed, emergency, oldEmergency }.All(q => q != null && missions.OpenQuests.Contains(q)), "New orders are listed as issued");
            ChooseReward(running, 0);
            running.Accept(officer);
            lapsed.acceptanceExpireTick = emergency.acceptanceExpireTick = Find.TickManager.TicksGame + 1;
            oldEmergency.acceptanceExpireTick = Find.TickManager.TicksGame - 3 * GenDate.TicksPerHour;
            TickFor(2);
            Check(lapsed.State == QuestState.EndedOfferExpired && missions.OpenQuests.ToHashSet().SetEquals(new[] { running, offered }), "Lapsed offers are off the list at once, the open ones stay",
                string.Join(", ", missions.OpenQuests.Select(q => q.name + " " + q.State)));
            // The tier badge's tooltip gives the difficulty the quest will have in the Quests tab.
            foreach (string name in new[] { "ROCA_DMC_M1_DelayingAction", "ROCA_DMC_M3_Casualties", "ROCA_SupplyChain", "ROCA_DMC_E1_EmergencyRelief" })
            {
                QuestScriptDef starred = DefDatabase<QuestScriptDef>.GetNamed(name);
                int stars = WorldComponent_DMCMissions.MissionStars(starred);
                Quest issued = Order(name);
                Check(issued != null && stars == Mathf.Max(issued.challengeRating, 1), name + ": stars on the board match the quest", stars + " / " + issued?.challengeRating);
                if (issued != null)
                {
                    ((List<DMCMissionRecord>)missions.Records).RemoveAll(r => r.questId == issued.id);
                    issued.End(QuestEndOutcome.Unknown, false, false);
                }
            }
            var board = (List<DMCBoardOffer>)missions.Board;
            List<DMCBoardOffer> savedBoard = board.ToList();
            board.Clear();
            foreach (string name in new[] { "ROCA_DMC_M1_DelayingAction", "ROCA_DMC_M5_IntelRecovery", "ROCA_DMC_M6_PersonnelLoan", "ROCA_DMC_M8_StrongholdAssault", "ROCA_DMC_M9_HoldLine", "ROCA_DMC_M7_LongStorage_T6" })
            {
                QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamed(name);
                DefModExtension_DMCMission ext = def.GetModExtension<DefModExtension_DMCMission>();
                board.Add(new DMCBoardOffer { def = def });
                string tip = Dialog_DMC.MissionTierTip(def, ext);
                Check(ext.tier == board.Count && DMCTex.ForTier(ext.tier) != BaseContent.BadTex && tip.Contains(WorldComponent_DMCMissions.MissionStars(def).ToString()),
                    "Tier " + board.Count + " badge and tooltip", tip.Replace("\n", " / "));
            }
            window = new Dialog_DMC(officer);
            Find.WindowStack.Add(window);
            DmcTabField.SetValue(window, Enum.Parse(DmcTabField.FieldType, "Orders"));
            foreach (int w in Shot("115_Campaign_Orders")) { yield return w; }
            CloseAll<Dialog_DMC>();
            ROCA_CooperationLevelDef boardLevel = dmc.level;
            foreach (int n in new[] { 1, 6 })
            {
                dmc.level = Level(n);
                missions.RefreshBoard(dmc);
                int different = board.Select(o => o.def).Distinct().Count();
                Check(board.Count == 6 && different >= 4, "Level " + n + ": six missions on the board", different + " kinds: " + string.Join(", ", board.Select(o => o.def.defName)));
            }
            dmc.level = Level(1);
            missions.RefreshBoard(dmc);
            window = new Dialog_DMC(officer);
            Find.WindowStack.Add(window);
            DmcTabField.SetValue(window, Enum.Parse(DmcTabField.FieldType, "Orders"));
            foreach (int w in Shot("115b_Campaign_FirstBoard")) { yield return w; }
            dmc.level = boardLevel;
            CloseAll<Dialog_DMC>();
            board.Clear();
            board.AddRange(savedBoard);
            dmc.front = 500f;
            float penalty = emergency.root.GetModExtension<DefModExtension_DMCMission>().frontPenaltyOnFail;
            TickFor(GenDate.TicksPerHour + 1);
            Check(missions.Records.Select(r => r.questId).ToHashSet().SetEquals(new[] { running.id, offered.id }), "and their records are cleared", missions.Records.Count.ToString());
            Check(penalty > 0f && Mathf.Abs(500f - penalty - dmc.front) < 5f, "Only the emergency call that has just lapsed costs front", "500 -> " + dmc.front + ", penalty " + penalty);
            offered.End(QuestEndOutcome.Unknown, false, false);
            running.End(QuestEndOutcome.Fail, false, false);
            Check(!missions.OpenQuests.Any() && missions.Records.Count == 0, "Finished orders leave the list");
            next.Clear();

            // ---- older saves
            void Older(bool b, bool c, int level, bool first, bool second)
            {
                Forget();
                Research("Research_B", b);
                Research("Research_C", c);
                dmc.level = Level(level);
                WorldComponent_ROCAProgression.MigrateIntelligence();
                bool one = ROCABossgroups.Analyzed(ROCABossgroups.OfStage(1)), two = ROCABossgroups.Analyzed(ROCABossgroups.OfStage(2)), three = ROCABossgroups.Analyzed(ROCABossgroups.OfStage(3));
                Check(one == first && two == second && !three, "Older save, B " + b + ", C " + c + ", level " + level, one + " " + two + " " + three);
            }
            Older(false, false, 2, false, false);
            Older(true, false, 1, true, false);
            Older(false, false, 3, true, false);
            Older(true, true, 1, true, true);
            Older(false, false, 5, true, true);
            beaten.Clear();
            Check(ROCABossgroups.WaveFor(ROCABossgroups.OfStage(1)) == 0, "With intelligence from an older save the first fight is still the first wave");

            // ---- without Biotech
            Forget();
            List<ResearchProjectDef> locked = DefDatabase<ResearchProjectDef>.AllDefs.Where(p => p.GetModExtension<DefModExtension_ROCARequiredAnalyzed>() != null).ToList();
            Check(locked.Count == 6 && locked.All(p => p.requiredAnalyzed.SequenceEqual(p.GetModExtension<DefModExtension_ROCARequiredAnalyzed>().things)), "Six projects need intelligence, and the spare lists match", string.Join(", ", locked.Select(p => p.defName)));
            foreach (ResearchProjectDef p in locked) { p.requiredAnalyzed = null; }
            ROCABossgroups.RestoreAnalysisLocks();
            Check(locked.All(p => p.requiredAnalyzed?.Count == 1 && !p.AnalyzedThingsRequirementsMet), "Lists the game has emptied are put back");
            Check(new[] { "NotStudied", "StudyRequirements", "StudyRequirementTip" }.All(k => k.CanTranslate()), "The texts of the research window exist", "Biotech " + ModsConfig.BiotechActive + ": " + "NotStudied".Translate("X"));
            Find.BossgroupManager.DebugResetDefeatedPawns();
            Check(ROCABossgroups.All.All(g => Patch_PawnGenOptionValid_NoBiotech.Reserved(g.boss.kindDef)) && !Patch_PawnGenOptionValid_NoBiotech.Reserved(DefDatabase<PawnKindDef>.GetNamed("ROCA_Mech_MGWalker")), "The rule that keeps bosses out of raids knows its three kinds");

            // ---- after the command is gone
            dmc.collapsed = true;
            Check(!dmc.CanRequestLevelUp().Accepted && Ordered() == null && !ROCABossgroups.NextStep.Contains("ROCA_"), "After the collapse nothing is ordered, and the steps stay readable", ROCABossgroups.NextStep);
            dmc.collapsed = false;

            beaten.Clear();
            beaten.AddRange(keptBeaten);
            Forget();
            progress.Clear();
            foreach (KeyValuePair<ResearchProjectDef, float> p in kept) { progress[p.Key] = p.Value; }
            (dmc.level, dmc.merit, dmc.front) = keptDmc;
            ROCARankUtil.SetRank(officer, keptOfficer.rank, keptOfficer.branch);
            ROCARankUtil.SetRank(nco, keptNco.rank, null);
        }

        /// <summary>The boss groups: bait, arrival, victory, intelligence, unlocking, losing and trying again.</summary>
        private static IEnumerable<int> BossgroupSection(Map map, Pawn officer, WorldComponent_DMC dmc)
        {
            Section("Boss groups");
            GameComponent_Bossgroup manager = Find.BossgroupManager;
            WorldComponent_ROCAProgression progression = WorldComponent_ROCAProgression.Get;
            Faction norimco = ROCABossgroups.EnemyFaction;
            List<BossgroupDef> groups = ROCABossgroups.All;
            string Names(IEnumerable<Def> defs) => string.Join(", ", defs.Select(d => d.defName));
            Check(groups.Count > 0 && groups.Select(g => ROCABossgroups.Ext(g).stage).SequenceEqual(Enumerable.Range(1, groups.Count)), "The boss groups are in stage order", Names(groups));
            Check(groups.All(g => !g.ConfigErrors().Any() && g.quest != null && g.rewardDef != null && !g.LeaderDescription.Contains("LEADERKIND")), "No config errors, and each has a quest, a reward and a text");
            Check(groups.All(g => g.boss.appearAfterTicks == ROCABossgroups.Ext(g).stage * 3600000), "Each boss joins ordinary raids a year after the one before", string.Join(", ", groups.Select(g => g.boss.appearAfterTicks)));

            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 100, c => CellRect.CenteredOn(c, 14, 14).Cells.All(x => x.InBounds(map) && !x.InNoBuildEdgeArea(map) && !x.Fogged(map)), out IntVec3 center))
            {
                Check(false, "Boss groups: found room");
                yield break;
            }
            CellRect area = CellRect.CenteredOn(center, 14, 14);
            foreach (IntVec3 c in area.Cells)
            {
                foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && t is not Pawn).ToList()) { if (!t.Destroyed) { t.Destroy(); } }
                map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete);
                map.roofGrid.SetRoof(c, null);
            }
            Building generator = (Building)GenSpawn.Spawn(ThingDef.Named("WoodFiredGenerator"), center + new IntVec3(4, 0, 0), map);
            generator.SetFaction(Faction.OfPlayer);
            generator.TryGetComp<CompRefuelable>().Refuel(75f);
            Building bench = (Building)GenSpawn.Spawn(ThingMaker.MakeThing(ThingDef.Named("SimpleResearchBench"), ThingDefOf.Steel), center + new IntVec3(-4, 0, 3), map);
            bench.SetFaction(Faction.OfPlayer);
            ThingDef stationDef = ThingDef.Named("ROCA_DecoyStation");
            Check(stationDef.BuildableByPlayer && stationDef.researchPrerequisites.Single().defName == "ROCA_FieldComms" && stationDef.costList.Count == 2, "The decoy station can be built once field communications are known");
            CompROCADecoyStation Station()
            {
                Building b = (Building)GenSpawn.Spawn(stationDef, center, map);
                b.SetFaction(Faction.OfPlayer);
                map.powerNetManager.UpdatePowerNetsAndConnections_First(); // the game does this once a frame, not once a tick
                for (int i = 0; i < 40 && !b.GetComp<CompPowerTrader>().PowerOn; i++) { TickFor(30); }
                return b.GetComp<CompROCADecoyStation>();
            }
            Quest Running() => Find.QuestManager.QuestsListForReading.LastOrDefault(q => q.root.defName == "ROCA_Bossgroup" && q.State == QuestState.Ongoing);
            List<Thing> Drops(BossgroupDef g) => map.listerThings.ThingsOfDef(g.rewardDef);
            void ClearEnemies()
            {
                foreach (Pawn p in map.mapPawns.SpawnedPawnsInFaction(norimco).ToList()) { p.Destroy(); }
                foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).ToList()) { t.Destroy(); }
                foreach (Thing t in map.listerThings.ThingsOfDef(ThingDefOf.Fire).ToList()) { t.Destroy(); }
            }
            // Brings the group in at once instead of ticking through half a day.
            void Arrive(Quest q)
            {
                QuestPart_BossgroupArrives wait = q.PartsListForReading.OfType<QuestPart_BossgroupArrives>().Single();
                wait.minDelay = 0;
                wait.maxDelay = 1;
                TickFor(5);
            }
            void CallNow(CompROCADecoyStation station, BossgroupDef g)
            {
                station.Order(officer, g);
                for (int i = 0; i < 100 && !station.parent.Destroyed; i++) { TickFor(60); }
            }
            if (officer.Dead || !officer.Spawned)
            {
                Check(false, "Boss groups: the officer survived the sections before this one", "dead " + officer.Dead + ", spawned " + officer.Spawned);
                yield break;
            }
            foreach (Pawn p in map.mapPawns.FreeColonistsSpawned) { HealthUtility.HealNonPermanentInjuriesAndRestoreLegs(p); }
            officer.drafter.Drafted = false;
            officer.Position = center + new IntVec3(0, 0, -4);
            officer.Notify_Teleported();
            // Everything this section changes in the save, to put back afterwards.
            Dictionary<ResearchProjectDef, float> progress = Field<Dictionary<ResearchProjectDef, float>>(Find.ResearchManager, "progress");
            Dictionary<ResearchProjectDef, float> kept = new Dictionary<ResearchProjectDef, float>(progress);
            float keptFront = dmc.front;
            // The officer's skills are random. Below level 4 the longer analyses take more than the day this section waits for them.
            SkillRecord intellectual = officer.skills.GetSkill(SkillDefOf.Intellectual);
            int keptIntellectual = intellectual.Level;
            float unskilled = officer.GetStatValue(StatDefOf.ResearchSpeed);
            intellectual.Level = 10;
            Info("Research speed of the officer at Intellectual " + keptIntellectual + ": " + unskilled.ToStringPercent() + ", raised to " + officer.GetStatValue(StatDefOf.ResearchSpeed).ToStringPercent() + " for this section");

            foreach (BossgroupDef g in groups)
            {
                DefModExtension_ROCABossgroup ext = ROCABossgroups.Ext(g);
                string n = "Stage " + ext.stage + ": ";
                manager.lastBossgroupCalled = -9999999;
                List<ResearchProjectDef> locked = DefDatabase<ResearchProjectDef>.AllDefs.Where(r => r.requiredAnalyzed?.Contains(g.rewardDef) == true).ToList();
                Check(locked.Count > 0 && locked.All(r => !r.AnalyzedThingsRequirementsMet && !r.CanStartNow), n + "its intelligence is needed for research", Names(locked));
                progress[ext.research] = 0f;
                CompROCADecoyStation station = Station();
                Check(!station.CanBroadcast(g).Accepted && station.CanBroadcast(g).Reason.Contains(ext.research.LabelCap), n + "needs its research first", station.CanBroadcast(g).Reason);
                progress[ext.research] = ext.research.Cost;
                Check(station.CanOperate(officer, g).Accepted, n + "ready to call", station.CanOperate(officer, g).Reason);
                List<FloatMenuOption> menu = station.CompFloatMenuOptions(officer).ToList();
                Check(menu.Count == groups.Count && !menu[ext.stage - 1].Disabled, n + "offered on right click", string.Join(" | ", menu.Select(o => o.Label)));
                Command_Action command = station.CompGetGizmosExtra().OfType<Command_Action>().Single();
                Check(!command.defaultLabel.Contains("ROCA_") && !command.defaultDesc.Contains("ROCA_"), n + "has a button on the station", command.defaultLabel);
                string confirm = station.ConfirmText(g);
                Check(confirm.IndexOf(g.rewardDef.label, StringComparison.OrdinalIgnoreCase) >= 0 && g.waves[0].escorts.All(e => confirm.Contains("x" + e.count)) && !confirm.Contains("ROCA_"), n + "the warning lists the enemy and the reward", confirm.Replace("\n", " / "));
                Check(ROCABossgroups.WaveFor(g) == 0, n + "starts with the first wave");
                if (ext.stage == 1)
                {
                    Find.Selector.ClearSelection();
                    Find.Selector.Select(station.parent);
                    Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 8f);
                    foreach (int w in Shot("101_DecoyStation")) { yield return w; }
                    menu[0].action();
                    foreach (int w in Shot("102_DecoyConfirm")) { yield return w; }
                    CloseAll<Dialog_MessageBox>();
                }

                // Lost: the leader gets away.
                CallNow(station, g);
                Quest quest = Running();
                Check(station.parent.Destroyed && quest != null, n + "the broadcast uses up the station and starts the quest", officer.CurJobDef?.defName);
                if (quest == null) { yield break; }
                Check(quest.hidden || quest.root.defaultHidden, n + "the quest stays out of the quest list");
                station = Station();
                Check(!station.CanBroadcast(g).Accepted, n + "no second call within two days", station.CanBroadcast(g).Reason);
                manager.lastBossgroupCalled = -9999999;
                Check(!station.CanBroadcast(g).Accepted, n + "nor while a group is on its way", station.CanBroadcast(g).Reason);
                QuestPart_Alert alert = quest.PartsListForReading.OfType<QuestPart_Alert>().Single();
                Check(alert.State == QuestPartState.Enabled && !alert.label.Contains("ROCA_"), n + "an alert is up", alert.label);
                QuestPart_BossgroupArrives arrives = quest.PartsListForReading.OfType<QuestPart_BossgroupArrives>().Single();
                Check(arrives.minDelay >= 30000 && arrives.maxDelay == 60000, n + "half a day to a day of warning", arrives.minDelay + "~" + arrives.maxDelay);
                Arrive(quest);
                List<Pawn> enemies = map.mapPawns.SpawnedPawnsInFaction(norimco).ToList();
                List<Pawn> bosses = enemies.Where(p => p.kindDef == g.boss.kindDef).ToList();
                bool Wave(int index) => g.waves[index].escorts.All(e => enemies.Count(p => p.kindDef == e.kindDef) == e.count) && bosses.Count == g.waves[index].bossCount;
                Check(Wave(0) && enemies.Count == g.waves[0].bossCount + g.waves[0].escorts.Sum(e => e.count), n + "the first wave arrives as listed", string.Join(", ", enemies.GroupBy(p => p.kindDef.defName).Select(x => x.Key + " " + x.Count())));
                Check(enemies.All(p => p.Faction == norimco && p.HostileTo(Faction.OfPlayer) && p.GetLord()?.LordJob is LordJob_BossgroupAssaultColony), n + "all of them belong to NORIMCO and attack as one group");
                Check(enemies.All(p => p.Position.DistanceToEdge(map) < 25), n + "they come in from the edge", enemies.Max(p => p.Position.DistanceToEdge(map)).ToString());
                Check(alert.State != QuestPartState.Enabled, n + "the alert is gone");
                if (ext.stage == 1)
                {
                    foreach (int w in Shot("103_BossLetter")) { yield return w; }
                    Find.CameraDriver.SetRootPosAndSize(bosses[0].DrawPos, 11f);
                    TickFor(700);
                    foreach (int w in Shot("104_BossGroup")) { yield return w; }
                }
                foreach (Pawn boss in bosses.Skip(1)) { boss.Kill(null); }
                TickFor(30);
                Check(Drops(g).Count == 0 && quest.State == QuestState.Ongoing, n + "nothing is won while a leader is still standing", bosses.Count + " leaders");
                bosses[0].ExitMap(false, Rot4.North);
                TickFor(30);
                Check(quest.State == QuestState.EndedFailed && Drops(g).Count == 0 && !progression.Beaten(g), n + "a leader that gets away ends it without the intelligence", quest.State.ToString());
                ClearEnemies();

                // Tried again and won. The same wave, however often it was called.
                manager.lastBossgroupCalled = -9999999;
                Check(station.CanOperate(officer, g).Accepted && ROCABossgroups.WaveFor(g) == 0, n + "it can be called again, no harder than before", station.CanOperate(officer, g).Reason);
                CallNow(station, g);
                quest = Running();
                Arrive(quest);
                enemies = map.mapPawns.SpawnedPawnsInFaction(norimco).ToList();
                bosses = enemies.Where(p => p.kindDef == g.boss.kindDef).ToList();
                Check(Wave(0), n + "the second try is the first wave again");
                int merit = dmc.merit;
                float front = dmc.front;
                Hediff_ROCARank record = ROCARankUtil.RankHediff(officer);
                record.creditTicks = 0;
                IntVec3 last = bosses[0].Position;
                foreach (Pawn boss in Enumerable.Reverse(bosses)) { boss.Kill(null); }
                TickFor(30);
                Check(Drops(g).Count == 1 && Drops(g)[0].Position.InHorDistOf(last, 8f) && quest.State == QuestState.EndedSuccess, n + "the last leader leaves one piece of intelligence where it fell", Drops(g).Count + ", " + quest.State);
                Check(progression.Beaten(g) && dmc.merit > merit && dmc.front > front, n + "the first victory counts with the command", "merit +" + (dmc.merit - merit) + ", front +" + (dmc.front - front).ToString("0"));
                Check(record.creditTicks == Mathf.RoundToInt(ext.creditDays * GenDate.TicksPerDay), n + "and is credited toward time in rank", record.creditTicks / GenDate.TicksPerDay + "/" + ext.creditDays);
                Letter letter = Find.LetterStack.LettersListForReading.LastOrDefault(l => l.def == LetterDefOf.PositiveEvent);
                Check(letter is ChoiceLetter && !((ChoiceLetter)letter).Text.ToString().Contains("ROCA_"), n + "a letter says so", (letter as ChoiceLetter)?.Text.ToString().Replace("\n", " / "));
                ClearEnemies();

                // The research bench.
                Thing intel = Drops(g)[0];
                CompAnalyzableUnlockResearch study = intel.TryGetComp<CompAnalyzableUnlockResearch>();
                intel.DeSpawn();
                GenSpawn.Spawn(intel, center + new IntVec3(-2, 0, -2), map);
                officer.jobs.StopAll();
                study.OrderForceTarget(officer);
                Check(officer.CurJobDef == JobDefOf.AnalyzeItem, n + "a colonist takes it to a research bench", study.CanInteract(officer).Reason);
                for (int i = 0; i < 200 && !ROCABossgroups.Analyzed(g); i++) { TickFor(120); }
                Check(ROCABossgroups.Analyzed(g) && intel.Destroyed && locked.All(r => r.AnalyzedThingsRequirementsMet), n + "analyzing it lifts the lock", Names(locked));
                ChoiceLetter studied = Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().LastOrDefault();
                Check(studied != null && locked.All(r => studied.Text.ToString().Contains(r.label)), n + "the letter names the research", studied?.Text.ToString().Replace("\n", " / "));

                // From now on the waves climb.
                manager.lastBossgroupCalled = -9999999;
                merit = dmc.merit;
                station = Station();
                Check(ROCABossgroups.WaveFor(g) == 1 && station.ConfirmText(g) != confirm, n + "after that the enemy sends the second wave");
                CallNow(station, g);
                quest = Running();
                Check(ROCABossgroups.WaveFor(g) == 2, n + "and then the third");
                Arrive(quest);
                enemies = map.mapPawns.SpawnedPawnsInFaction(norimco).ToList();
                bosses = enemies.Where(p => p.kindDef == g.boss.kindDef).ToList();
                Check(Wave(1), n + "the second wave arrives as listed", string.Join(", ", enemies.GroupBy(p => p.kindDef.defName).Select(x => x.Key + " " + x.Count())));
                foreach (Pawn boss in bosses) { boss.Kill(null); }
                TickFor(30);
                Check(Drops(g).Count == 1 && dmc.merit == merit, n + "a later victory gives the item but no second reward");
                Drops(g)[0].Destroy();
                ClearEnemies();
            }

            // Which kinds ordinary raids may use. The harness has beaten every boss by now, so clear that first.
            System.Reflection.MethodInfo valid = AccessTools.Method(typeof(PawnGroupMakerUtility), "PawnGenOptionValid");
            PawnGroupMaker combat = norimco.def.pawnGroupMakers.Single(m => m.kindDef == PawnGroupKindDefOf.Combat);
            PawnGroupMakerParms parms = new PawnGroupMakerParms { groupKind = PawnGroupKindDefOf.Combat, faction = norimco, points = 5000f, tile = map.Tile };
            string Fielded(float points, int tries)
            {
                parms.points = points;
                HashSet<PawnKindDef> seen = new HashSet<PawnKindDef>();
                int most = 0;
                for (int i = 0; i < tries; i++)
                {
                    List<PawnGenOptionWithXenotype> chosen = PawnGroupMakerUtility.ChoosePawnGenOptionsByPoints(points, combat.options, parms).ToList();
                    seen.UnionWith(chosen.Select(o => o.Option.kind));
                    most = Mathf.Max(most, chosen.Count(o => o.Option.kind.defName == "ROCA_Mech_FieldCommandVehicle"));
                }
                Check(most <= 1, "Never more than one command vehicle in a raid of " + points, most.ToString());
                return string.Join(", ", groups.Where(g => seen.Contains(g.boss.kindDef)).Select(g => g.boss.kindDef.defName));
            }
            int now = Find.TickManager.TicksGame;
            manager.DebugResetDefeatedPawns();
            string before = Fielded(5000f, 60);
            Check(before == "", "Before the bosses are beaten ordinary raids do not use them", before);
            manager.Notify_PawnKilled(PawnGenerator.GeneratePawn(new PawnGenerationRequest(groups[0].boss.kindDef, norimco)));
            string after = Fielded(5000f, 60);
            Check(after == groups[0].boss.kindDef.defName, "Beating the first one lets that kind join raids", after);

            // The aura and the armour of the command vehicle.
            ClearEnemies();
            PawnKindDef vehicleKind = DefDatabase<PawnKindDef>.GetNamed("ROCA_Mech_FieldCommandVehicle");
            HediffDef link = DefDatabase<HediffDef>.GetNamed("ROCA_Hediff_CommandLink");
            Pawn Enemy(PawnKindDef k, IntVec3 at, Faction f)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(k, f, PawnGenerationContext.NonPlayer));
                GenSpawn.Spawn(p, at, map, Rot4.South);
                p.stances.stunner.StunFor(100000, null, false, false);
                return p;
            }
            PawnKindDef rifle = DefDatabase<PawnKindDef>.GetNamed("ROCA_Mech_PLANSynthroid_Rifle");
            Pawn near = Enemy(rifle, center + new IntVec3(-3, 0, -5), norimco), far = Enemy(rifle, CellFinder.RandomClosewalkCellNear(center + new IntVec3(22, 0, 0), map, 4), norimco);
            Pawn hive = Enemy(PawnKindDefOf.Mech_Scyther, center + new IntVec3(3, 0, -5), Faction.OfMechanoids);
            float alone = near.GetStatValue(StatDefOf.AimingDelayFactor);
            Pawn vehicle = Enemy(vehicleKind, center + new IntVec3(0, 0, -5), norimco);
            TickFor(130);
            bool Linked(Pawn p) => p.health.hediffSet.HasHediff(link);
            Check(Linked(near) && !Linked(far) && !Linked(hive) && !Linked(vehicle) && !Linked(officer), "The command vehicle links only its own side's machines, and only nearby");
            Check(near.GetStatValue(StatDefOf.AimingDelayFactor, true, -1) < alone * 0.75f, "Linked machines aim faster", alone.ToString("0.00") + " -> " + near.GetStatValue(StatDefOf.AimingDelayFactor).ToString("0.00"));
            Check(vehicle.equipment?.Primary?.def.defName == "ROCA_MechGun_CarrierHMG", "It mounts the heavy machine gun", vehicle.equipment?.Primary?.def.defName);
            Find.CameraDriver.SetRootPosAndSize(vehicle.DrawPos, 6f);
            Find.Selector.ClearSelection();
            foreach (Rot4 rot in new[] { Rot4.South, Rot4.East, Rot4.North })
            {
                vehicle.Rotation = rot;
                foreach (int w in Shot("105_CommandVehicle_" + rot.ToStringHuman())) { yield return w; }
            }
            if (!ModsConfig.IsActive("CETeam.CombatExtended"))
            {
                ThingDef rocket = ThingDef.Named("ROCA_M72Rocket").Verbs[0].defaultProjectile;
                float whole = vehicle.health.summaryHealth.SummaryHealthPercent;
                vehicle.TakeDamage(new DamageInfo(rocket.projectile.damageDef, rocket.projectile.GetDamageAmount((Thing)null), rocket.projectile.GetArmorPenetration((Thing)null), -1f, officer));
                Info("One 66mm rocket (" + rocket.projectile.GetDamageAmount((Thing)null) + " damage) takes the vehicle from " + whole.ToStringPercent() + " to " + vehicle.health.summaryHealth.SummaryHealthPercent.ToStringPercent());
            }
            if (!vehicle.Dead) { vehicle.Kill(null); }
            Check(!Linked(near), "The link is gone the moment the vehicle is destroyed");
            near.Destroy(); far.Destroy(); hive.Destroy();
            ClearEnemies();

            // The three pieces of intelligence on the ground, and below them the boss rewards of Dead Man's Switch they are drawn after (with -Dmse).
            List<Thing> shown = new List<Thing>();
            void Row(IEnumerable<ThingDef> defs, int z)
            {
                int x = -5;      // beside the officer who worked the station
                foreach (ThingDef def in defs.Where(d => d != null)) { shown.Add(GenSpawn.Spawn(ThingMaker.MakeThing(def), center + new IntVec3(x += 1, 0, z), map)); }
            }
            Row(groups.Select(g => g.rewardDef), -4);
            Row(new[] { "ComponentTransmitter", "ComponentFireControl", "ComponentControlChip", "Neurocomputer" }.Select(DefDatabase<ThingDef>.GetNamedSilentFail), -5);
            Find.CameraDriver.SetRootPosAndSize((center + new IntVec3(-3, 0, -4)).ToVector3Shifted(), 4f);
            foreach (int w in Shot("106_Intelligence")) { yield return w; }
            foreach (Thing thing in shown) { thing.Destroy(); }

            // Without the command there is nothing to pay out, but the way forward stays open.
            manager.lastBossgroupCalled = -9999999;
            bool collapsed = dmc.collapsed;
            dmc.collapsed = true;
            Field<List<BossgroupDef>>(progression, "beaten").Clear();
            CompROCADecoyStation lastStation = Station();
            Check(lastStation.CanOperate(officer, groups[0]).Accepted, "After the command has collapsed the enemy can still be drawn out", lastStation.CanOperate(officer, groups[0]).Reason);
            Check(progression.Notify_BossgroupDefeated(groups[0], map) == null && progression.Beaten(groups[0]), "It then pays no reward");
            dmc.collapsed = collapsed;
            lastStation.parent.Destroy();
            generator.Destroy();
            bench.Destroy();

            progress.Clear();
            foreach (KeyValuePair<ResearchProjectDef, float> p in kept) { progress[p.Key] = p.Value; }
            dmc.front = keptFront;
            intellectual.Level = keptIntellectual;
            manager.lastBossgroupCalled = -9999999;
        }

        /// <summary>The PU floor: its colours in the build menu, how it looks beside vanilla floors, how little filth it takes, and the tox gas of a fire on it.</summary>
        /// <summary>The research tree: layout, texts, what each project unlocks, and carrying over saves from the first tree.</summary>
        private static IEnumerable<int> ResearchTreeSection()
        {
            Section("Research tree");
            ResearchTabDef tab = DefDatabase<ResearchTabDef>.GetNamed("ROCA_Research");
            ModContentPack mod = tab.modContentPack;
            bool ce = ModsConfig.IsActive("CETeam.CombatExtended"), exosuit = ModsConfig.IsActive("Aoba.Exosuit.Framework");
            List<ResearchProjectDef> tree = DefDatabase<ResearchProjectDef>.AllDefs.Where(r => r.tab == tab).ToList();
            ResearchProjectDef R(string n) => DefDatabase<ResearchProjectDef>.GetNamed(n);
            string Names(IEnumerable<Def> defs) => string.Join(", ", defs.Select(d => d.defName));

            Check(tree.Count == (exosuit ? 18 : 16), "Every project is on the tab", tree.Count.ToString());
            Check(tree.Select(r => (r.ResearchViewX, r.ResearchViewY)).Distinct().Count() == tree.Count && tree.All(r => r.ResearchViewX == r.researchViewX && r.ResearchViewY == r.researchViewY), "No two share a place, and the game moved none of them");
            Check(tree.All(r => r.prerequisites.Where(p => p.tab == tab).All(p => p.ResearchViewX < r.ResearchViewX)), "Prerequisites stand to the left");
            Check(tree.All(r => !r.ConfigErrors().Any()), "No config errors", string.Join("; ", tree.SelectMany(r => r.ConfigErrors())));
            Check(tree.All(r => r.description.Length > 15 && !r.description.Contains("TODO") && !r.description.Contains("...") && !r.label.StartsWith("ROCA_")), "Each has a description");
            foreach (ResearchProjectDef r in tree.OrderBy(r => r.ResearchViewX).ThenBy(r => r.ResearchViewY))
            {
                Info(r.defName + " (" + r.label + ", " + r.Cost + "): " + Names(r.UnlockedDefs));
            }
            string[] later = { "ROCA_SignalDeception", "ROCA_StrategicDeception", "ROCA_CommandNetwork" };
            List<ResearchProjectDef> idle = tree.Where(r => !r.UnlockedDefs.Any()).ToList();
            Check(idle.All(r => later.Contains(r.defName)), "Only the projects for boss groups and missions make nothing", Names(idle));

            IEnumerable<ResearchProjectDef> Needs(RecipeDef r) => (r.researchPrerequisites ?? new List<ResearchProjectDef>()).Concat(new[] { r.researchPrerequisite }).Where(x => x != null);
            List<RecipeDef> recipes = DefDatabase<RecipeDef>.AllDefs.Where(r => r.ProducedThingDef?.modContentPack == mod && (r.ProducedThingDef.IsWeapon || r.ProducedThingDef.IsApparel || r.defName.Contains("Missile") || r.defName.Contains("Module") || r.defName.Contains("Turret"))).ToList();
            List<RecipeDef> outside = recipes.Where(r => !Needs(r).Any(x => x.tab == tab)).ToList();
            Check(recipes.Count > 40 && outside.All(r => r.ProducedThingDef.defName is "ROCA_Apparel_HelmetNightVision" or "ROCA_Weeder"), "All " + recipes.Count + " recipes for this mod's gear need research from this tab", Names(outside));

            Check(ThingDef.Named("ROCA_Turret_T74GPMG").researchPrerequisites.NullOrEmpty(), "The machine gun does not inherit the need for mortars");
            // Which project each item belongs to must not depend on Combat Extended.
            foreach ((string item, string project) in new[] { ("ROCA_T57R", "ROCA_Research_A"), ("ROCA_T65AR", "ROCA_Research_A"), ("ROCA_T77SMG", "ROCA_Research_A"), ("ROCA_M72Rocket", "ROCA_SquadSupport"), ("ROCA_Turret_T74GPMG", "ROCA_SquadSupport"), ("ROCA_Turret_Mortar81mm", "ROCA_SquadSupport"),
                ("ROCA_Apparel_RadioBackpack", "ROCA_FieldComms"), ("ROCA_T85GL", "ROCA_Research_B"), ("ROCA_T91SAR", "ROCA_Research_B"), ("ROCA_T91AR", "ROCA_NewRifle"), ("ROCA_T93K1SR", "ROCA_NewRifle"), ("ROCA_M249SAW", "ROCA_HeavySupport"), ("ROCA_Apparel_T91GMG", "ROCA_HeavySupport"), ("ROCA_Apparel_TOW", "ROCA_AntiArmorOps"), ("ROCA_Kestrel", "ROCA_AntiArmorOps"),
                ("ROCA_InfantrySearchRadar", "ROCA_FieldAirDefense"), ("ROCA_XT68AR", "ROCA_Research_C"), ("ROCA_Apparel_JavelinLauncher", "ROCA_PrecisionGuided"), ("ROCA_KestrelII", "ROCA_PrecisionGuided") })
            {
                List<RecipeDef> makes = DefDatabase<RecipeDef>.AllDefs.Where(r => r.ProducedThingDef?.defName == item).ToList();
                Check(makes.Count > 0 && makes.All(r => Needs(r).Contains(R(project))), item + " needs " + project, string.Join("; ", makes.Select(r => r.defName + ": " + Names(Needs(r)))));
            }

            // Carrying over: put the progress of a first-tree save in, run it, then put everything back.
            Dictionary<ResearchProjectDef, float> progress = Field<Dictionary<ResearchProjectDef, float>>(Find.ResearchManager, "progress");
            Dictionary<ResearchProjectDef, float> kept = new Dictionary<ResearchProjectDef, float>(progress);
            void Old(params (string name, float amount)[] old)
            {
                foreach (ResearchProjectDef r in tree) { progress[r] = 0f; }
                progress[R("Fabrication")] = 0f;
                progress[R("BlowbackOperation")] = 0f;
                progress[R("PrecisionRifling")] = 0f;
                foreach ((string name, float amount) in old) { progress[R(name)] = amount; }
            }
            string Finished() => string.Join(",", tree.Where(r => r.IsFinished).Select(r => r.defName.Replace("ROCA_", "")).OrderBy(n => n, StringComparer.Ordinal));
            string Sorted(string names) => string.Join(",", names.Split(' ').Where(n => exosuit || !n.StartsWith("Walker")).OrderBy(n => n, StringComparer.Ordinal));
            Old(("ROCA_Research_A", 250f));
            Check(!R("ROCA_Research_A").IsFinished, "The raised cost alone would undo finished research");
            WorldComponent_ROCAProgression.MigrateFirstTree(false);
            Check(Finished() == Sorted("Research_A FieldComms SquadSupport"), "Old save, first project done", Finished());
            Old(("ROCA_Research_A", 250f), ("ROCA_Research_B", 500f), ("ROCA_Research_C", 500f), ("ROCA_BDU", 100f), ("ROCA_VestGear", 150f));
            WorldComponent_ROCAProgression.MigrateFirstTree(false);
            Check(Finished() == Sorted("Research_A FieldComms SquadSupport Research_B NewRifle FieldAirDefense WalkerFrame Research_C HeavySupport AntiArmorOps PrecisionGuided WalkerArmament BDU"), "Old save, weapons done", Finished());
            Check(R("ROCA_VestGear").ProgressReal == 150f && !R("Fabrication").IsFinished, "Unfinished research keeps its progress, and no vanilla research is given away");
            Old(("PrecisionRifling", R("PrecisionRifling").Cost));
            WorldComponent_ROCAProgression.MigrateFirstTree(false);
            Check(Finished() == "", "Without Combat Extended vanilla research carries nothing over", Finished());
            WorldComponent_ROCAProgression.MigrateFirstTree(true);
            Check(Finished() == Sorted("Research_A Research_B NewRifle"), "Old Combat Extended save, rifles done", Finished());
            progress.Clear();
            foreach (KeyValuePair<ResearchProjectDef, float> p in kept) { progress[p.Key] = p.Value; }
            Check(Find.World.GetComponent<WorldComponent_ROCAProgression>() is { } comp && Field<int>(comp, "version") == WorldComponent_ROCAProgression.CurrentVersion, "A new game starts at the current version");

            Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Research, false);
            MainTabWindow_Research window = Find.WindowStack.WindowOfType<MainTabWindow_Research>();
            Check(window != null, "The research window opens");
            if (window != null)
            {
                window.CurTab = tab;
                window.Select(R("ROCA_SquadSupport"));
                foreach (int w in Shot("100_ResearchTree")) { yield return w; }
            }
            Find.MainTabsRoot.EscapeCurrentTab(false);
        }

        private static IEnumerable<int> FloorSection(Map map)
        {
            Section("PU floor");
            DesignatorDropdownGroupDef group = DefDatabase<DesignatorDropdownGroupDef>.GetNamed("ROCA_PUFloor");
            List<TerrainDef> colours = DefDatabase<TerrainDef>.AllDefs.Where(d => d.designatorDropdown == group).ToList();
            TerrainDef floor = TerrainDef.Named("ROCA_PUFloorGreen"), burned = TerrainDef.Named("ROCA_PUFloorBurned"), wood = TerrainDef.Named("WoodPlankFloor");
            int wanted = DefDatabase<ColorDef>.AllDefs.Count(d => d.colorType == ColorType.Structure);
            Check(colours.Count == wanted && wanted > 0 && colours.Select(d => d.colorDef).Distinct().Count() == wanted, "There is one for every structure colour, like carpet", colours.Count + " of " + wanted);
            Check(colours.All(d => d.BuildableByPlayer && d.burnedDef == burned && d.HasModExtension<ModExtension_ToxicWhenBurning>()), "Each can be built, burns down to the burned floor and is toxic when it burns");
            Info("Label: " + floor.label + "; " + floor.description);

            // The colour menu.
            foreach (ResearchProjectDef r in floor.researchPrerequisites) { Find.ResearchManager.FinishProject(r); }
            Designator_Dropdown menu = DesignationCategoryDefOf.Floors.AllResolvedDesignators.OfType<Designator_Dropdown>().FirstOrDefault(d => d.Elements.OfType<Designator_Build>().Any(e => e.PlacingDef == floor));
            Check(menu != null && menu.Visible && menu.Elements.Count == wanted, "The build menu has one button with all colours", menu?.Elements.Count.ToString());
            if (menu != null)
            {
                menu.ProcessInput(new Event());
                FloatMenuGrid grid = Find.WindowStack.WindowOfType<FloatMenuGrid>();
                Check(grid != null, "The button opens the colour grid");
                if (grid != null)
                {
                    List<FloatMenuGridOption> options = (List<FloatMenuGridOption>)AccessTools.Field(typeof(FloatMenuGrid), "options").GetValue(grid);
                    Find.WindowStack.TryRemove(grid, false);
                    Find.WindowStack.Add(new PinnedGrid(options));
                    foreach (int w in Shot("92a_PUFloor_Colours")) { yield return w; }
                    CloseAll<PinnedGrid>();
                }
                Find.DesignatorManager.Deselect();
            }
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 100, c => CellRect.CenteredOn(c, 34, 24).Cells.All(x => x.InBounds(map) && !x.Fogged(map)), out IntVec3 center))
            {
                Check(false, "Floors: found room");
                yield break;
            }
            CellRect area = CellRect.CenteredOn(center, 34, 24);
            void Clean(TerrainDef under)
            {
                foreach (IntVec3 c in area.Cells)
                {
                    foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && t is not Pawn).ToList()) { if (!t.Destroyed) { t.Destroy(); } }
                    map.terrainGrid.SetTerrain(c, under);
                    map.roofGrid.SetRoof(c, null);
                    map.areaManager.Home[c] = false;
                }
                map.gasGrid.Debug_ClearAll();
            }
            int GasTotal() => area.Cells.Sum(c => c.GasDensity(map, GasType.ToxGas));
            Clean(TerrainDefOf.Concrete);
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + 12f - GenLocalDate.HourFloat(map)) % 24f * GenDate.TicksPerHour));
            map.weatherManager.curWeather = map.weatherManager.lastWeather = WeatherDefOf.Clear;
            map.weatherDecider.DisableRainFor(GenDate.TicksPerDay);

            // Picture: green, burned, vanilla wood; below vanilla carpet in the same green, then two more colours.
            TerrainDef[] samples = { floor, burned, wood, TerrainDef.Named("CarpetGreen"), colours[colours.Count / 3], colours[colours.Count * 2 / 3] };
            for (int i = 0; i < samples.Length; i++)
            {
                foreach (IntVec3 c in new CellRect(center.x - 15 + i % 3 * 10, i < 3 ? center.z + 1 : center.z - 8, 9, 8).Cells)
                {
                    map.terrainGrid.SetTerrain(c, samples[i]);
                }
            }
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 12f);
            foreach (int w in Shot("92_PUFloor")) { yield return w; }

            // Filth: the same amount of dirt dropped on both. Vanilla lets blood, vomit and ash ignore the multiplier.
            int Stained(TerrainDef d)
            {
                Clean(d);
                foreach (IntVec3 c in area.Cells) { FilthMaker.TryMakeFilth(c, map, ThingDefOf.Filth_Dirt); }
                return area.Cells.Count(c => c.GetFirstThing(map, ThingDefOf.Filth_Dirt) != null);
            }
            int onConcrete = Stained(TerrainDefOf.Concrete), onFloor = Stained(floor);
            Check(onFloor > 0 && onFloor < onConcrete * 0.4f, "It takes far less filth than concrete", onFloor + " against " + onConcrete + " of " + area.Area + " cells");

            // Fire in a closed room, on wood and on PU.
            CellRect outer = CellRect.CenteredOn(center, 4);
            void Room(TerrainDef d)
            {
                Clean(TerrainDefOf.Concrete);
                foreach (IntVec3 c in outer.EdgeCells) { GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), c, map); }
                foreach (IntVec3 c in outer.Cells) { map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed); }
                foreach (IntVec3 c in outer.ContractedBy(1).Cells) { map.terrainGrid.SetTerrain(c, d); }
                map.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();
                FireUtility.TryStartFireIn(center, map, 0.5f, null);
            }
            Room(wood);
            TickFor(900);
            Check(center.ContainsStaticFire(map) && GasTotal() == 0, "Burning wood gives off no tox gas", "gas " + GasTotal());
            Room(floor);
            TickFor(900);
            int early = GasTotal();
            Check(center.ContainsStaticFire(map) && early > 0, "A burning PU floor gives off tox gas", early + " after 900 ticks from one fire");
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 8f);
            List<string> course = new List<string>();
            for (int i = 0; i < 12; i++)
            {
                TickFor(300);
                course.Add(GasTotal() + " (" + area.Cells.Count(c => c.ContainsStaticFire(map)) + ")");
            }
            Check(GasTotal() > early, "The gas builds up as the fire spreads", string.Join(", ", course) + " gas (fires) every 300 ticks");
            foreach (int w in Shot("92b_PUFloor_Fire")) { yield return w; }
            TickFor(4500);
            Check(center.GetTerrain(map) == burned, "It burns down to the burned floor", center.GetTerrain(map).defName);
            foreach (Thing t in map.listerThings.ThingsOfDef(ThingDefOf.Fire).ToList()) { t.Destroy(); }
            // All of it: what is left of the PU would catch fire again in the heat.
            foreach (IntVec3 c in outer.ContractedBy(1).Cells) { map.terrainGrid.SetTerrain(c, burned); }
            map.gasGrid.Debug_ClearAll();
            FireUtility.TryStartFireIn(center, map, 0.5f, null);
            TickFor(450);
            Check(GasTotal() == 0, "The burned floor gives off nothing", "gas " + GasTotal());
            foreach (Thing t in map.listerThings.ThingsOfDef(ThingDefOf.Fire).ToList()) { t.Destroy(); }

            // Pallets on concrete, in the same closed room: only the plastic ones are toxic, standing or packed, and they leave no fuel behind.
            foreach ((string name, bool packed) in new[] { ("ROCA_Pallet_Large", false), ("ROCA_PalletPlastic_Large", false), ("ROCA_PalletPlastic_Large", true) })
            {
                Room(TerrainDefOf.Concrete);
                map.gasGrid.Debug_ClearAll();
                Thing pallet = ThingMaker.MakeThing(ThingDef.Named(name));
                Thing placed = GenSpawn.Spawn(packed ? pallet.MakeMinified() : pallet, center, map);
                FireUtility.TryStartFireIn(center, map, 0.5f, null);
                TickFor(600);
                int gas = GasTotal();
                Check(name.Contains("Plastic") ? gas > 0 : gas == 0, name + (packed ? ", packed" : "") + (name.Contains("Plastic") ? ": gives off tox gas when it burns" : ": burns without tox gas"), "gas " + gas);
                if (!placed.Destroyed) { placed.TakeDamage(new DamageInfo(DamageDefOf.Flame, 9999f)); }
                Check(placed.Destroyed && !outer.Cells.Any(c => c.GetFirstThing(map, ThingDefOf.Chemfuel) != null), name + (packed ? ", packed" : "") + ": burns up without leaving chemfuel");
                foreach (Thing t in map.listerThings.ThingsOfDef(ThingDefOf.Fire).ToList()) { t.Destroy(); }
            }
            map.gasGrid.Debug_ClearAll();
            Clean(TerrainDefOf.Concrete);
        }

        /// <summary>The fire division sign: only on south faces, reads the room behind its wall, shows the worst cargo.</summary>
        private static IEnumerable<int> SignSection(Map map)
        {
            Section("Fire division sign");
            ThingDef signDef = ThingDef.Named("ROCA_FireDivisionSign");
            ThingDef Crate(string name) => ThingDef.Named("ROCA_StorageCrate_" + name);
            QuestNode_Root_ROCALongStorage root = (QuestNode_Root_ROCALongStorage)DefDatabase<QuestScriptDef>.GetNamed("ROCA_Garrison_LongStorage").root;
            string Divisions(string kind) => string.Join(",", root.containerDefs.Where(d => d.GetCompProperties<CompProperties_ROCAStoredCargo>().cargoKind == kind)
                .Select(d => d.GetModExtension<ROCAFireDivisionExtension>()?.division ?? 0));
            foreach ((string kind, string want) in new[] { ("general", "0,0,0,0"), ("gun", "0,0,0"), ("ammo", "4,2,2"), ("missile", "1,1,1"), ("instrument", "0,0,0"), ("fuel", "3,3,3,3"), ("chemical", "0,0,0,0") })
            {
                Check(Divisions(kind) == want, "Fire divisions of " + kind + " cargo", Divisions(kind));
            }
            Check(Enumerable.Range(0, 5).All(i => ContentFinder<Texture2D>.Get("Things/Building/Misc/ROCA/Signs/FireDivision_" + i, false) != null) && signDef.uiIcon != BaseContent.BadTex && signDef.BuildableByPlayer, "The pictures of the sign load, and it can be built");

            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 100, c => CellRect.CenteredOn(c, 36, 20).Cells.All(x => x.InBounds(map) && !x.InNoBuildEdgeArea(map) && !x.Fogged(map)), out IntVec3 center))
            {
                Check(false, "Signs: found room");
                yield break;
            }
            CellRect area = CellRect.CenteredOn(center, 36, 20);
            void Clean()
            {
                foreach (IntVec3 c in area.Cells)
                {
                    foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && t is not Pawn).ToList()) { if (!t.Destroyed) { t.Destroy(); } }
                    map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete);
                    map.roofGrid.SetRoof(c, null);
                }
            }
            T Put<T>(ThingDef d, IntVec3 at, ThingDef stuff = null) where T : Thing
            {
                Thing t = GenSpawn.Spawn(ThingMaker.MakeThing(d, stuff), at, map, Rot4.North);
                t.SetFaction(Faction.OfPlayer);
                return (T)t;
            }
            Building_ROCAFireDivisionSign Sign(IntVec3 at) => Put<Building_ROCAFireDivisionSign>(signDef, at);
            Clean();
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + 12f - GenLocalDate.HourFloat(map)) % 24f * GenDate.TicksPerHour));
            map.weatherManager.curWeather = WeatherDefOf.Clear;

            // Five rooms side by side, sharing walls. No roofs, so that the picture shows the cargo.
            CellRect Room(int i) => new CellRect(center.x - 15 + i * 6, center.z - 1, 7, 7);
            for (int i = 0; i < 5; i++)
            {
                foreach (IntVec3 c in Room(i).EdgeCells.Where(c => c.GetEdifice(map) == null)) { Put<Building>(ThingDefOf.Wall, c, ThingDefOf.Steel); }
            }
            map.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();
            IntVec3 Under(int i) => new IntVec3(Room(i).minX + 3, 0, Room(i).minZ - 1);
            IntVec3 Inside(int i) => new IntVec3(Room(i).minX + 3, 0, Room(i).minZ + 2);

            // Where it may hang.
            CellRect first = Room(0);
            AcceptanceReport Try(IntVec3 c, Rot4 rot) => GenConstruct.CanPlaceBlueprintAt(signDef, c, rot, map);
            Check(Try(Under(0), Rot4.North).Accepted, "It can hang on the south face of an outer wall", Try(Under(0), Rot4.North).Reason);
            Check(Try(new IntVec3(first.minX + 3, 0, first.maxZ - 1), Rot4.North).Accepted, "And on the south face inside a room", Try(new IntVec3(first.minX + 3, 0, first.maxZ - 1), Rot4.North).Reason);
            (string side, IntVec3 cell, Rot4 toWall)[] wrong = { ("north", new IntVec3(first.minX + 3, 0, first.maxZ + 1), Rot4.South), ("west", new IntVec3(first.minX - 1, 0, first.minZ + 3), Rot4.East),
                ("east", new IntVec3(Room(4).maxX + 1, 0, first.minZ + 3), Rot4.West), ("open ground", new IntVec3(first.minX + 3, 0, first.minZ - 4), Rot4.North) };
            foreach ((string side, IntVec3 cell, Rot4 toWall) in wrong)
            {
                Check(!Try(cell, toWall).Accepted && !Try(cell, Rot4.North).Accepted, "Not on the " + side + (side == "open ground" ? "" : " face"), Try(cell, toWall).Reason);
            }
            Designator_Build designator = new Designator_Build(signDef), lamp = new Designator_Build(ThingDef.Named("WallLamp"));
            foreach (Designator_Build d in new[] { designator, lamp })
            {
                d.Selected();
                AccessTools.Method(typeof(Designator_Place), "HandleRotation").Invoke(d, new object[] { RotationDirection.Clockwise });
            }
            Rot4 RotOf(Designator_Build d) => (Rot4)AccessTools.Field(typeof(Designator_Place), "placingRot").GetValue(d);
            Check(RotOf(designator) == Rot4.North, "The build tool never turns the sign", RotOf(designator).ToStringHuman());
            Check(RotOf(lamp) != Rot4.North, "It still turns a wall lamp", RotOf(lamp).ToStringHuman());

            // One division per room; the last one holds cargo without any.
            string[] cargo = { "Missile_Medium", "Ammo_Medium", "Fuel_Medium", "Ammo_Tiny", "Chemical_Medium" };
            Building_ROCAFireDivisionSign[] signs = new Building_ROCAFireDivisionSign[5];
            for (int i = 0; i < 5; i++)
            {
                signs[i] = Sign(Under(i));
            }
            Check(signs.All(s => s.Division == 0), "Empty rooms: the signs are blank");
            for (int i = 0; i < 5; i++) { Put<Building>(Crate(cargo[i]), Inside(i)); }
            TickFor(260);
            string shown = string.Join(",", signs.Select(s => s.Division));
            Check(shown == "1,2,3,4,0", "Each sign outside shows the division of the room behind it", shown);
            Check(signs.All(s => !s.GetInspectString().Contains("ROCA_") && !s.GetInspectString().Contains("\n\n")) && signs[1].GetInspectString().Contains(Crate("Ammo_Medium").label), "The inspect pane explains it", signs[1].GetInspectString().Replace("\n", " / ") + " | " + signs[4].GetInspectString().Replace("\n", " / "));
            Building_ROCAFireDivisionSign indoors = Sign(new IntVec3(Room(2).minX + 3, 0, Room(2).maxZ - 1));
            Check(indoors.Division == 3, "A sign inside shows its own room, as there is only open ground behind the wall", indoors.Division.ToString());
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize((center + new IntVec3(0, 0, 1)).ToVector3Shifted(), 12f);
            foreach (int w in Shot("91e_FireDivisionSigns")) { yield return w; }
            Find.Selector.Select(signs[1], false, false);
            Find.CameraDriver.SetRootPosAndSize((Under(1) + new IntVec3(3, 0, 2)).ToVector3Shifted(), 6f);
            foreach (int w in Shot("91f_FireDivisionSign_Selected")) { yield return w; }
            Find.Selector.ClearSelection();

            // The worst cargo counts, and it follows when the cargo leaves.
            Thing missile = Put<Building>(Crate("Missile_Tiny"), Inside(3) + new IntVec3(-2, 0, 2));
            TickFor(260);
            Check(signs[3].Division == 1 && signs[2].Division == 3, "Mixed cargo: the most dangerous one counts, in that room only", signs[3].Division + ", next door " + signs[2].Division);
            missile.Destroy();
            TickFor(260);
            Check(signs[3].Division == 4, "It drops back when that cargo is gone", signs[3].Division.ToString());

            // A thicker wall, and saving.
            foreach (IntVec3 c in new CellRect(first.minX, first.minZ - 2, 7, 2).Cells)
            {
                foreach (Thing t in c.GetThingList(map).Where(t => t is Building_ROCAFireDivisionSign).ToList()) { t.Destroy(); }
                Put<Building>(ThingDefOf.Wall, c, ThingDefOf.Steel);
            }
            Building_ROCAFireDivisionSign thick = Sign(new IntVec3(first.minX + 3, 0, first.minZ - 3));
            Check(thick.Division == 1, "It reads through a wall three cells thick", thick.Division.ToString());
            string xml = Scribe.saver.DebugOutputFor(signs[1]);
            Check(xml.Contains("<fireDivision>2</fireDivision>") && xml.Contains("<fireDivisionCargo>ROCA_StorageCrate_Ammo_Medium</fireDivisionCargo>"), "The division is saved with the sign");

            // Cost, with the crates above on the map.
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 10000; i++) { signs[1 + i % 4].Refresh(); }
            double micro = watch.Elapsed.TotalMilliseconds * 1000 / 10000;
            Check(micro < 100, "One reading is cheap", micro.ToString("0.00") + " microseconds; 50 signs: " + (micro * 50 / 250).ToString("0.000") + " a tick");

            new IntVec3(Under(1).x, 0, Under(1).z + 1).GetEdifice(map).Destroy();
            Check(signs[1].Destroyed, "It goes when its wall goes");
            Clean();
        }

        /// <summary>Every storage crate the quests can send, in all directions, the pallets and the pallet jack, and the garrison's reason for each kind of cargo.</summary>
        private static IEnumerable<int> CratesSection(Map map)
        {
            Section("Storage crates");
            QuestScriptDef garrisonQuest = DefDatabase<QuestScriptDef>.GetNamed("ROCA_Garrison_LongStorage");
            QuestNode_Root_ROCALongStorage root = (QuestNode_Root_ROCALongStorage)garrisonQuest.root;
            List<ThingDef> crates = root.containerDefs.ToList();
            Check(crates.Count == 24 && crates.All(d => d.HasComp(typeof(CompROCAStoredCargo)))
                && ((QuestNode_Root_ROCALongStorage)DefDatabase<QuestScriptDef>.GetNamed("ROCA_DMC_M7_LongStorage").root).containerDefs.SequenceEqual(crates), "Both storage quests offer all the crates", crates.Count.ToString());
            foreach (ThingDef d in crates.Concat(new[] { "ROCA_WeaponCrate_T65Rifle", "ROCA_SupplyCrate_Small", "ROCA_SupplyCrate_Medium", "ROCA_SupplyCrate_Large" }.Select(ThingDef.Named)))
            {
                Check(d.graphicData.texPath.Contains("/Crates/") && new[] { "_south", "_east", "_north" }.All(s => ContentFinder<Texture2D>.Get(d.graphicData.texPath + s, false) != null) && d.uiIcon != BaseContent.BadTex, d.defName + ": pictures load");
            }
            try
            {
                foreach (IGrouping<string, ThingDef> kind in crates.GroupBy(d => d.GetCompProperties<CompProperties_ROCAStoredCargo>().cargoKind))
                {
                    root.containerDefs = new List<ThingDef> { kind.First() };
                    Slate slate = new Slate();
                    slate.Set("points", 900f);
                    slate.Set("map", map);
                    string text = QuestGen.Generate(garrisonQuest, slate).description.RawText;
                    Check(!text.Contains("[") && !text.Contains("storageReason") && !text.Contains("ROCA_"), "The order's reason fits the cargo: " + kind.Key, text.Substring(0, Math.Min(110, text.Length)));
                }
            }
            finally
            {
                root.containerDefs = crates;
            }

            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 100, c => CellRect.CenteredOn(c, 30, 30).Cells.All(x => x.InBounds(map) && !x.Fogged(map)), out IntVec3 center))
            {
                Check(false, "Crates: found room");
                yield break;
            }
            foreach (IntVec3 c in CellRect.CenteredOn(center, 30, 30).Cells)
            {
                foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && t is not Pawn).ToList()) { t.Destroy(); }
                map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete);
            }
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + 12f - GenLocalDate.HourFloat(map)) % 24f * GenDate.TicksPerHour));
            int placed = 0;
            Rot4[] rotations = { Rot4.South, Rot4.East, Rot4.North, Rot4.West };
            for (int row = 0; row < rotations.Length; row++)
            {
                int x = center.x - 14;
                foreach (ThingDef d in crates.Where(d => d.size.x < 3 && !d.defName.Contains("_Fuel_") && !d.defName.Contains("_Chemical_")))   // the liquids: HazardSection
                {
                    IntVec2 size = rotations[row].IsHorizontal ? d.size.Rotated() : d.size;
                    if (d.size.x == 1 && d.size.z == 1 && row > 1 && d != crates[0]) { continue; }
                    CellRect rect = new CellRect(x, center.z + 7 - row * 4, size.x, size.z);
                    if (rect.maxX > center.x + 15) { break; }
                    IntVec3 at = rect.Cells.First(c => GenAdj.OccupiedRect(c, rotations[row], d.size) == rect);
                    GenSpawn.Spawn(ThingMaker.MakeThing(d), at, map, rotations[row]).SetFaction(Faction.OfPlayer);
                    placed++;
                    x += size.x + (d.size.x == 2 ? 1 : 0);
                }
            }
            // Crates cannot be packed; the small ones are pushed by hand, the large ones need the jack.
            Check(crates.All(d => !d.Minifiable && d.HasComp(typeof(CompRelocatable)) && d.placeWorkers?.Contains(typeof(PlaceWorker_ROCAOnPallet)) == true),
                "No storage crate can be uninstalled, all can be moved, and only onto pallets", string.Join(", ", crates.Where(d => d.Minifiable || !d.HasComp(typeof(CompRelocatable))).Select(d => d.defName)));
            Check(crates.All(d => ROCACrates.NeedsJack(d) == d.size.Area >= 4), "Exactly the 2x2 and larger crates need a pallet jack");
            Check(new[] { "ROCA_SupplyCrate_Small", "ROCA_SupplyCrate_Medium", "ROCA_SupplyCrate_Large" }.Select(ThingDef.Named).All(d => !d.Minifiable && d.HasComp(typeof(CompRelocatable)) && ROCACrates.NeedsJack(d) == d.size.Area >= 4 && d.placeWorkers.NullOrEmpty()), "DMC supply crates cannot be uninstalled, can be moved like storage crates, and stand anywhere");
            // Bottom rows: each pallet empty and with a crate on it, then the jack in four directions.
            int px = center.x - 14, pz = center.z - 9;
            void Put(string name, Rot4 rot, string cargo = null)
            {
                ThingDef d = ThingDef.Named(name);
                IntVec2 size = rot.IsHorizontal ? d.size.Rotated() : d.size;
                CellRect rect = new CellRect(px, pz, size.x, size.z);
                IntVec3 at = rect.Cells.First(c => GenAdj.OccupiedRect(c, rot, d.size) == rect);
                GenSpawn.Spawn(ThingMaker.MakeThing(d, d.MadeFromStuff ? GenStuff.DefaultStuffFor(d) : null), at, map, rot).SetFaction(Faction.OfPlayer);
                if (cargo != null)
                {
                    GenSpawn.Spawn(ThingMaker.MakeThing(ThingDef.Named(cargo)), at, map, rot).SetFaction(Faction.OfPlayer);
                    Check(ROCACrates.PalletUnder(rect, map) != null && rect.Min.GetThingList(map).Any(t => t is Building_ROCAPallet), name + ": a crate stands on it without replacing it");
                }
                px += size.x + 1;
            }
            foreach ((string size, string cargo) in new[] { ("Small", "ROCA_StorageCrate_Ammo_Small"), ("Medium", "ROCA_StorageCrate_Missile_Medium"), ("Large", crates.First(d => d.size.x == 3).defName) })
            {
                Put("ROCA_Pallet_" + size, Rot4.North);
                Put("ROCA_Pallet_" + size, Rot4.North, cargo);
            }
            // The plastic ones in the row below: from the front, from the side, and under a crate.
            int wooden = px;
            px = center.x - 14; pz = center.z - 13;
            foreach ((string size, string cargo) in new[] { ("Small", "ROCA_StorageCrate_Ammo_Small"), ("Medium", "ROCA_StorageCrate_Missile_Medium"), ("Large", crates.First(d => d.size.x == 3).defName) })
            {
                Put("ROCA_PalletPlastic_" + size, Rot4.North);
                Put("ROCA_PalletPlastic_" + size, Rot4.East);
                Put("ROCA_PalletPlastic_" + size, Rot4.North, cargo);
                ThingDef plastic = ThingDef.Named("ROCA_PalletPlastic_" + size), wood = ThingDef.Named("ROCA_Pallet_" + size);
                Check(plastic.size == wood.size && plastic.placeWorkers.SequenceEqual(wood.placeWorkers), plastic.defName + ": same size and rules as the wooden one");
                Check(Mathf.Approximately(plastic.GetStatValueAbstract(StatDefOf.Cleanliness), 0.4f * plastic.size.Area) && wood.GetStatValueAbstract(StatDefOf.Cleanliness) == 0f, plastic.defName + ": adds to the cleanliness of the room", plastic.GetStatValueAbstract(StatDefOf.Cleanliness).ToString());
                Check(!plastic.BuildableByPlayer && plastic.Minifiable && plastic.designatorDropdown == null && plastic.uiIcon != BaseContent.BadTex && wood.BuildableByPlayer, plastic.defName + ": cannot be built, can be packed, and its picture loads");
                string sellers = string.Join(", ", DefDatabase<TraderKindDef>.AllDefs.Where(k => k.stockGenerators.OfType<StockGenerator_SingleDef>().Any(g => g.HandlesThingDef(plastic))).Select(k => k.defName).OrderBy(n => n));
                Check(sellers == "Base_Outlander_Standard, Caravan_Outlander_BulkGoods, Orbital_BulkGoods" && plastic.tradeability.TraderCanSell(), plastic.defName + ": traders sell it", sellers + " for " + plastic.BaseMarketValue);
                Check(DefDatabase<ThingSetMakerDef>.GetNamed("Reward_ItemsStandard").root.AllGeneratableThingsDebug(new ThingSetMakerParams { totalMarketValueRange = new FloatRange(plastic.BaseMarketValue, plastic.BaseMarketValue * 3f) }).Contains(plastic), plastic.defName + ": can be a quest reward");
            }
            px = wooden; pz = center.z - 9;
            // What a trader really carries: packed, one pallet a piece.
            List<Thing> stock = Enumerable.Range(0, 5).SelectMany(_ => ThingSetMakerDefOf.TraderStock.root.Generate(new ThingSetMakerParams { traderDef = DefDatabase<TraderKindDef>.GetNamed("Orbital_BulkGoods"), tile = map.Tile })).ToList();
            List<Thing> carried = stock.Where(t => t.GetInnerIfMinified() is Building_ROCAPallet).ToList();
            Check(carried.Count > 0 && carried.All(t => t is MinifiedThing), "A bulk goods ship carries plastic pallets, packed", string.Join(", ", carried.Select(t => t.LabelCap)));
            foreach (Thing t in stock) { t.Destroy(); }
            foreach (Rot4 rot in new[] { Rot4.North, Rot4.East, Rot4.South, Rot4.West }) { Put("ROCA_PalletJack", rot); }
            foreach (string name in new[] { "ROCA_Pallet_Small", "ROCA_Pallet_Medium", "ROCA_Pallet_Large", "ROCA_PalletJack", "ROCA_PalletJackSpot" })
            {
                Check(ThingDef.Named(name).uiIcon != BaseContent.BadTex && ThingDef.Named(name).BuildableByPlayer, name + ": buildable, and its picture loads");
            }
            Check(placed > 40, "The crates stand on the map in four directions", placed.ToString());
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize((center + new IntVec3(-7, 0, 1)).ToVector3Shifted(), 11f);
            foreach (int w in Shot("91_Crates_Left")) { yield return w; }
            Find.CameraDriver.SetRootPosAndSize((center + new IntVec3(7, 0, 1)).ToVector3Shifted(), 11f);
            foreach (int w in Shot("92_Crates_Right")) { yield return w; }
            Find.CameraDriver.SetRootPosAndSize((center + new IntVec3(1, 0, -8)).ToVector3Shifted(), 9f);
            foreach (int w in Shot("93_Pallets")) { yield return w; }
            Find.CameraDriver.SetRootPosAndSize((center + new IntVec3(-3, 0, -12)).ToVector3Shifted(), 9f);
            foreach (int w in Shot("93b_Pallets_Plastic")) { yield return w; }

            // The two supply containers share one picture and differ in colour.
            foreach (Thing t in CellRect.CenteredOn(center, 30, 30).Cells.SelectMany(c => c.GetThingList(map)).Where(t => t.def.destroyable && t is not Pawn).Distinct().ToList()) { t.Destroy(); }
            ThingDef[] containers = { ThingDef.Named("ROCA_CargoContainer_Medium"), ThingDef.Named("ROCA_PLAN_SupplyContainer") };
            foreach (ThingDef d in containers)
            {
                Check(d.size == new IntVec2(2, 3) && new[] { "_south", "_east", "_north", "_southm", "_eastm", "_northm" }.All(s => ContentFinder<Texture2D>.Get(d.graphicData.texPath + s, false) != null) && d.uiIcon != BaseContent.BadTex,
                    d.defName + ": 2x3, and its pictures and paint masks load");
            }
            Check(containers[0].graphicData.texPath == containers[1].graphicData.texPath && containers[0].graphicData.color != containers[1].graphicData.color, "The supply containers share one picture in two colours");
            for (int row = 0; row < containers.Length; row++)
            {
                int cx = center.x - 7;
                foreach (Rot4 rot in rotations)
                {
                    IntVec2 size = rot.IsHorizontal ? containers[row].size.Rotated() : containers[row].size;
                    CellRect rect = new CellRect(cx, center.z + 1 - row * 5, size.x, size.z);
                    GenSpawn.Spawn(ThingMaker.MakeThing(containers[row]), rect.Cells.First(c => GenAdj.OccupiedRect(c, rot, containers[row].size) == rect), map, rot);
                    cx += size.x + 1;
                }
            }
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize((center + new IntVec3(-1, 0, 0)).ToVector3Shifted(), 7f);
            foreach (int w in Shot("94_Containers")) { yield return w; }

            // In the outposts: every container of the layout stands, whole, and a pawn can walk up to its doors. Turned as well, because sites are.
            foreach ((string layout, int expected, Rot4 turn, string shot) in new[] { ("ROCA_PLAN_SupplyDepot_A", 9, Rot4.North, "95_SupplyDepot"), ("ROCA_PLAN_SupplyDepot_A", 9, Rot4.East, null), ("ROCA_PLAN_CommandNode_A", 3, Rot4.North, "96_CommandNode") })
            {
                CellRect ground = CellRect.CenteredOn(map.Center, 45, 45);
                foreach (Thing t in ground.Cells.SelectMany(c => c.GetThingList(map)).Where(t => t.def.destroyable && t is not Pawn).Distinct().ToList()) { t.Destroy(); }
                foreach (IntVec3 c in ground.Cells) { map.roofGrid.SetRoof(c, null); map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete); map.fogGrid.Unfog(c); }
                Fortified.Structures.FFF_StructureUtility.Generate(DefDatabase<Fortified.Structures.FFF_StructureDef>.GetNamed(layout), map.Center, map, null, turn);
                yield return 5;
                foreach (IntVec3 c in ground.Cells) { map.fogGrid.Unfog(c); }
                List<Thing> standing = map.listerThings.ThingsOfDef(containers[1]).Where(t => ground.Contains(t.Position)).ToList();
                Check(standing.Count == expected, layout + ", turned " + turn.ToStringHuman() + ": all supply containers stand", standing.Count + " / " + expected);
                List<Thing> blocked = standing.Where(t =>
                {
                    // The side of the doors: south of the container before it is turned.
                    IntVec3 outward = IntVec3.South.RotatedBy(new Rot4((t.Rotation.AsInt + 2) % 4));
                    CellRect r = t.OccupiedRect();
                    List<IntVec3> front = r.Cells.Select(c => c + outward).Where(c => !r.Contains(c)).ToList();
                    return front.Count != 2 || !front.All(c => c.Standable(map)) || !front.All(c => map.reachability.CanReach(ground.Min, c, PathEndMode.OnCell, TraverseParms.For(TraverseMode.PassDoors)));
                }).ToList();
                Check(blocked.Count == 0, layout + ", turned " + turn.ToStringHuman() + ": the doors of every container are free and can be reached", string.Join(", ", blocked.Select(t => t.Position + " " + t.Rotation.ToStringHuman())));
                if (shot != null)
                {
                    Find.CameraDriver.SetRootPosAndSize(map.Center.ToVector3Shifted(), 16f);
                    foreach (int w in Shot(shot)) { yield return w; }
                }
            }
        }

        private static IEnumerable<int> WornOnBackSection(Map map, string defName, string name, string shot, bool alone = false, string headgear = null, Color? paint = null)
        {
            Section(name + ", worn");
            ThingDef gear = DefDatabase<ThingDef>.GetNamed(defName);
            ThingDef[] outfit = { DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_FieldUniform"), DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_TacVest"), gear };
            if (alone) { outfit = headgear == null ? new[] { gear } : new[] { gear, ThingDef.Named(headgear) }; }
            // Clothes have a picture for each body type, gear on the back has one for all.
            foreach (string side in (alone ? new[] { "_Male", "_Female", "_Thin", "_Hulk", "_Fat" } : new[] { "" }).SelectMany(b => new[] { b + "_north", b + "_south", b + "_east" }))
            {
                Check(ContentFinder<Texture2D>.Get(gear.apparel.wornGraphicPath + side, false) != null, name + ": texture " + side + " loads");
            }
            if (headgear != null)
            {
                ThingDef hat = ThingDef.Named(headgear);
                Check(new[] { "_south", "_east", "_north" }.All(s => ContentFinder<Texture2D>.Get(hat.apparel.wornGraphicPath + s, false) != null) && hat.uiIcon != BaseContent.BadTex, name + ": the helmet's pictures load");
            }
            if (!CellFinder.TryFindRandomCellNear(map.Center, map, 100, c => CellRect.CenteredOn(c, 13, 9).Cells.All(x => x.InBounds(map) && !x.Fogged(map)), out IntVec3 center))
            {
                Check(false, name + ": found room");
                yield break;
            }
            foreach (IntVec3 c in CellRect.CenteredOn(center, 13, 9).Cells)
            {
                foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && t is not Pawn).ToList()) { t.Destroy(); }
            }
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (int)((24f + 12f - GenLocalDate.HourFloat(map)) % 24f * GenDate.TicksPerHour));
            List<(Pawn pawn, Rot4 rot)> pawns = new List<(Pawn, Rot4)>();
            BodyTypeDef[] bodies = { BodyTypeDefOf.Male, BodyTypeDefOf.Female, BodyTypeDefOf.Thin, BodyTypeDefOf.Hulk, BodyTypeDefOf.Fat };
            Rot4[] rotations = { Rot4.South, Rot4.East, Rot4.North, Rot4.West };
            for (int row = 0; row < rotations.Length; row++)
            {
                for (int col = 0; col < bodies.Length; col++)
                {
                    Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer, fixedGender: Gender.Male));
                    p.apparel.DestroyAll();
                    p.story.bodyType = bodies[col];
                    foreach (ThingDef def in outfit) { p.apparel.Wear((Apparel)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def)), dropReplacedApparel: false); }
                    if (paint is { } color)
                    {
                        Fortified.CompPaintable suit = p.apparel.WornApparel.First(a => a.def == gear).GetComp<Fortified.CompPaintable>();
                        suit.color1 = color;
                        suit.Notify_ColorChanged();
                    }
                    GenSpawn.Spawn(p, center + new IntVec3(-4 + col * 2, 0, 3 - row * 2), map);
                    p.playerSettings.hostilityResponse = HostilityResponseMode.Ignore;
                    p.Drawer.renderer.SetAllGraphicsDirty();
                    pawns.Add((p, rotations[row]));
                }
            }
            Thing ground = GenSpawn.Spawn(ThingMaker.MakeThing(gear, GenStuff.DefaultStuffFor(gear)), center + new IntVec3(6, 0, 1), map);
            Thing groundHat = headgear == null ? null : GenSpawn.Spawn(ThingMaker.MakeThing(ThingDef.Named(headgear)), center + new IntVec3(6, 0, -1), map);
            Check(ContentFinder<Texture2D>.Get(gear.graphicData.texPath, false) != null && gear.uiIcon != BaseContent.BadTex, name + ": the ground icon loads", gear.graphicData.texPath);
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 6f);
            foreach ((Pawn p, Rot4 rot) in pawns)
            {
                p.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture), JobCondition.InterruptForced);
                p.Rotation = rot;
            }
            foreach (int w in Shot(shot)) { yield return w; }
            Check(pawns.All(x => x.pawn.Rotation == x.rot), name + ": the screenshot shows all four rotations");
            if (headgear != null)
            {
                IEnumerable<PawnRenderNode> All(PawnRenderNode node) => new[] { node }.Concat((node.children ?? Array.Empty<PawnRenderNode>()).SelectMany(All));
                List<string> wrong = new List<string>();
                foreach ((Pawn p, Rot4 rot) in pawns.Where(x => x.rot != Rot4.North))
                {
                    List<PawnRenderNode> nodes = All(p.Drawer.renderer.renderTree.rootNode).ToList();
                    PawnDrawParms parms = new PawnDrawParms { pawn = p, facing = rot, flags = PawnRenderFlags.Clothes | PawnRenderFlags.Headgear, rotDrawMode = RotDrawMode.Fresh };
                    float Layer(PawnRenderNode n) => n == null ? float.NaN : n.Worker.LayerFor(n, parms);
                    PawnRenderNode Worn(string path) => nodes.FirstOrDefault(n => n.apparel?.def.defName == headgear && n.PrimaryGraphic?.path.Contains(path) == true);
                    float lining = Layer(Worn("/FlightLining")), head = Layer(nodes.FirstOrDefault(n => n is Verse.PawnRenderNode_Head)), helmet = Layer(Worn("/FlightHelmet/FlightHelmet")), glass = Layer(Worn("/FlightGlass"));
                    if (!(lining < head && head < helmet && helmet < glass)) { wrong.Add(p.story.bodyType.defName + " " + rot.ToStringHuman() + ": " + lining + " " + head + " " + helmet + " " + glass); }
                }
                Check(wrong.Count == 0, name + ": the face shows in the visor (lining, head, helmet, glass)", string.Join("; ", wrong));
                foreach ((Pawn p, Rot4 _) in pawns) { p.health.AddHediff(HediffDefOf.Anesthetic); }
                foreach (int w in Shot(shot + "_Downed")) { yield return w; }
                Check(pawns.All(x => x.pawn.Downed), name + ": the second screenshot shows them lying down");
            }
            if (shot == "87_HazmatSuit_Worn")
            {
                IEnumerable<PawnRenderNode> Nodes(PawnRenderNode node) => new[] { node }.Concat((node.children ?? Array.Empty<PawnRenderNode>()).SelectMany(Nodes));
                foreach ((Pawn p, Rot4 rot) in pawns.Where(x => x.rot != Rot4.North))
                {
                    List<PawnRenderNode> nodes = Nodes(p.Drawer.renderer.renderTree.rootNode).ToList();
                    PawnDrawParms parms = new PawnDrawParms { pawn = p, facing = rot, flags = PawnRenderFlags.Clothes | PawnRenderFlags.Headgear, rotDrawMode = RotDrawMode.Fresh };
                    float Layer(PawnRenderNode n) => n == null ? float.NaN : n.Worker.LayerFor(n, parms);
                    float inside = Layer(nodes.FirstOrDefault(n => n.apparel?.def == gear && n.PrimaryGraphic?.path.EndsWith("HazmatHood") == true));
                    float head = Layer(nodes.FirstOrDefault(n => n is Verse.PawnRenderNode_Head));
                    float worn = Layer(nodes.FirstOrDefault(n => n.apparel?.def == gear && n.PrimaryGraphic?.path.Contains("HazmatSuit_") == true));
                    float glass = Layer(nodes.FirstOrDefault(n => n.apparel?.def == gear && n.PrimaryGraphic?.path.EndsWith("HazmatGlass") == true));
                    Check(inside < head && head < worn && worn < glass, "The face shows in the window: hood inside, head, suit, glass (" + p.story.bodyType.defName + ", " + rot.ToStringHuman() + ")", inside + " < " + head + " < " + worn + " < " + glass);
                }
            }
            foreach ((Pawn p, Rot4 _) in pawns) { p.Destroy(); }
            ground.Destroy();
            groundHat?.Destroy();
        }

        /// <summary>The Level A suit: keeps toxic gas out, shuts out helmets, masks and vests, and is issued to the chemical company.</summary>
        private static IEnumerable<int> HazmatSection(Map map, Pawn officer, WorldComponent_DMC dmc)
        {
            Section("Level A suit");
            ThingDef suit = ThingDef.Named("ROCA_Apparel_HazmatSuit");
            BodyDef human = ThingDefOf.Human.race.body;
            foreach (string other in new[] { "ROCA_Apparel_Helmet", "ROCA_Apparel_M1Helmet", "ROCA_Apparel_TacVest", "Apparel_Duster", "Apparel_GasMask" })
            {
                if (DefDatabase<ThingDef>.GetNamedSilentFail(other) is { } def) { Check(!ApparelUtility.CanWearTogether(suit, def, human), "The suit shuts out " + other); }
            }
            foreach (string other in new[] { "ROCA_Apparel_FieldUniform", "ROCA_Apparel_MaskPouch" })
            {
                Check(ApparelUtility.CanWearTogether(suit, ThingDef.Named(other), human), "The suit goes on over " + other);
            }
            ROCA_UnitTypeDef chemical = DefDatabase<ROCA_UnitTypeDef>.GetNamed("ROCA_Unit_Chemical");
            ROCA_SupplySlot slot = chemical.supplySlots.FirstOrDefault(s => s.key == "HazmatSuit");
            Check(slot != null && ("ROCA_DMC_Slot_HazmatSuit").CanTranslate(), "The chemical company issues the suit", slot?.Label + " " + slot?.Quota(5) + "/" + slot?.Quota(24));

            // the company asks for it: from level 4 on, as many as the quota allows, from the form to the crate
            ROCA_RankDef oldRank = ROCARankUtil.GetRank(officer);
            ROCA_BranchDef oldBranch = ROCARankUtil.GetBranch(officer);
            ROCA_CooperationLevelDef oldLevel = dmc.level;
            WorldComponent_DMCSupply supply = WorldComponent_DMCSupply.Get;
            dmc.level = ROCA_CooperationLevelDef.Ordered.First(l => l.level == 4);
            ResetFormation(dmc, EchelonOf("Battalion"));
            Command(dmc, officer, dmc.MainEchelon, "Captain", "Infantry");
            Check(FormMain(dmc, chemical), "The chemical company is formed", CanFormMain(dmc, chemical).Reason);
            Check(!dmc.IssueSlots(3, false).Any(s => s.items.Contains(suit)) && dmc.IssueSlots(4, false).Any(s => s.items.Contains(suit)), "The suit is on the request form from level 4");
            int suits = slot?.Quota(ROCARankUtil.ColonySoldierCount()) ?? 0;
            Dictionary<ThingDef, int> want = new Dictionary<ThingDef, int> { [suit] = suits };
            foreach (int w in SupplyShot(officer, dmc, "87_DMC_Supply_HazmatSuit", want)) { yield return w; }
            supply.equipment.ClearCooldown();
            Check(suits > 0 && RequestAndDrop(supply, want, map), "Suits are requested and dropped", suits + " " + supply.equipment.CanRequest(map).Reason);
            for (int i = 0; i < 600; i++) { Find.TickManager.DoSingleTick(); }
            yield return 1;
            Building_ROCASupplyCrate pack = LandedCrate(map);
            List<Thing> held = pack?.GetDirectlyHeldThings().ToList() ?? new List<Thing>();
            Check(held.Count > 0 && held.All(t => t.def == suit) && held.Sum(t => t.stackCount) == suits, "The crate holds the suits asked for", string.Join(", ", held.Select(t => t.LabelCap)));
            Check(held.All(t => !DMCDonation.Evaluate(t, dmc.level).Accepted), "Issued suits cannot be donated back");
            pack?.Destroy();
            supply.equipment.ClearCooldown();
            ResetFormation(dmc, EchelonOf("Platoon"));
            dmc.level = oldLevel;
            ROCARankUtil.SetRank(officer, oldRank, oldBranch);

            Check(suit.AllRecipes != null || DefDatabase<RecipeDef>.GetNamedSilentFail("Make_" + suit.defName)?.AllRecipeUsers.Any() == true, "The suit can be made at a bench");

            CellFinder.TryFindRandomCellNear(map.Center, map, 60, c => CellRect.CenteredOn(c, 5, 5).Cells.All(x => x.InBounds(map) && x.Standable(map)), out IntVec3 center);
            Pawn[] pawns = new Pawn[2];
            for (int i = 0; i < 2; i++)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer, forcedXenotype: XenotypeDefOf.Baseliner));
                p.apparel.DestroyAll();
                p.health.RemoveAllHediffs();
                if (i == 1) { p.apparel.Wear((Apparel)ThingMaker.MakeThing(suit), dropReplacedApparel: false); }
                GenSpawn.Spawn(p, center + new IntVec3(i * 2 - 1, 0, 0), map);
                p.drafter.Drafted = true;
                pawns[i] = p;
            }
            Info("Suited: toxic environment resistance " + pawns[1].GetStatValue(StatDefOf.ToxicEnvironmentResistance) + ", move speed " + pawns[1].GetStatValue(StatDefOf.MoveSpeed).ToString("0.00") + " against " + pawns[0].GetStatValue(StatDefOf.MoveSpeed).ToString("0.00"));
            Check(pawns[1].GetStatValue(StatDefOf.ToxicEnvironmentResistance) >= 1f, "The suit shuts out a toxic environment");
            for (int t = 0; t < 600; t++)
            {
                if (t % 60 == 0) { foreach (IntVec3 c in CellRect.CenteredOn(center, 7, 7).Cells.Where(c => c.InBounds(map))) { map.gasGrid.AddGas(c, GasType.ToxGas, 255, canOverflow: false); } }
                Find.TickManager.DoSingleTick();
            }
            float Dose(Pawn p) => p.health.hediffSet.hediffs.Where(h => h.def == HediffDefOf.ToxGasExposure || h.def == HediffDefOf.ToxicBuildup).Sum(h => h.Severity);
            if (ModsConfig.BiotechActive)
            {
                Check(Dose(pawns[0]) > 0f, "Without the suit the gas gets to the pawn", Dose(pawns[0]).ToString("0.000"));
                Check(Dose(pawns[1]) == 0f, "In the suit it does not", Dose(pawns[1]).ToString("0.000"));
            }
            // disease and wound infection: the chance is zero in the suit, and an open wound left alone never turns septic
            foreach (string name in new[] { "Flu", "Plague", "Malaria", "WoundInfection" })
            {
                HediffDef d = HediffDef.Named(name);
                float bare = pawns[0].health.immunity.DiseaseContractChanceFactor(d, null), suited = pawns[1].health.immunity.DiseaseContractChanceFactor(d, null);
                Check(bare > 0f && suited == 0f, "The suit keeps out " + d.label, bare + " / " + suited);
            }
            if (ModsConfig.AnomalyActive) { Check(!MetalhorrorUtility.CanBeInfected(pawns[1]), "The suit keeps out metalhorrors", "without it: " + MetalhorrorUtility.CanBeInfected(pawns[0])); }
            int[] septic = new int[2];
            for (int i = 0; i < 2; i++)
            {
                Pawn p = pawns[i];
                BodyPartRecord torso = p.RaceProps.body.corePart;
                for (int n = 0; n < 60; n++)
                {
                    Hediff_Injury cut = (Hediff_Injury)HediffMaker.MakeHediff(HediffDefOf.Cut, p, torso);
                    cut.Severity = 8f;
                    p.health.AddHediff(cut, torso);
                    cut.ageTicks = 10 * GenDate.TicksPerDay;     // Combat Extended has an infection comp of its own, which counts the hours untended
                    HediffComp infecter = cut.comps.First(c => c.GetType().Name.StartsWith("HediffComp_Infecter"));
                    AccessTools.Method(infecter.GetType(), "CheckMakeInfection").Invoke(infecter, null);
                    septic[i] += p.health.hediffSet.hediffs.Count(h => h.def == HediffDefOf.WoundInfection);
                    p.health.RemoveAllHediffs();
                }
            }
            Check(septic[0] > 0 && septic[1] == 0, "Of 60 untended cuts none turns septic in the suit", septic[0] + " without / " + septic[1] + " with");

            foreach (Pawn p in pawns) { p.Destroy(); }
            map.gasGrid.Debug_ClearAll();
            yield return 1;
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
                float? head = Layer(n => n is Verse.PawnRenderNode_Head);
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

        /// <summary>CE moves the mortar shells to its own category: every supply contract category must still hold goods.</summary>
        private static void CombatExtendedSupplyChain(Map map)
        {
            Section("Combat Extended supply contracts");
            QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamed("ROCA_SupplyChain");
            QuestNode_Root_ROCASupplyChain root = (QuestNode_Root_ROCASupplyChain)def.root;
            foreach (ROCASupplyCategoryOption o in root.categoryPool)
            {
                float value = QuestNode_Root_ROCASupplyChain.MedianUnitValue(o.category);
                Check(value > 0f, "CE: supply contracts can ask for " + o.category?.defName, "$" + value.ToString("0.##") + " " + QuestNode_Root_ROCASupplyChain.MedianUnitMass(o.category).ToString("0.##") + "kg");
            }
            Info("vanilla MortarShells holds " + ThingCategoryDef.Named("MortarShells").DescendantThingDefs.Count() + " defs");
            ROCASupplyCategoryOption shells = root.categoryPool.FirstOrDefault(o => o.category != null && o.category.DescendantThingDefs.Contains(ThingDef.Named("Shell_HighExplosive")));
            Check(shells != null, "CE: a supply contract category accepts Shell_HighExplosive", shells?.category.LabelCap);
            if (shells == null) { return; }
            Info("accepted shells: " + string.Join(", ", shells.category.DescendantThingDefs.Select(d => d.defName + " $" + d.BaseMarketValue.ToString("0.#"))));
            List<ROCASupplyCategoryOption> pool = root.categoryPool;
            try
            {
                root.categoryPool = new List<ROCASupplyCategoryOption> { shells };
                Slate slate = new Slate();
                slate.Set("points", 1500f);
                slate.Set("map", map);
                Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
                QuestPart_ROCASupplyChainGenerator part = quest.PartsListForReading.OfType<QuestPart_ROCASupplyChainGenerator>().First();
                Check(part.category == shells.category && part.baseCount > 0, "CE: a mortar shell contract is issued", quest.name + ", first delivery " + part.baseCount);
                Info(quest.description.Resolve().Replace("\n", " / "));
                quest.End(QuestEndOutcome.Unknown, sendLetter: false);
            }
            finally
            {
                root.categoryPool = pool;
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
            foreach ((string shooterKind, string ability, string targetKind) in new[] { ("ROCA_Mech_MGCarrier", "ROCA_Ability_MechATGM", "ROCA_Mech_ArmouredWalker"), ("ROCA_Mech_ArmouredWalker", "ROCA_Ability_MechAPGrenade", "ROCA_Mech_PLANSynthroid_Rifle") })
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

        /// <summary>One field uniform and one tactical vest def: pawn kinds paint them camouflage or black.</summary>
        private static IEnumerable<int> UniformPaint(Map map)
        {
            Section("Uniform paint");
            ThingDef bdu = DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_FieldUniform");
            ThingDef vest = DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_TacVest");
            Fortified.FFF_FactionPaintDef camo = DefDatabase<Fortified.FFF_FactionPaintDef>.GetNamed("ROCA_Paint_Camo");
            Fortified.FFF_FactionPaintDef black = DefDatabase<Fortified.FFF_FactionPaintDef>.GetNamed("ROCA_Paint_Black");
            Check(new[] { "ROCA_Apparel_BDUASID", "ROCA_Apparel_BDUBlack", "ROCA_Apparel_TacVestASID", "ROCA_Apparel_TacVestBlack", "ROCA_Apparel_ASIDHelmet", "ROCA_Apparel_ASIDHelmetCover", "ROCA_Apparel_ASIDHelmetEyeCover", "ROCA_Apparel_ASIDHelmetGasMask", "ROCA_Apparel_ASIDHelmetNightVision" }.All(n => DefDatabase<ThingDef>.GetNamedSilentFail(n) == null), "Uniform: the old separate camouflage and black defs are gone");
            Check(DefDatabase<ThingDef>.GetNamedSilentFail("ROCA_Apparel_BDU") == null && BackCompatibility.BackCompatibleDefName(typeof(ThingDef), "ROCA_Apparel_BDU") == bdu.defName, "Uniform: the merged BDU loads from old saves as the field uniform");
            Check(DefDatabase<ThingDef>.GetNamedSilentFail("ROCA_Apparel_GarrisonCap") == null && BackCompatibility.BackCompatibleDefName(typeof(ThingDef), "ROCA_Apparel_GarrisonCap") == "ROCA_Apparel_FieldCap", "Uniform: the merged garrison cap loads from old saves as the field cap");
            // The night vision helmet exists only with Combat Extended.
            List<ThingDef> helmets = new[] { "", "Cover", "EyeCover", "GasMask", "NightVision" }.Select(n => DefDatabase<ThingDef>.GetNamedSilentFail("ROCA_Apparel_Helmet" + n)).Concat(new[] { "FieldCap", "M1Helmet", "HelmetPASGT" }.Select(n => DefDatabase<ThingDef>.GetNamed("ROCA_Apparel_" + n))).Where(d => d != null).ToList();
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
            Check(BackCompatibility.BackCompatibleDefName(typeof(ThingDef), "ROCA_Mech_Robot") == race.defName
                && BackCompatibility.BackCompatibleDefName(typeof(PawnKindDef), "ROCA_Mech_Robot") == "ROCA_Mech_PLANSynthroid_Rifle", "The merged robot loads from old saves as the synthroid");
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

            // Without clothes: the paint has to reach the body and the head. One pawn per direction, the last one repainted.
            for (int n = 0; n < spawned.Count; n++)
            {
                spawned[n].apparel?.DestroyAll();
                spawned[n].Rotation = n == 0 ? Rot4.South : n == 1 ? Rot4.East : Rot4.North;
                CompPaintable paint = spawned[n].GetComp<CompPaintable>();
                Check(paint != null, spawned[n].kindDef.defName + ": can be painted");
                if (n == spawned.Count - 1 && paint != null) { paint.color1 = new Color(0.65f, 0.2f, 0.15f); }
                spawned[n].Drawer.renderer.SetAllGraphicsDirty();
            }
            foreach (int w in Shot("23b_PLANSynthroid_Paint")) { yield return w; }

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
            string[] kinds = { "ROCA_Drone_LightDogge", "ROCA_Mech_MGWalker", "ROCA_Mech_MGWalker_AT", "ROCA_Mech_MGCarrier", "ROCA_Mech_FieldCommandVehicle", "ROCA_Mech_ArmouredWalker" };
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
                        Check(pawn.equipment?.Primary?.def.weaponTags?.Contains("ROCA_MechMountedCannon") == true, kindName + ": mounts one of its three main guns", pawn.equipment?.Primary?.def.defName);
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
            CompAbilityEffect_MissileAmmo magazine = carrier == null ? null : CompAbilityEffect_MissileAmmo.FindOn(carrier, ThingDef.Named("ROCA_GuidedMissile"));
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
            foreach (int w in WalkerInWater(map, norimco, spawned)) { yield return w; }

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

        /// <summary>The player's machine gun carrier launches its two loitering munitions, runs dry, is reloaded by a colonist, and still fires its gun and keeps its guided missiles.</summary>
        private static IEnumerable<int> CarrierLoiter(Map map)
        {
            Section("Carrier loitering munitions");
            int errorsBefore = errors.Count;
            AbilityDef loiterDef = DefDatabase<AbilityDef>.GetNamed("ROCA_Ability_MechLoiter"), atgmDef = DefDatabase<AbilityDef>.GetNamed("ROCA_Ability_MechATGM");
            ThingDef round = ThingDef.Named("FFF_Missile_LightLoiter");
            bool dmse = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("DMSE_FireControlNetwork") != null;
            RecipeDef recipe = ThingDef.Named("TableMachining").AllRecipes.FirstOrDefault(x => x.ProducedThingDef == round);
            Check(recipe != null && recipe.researchPrerequisite?.defName == (dmse ? "DMSE_FireControlNetwork" : "ROCA_PrecisionGuided"), "The munition can be made at the machining table", recipe?.researchPrerequisite?.defName ?? "no recipe");
            if (!FiringRange(map, out IntVec3 middle)) { yield break; }
            IntVec3 post = middle + new IntVec3(-10, 0, 0), field = middle + new IntVec3(10, 0, 0);
            Faction enemy = Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);

            // The player's own carrier, under a mechanitor: that is how it takes orders.
            Pawn carrier = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed("ROCA_Mech_MGCarrier"), Faction.OfPlayer, PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true));
            GenSpawn.Spawn(carrier, post, map, Rot4.East);
            // Everyone else is off the map meanwhile: they would shoot at the targets, and earlier sections may have left them wounded.
            List<(Pawn pawn, IntVec3 cell)> away = map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).Where(p => p != carrier).Select(p => (p, p.Position)).ToList();
            Pawn mechanitor = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true, mustBeCapableOfViolence: true));
            mechanitor.equipment.DestroyAllEquipment();
            GenSpawn.Spawn(mechanitor, post + new IntVec3(-2, 0, -3), map);
            foreach ((Pawn p, _) in away) { p.DeSpawn(); }
            mechanitor.health.AddHediff(HediffDefOf.MechlinkImplant, mechanitor.health.hediffSet.GetBrain());
            if (carrier.GetOverseer() != mechanitor) { mechanitor.relations.AddDirectRelation(PawnRelationDefOf.Overseer, carrier); }
            carrier.drafter.Drafted = true;
            carrier.drafter.FireAtWill = false;
            Select(carrier);
            Command_Ability Button(AbilityDef d) => carrier.GetGizmos().OfType<Command_Ability>().FirstOrDefault(c => c.Ability.def == d);
            Check(carrier.Drafted && carrier.IsColonyMechPlayerControlled, "The player drafts the carrier");
            Command_Ability button = Button(loiterDef);
            Check(button is { Disabled: false }, "It has a button for the loitering munitions", button == null ? "no button" : button.Label + ", " + button.TopRightLabel + ", " + button.disabledReason);
            if (button == null) { foreach ((Pawn p, IntVec3 cell) in away) { GenSpawn.Spawn(p, cell, map); } yield break; }
            Ability loiter = button.Ability, atgm = Button(atgmDef).Ability;
            Check(loiter.RemainingCharges == 2 && loiter.maxCharges == 2 && button.icon != null && button.icon != BaseContent.BadTex, "Two are loaded, and the button has its picture", loiter.RemainingCharges + "/" + loiter.maxCharges);
            Find.CameraDriver.SetRootPosAndSize(carrier.DrawPos + new Vector3(4f, 0f, 0f), 9f);
            foreach (int w in Shot("41a_Carrier_LoiterButton", 0.5)) { yield return w; }

            // under a mountain
            map.roofGrid.SetRoof(post, RoofDefOf.RoofRockThick);
            Check(Button(loiterDef).Disabled && !loiter.verb.ValidateTarget(field, showMessages: false), "Under a mountain the button is off", Button(loiterDef).disabledReason);
            map.roofGrid.SetRoof(post, null);
            Check(!loiter.verb.ValidateTarget(post + new IntVec3(4, 0, 0), showMessages: false), "Too close is refused");

            Pawn Target(IntVec3 at)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed("ROCA_Mech_ArmouredWalker"), enemy, PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true));
                GenSpawn.Spawn(p, at, map, Rot4.West);
                p.stances.stunner.StunFor(20000, null, addBattleLog: false);
                return p;
            }
            float Hurt(Pawn p) => p.Dead || p.Destroyed ? 999f : p.health.hediffSet.hediffs.OfType<Hediff_Injury>().Sum(h => h.Severity) + (p.health.hediffSet.hediffs.Any(h => h is Hediff_MissingPart) ? 1f : 0f);
            // With Combat Extended a wrecked vehicle drops its shells, which burn for a while and then go off under whatever stands there next.
            void Remove(Pawn p)
            {
                p.Corpse?.Destroy();
                if (!p.Destroyed) { p.Destroy(); }
                foreach (Thing t in GenRadial.RadialDistinctThingsAround(field, map, 9f, true).Where(t => t.def.category == ThingCategory.Item || t is Fire).ToList()) { t.Destroy(); }
            }
            List<Thing> Flying(string def) => map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Where(t => t.def.defName == def).ToList();

            // Who else is about, and what a vehicle died of: for reading a failure.
            string Fate(Pawn p) => (p.Dead ? "dead" : p.Destroyed ? "destroyed" : p.Spawned ? "at " + (p.Position - middle) + " doing " + p.CurJobDef?.defName + (p.Downed ? " downed" : "") : "off the map")
                + ", wounds: " + string.Join("; ", p.health.hediffSet.hediffs.Select(h => h.def.defName + " " + h.Severity.ToString("0") + " by " + (h.sourceDef?.defName ?? "?")).Distinct().Take(6))
                + ", around: " + string.Join("; ", map.mapPawns.AllPawnsSpawned.Where(q => q != p && !q.IsAnimal && q.Position.DistanceTo(middle) < 60f).Select(q => q.kindDef.defName + "/" + q.Faction?.def.defName + " " + (q.Position - middle)))
                + ", turrets: " + map.listerThings.ThingsInGroup(ThingRequestGroup.AttackTarget).Count(t => t is Building) + ", fires: " + map.listerThings.ThingsOfDef(ThingDefOf.Fire).Count;

            for (int n = 1; n <= 2; n++)
            {
                TickFor(60); // the last blast on this spot must be over
                Pawn target = Target(field);
                Check(loiter.verb.ValidateTarget(target, showMessages: false), "Shot " + n + ": the target is accepted");
                loiter.verb.OrderForceTarget(target);
                int began = Find.TickManager.TicksGame;
                bool up = false, down = false, gone = false;
                float before = 0f;
                for (int i = 0; i < 2500 && !gone; i++)
                {
                    Find.TickManager.DoSingleTick();
                    if (!up && Flying("FFF_Launch_LightLoiter").Count > 0)
                    {
                        up = true;
                        Check(Flying("FFF_Launch_LightLoiter")[0].Rotation == Rot4.East, "Shot " + n + ": it leaves towards the target, whichever way the hull points", "missile " + Flying("FFF_Launch_LightLoiter")[0].Rotation.ToStringHuman() + ", hull " + carrier.Rotation.ToStringHuman());
                        if (n == 1)
                        {
                            TickFor(25);
                            // Its tail is 0.35 cells from the middle of the picture; the screenshot shows the flame itself.
                            float nozzle = -(Flying("FFF_Launch_LightLoiter").FirstOrDefault() as ThingWithComps)?.GetComp<CompEffecterColdLaunch>()?.Props.offsetY ?? 99f;
                            Check(nozzle > 0.25f && nozzle < 0.4f, "The flame is set at the tail of the missile", nozzle.ToString("0.00") + " cells from its middle");
                            foreach (int w in Shot("41b_Carrier_LoiterLaunch", 0.1)) { yield return w; }
                        }
                    }
                    // Only what the missile does counts: the damage is taken from the last tick it is still in the air.
                    bool diving = Flying("FFF_Incoming_LightLoiter").Count > 0;
                    gone = down && !diving;
                    if (!gone) { before = Hurt(target); }
                    if (!down && diving)
                    {
                        down = true;
                        if (n == 1)
                        {
                            Find.CameraDriver.SetRootPosAndSize(field.ToVector3Shifted() + new Vector3(0f, 0f, 3f), 9f);
                            for (int k = 0; k < 30 && Flying("FFF_Incoming_LightLoiter").Count > 0; k++) { before = Hurt(target); Find.TickManager.DoSingleTick(); }
                            foreach (int w in Shot("41c_Carrier_LoiterDive", 0.1)) { yield return w; }
                        }
                    }
                    if (i % 60 == 0) { yield return 1; }
                }
                TickFor(30);
                Check(up && gone && Hurt(target) > before, "Shot " + n + ": it climbs off the map, comes back down and hits", "up " + up + ", down " + down + ", damage " + before.ToString("0") + " -> " + (target.Dead ? "dead" : Hurt(target).ToString("0")) + ", " + (Find.TickManager.TicksGame - began) + " ticks after the order");
                if (!up) { Info("Target: " + Fate(target)); Info("Carrier: " + Fate(carrier)); }
                Check(loiter.RemainingCharges == 2 - n, "Shot " + n + ": uses one munition", loiter.RemainingCharges.ToString());
                Remove(target);
            }

            // empty
            Pawn next = Target(field);
            Check(Button(loiterDef).Disabled, "After two shots the button is off", Button(loiterDef).disabledReason);
            loiter.verb.OrderForceTarget(next);
            bool any = false;
            for (int i = 0; i < 600; i++) { Find.TickManager.DoSingleTick(); any |= Flying("FFF_Launch_LightLoiter").Count > 0; }
            Check(!any && loiter.RemainingCharges == 0, "An order all the same launches nothing");
            Check(atgm.RemainingCharges == 2 && Button(atgmDef) is { Disabled: false }, "The guided missiles are untouched", atgm.RemainingCharges + "/" + atgm.maxCharges);

            // the heavy machine gun
            carrier.jobs.StopAll();
            carrier.drafter.Drafted = true;
            Verb gun = carrier.equipment.PrimaryEq.PrimaryVerb;
            HashSet<int> shots = new HashSet<int>();
            for (int order = 0; order < 3 && shots.Count == 0; order++)
            {
                gun.OrderForceTarget(next);
                for (int i = 0; i < 700 && shots.Count < 10; i++)
                {
                    Find.TickManager.DoSingleTick();
                    foreach (Thing b in map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Where(b => !b.def.defName.StartsWith("Fragment"))) { shots.Add(b.thingIDNumber); }
                }
            }
            Check(shots.Count >= 10, "The machine gun fires as before", shots.Count + " rounds, " + carrier.equipment.Primary.def.defName);
            carrier.jobs.StopAll();
            Remove(next);
            TickFor(200);

            // A mental break of the mechanitor would cut the carrier off, and has nothing to do with this.
            void Steady()
            {
                mechanitor.mindState.mentalStateHandler.Reset();
                foreach (Need need in mechanitor.needs.AllNeeds) { need.CurLevelPercentage = 1f; }
                carrier.needs.energy.CurLevelPercentage = 1f;
                carrier.drafter.Drafted = true;
            }

            // reloading, one munition per order
            Steady();
            List<Thing> laid = LayAmmo(map, round, 2, post + new IntVec3(-4, 0, -2));
            string load = "ROCA_MissileMagazine_Load".Translate(round.label, "#", "#").RawText.Split('#')[0];
            int ticks = 0;
            for (int n = 1; n <= 2; n++)
            {
                List<FloatMenuOption> menu = FloatMenuMakerMap.GetOptions(new List<Pawn> { mechanitor }, carrier.DrawPos, out _);
                FloatMenuOption option = menu.FirstOrDefault(o => o.Label.StartsWith(load));
                if (n == 1) { Check(menu.Count(o => o.Label.Contains(ThingDef.Named("ROCA_GuidedMissile").label)) == 1, "Each magazine has its own entry in the menu", string.Join(" | ", menu.Select(o => o.Label))); }
                Check(option is { Disabled: false }, "Load " + n + ": a colonist is offered to load it", option?.Label ?? string.Join(" | ", menu.Select(o => o.Label)));
                if (option == null) { break; }
                option.action();
                string report = mechanitor.jobs.curDriver?.GetReport();
                for (int i = 0; i < 3000 && loiter.RemainingCharges < n; i++, ticks++) { Find.TickManager.DoSingleTick(); if (i % 200 == 0) { yield return 1; } }
                Check(loiter.RemainingCharges == n && atgm.RemainingCharges == 2, "Load " + n + ": it goes into the right magazine", loiter.RemainingCharges + "/2 in " + ticks + " ticks, \"" + report + "\"");
                mechanitor.jobs.StopAll();
            }
            Check(laid.All(t => t.Destroyed), "Both munitions are used up");
            FloatMenuOption full = FloatMenuMakerMap.GetOptions(new List<Pawn> { mechanitor }, carrier.DrawPos, out _).FirstOrDefault(o => o.Label.StartsWith(load));
            Check(full is { Disabled: true }, "A full magazine takes no more", full?.Label);
            Steady();
            Check(Button(loiterDef) is { Disabled: false }, "Reloaded, the button works again");

            // at empty ground: it circles, then falls on the spot
            loiter.verb.OrderForceTarget(field);
            bool came = false, over = false;
            IntVec3 last = IntVec3.Invalid;
            for (int i = 0; i < 6000 && !over; i++)
            {
                Find.TickManager.DoSingleTick();
                Thing missile = Flying("FFF_Incoming_LightLoiter").FirstOrDefault();
                if (missile != null) { came = true; last = missile.Position; }
                over = came && missile == null;
                if (i % 100 == 0) { yield return 1; }
            }
            Check(came && over && last.DistanceTo(field) < 6f, "Aimed at empty ground, it waits and then lands near the spot", "landed " + (last - field));

            // a carrier from an older save
            Steady();
            carrier.abilities.RemoveAbility(loiterDef);
            atgm.RemainingCharges = 1;
            Check(Button(loiterDef) == null, "An older carrier has no such button");
            WorldComponent_ROCAProgression.GiveMissingMechAbilities();
            Check(carrier.abilities.GetAbility(loiterDef) is { RemainingCharges: 2 } && Button(loiterDef) is { Disabled: false } && carrier.abilities.abilities.Count == 2 && atgm.RemainingCharges == 1, "Bringing the save up to date gives it one, and leaves the rest alone");

            // the enemy's: what it may choose for itself
            Remove(carrier);
            TickFor(60); // the munition aimed at empty ground has only just gone off where the raider will stand
            Pawn Carrier(Faction f, IntVec3 at)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed("ROCA_Mech_MGCarrier"), f, PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true));
                GenSpawn.Spawn(p, at, map, Rot4.West);
                return p;
            }
            Pawn raider = Carrier(enemy, field), prey = Carrier(Faction.OfPlayer, post);
            prey.stances.stunner.StunFor(20000, null, addBattleLog: false);
            Ability theirs = raider.abilities.GetAbility(loiterDef);
            AbilityDef Choice(Pawn who, Thing at) => JobGiver_AIFightEnemy.GetAbilityJob(who, at)?.ability?.def;
            Check(Choice(raider, prey) == atgmDef, "In plain sight an enemy carrier spends its guided missiles first", Choice(raider, prey)?.defName ?? "nothing");
            raider.abilities.GetAbility(atgmDef).RemainingCharges = 0;
            Check(Choice(raider, prey) == loiterDef, "Then it chooses the loitering munition", Choice(raider, prey)?.defName ?? "nothing");
            map.roofGrid.SetRoof(prey.Position, RoofDefOf.RoofConstructed);
            Check(Choice(raider, prey) == null, "Not at anyone under a roof, whom the seeker cannot see", Choice(raider, prey)?.defName);
            map.roofGrid.SetRoof(prey.Position, null);
            map.roofGrid.SetRoof(raider.Position, RoofDefOf.RoofRockThick);
            Check(Choice(raider, prey) == null, "Not from under a mountain", Choice(raider, prey)?.defName);
            map.roofGrid.SetRoof(raider.Position, null);
            Thing block = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), post + new IntVec3(0, 0, 3), map);
            Check(Choice(raider, block) == null, "Not at a building", Choice(raider, block)?.defName);
            block.Destroy();
            prey.abilities.GetAbility(atgmDef).RemainingCharges = 0;
            Check(Choice(prey, raider) == null && prey.abilities.GetAbility(loiterDef).RemainingCharges == 2, "The player's own carrier never launches without an order", Choice(prey, raider)?.defName);

            // and in a real attack, left to its own thinking. A vehicle nobody controls is no threat to it, but the mechanitor in the open is;
            // the seeker then takes the strongest it finds near by, which is the vehicle beside.
            mechanitor.jobs.StopAll();
            mechanitor.Position = post + new IntVec3(0, 0, -2);
            mechanitor.Notify_Teleported();
            mechanitor.stances.stunner.StunFor(3000, null, addBattleLog: false);
            Verse.AI.Group.LordMaker.MakeNewLord(enemy, new LordJob_AssaultColony(enemy, canKidnap: false, canTimeoutOrFlee: false, canSteal: false), map, new List<Pawn> { raider });
            HashSet<int> sent = new HashSet<int>();
            // Only the missiles count, not the raider's machine gun, whose wounds name the gun: more damage within half a second of one coming down.
            float Blasted() => prey.Dead || prey.Destroyed ? 999f : prey.health.hediffSet.hediffs.OfType<Hediff_Injury>().Where(h => h.sourceDef != raider.equipment.Primary?.def).Sum(h => h.Severity);
            HashSet<int> inbound = new HashSet<int>();
            bool struck = false, seen = false;
            float blasted = 0f;
            int waited = 0, landed = -1000;
            for (; waited < 5000 && raider.Spawned && !(sent.Count == 2 && struck); waited++)
            {
                Find.TickManager.DoSingleTick();
                foreach (Thing m in Flying("FFF_Launch_LightLoiter")) { if (sent.Add(m.thingIDNumber)) { Info("Launched at " + raider.mindState.enemyTarget); } }
                if (sent.Count == 1 && !seen)
                {
                    seen = true;
                    TickFor(15);
                    Find.CameraDriver.SetRootPosAndSize(raider.DrawPos + new Vector3(-3f, 0f, 1f), 7f);
                    foreach (int w in Shot("41d_Carrier_EnemyLoiter", 0.1)) { yield return w; }
                }
                HashSet<int> now = Flying("FFF_Incoming_LightLoiter").Select(m => m.thingIDNumber).ToHashSet();
                if (inbound.Any(id => !now.Contains(id))) { landed = waited; }
                struck |= waited - landed <= 30 && Blasted() > blasted;
                if (waited - landed > 30) { blasted = Blasted(); }
                inbound = now;
                if (waited % 60 == 0) { yield return 1; }
            }
            Check(sent.Count == 2 && theirs.RemainingCharges == 0, "In an attack the enemy carrier launches both by itself", sent.Count + " launched, " + theirs.RemainingCharges + " left, " + waited + " ticks");
            Check(struck, "And hits the player's vehicle", prey.Dead ? "destroyed" : "damage " + Hurt(prey).ToString("0"));
            if (sent.Count < 2 || !struck) { Info("Raider: " + Fate(raider)); Info("Prey: " + Fate(prey)); }
            Check(!raider.Spawned || Choice(raider, prey) == null, "With both gone it chooses neither missile", Choice(raider, prey)?.defName);
            for (int i = 0; i < 3000 && (Flying("FFF_Launch_LightLoiter").Count > 0 || Flying("FFF_Incoming_LightLoiter").Count > 0 || i < 200); i++) { Find.TickManager.DoSingleTick(); if (i % 100 == 0) { yield return 1; } }
            Remove(raider);
            Remove(prey);
            Check(errors.Count == errorsBefore, "No errors with the carrier", string.Join(" | ", errors.Skip(errorsBefore)));

            Remove(mechanitor);
            foreach ((Pawn p, IntVec3 cell) in away) { GenSpawn.Spawn(p, cell, map); }
            Find.Selector.ClearSelection();
        }

        /// <summary>The Type 59 and its command version from all four sides, next to an armored walker for size and colour.</summary>
        private static IEnumerable<int> Type59Section(Map map, Faction faction)
        {
            Section("Type 59 pictures");
            int errorsBefore = errors.Count;
            Check(CellFinder.TryFindRandomCellNear(map.Center, map, 80, c => CellRect.CenteredOn(c, 13).InBounds(map)
                && CellRect.CenteredOn(c, 13).Cells.All(x => !x.Fogged(map) && x.GetEdifice(map) == null && x.Walkable(map) && !x.GetTerrain(map).IsWater), out IntVec3 center), "Found an open field");
            foreach (Thing t in CellRect.CenteredOn(center, 13).Cells.SelectMany(c => c.GetThingList(map).ToList()).Where(t => t is Plant || t.def.category == ThingCategory.Item).ToList()) { t.Destroy(); }
            string[] kinds = { "ROCA_Mech_Type59Command", "ROCA_Mech_Type59Tank", "ROCA_Mech_ArmouredWalker" };
            List<Pawn> line = new List<Pawn>();
            for (int k = 0; k < 3; k++)
            {
                for (int r = 0; r < 4; r++)
                {
                    Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed(kinds[k]), faction, PawnGenerationContext.NonPlayer, map.Tile));
                    GenSpawn.Spawn(p, center + new IntVec3(-8 + r * 5, 0, 5 - k * 5), map, new Rot4(r));
                    p.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture), JobCondition.InterruptForced);
                    p.Rotation = new Rot4(r);
                    Traverse.Create(p.GetComp<Fortified.CompVehicleWeapon>()).Field("_currentAngle").SetValue(p.Rotation.AsAngle);
                    p.Drawer.renderer.SetAllGraphicsDirty();
                    line.Add(p);
                }
            }
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 9f);
            yield return SettleFrames;
            foreach (Pawn p in new[] { line[0], line[4] })
            {
                Graphic g = p.Drawer.renderer.BodyGraphic;
                Check(g != null && g.path.EndsWith("Type59Mech") && g.Shader == ShaderDatabase.CutoutComplex && g.MatSingle.GetTexture("_MaskTex") != null, p.kindDef.defName + " uses the paintable picture", g?.path + ", " + g?.Shader?.name + ", colour " + g?.Color + ", size " + g?.drawSize);
            }
            foreach (Pawn p in new[] { line[0], line[4] })
            {
                Fortified.SubTurret roof = p.TryGetComp<Fortified.CompMultipleTurretGun>()?.turrets.FirstOrDefault();
                Check(roof?.turret?.def.defName == "ROCA_MechTurret_Type54AA", p.kindDef.defName + " carries the roof machine gun", roof?.turret?.def.defName ?? "none");
            }
            foreach (Pawn p in new[] { line[0], line[4] })
            {
                // A colonist who walks up to a hostile mech makes it turn, so it is faced north again.
                p.Rotation = Rot4.North;
                // The gun was measured on the tank's hull of 3.7 cells; the bigger command mech must carry a bigger gun, further out, and each in its own paint.
                Fortified.CompVehicleWeapon mount = p.GetComp<Fortified.CompVehicleWeapon>();
                Thing main = p.equipment.Primary;
                Graphic hull = p.Drawer.renderer.BodyGraphic, g = main == null ? null : mount.TurretGraphicFor(main);
                float scale = hull.drawSize.x / 3.7f;
                Check(main?.def.defName == "ROCA_MechGun_ZPL94", p.kindDef.defName + " is issued the ZPL94", main?.def.defName ?? "none");
                Check(g != null && g.path.EndsWith("Gun_ZPL94") && g.Color == hull.Color && Mathf.Abs(g.drawSize.x - 3.2f * scale) < 0.01f && Mathf.Abs(mount.GetOffsetByRot().x - 1f * scale) < 0.01f,
                    p.kindDef.defName + "'s main gun follows the hull's size and colour", "gun " + g?.drawSize + " " + g?.Color + " at " + mount.GetOffsetByRot() + ", hull " + hull.drawSize + " " + hull.Color);
            }
            foreach (int w in Shot("130_Type59")) { yield return w; }
            // Facing west the gun is behind the hull: far enough that the Animation Studio, which squeezes a pawn's heights together, still tells them apart, but within the pawns' own layer.
            float slot = (AltitudeLayer.Pawn.AltitudeFor() - ((AltitudeLayer)((int)AltitudeLayer.Pawn - 1)).AltitudeFor()) / Altitudes.AltInc;
            List<string> layers = line.Take(8).Select(p => p.Rotation.ToStringHuman() + " " + p.GetComp<Fortified.CompVehicleWeapon>().Props.drawData.LayerForRot(p.Rotation, 1f)).ToList();
            Check(line.Take(8).All(p => p.GetComp<Fortified.CompVehicleWeapon>().Props.drawData.LayerForRot(p.Rotation, 1f) is float layer && (p.Rotation == Rot4.West ? layer <= -5f && layer > 1f - slot : layer > 0f && layer < 0.2f)),
                "The main gun is well under the hull facing west, else between hull and roof gun", string.Join(", ", layers) + "; pawn layer is " + slot.ToString("0.#") + " high");
            foreach (Pawn p in line) { p.Destroy(); }

            Pawn shooter = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed("ROCA_Mech_Type59Tank"), faction, PawnGenerationContext.NonPlayer, map.Tile));
            GenSpawn.Spawn(shooter, center + new IntVec3(-9, 0, 0), map, Rot4.East);
            shooter.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture), JobCondition.InterruptForced);
            shooter.Rotation = Rot4.East;
            // CE draws a kind of shell for each mech, so one tank proves nothing.
            List<string> rounds59 = new List<string>();
            for (int i = 0; i < 20; i++)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed(kinds[i % 2]), faction, PawnGenerationContext.NonPlayer, map.Tile));
                rounds59.Add(p.equipment.PrimaryEq.PrimaryVerb.GetProjectile().defName);
                p.Destroy();
            }
            ThingDef round = shooter.equipment.PrimaryEq.PrimaryVerb.GetProjectile();
            bool ce59 = ModsConfig.IsActive("CETeam.CombatExtended");
            Check(rounds59.All(n => ce59 ? n.StartsWith("Bullet_105x617mmRCannonShell_") : n == round.defName), "Twenty more carry the right shells", string.Join(", ", rounds59.GroupBy(n => n).Select(g => g.Key + " " + g.Count())));
            Check(ce59 ? round.defName.StartsWith("Bullet_105x617mmRCannonShell_") : round.defName == "ROCA_Bullet_ZPL94" && round.graphicData.texPath.EndsWith("Bullet_105mmSabot"), ce59 ? "The main gun is loaded with CE's own 105mm tank shell" : "The main gun is loaded with the fin-stabilized sabot shell", round.defName + ", " + round.label);
            foreach (int w in FireMainGun(map, shooter, "132_Type59_MainGun", "133_Type59_Impact")) { yield return w; }

            foreach (int w in RoofGun(map, faction, "ROCA_Mech_Type59Tank", center, "131_Type59_RoofGun")) { yield return w; }
            Check(errors.Count == errorsBefore, "No errors", string.Join(" | ", errors.Skip(errorsBefore)));
        }

        /// <summary>The Type 54 on the roof of a mech: it picks a target, turns to it while the hull faces away, fires, and is drawn pointing where it aims.</summary>
        private static IEnumerable<int> RoofGun(Map map, Faction faction, string kindName, IntVec3 center, string shot)
        {
            // The roof gun picks its own target: a hostile mechanoid nearby, or a colonist if NORIMCO is at war with the player. The tank always faces away from it.
            Pawn tank = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed(kindName), faction, PawnGenerationContext.NonPlayer, map.Tile));
            GenSpawn.Spawn(tank, center + new IntVec3(-5, 0, 0), map, Rot4.South);
            tank.equipment.DestroyAllEquipment();   // only the roof gun may shoot
            Pawn target = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed("Mech_CentipedeBlaster"), Faction.OfMechanoids, PawnGenerationContext.NonPlayer, map.Tile));
            GenSpawn.Spawn(target, center + new IntVec3(7, 0, 3), map, Rot4.West);
            target.equipment.DestroyAllEquipment();
            Fortified.SubTurret gun = tank.TryGetComp<Fortified.CompMultipleTurretGun>().turrets[0];
            Verb roofVerb = gun.CurrentEffectiveVerb;
            HashSet<int> rounds = new HashSet<int>();
            bool shown = false, aimed = false;
            string aim = "never fired", lost = "";
            LocalTargetInfo last = LocalTargetInfo.Invalid;
            for (int i = 0; i < 900 && (rounds.Count < roofVerb.verbProps.burstShotCount || !shown); i++)
            {
                foreach (Pawn p in new[] { tank, target })
                {
                    if (p.CurJobDef != JobDefOf.Wait_MaintainPosture) { p.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture), JobCondition.InterruptForced); }
                }
                tank.Rotation = gun.currentTarget.IsValid ? Rot4.FromAngleFlat((gun.currentTarget.CenterVector3 - tank.DrawPos).AngleFlat() + 180f) : Rot4.South;
                Find.TickManager.DoSingleTick();
                foreach (Thing b in map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Where(b => b.def == roofVerb.GetProjectile())) { rounds.Add(b.thingIDNumber); }
                // A burst goes on after its target falls, so the aim is only read while there is a target.
                if (gun.currentTarget.IsValid) { last = gun.currentTarget; }
                else if (lost == "" && last.IsValid && rounds.Count > 0) { lost = "; lost " + last + " after " + rounds.Count + " rounds" + (last.Pawn == null ? "" : ", dead " + last.Pawn.Dead + ", downed " + last.Pawn.Downed); }
                if (!shown && rounds.Count >= 2 && gun.currentTarget.IsValid)
                {
                    shown = true;
                    aimed = gun.currentTarget.IsValid && Mathf.Abs(Mathf.DeltaAngle(gun.curRotation, (gun.currentTarget.Cell.ToVector3Shifted() - tank.DrawPos).AngleFlat() - 90f)) < 5f
                        && Mathf.Abs(Mathf.DeltaAngle(gun.curRotation, tank.Rotation.AsAngle - 90f)) > 90f;
                    aim = "target " + gun.currentTarget + " at " + (gun.currentTarget.IsValid ? (gun.currentTarget.Cell.ToVector3Shifted() - tank.DrawPos).AngleFlat() : 0f) + ", gun aims " + (gun.curRotation + 90f) + ", tank faces " + tank.Rotation.ToStringHuman();
                    Find.CameraDriver.SetRootPosAndSize(tank.DrawPos + new Vector3(3f, 0f, 0f), 7f);
                    foreach (int w in Shot(shot, 0.1)) { yield return w; }
                }
            }
            Check(rounds.Count >= roofVerb.verbProps.burstShotCount, "The roof machine gun fires its burst of " + roofVerb.verbProps.burstShotCount + " by itself", rounds.Count + " rounds of " + roofVerb.GetProjectile()?.defName);
            // Facing west the game flips the picture, so what is drawn can point the other way while curRotation is right.
            PawnRenderNode FindGun(PawnRenderNode n) => n is Fortified.PawnRenderNode_SubTurretGun ? n : n.children?.Select(FindGun).FirstOrDefault(x => x != null);
            PawnRenderNode roofNode = FindGun(tank.Drawer.renderer.renderTree.rootNode);
            List<string> wrong = new List<string>();
            for (int r = 0; r < 4 && roofNode != null; r++)
            {
                PawnDrawParms parms = new PawnDrawParms { pawn = tank, facing = new Rot4(r), matrix = Matrix4x4.identity };
                Mesh mesh = roofNode.GetMesh(parms);
                int muzzle = Enumerable.Range(0, mesh.uv.Length).First(v => mesh.uv[v].x > 0.5f);   // the muzzle is on the right of the picture
                float drawn = (roofNode.Worker.RotationFor(roofNode, parms) * new Vector3(Mathf.Sign(mesh.vertices[muzzle].x), 0f, 0f)).AngleFlat();
                if (Mathf.Abs(Mathf.DeltaAngle(drawn, gun.curRotation + 90f)) > 2f) { wrong.Add(parms.facing.ToStringHuman() + " " + drawn); }
            }
            Check(roofNode != null && wrong.Count == 0, "The drawn muzzle points where the gun aims on all four sides", "aims " + (gun.curRotation + 90f) + (wrong.Count == 0 ? "" : ", drawn " + string.Join(", ", wrong)));
            Check(aimed, "It turns to the target while the tank faces another way", aim + lost);
            tank.Destroy();
            target.Destroy();
        }

        /// <summary>The armoured walker's two main guns: how often each is issued, how it sits on the hull from four sides, and a live shot with each at a wall.</summary>
        private static IEnumerable<int> WalkerGuns(Map map, Faction faction)
        {
            Section("Armoured walker guns");
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed("ROCA_Mech_ArmouredWalker");
            string[] names = { "ROCA_MechGun_RecoillessGun", "ROCA_MechGun_LightRapidGun" };
            Pawn Make() => PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer, mustBeCapableOfViolence: true));
            Dictionary<string, int> issued = names.ToDictionary(n => n, n => 0);
            for (int i = 0; i < 80; i++)
            {
                Pawn p = Make();
                string gun = p.equipment?.Primary?.def.defName ?? "none";
                issued[gun] = issued.TryGetValue(gun, out int n) ? n + 1 : 1;
                p.Destroy();
            }
            Check(issued.Count == 2 && names.All(n => issued[n] > 0), "Walkers are issued both guns and nothing else", string.Join(", ", issued.Select(x => x.Key + " " + x.Value)));
            string saved = BackCompatibility.BackCompatibleDefName(typeof(ThingDef), "ROCA_MechGun_LowPressureCannon");
            Check(saved == names[0], "The removed low-pressure cannon loads from an old save as the recoilless gun", saved);
            saved = BackCompatibility.BackCompatibleDefName(typeof(ThingDef), "ROCA_MechTurret_RemoteLMG");
            Check(saved == "ROCA_MechTurret_Type54AA", "The removed remote light machine gun loads from an old save as the Type 54", saved);

            Check(CellFinder.TryFindRandomCellNear(map.Center, map, 80, c => CellRect.CenteredOn(c, 15).InBounds(map)
                && CellRect.CenteredOn(c, 15).Cells.All(x => !x.Fogged(map) && x.GetEdifice(map) == null && x.Walkable(map) && !x.GetTerrain(map).IsWater), out IntVec3 center), "Found a range for the walkers");
            foreach (Thing t in CellRect.CenteredOn(center, 15).Cells.SelectMany(c => c.GetThingList(map).ToList()).Where(t => t is Plant || t.def.category == ThingCategory.Item).ToList()) { t.Destroy(); }
            Pawn Armed(string gun, IntVec3 cell, Rot4 rot)
            {
                Pawn p = Make();
                for (int tries = 0; tries < 200 && p.equipment.Primary?.def.defName != gun; tries++) { p.Destroy(); p = Make(); }
                GenSpawn.Spawn(p, cell, map, rot);
                p.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture), JobCondition.InterruptForced);
                p.Rotation = rot;
                Traverse.Create(p.AllComps.First(c => c.GetType().Name == "CompVehicleWeapon")).Field("_currentAngle").SetValue(rot.AsAngle);
                p.Drawer.renderer.SetAllGraphicsDirty();
                return p;
            }
            List<Pawn> line = new List<Pawn>();
            for (int g = 0; g < names.Length; g++) { for (int r = 0; r < 4; r++) { line.Add(Armed(names[g], center + new IntVec3(-9 + r * 6, 0, 5 - g * 5), new Rot4(r))); } }
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 11f);
            yield return SettleFrames;
            foreach (int w in Shot("40_ArmouredWalker_Guns")) { yield return w; }
            foreach (Pawn p in line) { p.Destroy(); }

            foreach (string name in names)
            {
                foreach (int w in FireMainGun(map, Armed(name, center + new IntVec3(-9, 0, 0), Rot4.East), "41_ArmouredWalker_Fires_" + name.Substring("ROCA_MechGun_".Length))) { yield return w; }
            }
            int errorsBefore = errors.Count;
            Pawn sample = Make();
            Fortified.SubTurret roof = sample.TryGetComp<Fortified.CompMultipleTurretGun>()?.turrets.FirstOrDefault();
            Check(roof?.turret?.def.defName == "ROCA_MechTurret_Type54AA", "The walker carries the Type 54 on its roof", (roof?.turret?.def.defName ?? "none") + ", carried " + string.Join(", ", sample.inventory.innerContainer.Select(x => x.def.defName + "x" + x.stackCount)));
            sample.Destroy();
            foreach (int w in RoofGun(map, faction, "ROCA_Mech_ArmouredWalker", center, "42_ArmouredWalker_RoofGun")) { yield return w; }
            Check(errors.Count == errorsBefore, "No errors", string.Join(" | ", errors.Skip(errorsBefore)));
        }

        /// <summary>A mech's main gun against a wall 18 cells to its east; the mech and the wall are removed afterwards.</summary>
        private static IEnumerable<int> FireMainGun(Map map, Pawn walker, string shot, string impactShot = null)
        {
            int errorsBefore = errors.Count;
            ThingWithComps weapon = walker.equipment.Primary;
            string name = weapon.def.defName;
            Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Plasteel), walker.Position + new IntVec3(18, 0, 0), map);
            if (ModsConfig.IsActive("CETeam.CombatExtended"))
            {
                ThingComp ammo = weapon.AllComps.FirstOrDefault(c => c.GetType().Name == "CompAmmoUser");
                Check(ammo != null && (int)AccessTools.Property(ammo.GetType(), "CurMagCount").GetValue(ammo) > 0, "CE: " + name + " is loaded", ammo == null ? "no ammo user" : AccessTools.Property(ammo.GetType(), "CurrentAmmo").GetValue(ammo) + ", carried " + string.Join(", ", walker.inventory.innerContainer.Select(t => t.def.defName + "x" + t.stackCount)));
            }
            Verb verb = walker.equipment.PrimaryEq.PrimaryVerb;
            bool began = verb.TryStartCastOn(wall);
            HashSet<int> shells = new HashSet<int>();
            int sinceShot = 0;
            bool shown = false;
            for (int i = 0; i < 420; i++)
            {
                Find.TickManager.DoSingleTick();
                foreach (Thing b in map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Where(b => b.def == verb.GetProjectile())) { shells.Add(b.thingIDNumber); }
                if (shells.Count > 0) { sinceShot++; }
                if (!shown && sinceShot == 12)   // late enough for the backblast to fade in
                {
                    shown = true;
                    Find.CameraDriver.SetRootPosAndSize(walker.DrawPos + new Vector3(2f, 0f, 0f), 7f);
                    foreach (int w in Shot(shot, 0.1)) { yield return w; }
                }
                if (impactShot != null && shells.Count > 0 && (wall.Destroyed || wall.HitPoints < wall.MaxHitPoints))
                {
                    for (int k = 0; k < 4; k++) { Find.TickManager.DoSingleTick(); }
                    foreach (int w in Shot(impactShot, 0.1)) { yield return w; }
                    impactShot = null;
                }
                if (shells.Count >= verb.verbProps.burstShotCount && verb.state != VerbState.Bursting && i > 330) { break; }
            }
            Check(began && shells.Count >= verb.verbProps.burstShotCount, name + " fires its burst of " + verb.verbProps.burstShotCount, shells.Count + " shells of " + verb.GetProjectile()?.defName + ", began " + began);
            bool emp = verb.GetProjectile().defName.EndsWith("_EMP");   // CE may issue EMP shells, which leave walls alone
            Check(emp || wall.Destroyed || wall.HitPoints < wall.MaxHitPoints, name + " damages a wall 18 cells away", emp ? "EMP shell, not measured" : wall.Destroyed ? "destroyed" : wall.HitPoints + "/" + wall.MaxHitPoints);
            Check(errors.Count == errorsBefore, name + ": no errors while firing", string.Join(" | ", errors.Skip(errorsBefore)));
            walker.Destroy();
            if (!wall.Destroyed) { wall.Destroy(); }
        }

        /// <summary>Four armoured walkers, one per facing, in shallow water with a fifth on the shore: only those in the water swap to the swimming picture, in their own paint.</summary>
        private static IEnumerable<int> WalkerInWater(Map map, Faction faction, List<Pawn> cleanup)
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed("ROCA_Mech_ArmouredWalker");
            Check(CellFinder.TryFindRandomCellNear(map.Center, map, 80, c => CellRect.CenteredOn(c, 8).InBounds(map)
                && CellRect.CenteredOn(c, 8).Cells.All(x => !x.Fogged(map) && x.GetEdifice(map) == null && x.Walkable(map)), out IntVec3 center), "Found open ground for the pond");
            foreach (Thing t in CellRect.CenteredOn(center, 8).Cells.SelectMany(c => c.GetThingList(map).ToList()).Where(t => t is Plant || t.def.category == ThingCategory.Item).ToList()) { t.Destroy(); }
            // The ring around the pond is soil, or natural water next to it would leave no shore.
            foreach (IntVec3 c in CellRect.CenteredOn(center, 8)) { map.terrainGrid.SetTerrain(c, CellRect.CenteredOn(center, 6).Contains(c) ? TerrainDefOf.WaterShallow : TerrainDefOf.Soil); }
            int errorsBefore = errors.Count;
            for (int i = 0; i < 5; i++)
            {
                bool shore = i == 4;
                Rot4 rot = shore ? Rot4.East : new Rot4(i);
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer));
                GenSpawn.Spawn(p, center + (shore ? new IntVec3(0, 0, -8) : new IntVec3(i % 2 * 6 - 3, 0, i / 2 * 5 - 2)), map, rot);
                p.jobs?.StopAll();
                p.Rotation = rot;
                Traverse.Create(p.AllComps.First(c => c.GetType().Name == "CompVehicleWeapon")).Field("_currentAngle").SetValue(rot.AsAngle);
                p.Drawer.renderer.SetAllGraphicsDirty();
                cleanup.Add(p);
                Check(p.DrawNonHumanlikeSwimmingGraphic == !shore, "Armoured walker " + (shore ? "on the shore keeps its land picture" : "facing " + rot.ToStringHuman() + " swims"));
                if (i == 0)
                {
                    p.Drawer.renderer.EnsureGraphicsInitialized();
                    PawnRenderNode body = p.Drawer.renderer.renderTree.rootNode.children.FirstOrDefault(n => n.GetType().Name == "PawnRenderNode_SwimmingMechBody");
                    Graphic swim = body?.GraphicForState(GraphicStateDefOf.Swimming);
                    Check(swim != null && swim.path.EndsWith("ArmouredWalker_Swimming"), "The walker has a swimming picture", swim?.path);
                    string Paint(Graphic g) => g == null ? "none" : ((Color32)(Color)g.MatSouth.GetVector("_ColorOne")).ToString();
                    Check(swim != null && Paint(swim) == Paint(body.PrimaryGraphic), "The swimming picture wears the hull's paint", Paint(swim) + " / " + Paint(body?.PrimaryGraphic));
                }
            }
            Find.Selector.ClearSelection();
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted() + new Vector3(0f, 0f, -1.5f), 10f);
            yield return SettleFrames;
            foreach (int w in Shot("29_ArmouredWalker_Swimming")) { yield return w; }

            // What the renderer last sent to the screen, not what it would choose if asked again: the list of draw requests is cached between frames.
            List<PawnGraphicDrawRequest> Drawn(Pawn p) => Traverse.Create(p.Drawer.renderer.renderTree).Field("drawRequests").GetValue<List<PawnGraphicDrawRequest>>();
            Material HullOf(Pawn p) => Drawn(p).FirstOrDefault(r => r.node?.GetType().Name == "PawnRenderNode_SwimmingMechBody").material;
            bool Band(Pawn p) => Drawn(p).Any(r => r.node?.GetType().Name == "PawnRenderNode_SwimmingMechWater" && r.material != null);
            List<Pawn> walkers = cleanup.Skip(cleanup.Count - 5).ToList();

            // Repainted while in the water: new colours, then three camo patterns, one per facing; the one on the shore wears the last pattern for comparison.
            Fortified.CompPaintable PaintOf(Pawn p) => p.GetComp<Fortified.CompPaintable>();
            void Repaint(Pawn p, Color one, Color two, Color three, string camo)
            {
                Fortified.FFF_CamoDef def = camo == null ? null : DefDatabase<Fortified.FFF_CamoDef>.GetNamed(camo);
                PaintOf(p).RequestPaint(one, two, three, def, 0f, null);
                PaintOf(p).ApplyPaintRequest();
            }
            Color green = new Color32(95, 111, 86, 255), brown = new Color32(95, 94, 74, 255), grey = new Color32(193, 196, 186, 255);
            Color blue = new Color32(70, 95, 120, 255), pale = new Color32(150, 165, 175, 255), navy = new Color32(40, 55, 75, 255);
            Repaint(walkers[0], new Color32(150, 60, 45, 255), Color.white, Color.white, null);
            Repaint(walkers[1], green, brown, grey, "ROCA_Camo_Digital");
            Repaint(walkers[2], blue, pale, navy, "FFF_Camo_Marine");
            Repaint(walkers[3], blue, pale, navy, "FFF_Camo_Hex");
            Repaint(walkers[4], green, brown, grey, "ROCA_Camo_Digital");
            yield return SettleFrames;
            foreach (Pawn p in walkers)
            {
                Fortified.CompPaintable c = PaintOf(p);
                Material mat = HullOf(p);
                string who = p == walkers[4] ? "Shore, " + c.camoDef.defName : "Water, " + (c.camoDef?.defName ?? "plain red");
                Check(mat != null && mat.mainTexture.name.Contains("Swimming") == p.DrawNonHumanlikeSwimmingGraphic, who + ": the right picture is on screen", mat?.mainTexture.name);
                if (mat == null) { continue; }
                Color32 one = (Color)mat.GetVector("_ColorOne");
                bool camoOn = mat.GetFloat("_UseCamo") > 0.5f;
                Check(one.Equals((Color32)c.color1) && camoOn == (c.camoDef != null) && (!camoOn || mat.GetTexture("_CamoTex") == c.camoDef.Texture), who + ": it wears the new paint",
                    one + ", camo " + (camoOn ? mat.GetTexture("_CamoTex")?.name : "off"));
                Graphic land = PawnRenderNodeOf(p).PrimaryGraphic;
                Graphic swim = PawnRenderNodeOf(p).GraphicForState(GraphicStateDefOf.Swimming);
                Check(new[] { "_ColorOne", "_ColorTwo", "_ColorThree" }.All(v => land.MatAt(p.Rotation).GetVector(v) == swim.MatAt(p.Rotation).GetVector(v))
                    && land.MatAt(p.Rotation).GetFloat("_CamoRotation") == swim.MatAt(p.Rotation).GetFloat("_CamoRotation"), who + ": land and swimming pictures are painted alike");
            }
            foreach (int w in Shot("29_ArmouredWalker_SwimmingCamo")) { yield return w; }
            foreach (Pawn p in walkers) { PaintOf(p).ClearPaint(); }
            yield return SettleFrames;
            Check(walkers.All(p => ((Color32)(Color)HullOf(p).GetVector("_ColorOne")).Equals((Color32)PaintOf(p).Props.defaultColor) && HullOf(p).GetFloat("_UseCamo") < 0.5f), "Back to the factory paint, in and out of the water");

            // One walks straight across the pond, so nothing but the terrain changes: both pictures and the waterline band must follow it cell by cell.
            foreach (Pawn p in walkers.Take(4)) { p.Destroy(); }
            Pawn walker = walkers[4];
            IntVec3 from = center + new IntVec3(-8, 0, 0), to = center + new IntVec3(8, 0, 0);
            walker.Position = from;
            walker.Notify_Teleported();
            Repaint(walker, green, brown, grey, "ROCA_Camo_Digital");
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 9f);
            yield return SettleFrames;
            int wrongPicture = 0, wrongBand = 0, wet = 0, dry = 0, crossings = 0, reissued = 0, facings = 0;
            bool before = walker.Position.GetTerrain(map).IsWater, shotIn = false, shotMid = false, shotOut = false;
            string firstWrong = null;
            int startTick = Find.TickManager.TicksGame;
            while (walker.Position != to && Find.TickManager.TicksGame - startTick < 3000 && !walker.Dead)
            {
                if (walker.CurJobDef != JobDefOf.Goto)
                {
                    walker.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, to), JobCondition.InterruptForced);
                    reissued++;
                }
                Find.TickManager.DoSingleTick();
                Find.TickManager.DoSingleTick();
                walker.Drawer.tweener.ResetTweenedPosToRoot(); // the drawn position does not follow while the game is paused
                bool water = walker.Position.GetTerrain(map).IsWater;
                yield return 2;
                Material mat = HullOf(walker);
                if (water) { wet++; } else { dry++; }
                if (walker.Rotation != Rot4.East) { facings++; }
                bool picture = mat != null && mat.mainTexture.name.Contains("Swimming") == water, band = Band(walker) == water;
                if (!picture) { wrongPicture++; }
                if (!band) { wrongBand++; }
                if ((!picture || !band) && firstWrong == null) { firstWrong = walker.Position + " water " + water + ", picture " + mat?.mainTexture.name + ", band " + Band(walker); }
                if (water != before) { crossings++; before = water; }
                if (!shotIn && water)
                {
                    shotIn = true;
                    foreach (int w in Shot("29_ArmouredWalker_WalkedIn")) { yield return w; }
                }
                if (!shotMid && walker.Position.x == center.x)
                {
                    shotMid = true;
                    foreach (int w in Shot("29_ArmouredWalker_WalkedMid")) { yield return w; }
                }
                if (!shotOut && !water && walker.Position.x > center.x)
                {
                    shotOut = true;
                    foreach (int w in Shot("29_ArmouredWalker_WalkedOut")) { yield return w; }
                }
            }
            Info("Pond crossing: " + (Find.TickManager.TicksGame - startTick) + " ticks, frames in water " + wet + ", on land " + dry + ", not facing east " + facings + ", goto issued " + reissued + " times");
            Check(walker.Position == to && crossings == 2, "The walker walks into the pond and out on the far side", "at " + (walker.Position - center) + ", crossings " + crossings);
            Check(wrongPicture == 0, "The hull picture follows the terrain all the way", wrongPicture + " frames wrong; first: " + firstWrong);
            Check(wrongBand == 0, "The waterline band shows in the water only", wrongBand + " frames wrong; first: " + firstWrong);
            Check(errors.Count == errorsBefore, "No errors while the walkers swim", string.Join(" | ", errors.Skip(errorsBefore)));

            PawnRenderNode PawnRenderNodeOf(Pawn p) => p.Drawer.renderer.renderTree.rootNode.children.First(n => n.GetType().Name == "PawnRenderNode_SwimmingMechBody");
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

        /// <summary>The rank chip on vanilla's character card; none once discharged.</summary>
        private static IEnumerable<int> CharacterCardSection(Pawn officer, Pawn nco)
        {
            Section("Character card");
            foreach (Pawn pawn in new[] { officer, nco }.Where(p => p != null))
            {
                Select(pawn);
                yield return 10;
                InspectPaneUtility.OpenTab(typeof(ITab_Pawn_Character));
                foreach (int w in Shot("04d_Card_Rank_" + (pawn == officer ? "Officer" : "NCO"))) { yield return w; }
                Check(CardChips(pawn) == 1, "The character card shows the rank", ROCARankUtil.GetRank(pawn).label);
            }
            Pawn last = nco ?? officer;
            ROCA_RankDef rank = ROCARankUtil.GetRank(last);
            ROCARankUtil.Discharge(last);
            Check(CardChips(last) == 0, "No rank on the card after discharge");
            foreach (int w in Shot("04e_Card_NoRank")) { yield return w; }
            ROCARankUtil.SetRank(last, rank, null);
            CloseInspectTab();
        }

        private static int CardChips(Pawn pawn)
        {
            List<GenUI.AnonymousStackElement> chips = new List<GenUI.AnonymousStackElement>();
            Patch_CharacterCardRank.AddRank(pawn, chips);
            return chips.Count;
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
            foreach (Type type in GenDefDatabase.AllDefTypesWithDatabases())
            {
                foreach (Def def in GenDefDatabase.GetAllDefsInDatabaseForDef(type))
                {
                    string at = null;
                    DefInjectionUtility.PossibleDefInjectionTraverser note = (s, n, isCollection, v, vs, allowed, full, f, d) => at = n;
                    try { AccessTools.Method(typeof(DefInjectionUtility), "ForEachPossibleDefInjectionInDef").Invoke(null, new object[] { def, note }); }
                    catch (Exception ex) { Info("Translation scan fails in " + type.Name + " " + def.defName + " of " + def.modContentPack?.Name + " after " + at + ": " + (ex.InnerException ?? ex).Message); }
                }
            }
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
                // The game's own scan breaks on Core's GenStepDef Roads (1.7).
                try { m?.Invoke(null, m.GetParameters().Length == 2 ? new object[] { missing, new List<string>() } : new object[] { missing }); }
                catch (TargetInvocationException ex) { Info(name + " broke off: " + ex.InnerException?.Message); }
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

        // ---------------------------------------------------------------- storage quest terms and the warehouse room

        /// <summary>The storage quests fit their standard, crates and count to the free pallets, and a room with pallets is a warehouse.</summary>
        /// <summary>Contains, in any case: English words get a capital at the start of a sentence.</summary>
        private static bool Mentions(string text, string part) => text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>-rocaload=name: a real save from before the factions were added, out of the test's own Saves folder.</summary>
        private static IEnumerable<int> OldSaveSection(string save)
        {
            Section("Old save " + save);
            string raw = System.IO.File.ReadAllText(GenFilePaths.FilePathForSavedGame(save));
            Check(!raw.Contains("<def>ROCA_GarrisonCommand</def>") && !raw.Contains("<def>ROCA_PLAN</def>"), "The save has neither faction");
            GameDataSaveLoader.LoadGame(save);
            yield return 0;
            Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
            FactionDef garrisonDef = ROCA_QuestDefOf.ROCA_GarrisonCommand, norimcoDef = ROCA_QuestDefOf.ROCA_PLAN;
            int Count(FactionDef d) => Find.FactionManager.AllFactionsListForReading.Count(f => f.def == d);
            bool Settled() => Field<bool>(Find.World.GetComponent<WorldComponent_ROCAFactions>(), "settled");
            Info("Tick " + Find.TickManager.TicksGame + ", " + Find.FactionManager.AllFactionsListForReading.Count + " factions, windows: " + string.Join(", ", Find.WindowStack.Windows.Select(w => w.GetType().Name)));
            int errorsBefore = errors.Count;
            Find.TickManager.DoSingleTick();
            Faction garrison = Find.FactionManager.FirstFactionOfDef(garrisonDef), norimco = Find.FactionManager.FirstFactionOfDef(norimcoDef);
            Check(Settled() && Count(garrisonDef) == 1 && Count(norimcoDef) == 1 && garrison.leader != null && !garrison.HostileTo(Faction.OfPlayer) && norimco.HostileTo(Faction.OfPlayer), "It gets both", garrison?.Name + ", leader " + garrison?.leader?.LabelShort + ", " + garrison?.PlayerRelationKind);
            Info("Bases by faction: " + string.Join(", ", Find.WorldObjects.Settlements.Where(s => s.Faction != null).GroupBy(s => s.Faction.def.defName).Select(g => g.Key + " " + g.Count())));
            Letter letter = Find.LetterStack.LettersListForReading.LastOrDefault(l => l.Label.RawText == "ROCA_Factions_AddedLabel".Translate().RawText);
            Check(letter != null, "A letter tells of them", (letter as ChoiceLetter)?.Text.RawText.Replace("\n", " / "));
            Check(errors.Count == errorsBefore, "Adding them logs no errors", string.Join(" | ", errors.Skip(errorsBefore)));
            foreach (int w in Shot("94_OldSave")) { yield return w; }
            TickFor(600);
            QuestScriptDef order = ROCA_StorageDefOf.ROCA_Garrison_LongStorage;
            Map map = Find.CurrentMap;
            float points = StorytellerUtility.DefaultThreatPointsNow(map);
            Check(order.CanRun(points, map) && DefDatabase<QuestScriptDef>.GetNamed("ROCA_SupplyChain").CanRun(points, map), "Contracts and storage orders can come", points + " points");
            string[] drawn = { "ROCA_SupplyChain", "ROCA_Garrison_LongStorage" };
            float Weight(string d) => NaturalRandomQuestChooser.GetNaturalRandomSelectionWeight(DefDatabase<QuestScriptDef>.GetNamed(d), points, map.StoryState);
            float total = DefDatabase<QuestScriptDef>.AllDefs.Where(d => d.IsRootRandomSelected && !d.rootIncreasesPopulation && d.CanRun(points, map)).Sum(d => Weight(d.defName));
            Check(drawn.All(d => Weight(d) > 0f), "The storyteller can draw them", string.Join(", ", drawn.Select(d => d + " " + (Weight(d) / total).ToStringPercent())));
            WorldComponent_ROCAStorage storage = WorldComponent_ROCAStorage.Get;
            float days = (Field<int>(storage, "nextOrderTick") - Find.TickManager.TicksGame) / (float)GenDate.TicksPerDay;
            Check(days > 2.9f && days < 5.1f, "The garrison will send its first order in 3 to 5 days", days.ToString("0.0"));
            Traverse.Create(storage).Field("nextOrderTick").SetValue(Find.TickManager.TicksGame);
            TickFor(GenDate.TicksPerHour + 1);
            Quest quest = Find.QuestManager.QuestsListForReading.LastOrDefault(q => q.root == order);
            Check(quest != null && quest.InvolvedFactions.Contains(garrison) && Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().Any(l => l.quest == quest), "It comes by itself, with a letter", quest?.name + " // " + quest?.description.RawText.Replace("\n", " / "));
            string name = garrison.Name;
            GameDataSaveLoader.SaveGame("roundtrip");
            yield return 60;
            GameDataSaveLoader.LoadGame("roundtrip");
            yield return 120;
            TickFor(120);
            Check(Settled() && Count(garrisonDef) == 1 && Count(norimcoDef) == 1 && Find.FactionManager.FirstFactionOfDef(garrisonDef).Name == name && WorldComponent_ROCAStorage.GarrisonOrderOpen, "Saved and loaded again: the same factions, no others");
        }

        /// <summary>Quick test worlds get their factions by another rule than the "Create world" page, so test that one, and saves from before.</summary>
        private static IEnumerable<int> FactionsSection(Map map)
        {
            Section("Factions of the mod");
            FactionDef garrisonDef = ROCA_QuestDefOf.ROCA_GarrisonCommand, norimcoDef = ROCA_QuestDefOf.ROCA_PLAN;
            Page_CreateWorldParams page = new Page_CreateWorldParams();
            Traverse.Create(page).Method("ResetFactionCounts").GetValue();
            List<FactionDef> listed = Field<List<FactionDef>>(page, "factions");
            Check(new[] { garrisonDef, norimcoDef, ROCA_DMC_DefOf.ROCA_DefenseMobilization }.All(d => listed.Count(x => x == d) == 1), "The Create world page includes each faction once", string.Join(" ", listed.Select(d => d.defName)));

            WorldComponent_ROCAFactions comp = Find.World.GetComponent<WorldComponent_ROCAFactions>();
            Check(Field<bool>(comp, "settled"), "A new world needs nothing added");
            FactionManager factions = Find.FactionManager;
            QuestScriptDef order = ROCA_StorageDefOf.ROCA_Garrison_LongStorage, contract = DefDatabase<QuestScriptDef>.GetNamed("ROCA_SupplyChain");
            // A save from before: neither faction.
            foreach (FactionDef d in new[] { garrisonDef, norimcoDef })
            {
                Faction f = factions.FirstFactionOfDef(d);
                foreach (Settlement s in Find.WorldObjects.Settlements.Where(s => s.Faction == f).ToList()) { s.Destroy(); }
                foreach (Pawn p in PawnsFinder.All_AliveOrDead.Where(p => p.Faction == f).ToList()) { p.SetFactionDirect(null); }
                factions.AllFactionsListForReading.Remove(f);
                foreach (Faction o in factions.AllFactionsListForReading) { Field<List<FactionRelation>>(o, "relations").RemoveAll(r => r.other == f); }
            }
            Find.TickManager.DoSingleTick();
            Check(!order.CanRun(3000f, map) && !contract.CanRun(3000f, map), "Without the garrison there are neither contracts nor storage orders");
            Check(factions.FirstFactionOfDef(garrisonDef) == null, "A garrison missing from a new world is left out");
            Traverse.Create(comp).Field("settled").SetValue(false);
            Find.TickManager.DoSingleTick();
            Faction garrison = factions.FirstFactionOfDef(garrisonDef), norimco = factions.FirstFactionOfDef(norimcoDef);
            int bases = Find.WorldObjects.Settlements.Count(s => s.Faction == garrison);
            Check(garrison != null && norimco != null && bases > 0 && garrison.leader != null && !garrison.HostileTo(Faction.OfPlayer) && norimco.HostileTo(Faction.OfPlayer) && !norimco.HostileTo(garrison), "An old save gets both factions", garrison?.Name + ", " + bases + " bases, leader " + garrison?.leader?.LabelShort + ", " + garrison?.PlayerRelationKind);
            Info("Bases by faction: " + string.Join(", ", Find.WorldObjects.Settlements.GroupBy(s => s.Faction.def.defName).Select(g => g.Key + " " + g.Count())));
            Letter letter = Find.LetterStack.LettersListForReading.LastOrDefault(l => l.Label.RawText == "ROCA_Factions_AddedLabel".Translate().RawText);
            Check(letter != null && letter.lookTargets.IsValid(), "A letter tells of them", (letter as ChoiceLetter)?.Text.RawText.Replace("\n", " / "));
            int count = factions.AllFactionsListForReading.Count;
            TickFor(120);
            Check(factions.AllFactionsListForReading.Count == count && Field<bool>(comp, "settled"), "Only once");
            Check(contract.CanRun(3000f, map) && order.CanRun(3000f, map), "Contracts and storage orders can come");
            Check(new[] { contract, order }.All(d => NaturalRandomQuestChooser.GetNaturalRandomSelectionWeight(d, 100f, map.StoryState) > 0f), "The storyteller can draw them from 100 points on");
            float due = (Field<int>(WorldComponent_ROCAStorage.Get, "nextOrderTick") - Find.TickManager.TicksGame) / (float)GenDate.TicksPerDay;
            Check(due > 2.9f && due < 5.1f, "The garrison will send its first order in 3 to 5 days", due.ToString("0.0"));
            Quest quest = WorldComponent_ROCAStorage.Get.IssueOrder();
            Check(quest != null && quest.InvolvedFactions.Contains(garrison), "The garrison's first storage order", quest?.name + " // " + quest?.description.RawText.Replace("\n", " / "));
            quest?.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
            foreach (int w in Shot("93_Factions_Letter")) { yield return w; }
            // The sections after this one start from a colony that has heard nothing of storage orders.
            Traverse.Create(WorldComponent_ROCAStorage.Get).Field("introduced").SetValue(false);
        }

        /// <summary>NORIMCO fights only the factions on its list, and the player only once the colony has joined the command.</summary>
        private static IEnumerable<int> NorimcoRelationsSection(Map map, WorldComponent_DMC dmc)
        {
            Section("Relations of NORIMCO");
            int errorsBefore = errors.Count;
            Faction norimco = Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN), player = Faction.OfPlayer;
            string[] wanted = { "ROCA_DefenseMobilization", "Pirate", "CannibalPirate", "PirateYttakin", "PirateWaster", "Insect", "Mechanoid" };
            DefModExtension_ROCAFixedEnemies list = norimco.def.GetModExtension<DefModExtension_ROCAFixedEnemies>();
            Check(list != null && list.factions.Select(f => f.defName).OrderBy(n => n).SequenceEqual(wanted.Where(n => DefDatabase<FactionDef>.GetNamedSilentFail(n) != null).OrderBy(n => n)), "The list on its Def: the command, pirates, insects, mechanoids", list?.factions.Select(f => f.defName).ToCommaList());

            RulePackDef namer = norimco.def.factionNameMaker;
            bool OwnName(string n) => n.StartsWith(norimco.def.label) && n.Any(char.IsDigit) && !n.Contains("[") && !n.Contains("ErrorName");
            Check(namer.defName == "ROCA_PLANFactionNamer" && OwnName(norimco.Name), "It has a name of its own", norimco.Name);
            string[] names = Enumerable.Range(0, 200).Select(i => NameGenerator.GenerateName(namer)).Distinct().OrderBy(n => n).ToArray();
            Check(names.All(OwnName) && names.Length > 40, "Every name its rules make is usable", names.Length + " different, such as " + names.Take(8).ToCommaList());
            // An older save: named like a mechanoid hive, and without the flag.
            WorldComponent_ROCAFactions factionsComp = Find.World.GetComponent<WorldComponent_ROCAFactions>();
            norimco.Name = "Omeiri Mechhive";
            TickFor(1);
            Check(norimco.Name == "Omeiri Mechhive", "In a new world the name is left alone");
            Traverse.Create(factionsComp).Field("norimcoNamed").SetValue(false);
            TickFor(1);
            string renamed = norimco.Name;
            Check(OwnName(renamed), "Older save: it gets a new name", renamed);
            TickFor(1);
            Check(norimco.Name == renamed, "Only once");

            // One faction of every kind the quick test world lacks, so that each rule is tried.
            foreach (FactionDef d in DefDatabase<FactionDef>.AllDefs.Where(d => !d.isPlayer && Find.FactionManager.FirstFactionOfDef(d) == null && (d.permanentEnemy || wanted.Contains(d.defName))).ToList())
            {
                Find.FactionManager.Add(FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(d, default, true)));
            }
            Faction[] others = Find.FactionManager.AllFactionsListForReading.Where(f => f != norimco && !f.IsPlayer).ToArray();
            string Enemies() => others.Where(f => f.HostileTo(norimco)).Select(f => f.def.defName).Distinct().OrderBy(n => n).ToCommaList();
            bool Right() => others.All(f => f.HostileTo(norimco) == wanted.Contains(f.def.defName) && norimco.HostileTo(f) == f.HostileTo(norimco));
            Info("Before the hourly check: " + Enemies());
            TickFor(GenDate.TicksPerHour + 1);
            Check(Right(), "Within the hour it is hostile to these and nobody else", Enemies() + " // neutral: " + others.Where(f => !f.HostileTo(norimco)).Select(f => f.def.defName).Distinct().ToCommaList());
            Check(norimco.HostileTo(player) && player.HostileTo(norimco), "And to a colony that serves the command");

            float front = dmc.front;
            int merit = dmc.merit;
            ROCA_CooperationLevelDef level = dmc.level;
            QuestScriptDef outpost = DefDatabase<QuestScriptDef>.GetNamed("ROCA_PLANOutpostAssault"), storage = DefDatabase<QuestScriptDef>.GetNamed("ROCA_DMC_M7_LongStorage");
            IncidentWorker_RaidEnemy raid = (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;
            bool CanRaid() => raid.FactionCanBeGroupSource(norimco, new IncidentParms { target = map, points = 3000f }, desperate: true);
            // CanRun keeps its answer for the rest of the tick.
            bool OutpostOffered()
            {
                TickFor(1);
                return outpost.CanRun(3000f, map);
            }
            int PlannedRaids()
            {
                int n = 0;
                for (int i = 0; i < 12; i++)
                {
                    Slate slate = new Slate();
                    slate.Set("points", 3000f);
                    slate.Set("map", map);
                    n += QuestGen.Generate(storage, slate).PartsListForReading.OfType<QuestPart_ROCALongStorage>().Sum(p => p.raids);
                }
                return n;
            }
            Check(CanRaid() && OutpostOffered() && PlannedRaids() > 0, "In service: raids, outposts and raids on stored cargo", "raid " + CanRaid() + ", outpost " + OutpostOffered());

            // An older save: hostile although the colony has not joined, with a fight going on.
            dmc.contacted = false;
            Pawn machine = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed("ROCA_Mech_PLANSynthroid_Rifle"), norimco, PawnGenerationContext.NonPlayer, map.Tile));
            GenSpawn.Spawn(machine, CellFinder.RandomEdgeCell(map), map);
            dmc.EnsureNorimcoRelations();
            Check(norimco.HostileTo(player), "Not in service, older save: it does not stand down in the middle of a fight");
            machine.Destroy();
            dmc.EnsureNorimcoRelations();
            Check(!norimco.HostileTo(player) && !player.HostileTo(norimco), "It does once the fight is over");
            Letter calm = Find.LetterStack.LettersListForReading.LastOrDefault(l => l.Label.RawText == "ROCA_Factions_NorimcoNeutralLabel".Translate(norimco.def.LabelCap).RawText);
            Check(calm != null, "A letter tells of it", calm?.Label.RawText + " // " + (calm as ChoiceLetter)?.Text.RawText);
            foreach (int w in Shot("116_Norimco_StandsDown")) { yield return w; }

            Check(!CanRaid(), "Not in service: it cannot raid");
            Check(!OutpostOffered(), "No outposts to attack");
            Check(PlannedRaids() == 0, "No raids on stored cargo");
            foreach (BossgroupDef boss in ROCABossgroups.All)
            {
                // Set aside rather than finished: later sections need the research untouched.
                ResearchProjectDef research = ROCABossgroups.Ext(boss).research;
                ROCABossgroups.Ext(boss).research = null;
                AcceptanceReport call = ROCABossgroups.CanCall(boss);
                ROCABossgroups.Ext(boss).research = research;
                Check(!call.Accepted && call.Reason == "ROCA_Boss_NotEnlisted".Translate(), "The decoy station cannot draw out " + boss.defName, call.Reason);
            }
            Slate old = new Slate();
            old.Set("points", 3000f);
            old.Set("map", map);
            int before = map.mapPawns.AllPawnsSpawnedCount;
            Traverse.Create(QuestGen.Generate(storage, old).PartsListForReading.OfType<QuestPart_ROCALongStorage>().First()).Method("TryRaid", map).GetValue();
            Check(map.mapPawns.AllPawnsSpawnedCount == before, "A raid planned in an older save does not come, nor another faction in its place");
            machine = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed("ROCA_Mech_PLANSynthroid_Rifle"), norimco, PawnGenerationContext.NonPlayer, map.Tile));
            GenSpawn.Spawn(machine, CellFinder.RandomEdgeCell(map), map);
            machine.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 5f, instigator: map.mapPawns.FreeColonistsSpawned.First()));
            Check(!norimco.HostileTo(player), "Hurting one of its machines does not start a war");
            machine.Destroy();
            Faction fresh = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(norimco.def, default, true));
            Check(fresh.RelationKindWith(player) == FactionRelationKind.Neutral, "In a new world it starts out neutral to the player");
            fresh.RemoveAllRelations();

            // Joining.
            dmc.StartContact();
            Check(norimco.HostileTo(player) && player.HostileTo(norimco) && CanRaid() && OutpostOffered(), "Joining the command makes it an enemy at once");
            Letter letter = Find.LetterStack.LettersListForReading.LastOrDefault(l => l.Label.RawText == "ROCA_DMC_MobilizedLabel".Translate().RawText);
            Check(letter != null, "The mobilization letter says so", (letter as ChoiceLetter)?.Text.RawText.Replace("\n", " / "));
            dmc.collapsed = true;
            dmc.EnsureNorimcoRelations();
            Check(norimco.HostileTo(player), "It stays one after the command collapses");
            dmc.collapsed = false;
            dmc.front = front;
            dmc.merit = merit;
            dmc.level = level;
            Check(Right(), "The other factions are untouched by all this", Enemies());
            Check(errors.Count == errorsBefore, "No errors", string.Join(" | ", errors.Skip(errorsBefore)));
        }

        private static IEnumerable<int> WarehouseSection(Map map, Pawn officer)
        {
            Section("Warehouse and storage terms");
            QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamed("ROCA_DMC_M7_LongStorage");
            QuestNode_Root_ROCALongStorage root = (QuestNode_Root_ROCALongStorage)def.root;
            ROCAStorageStandard Std(string key) => root.standards.First(s => s.key == key);
            ThingDef medium = ThingDef.Named("ROCA_StorageCrate_Medium"), small = ThingDef.Named("ROCA_StorageCrate_Small"), tiny = ThingDef.Named("ROCA_StorageCrate_Tiny"), large = ThingDef.Named("ROCA_StorageCrate_Large");
            // Terms are partly random: 60 draws each.
            List<(string key, ThingDef crate, int count)> Draw(float points) => Enumerable.Range(0, 60).Select(i =>
            {
                ROCAStorageOffer o = ROCAWarehouse.ChooseTerms(map, points, root);
                return (o.standard.key, o.crate, o.count);
            }).ToList();
            string Show(List<(string key, ThingDef crate, int count)> d) => string.Join("/", d.Select(x => x.key).Distinct()) + ", " + d.Select(x => x.crate).Distinct().Count() + " kinds, " + d.Min(x => x.count) + "-" + d.Max(x => x.count);

            // The garrison's version, with its stages.
            QuestScriptDef garrisonDef = ROCA_StorageDefOf.ROCA_Garrison_LongStorage;
            QuestNode_Root_ROCALongStorage garrisonRoot = (QuestNode_Root_ROCALongStorage)garrisonDef.root;
            WorldComponent_ROCAStorage progress = WorldComponent_ROCAStorage.Get;
            int Labels(ThingDef c) => CompROCACargoHazards.For(c)?.hazards.Count ?? 0;
            List<ROCAStorageOffer> Garrison(float points) => Enumerable.Range(0, 60).Select(i => ROCAWarehouse.ChooseTerms(map, points, garrisonRoot)).ToList();
            string ShowG(List<ROCAStorageOffer> d) => string.Join("/", d.Select(x => x.terms.stage + " " + x.standard.key).Distinct()) + ", " + d.Min(x => x.count) + "-" + d.Max(x => x.count) + "x "
                + string.Join(" ", d.Select(x => x.crate.GetCompProperties<CompProperties_ROCAStoredCargo>().cargoKind).Distinct());
            bool Is(List<ROCAStorageOffer> d, ROCAStorageStage stage, string key) => d.All(x => x.terms.stage == stage && x.standard.key == key);
            // Orders completed before: real quests, ended as a success and taken out of the log again.
            List<Quest> completed = new List<Quest>();
            void Completed(int n)
            {
                foreach (Quest q in completed) { Find.QuestManager.Remove(q); }
                completed.Clear();
                for (int i = 0; i < n; i++)
                {
                    Slate s = new Slate();
                    s.Set("points", 300f);
                    s.Set("map", map);
                    Quest q = QuestUtility.GenerateQuestAndMakeAvailable(def, s);
                    q.End(QuestEndOutcome.Success, sendLetter: false, playSound: false);
                    completed.Add(q);
                }
            }
            // An order as the player reads it.
            void Text(string what, float points, ROCAStorageStage stage, params string[] has)
            {
                Slate s = new Slate();
                s.Set("points", points);
                s.Set("map", map);
                s.Set(QuestNode_Root_ROCALongStorage.FromContractVar, what == "from a contract");
                Quest q = QuestUtility.GenerateQuestAndMakeAvailable(garrisonDef, s);
                string text = q.description.RawText;
                QuestPart_ROCALongStorage p = q.PartsListForReading.OfType<QuestPart_ROCALongStorage>().First();
                ROCAStorageOrderTerms t = garrisonRoot.TermsFor(stage);
                Check(!text.Contains("ROCA_") && !text.Contains("[") && !text.Contains("->") && !text.Contains("\n\n\n") && !q.name.Contains("[") && has.All(text.Contains), "The order reads well: " + stage + ", " + what, q.name + " // " + text.Replace("\n", " / "));
                Check(p.graceTicks == Mathf.RoundToInt(t.graceHours * GenDate.TicksPerHour) && p.raids <= t.raidCount.max && p.cargoRaidChance == t.cargoRaidChance && (t.inspectionChance != 1f || p.inspection) && (t.inspectionChance != 0f || !p.inspection)
                    && q.PartsListForReading.OfType<QuestPart_FactionGoodwillChange>().Single(g => g.inSignal == p.failSignal).change == t.goodwillOnFail, "The order follows the terms of its stage: " + stage, p.graceTicks + " ticks, " + p.raids + " raids, inspection " + p.inspection);
                q.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
            }
            Check(WorldComponent_ROCAStorage.CompletedOrders == 0 && !progress.certified && !progress.keptDangerous, "Nothing stored for anyone yet", WorldComponent_ROCAStorage.CompletedOrders.ToString());

            Check(!ROCACrates.PalletsOn(map).Any(), "No pallets on the map to begin with");
            var trial = Garrison(3000f);
            Check(Is(trial, ROCAStorageStage.Trial, "Basic") && trial.All(x => x.count == 1 && Labels(x.crate) == 0 && !ROCACrates.NeedsJack(x.crate)), "Garrison, first order: a trial with one harmless crate", ShowG(trial));
            Text("on its own", 3000f, ROCAStorageStage.Trial);
            Text("from a contract", 3000f, ROCAStorageStage.Trial);
            // The trial's reward is fixed, and paid when the order is handed over.
            Slate paidSlate = new Slate();
            paidSlate.Set("points", 300f);
            paidSlate.Set("map", map);
            Quest paid = QuestUtility.GenerateQuestAndMakeAvailable(garrisonDef, paidSlate);
            List<Thing> promised = paid.PartsListForReading.OfType<QuestPart_Choice>().Single().choices.Single().rewards.OfType<Reward_Items>().Single().items.ToList();
            int Of(ThingDef d) => promised.Where(t => t.def == d).Sum(t => t.stackCount);
            Check(Of(ThingDefOf.Steel) == 120 && Of(ThingDefOf.ComponentIndustrial) == 3 && promised.Count(t => t is MinifiedThing && t.GetInnerIfMinified().def.defName == "ROCA_PalletPlastic_Medium") == 1 && promised.All(t => t.stackCount <= t.def.stackLimit), "The trial promises 120 steel, 3 components and a packed plastic pallet", string.Join(", ", promised.Select(t => t.LabelCap)));
            paid.Accept(null);
            Find.SignalManager.SendSignal(new Signal(paid.PartsListForReading.OfType<QuestPart_ROCALongStorage>().First().successSignal));
            Check(promised.All(t => t.MapHeld == map), "The reward comes down in drop pods", string.Join(", ", promised.Select(t => t.ParentHolder?.GetType().Name)));
            paid.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
            TickFor(700);
            foreach (Thing t in promised.Concat(ROCACrates.CratesOn(map)).ToList()) { if (!t.Destroyed) { t.Destroy(); } }
            Completed(1);
            var second = Garrison(300f);
            Check(Is(second, ROCAStorageStage.Regular, "Basic") && second.All(x => Labels(x.crate) == 0 && !ROCACrates.NeedsJack(x.crate)), "Garrison, second order without a store: basic", ShowG(second));
            Completed(0);
            var none = Draw(3000f);
            Check(none.All(d => d.key == "Basic" && !ROCACrates.NeedsJack(d.crate) && d.count >= 1), "Without a store: basic standard, crates moved by hand", Show(none));

            // 7x7 inside, walls around it, all on clear ground.
            bool Clear(IntVec3 x) => CellRect.CenteredOn(x, 5).Cells.All(y => y.InBounds(map) && y.Standable(map) && y.SupportsStructureType(map, TerrainAffordanceDefOf.Heavy) && !y.InNoBuildEdgeArea(map) && !y.Roofed(map) && !y.Fogged(map)
                && !y.GetThingList(map).Any(t => t.def.category == ThingCategory.Building || t.def.category == ThingCategory.Item || t is Pawn));
            if (!CellFinder.TryFindRandomCellNear(officer.Position, map, 45, Clear, out IntVec3 center) && !CellFinder.TryFindRandomCellNear(map.Center, map, map.Size.x / 2, Clear, out center))
            {
                Check(false, "Found room for a warehouse");
                yield break;
            }
            CellRect outer = CellRect.CenteredOn(center, 4), inner = outer.ContractedBy(1);
            Dictionary<IntVec3, TerrainDef> ground = outer.Cells.ToDictionary(c => c, c => c.GetTerrain(map));
            List<Thing> built = new List<Thing>();
            Thing Put(ThingDef d, IntVec3 at, ThingDef stuff = null)
            {
                Thing t = GenSpawn.Spawn(ThingMaker.MakeThing(d, stuff), at, map, Rot4.North);
                if (d.CanHaveFaction) { t.SetFaction(Faction.OfPlayer); }
                built.Add(t);
                return t;
            }
            foreach (IntVec3 c in outer) { foreach (Thing p in c.GetThingList(map).Where(t => t.def.category == ThingCategory.Plant || t.def.category == ThingCategory.Filth).ToList()) { p.Destroy(); } map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete); }
            Building_ROCAPallet a = (Building_ROCAPallet)Put(ThingDef.Named("ROCA_Pallet_Medium"), center + new IntVec3(-2, 0, 0));
            Building_ROCAPallet b = (Building_ROCAPallet)Put(ThingDef.Named("ROCA_Pallet_Medium"), center + new IntVec3(2, 0, 0));

            Check(ROCAWarehouse.RoomOn(a, medium.size) == 1 && ROCAWarehouse.RoomOn(a, small.size) == 2 && ROCAWarehouse.RoomOn(a, tiny.size) == 4 && ROCAWarehouse.RoomOn(a, large.size) == 0, "A 2x2 pallet takes one 2x2 crate, two 1x2, four 1x1 and no 3x2");
            var open = Draw(3000f);
            Check(open.All(d => d.key == "Basic" && !ROCACrates.NeedsJack(d.crate)), "Pallets under the open sky are no store", Show(open));

            foreach (IntVec3 c in outer) { map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed); }
            Check(Mentions(a.GetInspectString(), "ROCA_Storage_Standard_Basic".Translate().Resolve()) && Mentions(a.GetInspectString(), "ROCA_Storage_Cond_Indoors".Translate().Resolve()), "A pallet in a shed: basic, and the next standard needs a room", a.GetInspectString().Replace("\n", " / "));
            Check(Is(Garrison(3000f), ROCAStorageStage.Trial, "Basic"), "Garrison: a shed alone still gets the trial");
            Completed(1);
            var regular = Garrison(300f);
            Check(Is(regular, ROCAStorageStage.Regular, "Standard") && regular.All(x => Labels(x.crate) == 0), "Garrison, 300 points, one order done, a shed: the standard of a warehouse, harmless cargo", ShowG(regular));
            Text("in a shed", 300f, ROCAStorageStage.Regular);
            Completed(0);
            var shed = Draw(3000f);
            Check(shed.All(d => d.key == "Standard"), "Pallets under a roof: one step above basic", Show(shed));
            Check(shed.All(d => d.crate != large) && shed.Any(d => d.crate.size == medium.size) && shed.All(d => d.crate.size != medium.size || d.count <= 2), "Only crates that fit, and no more than fit", Show(shed));

            foreach (IntVec3 c in outer.EdgeCells) { Put(ThingDefOf.Wall, c, ThingDefOf.Steel); }
            Room room = center.GetRoom(map);
            room.Temperature = 21f;
            Check(room.ProperRoom && !room.PsychologicallyOutdoors && room.Role.defName == "ROCA_Warehouse", "A room with pallets is a warehouse", room.Role.defName + " / " + room.GetRoomRoleLabel());
            float clean = room.GetStat(RoomStatDefOf.Cleanliness);
            var strict = Draw(3000f);
            Check(clean >= 0f && strict.All(d => d.key == "Strict"), "A clean warehouse gets the strict standard", clean.ToString("0.00") + ", " + Show(strict));
            Check(Mentions(a.GetInspectString(), "ROCA_Storage_Standard_Strict".Translate().Resolve()) && !Mentions(a.GetInspectString(), "ROCA_Pallet_NextStandard".Translate("").Resolve().Trim()), "A pallet in a clean warehouse: strict, nothing left to improve", a.GetInspectString().Replace("\n", " / "));
            Check(Draw(900f).All(d => d.key == "Standard") && Draw(300f).All(d => d.key == "Basic"), "Without completed orders the points cap the standard");
            var skipped = Garrison(3000f);
            Check(Is(skipped, ROCAStorageStage.Certification, "Strict") && skipped.All(x => Labels(x.crate) == 0) && Garrison(300f).All(x => x.terms.stage == ROCAStorageStage.Regular), "Garrison: with a warehouse there is no trial", ShowG(skipped));
            Completed(1);
            Check(Draw(300f).All(d => d.key == "Standard"), "One completed order raises the standard");
            Completed(2);
            Check(Draw(300f).All(d => d.key == "Strict"), "Two completed orders raise it again");
            var exam = Garrison(300f);
            Check(Is(exam, ROCAStorageStage.Certification, "Strict") && exam.All(x => Labels(x.crate) == 0), "Garrison, two orders done: strict, with an inspection, still harmless cargo", ShowG(exam));
            Text("certification", 300f, ROCAStorageStage.Certification);
            progress.certified = true;
            var danger = Garrison(300f);
            Check(Is(danger, ROCAStorageStage.Dangerous, "Strict") && danger.All(x => Labels(x.crate) == 1) && danger.Select(x => x.crate.GetCompProperties<CompProperties_ROCAStoredCargo>().cargoKind).Distinct().Count() == 2, "Garrison, certified: ammunition or instruments", ShowG(danger));
            Text("dangerous", 300f, ROCAStorageStage.Dangerous, "ROCA_Hazard_Note".Translate().Resolve());
            progress.keptDangerous = true;
            var all = Garrison(300f);
            Check(Is(all, ROCAStorageStage.Open, "Strict") && all.Any(x => Labels(x.crate) == 2) && all.Any(x => Labels(x.crate) == 0), "Garrison, onboarding over: every kind of cargo", ShowG(all));
            Text("open", 300f, ROCAStorageStage.Open);
            // The highest cooperation levels: dangerous cargo first, as long as there is room for it.
            foreach (string high in new[] { "ROCA_DMC_M7_LongStorage_T5", "ROCA_DMC_M7_LongStorage_T6" })
            {
                QuestNode_Root_ROCALongStorage highRoot = (QuestNode_Root_ROCALongStorage)DefDatabase<QuestScriptDef>.GetNamed(high).root;
                List<ROCAStorageOffer> d = Enumerable.Range(0, 60).Select(i => ROCAWarehouse.ChooseTerms(map, 3000f, highRoot)).ToList();
                Check(d.All(x => x.standard.key == "Strict" && Labels(x.crate) > 0 && x.count >= highRoot.terms.containerCount.min && x.count <= ROCAWarehouse.Capacity(map, x.crate, Std("Strict"))), high + ": dangerous cargo that fits, at the strict standard", ShowG(d));
            }
            // The low ones never ask for more than their standard, whatever the store can do.
            foreach ((string low, string key) in new[] { ("ROCA_DMC_M7_LongStorage_T1", "Basic"), ("ROCA_DMC_M7_LongStorage_T2", "Standard") })
            {
                List<ROCAStorageOffer> d = Enumerable.Range(0, 60).Select(i => ROCAWarehouse.ChooseTerms(map, 3000f, (QuestNode_Root_ROCALongStorage)DefDatabase<QuestScriptDef>.GetNamed(low).root)).ToList();
                Check(d.All(x => x.standard.key == key && Labels(x.crate) == 0), low + ": harmless cargo, no more than its standard", ShowG(d));
            }
            float Worth(string crate) => garrisonRoot.RewardValue(ThingDef.Named("ROCA_StorageCrate_" + crate), 2, 10f, Std("Strict"));
            Check(Mathf.Approximately(Worth("Ammo_Small"), Worth("Small") * 1.25f) && Mathf.Approximately(Worth("Fuel_Small"), Worth("Small") * 1.5f), "Each danger label pays a quarter more", Worth("Small") + " / " + Worth("Ammo_Small") + " / " + Worth("Fuel_Small"));
            progress.certified = progress.keptDangerous = false;
            Completed(0);

            // Orders the garrison sends by itself.
            int Due() => Field<int>(progress, "nextOrderTick");
            float DueDays() => (Due() - Find.TickManager.TicksGame) / (float)GenDate.TicksPerDay;
            Check(Due() < 0, "Nothing is scheduled yet", Due().ToString());
            progress.Notify_ContractCompleted();
            Check(DueDays() > 2.9f && DueDays() < 5.1f, "The first supply contract leads to an order in 3 to 5 days", DueDays().ToString("0.0"));
            Quest sent = progress.IssueOrder();
            Check(sent != null && Due() < 0 && Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().Any(l => l.quest == sent), "The order comes with a letter", sent?.name);
            Find.TickManager.DoSingleTick();
            Check(!garrisonDef.CanRun(3000f, map) && progress.IssueOrder() == null, "Only one garrison order at a time");
            sent?.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
            Find.TickManager.DoSingleTick();
            Check(garrisonDef.CanRun(3000f, map) && Due() < 0, "A declined order is not followed by another, but can come up again");
            progress.Notify_ContractCompleted();
            Check(Due() < 0, "Only the first supply contract does this");
            string ready = ROCAWarehouse.Report(map, medium, 2, Std("Strict"));
            Check(ready.Contains("ROCA_Storage_SurveyReady".Translate(2).Resolve()) && ready.Contains("ROCA_Storage_SurveyNoJack".Translate().Resolve()), "The report: ready, but no pallet jack", ready);

            foreach (IntVec3 c in inner.Cells.Where(c => c.GetFirstBuilding(map) == null)) { FilthMaker.TryMakeFilth(c, map, ThingDefOf.Filth_Dirt, 3); }
            string dirty = ROCAWarehouse.Report(map, small, 3, Std("Strict"));
            Check(room.GetStat(RoomStatDefOf.Cleanliness) < 0f && Mentions(dirty, "ROCA_Storage_SurveyShort".Translate(0, 3).Resolve()) && Mentions(dirty, "ROCA_Storage_Cond_Clean".Translate().Resolve()), "The report: a dirty store names the cleanliness", room.GetStat(RoomStatDefOf.Cleanliness).ToString("0.00") + ": " + dirty);

            // The report shows in the quest tab until the order is accepted.
            Slate slate = new Slate();
            slate.Set("points", 3000f);
            slate.Set("map", map);
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
            QuestPart_ROCALongStorage part = quest.PartsListForReading.OfType<QuestPart_ROCALongStorage>().First();
            QuestPart_ROCAStoreReport report = quest.PartsListForReading.OfType<QuestPart_ROCAStoreReport>().FirstOrDefault();
            Check(part.standard.key == "Strict" && part.containerCount <= ROCAWarehouse.Capacity(map, part.containerDef, Std("Standard")), "The generated order uses the terms", part.standard.key + ", " + part.containerCount + "x " + part.containerDef.defName);
            Check(report?.DescriptionPart == ROCAWarehouse.Report(map, part.containerDef, part.containerCount, part.standard), "The order tells how ready the store is", report?.DescriptionPart);
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 12f);
            Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Quests, playSound: false);
            (MainButtonDefOf.Quests.TabWindow as MainTabWindow_Quests)?.Select(quest);
            foreach (int w in Shot("17_Storage_Report")) { yield return w; }
            Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
            quest.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
            Check(report?.DescriptionPart == null, "The report is gone once the order is no longer on offer");

            Thing stored = Put(medium, a.OccupiedRect().Cells.First(x => GenAdj.OccupiedRect(x, Rot4.North, medium.size) == a.OccupiedRect()));
            stored.TryGetComp<CompROCAStoredCargo>().standard = Std("Standard").Copy();
            Check(stored.TryGetComp<CompROCAStoredCargo>().Violations().Count == 0, "A crate in the warehouse meets the standard", string.Join(", ", stored.TryGetComp<CompROCAStoredCargo>().Violations()));
            Check(ROCAWarehouse.RoomOn(a, tiny.size) == 0 && ROCAWarehouse.Capacity(map, medium, Std("Standard")) == 1, "A loaded pallet no longer counts");

            // Grace: too warm for the standard and for the cargo. The integrity waits, the corrosion does not.
            Thing instruments = Put(ThingDef.Named("ROCA_StorageCrate_Instrument_Tiny"), b.OccupiedRect().Min);
            CompROCAStoredCargo cargo = instruments.TryGetComp<CompROCAStoredCargo>();
            cargo.standard = Std("Strict").Copy();
            cargo.active = true;
            cargo.graceUntilTick = Find.TickManager.TicksGame + GenDate.TicksPerHour * 12;
            foreach (Thing dirt in outer.Cells.SelectMany(c => c.GetThingList(map)).Where(t => t.def.category == ThingCategory.Filth).ToList()) { dirt.Destroy(); }
            // A crate blocks its cells, so the room is a new one since it came.
            void Warm(float to) => a.GetRoom().Temperature = to;
            Alert spoiling = new Alert_ROCACargoSpoiling(), dangerous = new Alert_ROCADangerousCargo();
            void Hours(int n)
            {
                for (int i = 0; i < n * GenDate.TicksPerHour; i++)
                {
                    if (i % 60 == 0) { Warm(38f); }
                    Find.TickManager.DoSingleTick();
                    if (i % GenDate.TicksPerHour == 0) { cargo.HourlyCheck(0.01f); }
                }
                Warm(38f);
            }
            Hours(4);
            Check(cargo.integrity == 1f && instruments.HitPoints < instruments.MaxHitPoints, "Grace: the integrity is kept, corrosion goes on", cargo.integrity.ToStringPercent() + ", " + instruments.HitPoints + "/" + instruments.MaxHitPoints);
            Check(!spoiling.GetReport().active && dangerous.GetReport().active, "Grace: no alert for the cargo, one for the corroding crate", dangerous.GetExplanation().RawText.Replace("\n", " / "));
            Info("Crate in grace: " + instruments.GetInspectString().Replace("\n", " / "));
            cargo.graceUntilTick = Find.TickManager.TicksGame;
            Hours(2);
            Check(cargo.integrity < 1f && spoiling.GetReport().active && spoiling.GetExplanation().RawText.Contains(cargo.integrity.ToStringPercent()), "After the grace: the integrity drops, and an alert says so", cargo.integrity.ToStringPercent() + ": " + spoiling.GetExplanation().RawText.Replace("\n", " / "));
            Info("Crate after the grace: " + instruments.GetInspectString().Replace("\n", " / "));
            Find.CameraDriver.SetRootPosAndSize(center.ToVector3Shifted(), 9f);
            Select(instruments);
            foreach (int w in Shot("17b_Storage_Alerts")) { yield return w; }
            Warm(15f);
            Check(!spoiling.GetReport().active && !dangerous.GetReport().active, "Cooled down: both alerts are gone", instruments.GetInspectString().Replace("\n", " / "));
            instruments.Destroy();
            Thing drum = Put(ThingDef.Named("ROCA_StorageCrate_Chemical_Tiny"), b.OccupiedRect().Min);
            drum.HitPoints -= 5;
            Check(dangerous.GetReport().active && dangerous.GetExplanation().RawText.Contains("ROCA_Hazard_Leaking".Translate().RawText), "A leaking crate raises the alert", dangerous.GetExplanation().RawText.Replace("\n", " / "));
            drum.HitPoints = drum.MaxHitPoints;
            Check(!dangerous.GetReport().active, "Repaired, it no longer does");
            drum.Destroy();
            Select(b);
            foreach (int w in Shot("17c_Storage_Pallet")) { yield return w; }

            // Roof first, or it would fall in when the walls go.
            foreach (IntVec3 c in outer) { map.roofGrid.SetRoof(c, null); }
            foreach (Thing t in built.Where(t => !t.Destroyed)) { t.Destroy(); }
            foreach (IntVec3 c in outer) { foreach (Thing f in c.GetThingList(map).Where(t => t.def.category == ThingCategory.Filth).ToList()) { f.Destroy(); } map.terrainGrid.SetTerrain(c, ground[c]); }
        }

        /// <summary>One long-term storage order per cooperation level: which one is in the draw, its terms, text and rewards.</summary>
        private static void StorageLevelsSection(Map map)
        {
            Section("Long-term storage by cooperation level");
            WorldComponent_DMC dmc = WorldComponent_DMC.Get;
            WorldComponent_DMCMissions missions = WorldComponent_DMCMissions.Get;
            ROCA_CooperationLevelDef oldLevel = dmc.level;
            bool IsStorage(QuestScriptDef d) => d.root is QuestNode_Root_ROCALongStorage;
            List<QuestScriptDef> Pool() => Traverse.Create(typeof(WorldComponent_DMCMissions)).Method("Eligible", new[] { typeof(WorldComponent_DMC), typeof(Map) }, new object[] { dmc, map }).GetValue<IEnumerable<QuestScriptDef>>().ToList();
            float Weight(QuestScriptDef d) => Traverse.Create(typeof(WorldComponent_DMCMissions)).Method("Weight", new[] { typeof(QuestScriptDef), typeof(WorldComponent_DMC) }, new object[] { d, dmc }).GetValue<float>();
            QuestScriptDef lower = null;
            try
            {
                foreach (ROCA_CooperationLevelDef level in ROCA_CooperationLevelDef.Ordered)
                {
                    dmc.level = level;
                    List<QuestScriptDef> pool = Pool(), storage = pool.Where(IsStorage).ToList();
                    Check(storage.Count == 1 && storage[0].GetModExtension<DefModExtension_DMCMission>().tier == level.level, "Level " + level.level + ": exactly its own storage order is in the draw",
                        string.Join(", ", storage.Select(d => d.defName)) + ", " + (storage.Sum(Weight) / pool.Sum(Weight)).ToStringPercent() + " of " + pool.Count + " missions");
                    if (storage.Count != 1) { continue; }
                    QuestScriptDef def = storage[0];
                    QuestNode_Root_ROCALongStorage root = (QuestNode_Root_ROCALongStorage)def.root;
                    DefModExtension_DMCMission ext = def.GetModExtension<DefModExtension_DMCMission>();
                    if (level.level == 3) { Check(def.defName == "ROCA_DMC_M7_LongStorage", "Level 3 keeps the order older saves know"); }
                    if (lower != null)
                    {
                        ROCAStorageOrderTerms was = ((QuestNode_Root_ROCALongStorage)lower.root).terms;
                        DefModExtension_DMCMission extWas = lower.GetModExtension<DefModExtension_DMCMission>();
                        Check(root.terms.containerCount.max >= was.containerCount.max && root.terms.storageDays.max > was.storageDays.max && root.terms.raidCount.max >= was.raidCount.max && root.terms.inspectionChance >= was.inspectionChance
                            && ext.frontReward > extWas.frontReward && ext.meritReward > extWas.meritReward && ext.frontPenaltyOnFail >= extWas.frontPenaltyOnFail, "Level " + level.level + ": harder and better paid than the one below");
                    }
                    lower = def;
                    Check(root.standards.Count == 3 && root.lifterDef != null && root.inspectorKind != null && root.deliveryDays == 3f && root.containerDefs.Count == root.containerDefs.Distinct().Count(), def.defName + ": takes over what all of them share", root.containerDefs.Count + " crates");
                    Quest q = Traverse.Create(missions).Method("Issue", new[] { typeof(QuestScriptDef), typeof(Map), typeof(bool), typeof(float) }, new object[] { def, map, false, -1f }).GetValue<Quest>();
                    string text = q.description.RawText;
                    QuestPart_ROCALongStorage p = q.PartsListForReading.OfType<QuestPart_ROCALongStorage>().Single();
                    float days = p.storageTicks / (float)GenDate.TicksPerDay;
                    Check(!text.Contains("[") && !text.Contains("->") && !text.Contains("orderReason") && !text.Contains("ROCA_") && !text.Contains("\n\n\n") && !q.name.Contains("["), def.defName + ": reads well", WorldComponent_DMCMissions.MissionLabel(def) + " // " + q.name + " // " + text.Replace("\n", " / "));
                    Check(p.containerCount >= root.terms.containerCount.min && p.containerCount <= root.terms.containerCount.max && days >= root.terms.storageDays.min - 0.01f && days <= root.terms.storageDays.max + 0.01f
                        && p.graceTicks == Mathf.RoundToInt(root.terms.graceHours * GenDate.TicksPerHour) && p.raids >= root.terms.raidCount.min && p.raids <= root.terms.raidCount.max
                        && (root.terms.inspectionChance != 1f || p.inspection) && (root.terms.inspectionChance != 0f || !p.inspection), def.defName + ": the order follows its terms", p.containerCount + "x " + p.containerDef.defName + ", " + days.ToString("0") + " days, " + p.raids + " raids, inspection " + p.inspection);
                    Reward_ROCADMC std = q.PartsListForReading.OfType<QuestPart_Choice>().Single().choices[0].rewards.OfType<Reward_ROCADMC>().Single();
                    Check(std.merit > 0 && std.front > 0f, def.defName + ": pays front and merit", "front " + std.front + ", merit " + std.merit);
                    q.End(QuestEndOutcome.InvalidPreAcceptance, sendLetter: false, playSound: false);
                }
            }
            finally
            {
                dmc.level = oldLevel;
            }
        }

        // ---------------------------------------------------------------- long-term storage (M7) end to end

        /// <summary>
        /// Accept → crates drop as buildings, on a free pallet first → integrity drops while not to standard → inspection and raid →
        /// crates are moved with the pallet jack, only onto pallets → skip the storage period → lifter lands → auto-load orders
        /// the crates up to it → it takes them aboard → hand over → success.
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
            slate.Set("points", 900f); // no store yet, so the basic standard: roofed, on a pallet
            slate.Set("map", map);
            QuestNode_Root_ROCALongStorage root = (QuestNode_Root_ROCALongStorage)def.root;
            List<ThingDef> allCrates = root.containerDefs;
            root.containerDefs = new List<ThingDef> { ThingDef.Named("ROCA_StorageCrate_Missile_Medium") }; // needs the jack
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
            root.containerDefs = allCrates;
            QuestPart_ROCALongStorage part = quest.PartsListForReading.OfType<QuestPart_ROCALongStorage>().FirstOrDefault();
            Check(part != null, "The storage quest has its quest part");
            if (part == null)
            {
                yield break;
            }
            Check(!quest.description.RawText.Contains("ROCA_") && quest.description.RawText.Length > 200, "The storage order describes its conditions", part.containerDef?.defName + " x" + part.containerCount);
            part.containerCount = 3; // one lands on the pallet, the others on the ground
            Check(Mentions(quest.description.RawText, "ROCA_Storage_HandlingJack".Translate().RawText), "The order says that a pallet jack is needed", quest.description.RawText.Replace("\n", " / "));
            ChooseReward(quest, 0);
            bool PalletRoom(IntVec3 x, IntVec2 size) => GenAdj.OccupiedRect(x, Rot4.North, size).ExpandedBy(1).Cells.All(y => y.InBounds(map) && y.Standable(map) && y.SupportsStructureType(map, TerrainAffordanceDefOf.Light) && !y.InNoBuildEdgeArea(map) && !y.Roofed(map) && !y.Fogged(map)
                && !y.GetThingList(map).Any(t => t.def.category == ThingCategory.Building || t.def.category == ThingCategory.Item || t is Pawn)) && officer.CanReach(x, PathEndMode.Touch, Danger.Deadly);
            Building_ROCAPallet MakePallet(string size, float away)
            {
                ThingDef d = ThingDef.Named("ROCA_Pallet_" + size);
                if (!CellFinder.TryFindRandomCellNear(officer.Position, map, 30, x => PalletRoom(x, d.size) && x.DistanceTo(officer.Position) > away, out IntVec3 at)) { return null; }
                Thing p = GenSpawn.Spawn(ThingMaker.MakeThing(d, d.MadeFromStuff ? GenStuff.DefaultStuffFor(d) : null), at, map, Rot4.North);
                p.SetFaction(Faction.OfPlayer);
                return (Building_ROCAPallet)p;
            }
            Building_ROCAPallet ready = MakePallet("Medium", 4f);
            Check(ready != null && !ready.Occupied, "A pallet stands ready in the open");
            quest.Accept(null);
            TickFor(60);
            Thing falling = map.listerThings.ThingsOfDef(ROCA_StorageDefOf.ROCA_StorageCrateIncoming).FirstOrDefault();
            Check(falling != null, "The crates come down as themselves");
            if (falling != null)
            {
                while (falling.Spawned && ((Skyfaller)falling).ticksToImpact > 12) { Find.TickManager.DoSingleTick(); }
                Find.CameraDriver.SetRootPosAndSize(falling.Position.ToVector3Shifted(), 9f);
                foreach (int w in Shot("17_Storage_Arrival", 0.5)) { yield return w; }
            }
            TickFor(600);

            List<Thing> containers = Field<List<Thing>>(part, "containers");
            Check(containers != null && containers.Count == part.containerCount, "The containers were dropped", (containers?.Count ?? 0) + " / " + part.containerCount);
            if (containers == null || containers.Count == 0)
            {
                yield break;
            }
            Check(containers.All(c => c.Spawned && c is Building && !c.def.Minifiable) && map.listerThings.ThingsOfDef(ROCA_StorageDefOf.ROCA_StorageCrateIncoming).Count == 0,
                "The crates arrive as buildings", string.Join("; ", containers.Select(c => c.Position + (c.Spawned ? "" : " in " + c.ParentHolder?.GetType().Name))));
            Check(containers.Count(c => ROCACrates.PalletUnder(c.OccupiedRect(), map) == ready) == 1, "One crate lands on the free pallet");

            CompROCAStoredCargo first = containers[0].TryGetComp<CompROCAStoredCargo>();
            TickFor(GenDate.TicksPerHour * 2);
            Check(first != null && first.integrity == 1f && part.graceTicks == GenDate.TicksPerHour * 12, "There are 12 hours to put the crates away", first?.integrity.ToStringPercent() + ", " + containers[0].GetInspectString().Replace("\n", " / "));
            foreach (Thing c in containers) { c.TryGetComp<CompROCAStoredCargo>().graceUntilTick = Find.TickManager.TicksGame; }
            TickFor(GenDate.TicksPerHour * 2);
            Check(first != null && first.integrity < 1f, "Integrity drops while a container is not stored to standard", first?.integrity.ToStringPercent());
            Thing onGround = containers.FirstOrDefault(c => ROCACrates.PalletUnder(c.OccupiedRect(), map) == null);
            Check(onGround != null && onGround.TryGetComp<CompROCAStoredCargo>().Violations().Contains("ROCA_Storage_Cond_Pallet".Translate().RawText)
                && !containers.First(c => c != onGround && ROCACrates.PalletUnder(c.OccupiedRect(), map) != null).TryGetComp<CompROCAStoredCargo>().Violations().Contains("ROCA_Storage_Cond_Pallet".Translate().RawText),
                "A crate on the ground lacks a pallet, one on a pallet does not", onGround == null ? "all on pallets" : string.Join(", ", onGround.TryGetComp<CompROCAStoredCargo>().Violations()));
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
                Check(quest.State == QuestState.Ongoing && !part.InspectionPassed, "Variant A: the order goes on after the inspector leaves", quest.State.ToString());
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

            // Moving a crate: only onto a pallet, and a large one only with the pallet jack.
            int loadedTicks = 0;
            WorkGiver_Relocate giver = DefDatabase<WorkGiverDef>.GetNamedSilentFail("FFF_Relocate")?.Worker as WorkGiver_Relocate;
            MapComponent_RelocationTransit transit = map.GetComponent<MapComponent_RelocationTransit>();
            Check(giver != null && transit != null, "Move: FFF's relocation is available");
            Thing crate = onGround ?? containers[0];
            CompROCAStoredCargo crateComp = crate.TryGetComp<CompROCAStoredCargo>();
            CompRelocatable move = crate.TryGetComp<CompRelocatable>();
            Building_ROCAPallet goal = MakePallet("Large", 6f), goal2 = MakePallet("Medium", 14f);
            if (giver == null || transit == null || goal == null || goal2 == null || !CellFinder.TryFindRandomCellNear(officer.Position, map, 20, x => PalletRoom(x, crate.def.size), out IntVec3 bare))
            {
                Check(false, "Move: found room for two pallets and a bare spot");
                yield break;
            }
            AcceptanceReport onBare = move.CanPlaceAt(bare, Rot4.North, map);
            IntVec3 On(Building_ROCAPallet p) => p.OccupiedRect().Cells.First(x => ROCACrates.PalletUnder(GenAdj.OccupiedRect(x, Rot4.North, crate.def.size), map) == p);
            IntVec3 half = goal.OccupiedRect().Cells.First(x => !ROCAContains(goal.OccupiedRect(), GenAdj.OccupiedRect(x, Rot4.North, crate.def.size)));
            AcceptanceReport onGoal = move.CanPlaceAt(On(goal), Rot4.North, map);
            Check(!onBare.Accepted && onBare.Reason == "ROCA_Pallet_MustBeOn".Translate().RawText, "Move: bare ground is refused", onBare.Reason);
            Check(!move.CanPlaceAt(half, Rot4.North, map).Accepted, "Move: half on a pallet is refused");
            Check(onGoal.Accepted, "Move: a pallet is accepted", onGoal.Reason);
            ThingDef palletDef = ThingDef.Named("ROCA_Pallet_Medium");
            Check(!GenConstruct.CanPlaceBlueprintAt_NewTemp(palletDef, crate.Position, Rot4.North, map).Accepted, "Move: no pallet can be built under a standing crate");

            move.SetOrder(On(goal), Rot4.North);
            Check(TowCartFinder.Decide(officer, move, out _) == TowCartDecision.NoCart && !giver.HasJobOnThing(officer, crate), "Move: without a pallet jack nobody can move a large crate");
            CellFinder.TryFindRandomCellNear(officer.Position, map, 15, x => PalletRoom(x, new IntVec2(1, 2)), out IntVec3 jackAt);
            Thing jack = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDef.Named("ROCA_PalletJack")), jackAt, map, Rot4.East);
            jack.SetFaction(Faction.OfPlayer);
            Check(giver.HasJobOnThing(officer, crate), "Move: with a pallet jack a hauler takes the order");
            officer.jobs.TryTakeOrderedJob(giver.JobOnThing(officer, crate), JobTag.Misc);
            int start = Find.TickManager.TicksGame;
            bool shot = false, heldOnMap = true;
            while (Find.TickManager.TicksGame - start < 15000 && !(crate.Spawned && crate.Position == On(goal)))
            {
                Find.TickManager.DoSingleTick();
                if (!shot && transit.IsCarrying(crate) && transit.EntryFor(crate).carrier != null && ++loadedTicks > 90)
                {
                    shot = true;
                    heldOnMap = crate.MapHeld == map;
                    Check(crateComp.Violations().Count == 1 && crateComp.Violations()[0] == "ROCA_Storage_Viol_Moving".Translate().RawText, "Move: a crate on the jack counts as being moved", string.Join(", ", crateComp.Violations()));
                    // Drawn positions only follow while frames are shown: catch up, then walk a few cells on screen.
                    Pawn puller = transit.EntryFor(crate).carrier;
                    puller.Drawer.tweener.ResetTweenedPosToRoot();
                    for (int i = 0; i < 150 && !crate.Spawned; i++)
                    {
                        Find.CameraDriver.SetRootPosAndSize(puller.Position.ToVector3Shifted(), 7f);
                        Find.TickManager.DoSingleTick();
                        puller.Drawer.tweener.ResetTweenedPosToRoot();
                        yield return 1;
                    }
                    Select(transit.EntryFor(crate).carrier);
                    foreach (int w in Shot("23_Storage_PalletJack")) { yield return w; }
                    for (int i = 0; i < 150 && !crate.Spawned; i++) { Find.TickManager.DoSingleTick(); puller.Drawer.tweener.ResetTweenedPosToRoot(); Find.CameraDriver.SetRootPosAndSize(puller.Position.ToVector3Shifted(), 7f); yield return 1; }
                    foreach (int w in Shot("23b_Storage_PalletJack_Moving", 0.5)) { yield return w; }
                }
            }
            Check(shot && heldOnMap, "Move: the crate rides on the jack and still counts as on the map");
            Check(crate.Spawned && crate.Position == On(goal) && !move.HasOrder, "Move: the crate is set down whole on the pallet", crate.Position + " / " + On(goal) + ", " + (Find.TickManager.TicksGame - start) + " ticks");
            Check(!crateComp.Violations().Contains("ROCA_Storage_Cond_Pallet".Translate().RawText), "Move: the pallet condition is now met");
            start = Find.TickManager.TicksGame;
            while (Find.TickManager.TicksGame - start < 6000 && !jack.Spawned) { Find.TickManager.DoSingleTick(); }
            Check(jack.Spawned && !ROCACrates.PalletsOn(map).Any(p => p.OccupiedRect().Overlaps(jack.OccupiedRect())), "Move: the jack is put away, not on a pallet", jack.Spawned ? jack.Position.ToString() : "still in use");

            // An interrupted move keeps the crate where it is, still under the quest's watch, and is taken up again.
            move.SetOrder(On(goal2), Rot4.North);
            officer.jobs.TryTakeOrderedJob(giver.JobOnThing(officer, crate), JobTag.Misc);
            start = Find.TickManager.TicksGame;
            while (Find.TickManager.TicksGame - start < 9000 && !transit.IsCarrying(crate)) { Find.TickManager.DoSingleTick(); }
            bool wasMoving = transit.IsCarrying(crate);
            TickFor(60);
            transit.EntryFor(crate)?.carrier?.jobs.EndCurrentJob(JobCondition.InterruptForced);
            Check(wasMoving && transit.IsCarrying(crate) && !crate.Destroyed && quest.State == QuestState.Ongoing, "Move: an interrupted move does not lose the crate");
            start = Find.TickManager.TicksGame;
            while (Find.TickManager.TicksGame - start < 15000 && !crate.Spawned)
            {
                if (Find.TickManager.TicksGame % 250 == 0 && giver.NonScanJob(officer) is Job resume) { officer.jobs.TryTakeOrderedJob(resume, JobTag.Misc); }
                Find.TickManager.DoSingleTick();
            }
            Check(crate.Spawned && ROCACrates.PalletUnder(crate.OccupiedRect(), map) == goal2, "Move: the interrupted move is finished on the pallet", crate.Spawned ? crate.Position.ToString() : "not spawned");
            start = Find.TickManager.TicksGame;
            while (Find.TickManager.TicksGame - start < 6000 && !jack.Spawned) { Find.TickManager.DoSingleTick(); }

            // Skip the storage period.
            Traverse.Create(part).Field("storeStartTick").SetValue(Find.TickManager.TicksGame - part.storageTicks - 1);
            TickFor(1200);
            Thing lifter = Field<Thing>(part, "lifter");
            CompROCASupplyRequest pod = lifter?.TryGetComp<CompROCASupplyRequest>();
            Check(pod != null && lifter.Spawned, "The cargo lifter lands when storage ends");
            Check(containers.All(c => c.TryGetComp<CompROCAStoredCargo>().awaitingPickup && !c.TryGetComp<CompROCAStoredCargo>().Spoiling), "Waiting for the lifter, the crates no longer spoil");
            if (pod == null)
            {
                yield break;
            }
            Check(pod.requestedThings != null && pod.requestedThings.Count == containers.Count, "The lifter asks for exactly the stored containers");

            Command_Action auto = FindCommand<Command_Action>(lifter, "ROCA_SupplyPod_AutoDesignate");
            auto?.action();
            bool Ordered(Thing c) => c.TryGetComp<CompRelocatable>() is CompRelocatable m && m.HasOrder && pod.TakesCrateAt(c, GenAdj.OccupiedRect(m.TargetCell, m.TargetRot, c.def.size));
            Check(containers.All(c => Ordered(c) || c.ParentHolder is CompROCASupplyRequest || pod.TakesCrateAt(c, c.OccupiedRect())), "Auto-load orders the crates up to the lifter", string.Join("; ", containers.Select(c => c.Position + (Ordered(c) ? " ordered" : " not ordered"))));
            Find.CameraDriver.SetRootPosAndSize(lifter.DrawPos, 12f);
            Select(lifter);
            foreach (int w in Shot("19_Storage_Lifter")) { yield return w; }

            // The officer moves the crates up to the lifter, which takes them aboard by itself.
            start = Find.TickManager.TicksGame;
            shot = false;
            while (Find.TickManager.TicksGame - start < 60000 && !pod.Satisfied)
            {
                if (Find.TickManager.TicksGame % 250 == 0 && transit.EntryCarriedBy(officer) == null)
                {
                    Job job = giver.NonScanJob(officer) ?? containers.Where(c => c.Spawned && giver.HasJobOnThing(officer, c)).Select(c => giver.JobOnThing(officer, c)).FirstOrDefault();
                    if (job != null) { officer.jobs.TryTakeOrderedJob(job, JobTag.Misc); }
                }
                Find.TickManager.DoSingleTick();
                if (!shot && containers.Any(c => c.Spawned && pod.TakesCrateAt(c, c.OccupiedRect())))
                {
                    shot = true;
                    Find.CameraDriver.SetRootPosAndSize(lifter.DrawPos, 9f);
                    foreach (int w in Shot("20_Storage_LoadingArea")) { yield return w; }
                }
            }
            Check(pod.Satisfied, "The lifter takes aboard the crates set down next to it", pod.MatchingCount + " / " + pod.requestedCount + " in " + (Find.TickManager.TicksGame - start) + " ticks; " + string.Join("; ", containers.Select(c =>
                c.Position + (c.Spawned ? " spawned" : " in " + c.ParentHolder?.GetType().Name) + (Ordered(c) ? " ordered" : ""))));
            pod.Deliver();
            Check(quest.State == QuestState.EndedSuccess, "Handing over the containers completes the order", quest.State.ToString());
            Check(WorldComponent_ROCAStorage.Get.keptDangerous && !WorldComponent_ROCAStorage.Get.certified && Field<int>(WorldComponent_ROCAStorage.Get, "nextOrderTick") < 0, "The DMC's order counts as dangerous cargo, but the garrison certifies its own");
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
            string padBlocked = null, landing = null;
            string Hurt() => string.Join(", ", standIn.health.hediffSet.hediffs.OfType<Hediff_Injury>().Select(h => h.def.defName + " " + h.ageTicks));
            // Wounds from the raids earlier in this test do not count.
            List<Hediff> woundsBefore = standIn.health.hediffSet.hediffs.Where(h => h is Hediff_Injury).ToList();
            string hurtBefore = Hurt();
            for (int t = 0; t < 1200; t++)
            {
                if (Field<Thing>(part, "lifter") == null) { padBlocked = dock?.PadBlockedReason(); }
                else if (dock != null && Field<Thing>(part, "lifter") is Thing coming && coming.ParentHolder is Skyfaller sky)
                {
                    IntVec3 pc = dock.PadCenter;
                    landing = "skyfaller " + sky.GetType().Name + " at " + sky.Position + ", can spawn " + GenSpawn.CanSpawnAt(coming.def, pc, map, Rot4.North, canWipeEdifices: false)
                        + ", def " + coming.def.CanSpawnAt(pc, Rot4.North, map) + ", interaction " + GenConstruct.NotBlockingAnyInteractionCells(coming.def, pc, Rot4.North, map).Accepted
                        + ", terrain " + GenConstruct.CanBuildOnTerrain(coming.def, pc, map, Rot4.North) + ", things " + string.Join("/", dock.PadRect.Cells.SelectMany(x => x.GetThingList(map)).Distinct().Select(x => x.def.defName));
                }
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
                // The transport cannot be walked through: whoever stood there is moved aside.
                Check(onDock && standIn.Spawned && !standIn.Downed && standIn.health.hediffSet.hediffs.All(h => !(h is Hediff_Injury) || woundsBefore.Contains(h)) && !lifter.OccupiedRect().Contains(standIn.Position) && standIn.CanReach(dock.parent, PathEndMode.Touch, Danger.Deadly),
                    "Dock: a pawn on the pad is not hurt or trapped by the landing", standIn.Position + ", before: " + hurtBefore + " / after: " + Hurt() + ", downed " + standIn.Downed + ", spawned " + standIn.Spawned);
                Check(onDock, "Dock: the lifter lands on the dock pad", lifter.Position + " / pad " + dock.PadCenter + ", just before: " + (padBlocked ?? "clear") + "; " + landing);
            }
            if (onDock)
            {
                // Set the crates down in the loading area, which is the apron of the dock.
                CellRect area = pod.LoadingArea;
                Check(area.Cells.All(dock.ApronRect.Contains), "Dock: the lifter's loading area lies on the apron");
                int placed = 0;
                foreach (Thing c in containers)
                {
                    CompRelocatable m = c.TryGetComp<CompRelocatable>();
                    foreach (IntVec3 x in area.Cells)
                    {
                        if (c.Spawned && !pod.TakesCrateAt(c, c.OccupiedRect()) && pod.TakesCrateAt(c, GenAdj.OccupiedRect(x, Rot4.North, c.def.size)) && m.CanPlaceAt(x, Rot4.North, map).Accepted)
                        {
                            c.DeSpawn();
                            GenSpawn.Spawn(c, x, map, Rot4.North);
                            placed++;
                        }
                    }
                }
                Check(placed == containers.Count, "Dock: the crates fit around the lifter", placed + " / " + containers.Count);
                Find.CameraDriver.SetRootPosAndSize(lifter.DrawPos, 14f);
                Select(dock.parent);
                foreach (int w in Shot("24_Storage_LoadingDock")) { yield return w; }
                int start = Find.TickManager.TicksGame;
                while (!pod.Satisfied && Find.TickManager.TicksGame - start < 250 * (containers.Count + 2)) { Find.TickManager.DoSingleTick(); }
                Check(pod.Satisfied, "Dock: the lifter takes aboard the crates on the apron", pod.MatchingCount + " / " + pod.requestedCount + " in " + (Find.TickManager.TicksGame - start) + " ticks");
            }
            if (!pod.Satisfied)
            {
                foreach (Thing c in containers.Where(c => c.Spawned))
                {
                    c.DeSpawn();
                    pod.GetDirectlyHeldThings().TryAdd(c);
                }
            }
            int podsBefore = map.listerThings.ThingsOfDef(ThingDefOf.DropPodIncoming).Count;
            int goodwillBefore = garrison.PlayerGoodwill;
            // As if this had been a strict order that passed its inspection.
            part.standard.key = ROCAStorageStandard.Strict;
            Traverse.Create(part).Field("inspectionPassed").SetValue(true);
            WorldComponent_ROCAStorage progress = WorldComponent_ROCAStorage.Get;
            progress.certified = progress.keptDangerous = false;
            pod.Deliver();
            float dueDays = (Field<int>(progress, "nextOrderTick") - Find.TickManager.TicksGame) / (float)GenDate.TicksPerDay;
            Check(progress.certified && Find.LetterStack.LettersListForReading.Any(l => l.Label.RawText == "ROCA_Storage_CertifiedLabel".Translate().RawText), "Garrison: a passed inspection and a handover certify the store");
            Check(dueDays > 3.9f && dueDays < 8.1f, "Garrison: the next order follows in 4 to 8 days", dueDays.ToString("0.0"));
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
                Check(dock.PadBlockedReason() == null,
                    "Dock: the pad is clear again", dock.PadBlockedReason());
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
            failContainers[0].Destroy();
            TickFor(500);
            Check(failQuest.State == QuestState.EndedFailed && garrison.PlayerGoodwill < before, "Garrison: a lost container fails the order and costs goodwill",
                failQuest.State + ", goodwill " + before + " -> " + garrison.PlayerGoodwill);
            foreach (Thing t in failContainers.Skip(1))
            {
                if (!t.Destroyed)
                {
                    t.Destroy();
                }
            }
        }

        private static bool ROCAContains(CellRect outer, CellRect inner) => outer.Contains(inner.Min) && outer.Contains(inner.Max);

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
                CellRect apron = GenAdj.OccupiedRect(x, Rot4.North, def.size);
                return apron.Cells.All(y => y.InBounds(map) && y.Standable(map) && y.SupportsStructureType(map, TerrainAffordanceDefOf.Light) && !y.InNoBuildEdgeArea(map) && !y.Roofed(map) && !y.Fogged(map) && y.GetFirstBuilding(map) == null && y.GetFirstPawn(map) == null
                    && !y.GetThingList(map).Any(t => t.def.category == ThingCategory.Item));
            }
            if (!CellFinder.TryFindRandomCellNear(near, map, 40, Fits, out IntVec3 cell))
            {
                // Rough maps have no open 9x9 near the colony: level some ground without buildings, items or people on it.
                bool Level(IntVec3 x) => GenAdj.OccupiedRect(x, Rot4.North, def.size).Cells.All(y => y.InBounds(map) && !y.InNoBuildEdgeArea(map) && !y.Fogged(map) && !y.Roofed(map)
                    && y.GetThingList(map).All(t => t.def.category == ThingCategory.Plant || t.def.category == ThingCategory.Filth || t.def.thingCategories?.Contains(ThingCategoryDefOf.StoneChunks) == true));
                if (!CellFinder.TryFindRandomCellNear(near, map, 60, Level, out cell))
                {
                    Check(false, "Dock: found room for a loading dock");
                    yield break;
                }
                foreach (IntVec3 y in GenAdj.OccupiedRect(cell, Rot4.North, def.size))
                {
                    foreach (Thing t in y.GetThingList(map).ToList()) { t.Destroy(); }
                    map.terrainGrid.SetTerrain(y, TerrainDefOf.Concrete);
                }
            }
            Thing mast = GenSpawn.Spawn(ThingMaker.MakeThing(def), cell, map, Rot4.North);
            mast.SetFaction(Faction.OfPlayer);
            CompROCALoadingDock dock = mast.TryGetComp<CompROCALoadingDock>();
            Check(dock.PadBlockedReason() == null && CompROCALoadingDock.TryFindLandingCell(map, out IntVec3 landing, out Rot4 facing) && landing == dock.PadCenter && facing == dock.PadFacing,
                "Dock: a clear pad is offered as the landing spot", dock.PadBlockedReason());
            IntVec3 corner = dock.PadRect.Cells.First();
            map.roofGrid.SetRoof(corner, RoofDefOf.RoofConstructed);
            Check(dock.PadBlockedReason() != null, "Dock: a roofed pad is not used", dock.PadBlockedReason());
            map.roofGrid.SetRoof(corner, null);
            TerrainDef ground = corner.GetTerrain(map);
            map.terrainGrid.SetTerrain(corner, DefDatabase<TerrainDef>.GetNamed("Marsh"));
            Check(dock.PadBlockedReason() != null && !GenConstruct.CanPlaceBlueprintAt_NewTemp(def, cell, Rot4.North, map, thingToIgnore: mast).Accepted, "Dock: a pad on marsh is not used, and cannot be marked out", dock.PadBlockedReason());
            map.terrainGrid.SetTerrain(corner, ground);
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
            Find.WindowStack.TryRemove(typeof(LudeonTK.EditWindow_Log), false);   // opens by itself when any mod logs an error, and covers the picture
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
                    // Reaching the age limit during the course: the result is awaited.
                    long age = trainee.ageTracker.AgeBiologicalTicks;
                    int serving = ROCARankUtil.ColonySoldierCount();
                    trainee.ageTracker.AgeBiologicalTicks = 59L * GenDate.TicksPerYear;
                    ROCA_DMCSettingsDef.Settings.serviceLimits = true;
                    DMCServiceAge.Check();
                    Check(ROCARankUtil.IsSoldier(trainee), run + "a trainee past the age limit is not discharged during the course");
                    Check(ROCARankUtil.ColonySoldierCount() == serving, run + "nor is anyone else in the squad", ROCARankUtil.ColonySoldierCount() + "/" + serving);
                    ROCA_DMCSettingsDef.Settings.serviceLimits = false;
                    trainee.ageTracker.AgeBiologicalTicks = age;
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
                    // Watched tick by tick: the transport takes off 60 ticks after letting the trainee out.
                    bool Home() => quest.State != QuestState.Ongoing && trainee.Spawned;
                    List<Thing> Ships() => map.listerThings.ThingsOfDef(ROCATransports.Def.shipThing);
                    bool flownBack = false;
                    for (int i = 0; i < 40 && !Home(); i++)
                    {
                        for (int k = 0; k < 100 && !Home(); k++)
                        {
                            TickFor(1);
                            flownBack |= Ships().Any(t => t.TryGetComp<CompTransporter>().innerContainer.Contains(trainee));
                        }
                        yield return 1;
                    }
                    Check(flownBack && Ships().Count == 1, run + "a transport brings the trainee back", "aboard " + flownBack + ", " + Ships().Count + " on the map");
                    TickFor(130);
                    Check(Ships().Count == 0, run + "and leaves again", Ships().Count + " on the map");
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
