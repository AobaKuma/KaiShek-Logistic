using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorldAnimationStudio;
using ROCA_AutoTest;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Verse;
using Verse.AI;
using Keyframe = RimWorldAnimationStudio.Keyframe;

namespace ROCA_Stage
{
    /// <summary>Acts only when the game is started with -rocastage: run_stage.ps1 does that, with an isolated save-data folder.</summary>
    public class StageMod : Mod
    {
        public StageMod(ModContentPack content) : base(content)
        {
            if (GenCommandLine.CommandLineArgPassed("rocastage"))
            {
                Harmony harmony = new Harmony("AOBA.ROCA.Armory.Stage");
                harmony.Patch(AccessTools.Method(typeof(Root_Play), nameof(Root_Play.SetupForQuickTestPlay)), prefix: new HarmonyMethod(typeof(Stage), nameof(Stage.SetupPrefix)));
                harmony.Patch(AccessTools.PropertyGetter(typeof(Pawn_DrawTracker), nameof(Pawn_DrawTracker.DrawPos)), postfix: new HarmonyMethod(typeof(Stage), nameof(Stage.DrawPosPostfix)));
                // No names over the pawns.
                harmony.Patch(AccessTools.Method(typeof(PawnUIOverlay), nameof(PawnUIOverlay.DrawPawnGUIOverlay)), prefix: new HarmonyMethod(typeof(Stage), nameof(Stage.Nothing)));
                foreach (Type type in typeof(Thing).AllSubclasses().Append(typeof(Thing)))
                {
                    if (!type.ContainsGenericParameters && AccessTools.DeclaredMethod(type, nameof(Thing.DrawGUIOverlay)) is MethodInfo overlay && !overlay.IsAbstract) { harmony.Patch(overlay, prefix: new HarmonyMethod(typeof(Stage), nameof(Stage.Nothing))); }
                }
            }
        }
    }

    public class StageGameComponent : GameComponent
    {
        public StageGameComponent(Game game) { }

        public override void GameComponentUpdate()
        {
            if (GenCommandLine.CommandLineArgPassed("rocastage")) { Stage.Update(); }
        }
    }

    /// <summary>
    /// Waits for scene files (&lt;save data&gt;/Stage/in/*.txt, one command a line, see README.md), sets each one up on a cleared
    /// part of the map with RimWorld Animation Studio, and writes Stage/out/&lt;name&gt;.png and .log. The file "quit" ends the game.
    /// </summary>
    public static class Stage
    {
        private const int Width = 60, Height = 40;
        private static readonly string Folder = Path.Combine(GenFilePaths.SaveDataFolderPath, "Stage");
        private static readonly List<Thing> spawned = new List<Thing>();
        private static readonly Dictionary<string, Thing> things = new Dictionary<string, Thing>();
        private static IEnumerator<int> job;
        private static int wait;
        private static string jobName;
        private static List<string> log = new List<string>();
        private static volatile string captured;

        private static Map Map => Find.CurrentMap;
        private static IntVec3 Origin => new IntVec3(Map.Size.x / 2 - Width / 2, 0, Map.Size.z / 2 - Height / 2);
        private static CellRect Area => new CellRect(Origin.x, Origin.z, Width, Height);

        public static bool Nothing() => false;

        /// <summary>Where the pawns stand that the Studio does not draw.</summary>
        private static readonly Dictionary<Pawn, Vector2> standing = new Dictionary<Pawn, Vector2>();

        public static void DrawPosPostfix(Pawn ___pawn, ref Vector3 __result)
        {
            if (standing.Count > 0 && standing.TryGetValue(___pawn, out Vector2 at)) { __result = new Vector3(at.x, __result.y, at.y); }
        }

        public static bool SetupPrefix()
        {
            Current.ProgramState = ProgramState.Entry;
            Game.ClearCaches();
            Current.Game = new Game();
            Current.Game.InitData = new GameInitData();
            Current.Game.Scenario = DefDatabase<ScenarioDef>.GetNamed("ROCA_Scenario").scenario.CopyForEditing();
            Find.Scenario.PreConfigure();
            Current.Game.storyteller = new Storyteller(StorytellerDefOf.Cassandra, DifficultyDefOf.Rough);
            Current.Game.World = WorldGenerator.GenerateWorld(0.3f, "rocastage", OverallRainfall.Normal, OverallTemperature.Normal, OverallPopulation.Normal, LandmarkDensity.Normal);
            Rand.PushState(3);          // the same place every time: the light of an hour depends on it
            Find.GameInitData.ChooseRandomStartingTile();
            Rand.PopState();
            Find.GameInitData.mapSize = 150;
            Find.Scenario.PostIdeoChosen();
            return false;
        }

        public static void Update()
        {
            if (Current.ProgramState != ProgramState.Playing || Map == null || LongEventHandler.AnyEventNowOrWaiting) { return; }
            Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
            if (wait > 0) { wait--; return; }
            try
            {
                if (job == null)
                {
                    wait = 10;
                    string input = Path.Combine(Folder, "in");
                    Directory.CreateDirectory(input);
                    Directory.CreateDirectory(Path.Combine(Folder, "out"));
                    File.WriteAllText(Path.Combine(Folder, "ready"), "");
                    if (File.Exists(Path.Combine(input, "quit"))) { Environment.Exit(0); }
                    string next = Directory.GetFiles(input, "*.txt").OrderBy(f => f).FirstOrDefault();
                    if (next == null) { return; }
                    jobName = Path.GetFileNameWithoutExtension(next);
                    string[] lines = File.ReadAllLines(next);
                    File.Delete(next);
                    log = new List<string>();
                    job = Run(lines);
                }
                if (job.MoveNext()) { wait = job.Current; }
                else { End(null); }
            }
            catch (Exception ex) { End(ex); }
        }

        private static void End(Exception ex)
        {
            job = null;
            if (ex != null) { log.Add("ERROR " + ex); }
            File.WriteAllLines(Path.Combine(Folder, "out", jobName + ".log"), log);
        }

        // ---------------------------------------------------------------- one scene

        /// <summary>key=value words of a line; the others, in order, are the plain words.</summary>
        private sealed class Line
        {
            public readonly List<string> Words = new List<string>();
            public readonly Dictionary<string, string> Keys = new Dictionary<string, string>();

            public Line(string text)
            {
                foreach (string word in text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int i = word.IndexOf('=');
                    if (i > 0) { Keys[word.Substring(0, i)] = word.Substring(i + 1); }
                    else { Words.Add(word); }
                }
            }

            public string this[int i] => Words[i];
            public float F(int i) => Number(Words[i]);
            public int I(int i) => (int)Number(Words[i]);
            public string S(string key, string otherwise = null) => Keys.TryGetValue(key, out string v) ? v : otherwise;
            public float F(string key, float otherwise) => Keys.TryGetValue(key, out string v) ? Number(v) : otherwise;
            private static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);
        }

        private static IEnumerator<int> Run(string[] text)
        {
            AnimationManager studio = AnimationManager.Current;
            Strike(studio);
            List<Line> lines = text.Where(t => t.Trim().Length > 0 && !t.TrimStart().StartsWith("#")).Select(t => new Line(t)).ToList();
            foreach (Line l in lines) { Guard(l, () => Set(l)); }
            // The stage has no power grid and no fuel: everything in it simply runs.
            foreach (Building b in Area.Cells.SelectMany(c => c.GetThingList(Map)).OfType<Building>().Distinct().ToList())
            {
                if (b.TryGetComp<CompRefuelable>() is CompRefuelable fuel) { fuel.Refuel(fuel.Props.fuelCapacity); }
                if (b.TryGetComp<CompPowerTrader>() is CompPowerTrader power && !power.PowerOn) { power.PowerOn = true; }
            }
            MapMeshes();
            yield return 5;

            studio.CreateScene();
            studio.Scene.Duration = 20;
            studio.Scene.ControlCamera = true;
            studio.Scene.InfiniteAmmo = true;
            foreach (Line l in lines) { Guard(l, () => Direct(studio, l)); }
            studio.Scene.Validate();
            studio.Player.Rebuild();
            Traverse.Create(Find.UIRoot.screenshotMode).Field("active").SetValue(true);
            foreach (Line shot in lines.Where(l => l[0] == "shot"))
            {
                double time = shot.F(1);
                studio.Player.Seek(0);
                for (int i = 0; i < 600 && studio.Player.Combat.Pending; i++) { yield return 1; }
                if (time > 0)
                {
                    studio.Player.Play();
                    for (int i = 0; i < 4000 && studio.Player.Time < time; i++) { yield return 1; }
                    studio.Player.Pause();
                }
                foreach (Line l in lines.Where(l => l[0] == "pawn")) { Guard(l, () => { Paint(l); Turrets(l); }); }
                log.Add("windows " + string.Join(",", Find.WindowStack.Windows.Select(w => w.GetType().Name)));
                log.Add("time " + studio.Player.Time.ToString("0.00"));
                string path = Path.Combine(Folder, "out", jobName + (shot.Words.Count > 2 ? "_" + shot[2] : "") + ".png");
                // PrintWindow hands back the window's previous picture: the first call only primes it.
                for (int pass = 0; pass < 2; pass++)
                {
                    Stopwatch settle = Stopwatch.StartNew();
                    for (int i = 0; i < 20 || settle.Elapsed.TotalSeconds < 1.2; i++) { yield return 1; }
                    captured = null;
                    System.Threading.Tasks.Task.Run(() =>
                    {
                        try { captured = WindowCapture.CaptureToPng(path); }
                        catch (Exception ex) { captured = ex.ToString(); }
                    });
                    for (int i = 0; i < 600 && captured == null; i++) { yield return 1; }
                }
                log.Add("shot " + Path.GetFileName(path) + " " + (captured ?? "timed out"));
            }
        }

        private static void Guard(Line l, Action action)
        {
            try { action(); }
            catch (Exception ex) { log.Add("ERROR in \"" + string.Join(" ", l.Words) + "\": " + ex); }
        }

        /// <summary>Takes the last scene down and leaves an empty, unroofed stage.</summary>
        private static void Strike(AnimationManager studio)
        {
            studio.Player.Stop();
            // The last scene's error report would cover this one too.
            foreach (Window w in Find.WindowStack.Windows.Where(w => w.GetType().Name == "StudioLogErrorWindow").ToList()) { Find.WindowStack.TryRemove(w, false); }
            foreach (Pawn p in Map.mapPawns.AllPawnsSpawned.Where(p => !spawned.Contains(p)).ToList())
            {
                // The scenario's own colonists and wild animals: out of the picture.
                p.jobs?.StopAll();
                p.Position = new IntVec3(3, 0, 3);
                p.Notify_Teleported();
            }
            foreach (Thing t in spawned.Where(t => !t.Destroyed)) { t.Destroy(); }
            spawned.Clear();
            things.Clear();
            standing.Clear();
            foreach (IntVec3 c in Area)
            {
                foreach (Thing t in c.GetThingList(Map).Where(t => t.def.destroyable && !(t is Pawn)).ToList()) { t.Destroy(); }
                Map.roofGrid.SetRoof(c, null);
                Map.snowGrid.SetDepth(c, 0f);
                Map.fogGrid.Unfog(c);
                Map.gasGrid.SetDirect(c, 0, 0, 0, 0);
            }
        }

        private static void MapMeshes()
        {
            foreach (IntVec3 c in Area.Where(c => c.x % 17 == 0 && c.z % 17 == 0 || c == Area.Max || c == Area.Min)) { Map.mapDrawer.MapMeshDirty(c, ulong.MaxValue); }
        }

        private static IntVec3 Cell(float x, float z) => Origin + new IntVec3(Mathf.FloorToInt(x), 0, Mathf.FloorToInt(z));

        private static Faction FactionOf(string name) => name == "player" ? Faction.OfPlayer : name == "none" ? null : Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed(name));

        private static Rot4 Facing(string s) => new Rot4("NESW".IndexOf(s, StringComparison.Ordinal));

        private static Color Rgb(string s)
        {
            float[] v = s.Split(',').Select(n => float.Parse(n, CultureInfo.InvariantCulture) / 255f).ToArray();
            return new Color(v[0], v[1], v[2]);
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        /// <summary>Turrets turn by ticking, and the stage is paused: point them along the hull, or at turret= degrees.</summary>
        private static void Turrets(Line l)
        {
            Pawn p = (Pawn)things[l[1]];
            float hull = Facing(l[6]).AsAngle, main = l.F("turret", hull), second = l.F("turret2", hull);
            foreach (ThingComp c in p.AllComps)
            {
                Traverse comp = Traverse.Create(c);
                if (c.GetType().Name == "CompVehicleWeapon") { comp.Field("_currentAngle").SetValue(main); comp.Field("_turretFollowingAngle").SetValue(main); }
                if (c.GetType().Name == "CompMultipleTurretGun")
                {
                    foreach (object turret in (System.Collections.IEnumerable)comp.Field("turrets").GetValue())
                    {
                        Traverse gun = Traverse.Create(turret), prop = gun.Property("TurretProp");
                        gun.Field("curRotation").SetValue(prop.Field("angleOffset").GetValue<float>() + prop.Field("IdleAngleOffset").GetValue<float>() + second);
                    }
                }
            }
        }

        /// <summary>A folded turret exists only as the packed building: made on its own it is empty and cannot be drawn.</summary>
        private static Thing Make(ThingDef def, ThingDef stuff = null)
        {
            if (!typeof(MinifiedThing).IsAssignableFrom(def.thingClass)) { return ThingMaker.MakeThing(def, stuff ?? GenStuff.DefaultStuffFor(def)); }
            ThingDef turret = DefDatabase<ThingDef>.AllDefs.First(d => d.minifiedDef == def);
            return ThingMaker.MakeThing(turret, GenStuff.DefaultStuffFor(turret)).MakeMinified();
        }

        private static void Keep(string id, Thing t)
        {
            spawned.Add(t);
            things[id] = t;
        }

        /// <summary>What stands on the map.</summary>
        private static void Set(Line l)
        {
            Rand.PushState(l.Words[0] == "pawn" || l.Words[0] == "scatter" ? (int)l.F("seed", 7) + 0 : 1);
            try
            {
                switch (l[0])
                {
                    case "ground":      // ground <terrain> [x z w h]
                        CellRect rect = l.Words.Count > 2 ? new CellRect(Origin.x + l.I(2), Origin.z + l.I(3), l.I(4), l.I(5)) : Area;
                        foreach (IntVec3 c in rect.ClipInsideMap(Map)) { Map.terrainGrid.SetTerrain(c, DefDatabase<TerrainDef>.GetNamed(l[1])); }
                        break;
                    case "pawn":        // pawn <id> <kind> <faction> <x> <z> <N|E|S|W> [weapon= wear=a,b off=a,b bare=1 seed= gender= drafted=0 bed= berth=]
                        Pawn p = MakePawn(l);
                        GenSpawn.Spawn(p, Cell(l.F(4), l.F(5)), Map, Facing(l[6]), WipeMode.Vanish);
                        p.jobs?.StopAll();
                        if (p.drafter != null) { p.drafter.Drafted = l.F("drafted", 1) > 0; }
                        Keep(l[1], p);
                        break;
                    case "roof":        // roof <x> <z> <w> <h> [def]
                        foreach (IntVec3 c in new CellRect(Origin.x + l.I(1), Origin.z + l.I(2), l.I(3), l.I(4)).ClipInsideMap(Map)) { Map.roofGrid.SetRoof(c, DefDatabase<RoofDef>.GetNamed(l.Words.Count > 5 ? l[5] : "RoofConstructed")); }
                        break;
                    case "fog":         // fog <x> <z> <w> <h>: the black inside of a mountain
                        Map.fogGrid.Refog(new CellRect(Origin.x + l.I(1), Origin.z + l.I(2), l.I(3), l.I(4)).ClipInsideMap(Map));
                        break;
                    case "structure":   // structure <def> <x> <z> [faction=ROCA_PLAN]: one of the mod's own outposts, <x> <z> its middle
                        Fortified.Structures.FFF_StructureUtility.Generate(DefDatabase<Fortified.Structures.FFF_StructureDef>.GetNamed(l[1]), Cell(l.F(2), l.F(3)), Map, FactionOf(l.S("faction", "ROCA_PLAN")), Rot4.North, reconnectPower: false);
                        foreach (IntVec3 c in Area) { Map.fogGrid.Unfog(c); }
                        break;
                    case "put":         // like thing, but <x> <z> is the lower left of the cells it covers
                    case "thing":       // thing <id> <def> <x> <z> [rot=N stuff= stack= growth= faction= fire= color=r,g,b glow=r,g,b]
                        ThingDef def = Def(l[2]);
                        Thing t = Make(def, l.S("stuff") is string stuff ? Def(stuff) : null);
                        t.stackCount = (int)l.F("stack", 1);
                        if (t is Plant plant) { plant.Growth = l.F("growth", 1f); }
                        if (def.CanHaveFaction) { t.SetFactionDirect(FactionOf(l.S("faction", "player"))); }
                        if (t is Fire fire) { fire.fireSize = l.F("fire", 1f); }
                        if (l.S("color") is string colour) { t.SetColor(Rgb(colour), false); }
                        IntVec3 at = Cell(l.F(3), l.F(4));
                        Rot4 rot = Facing(l.S("rot", "N"));
                        if (l[0] == "put") { at += at - GenAdj.OccupiedRect(at, rot, def.size).Min; }
                        GenSpawn.Spawn(t, at, Map, rot, WipeMode.Vanish);
                        if (l.S("glow") is string glow && t.TryGetComp<CompGlower>() is CompGlower lamp) { lamp.GlowColor = new ColorInt(Rgb(glow)); }
                        // Weapons lie on the ground at a random angle; here the scene says which. (The game divides by this, so not zero.)
                        if (t.Graphic is Graphic_RandomRotated lying) { AccessTools.Field(typeof(Graphic_RandomRotated), "maxAngle").SetValue(lying, .001f); }
                        Keep(l[1], t);
                        break;
                    case "scatter":     // scatter <def> <x> <z> <w> <h> <count> [seed= growth=]
                        ThingDef wild = Def(l[1]);
                        for (int i = 0; i < l.I(6); i++)
                        {
                            IntVec3 c = Cell(l.F(2) + Rand.Value * l.F(4), l.F(3) + Rand.Value * l.F(5));
                            if (!c.InBounds(Map) || c.GetThingList(Map).Count > 0) { continue; }
                            Thing w = ThingMaker.MakeThing(wild);
                            if (w is Plant g) { g.Growth = l.F("growth", .8f) * Rand.Range(.75f, 1f); }
                            spawned.Add(GenSpawn.Spawn(w, c, Map));
                        }
                        break;
                    case "gas":         // gas <x> <z> <amount> [type=BlindSmoke]
                        GasUtility.AddGas(Cell(l.F(1), l.F(2)), Map, (GasType)Enum.Parse(typeof(GasType), l.S("type", "BlindSmoke")), l.I(3));
                        break;
                }
            }
            finally { Rand.PopState(); }
        }

        private static Pawn MakePawn(Line l)
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed(l[2]);
            PawnGenerationRequest request = new PawnGenerationRequest(kind, FactionOf(l[3]), PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true, mustBeCapableOfViolence: kind.RaceProps.Humanlike);
            if (l.S("gender") is string g) { request.FixedGender = (Gender)Enum.Parse(typeof(Gender), g); }
            if (kind.RaceProps.Humanlike) { request.FixedBiologicalAge = l.F("age", 24f); request.FixedChronologicalAge = l.F("age", 24f); request.ForcedXenotype = XenotypeDefOf.Baseliner; }
            Pawn p = PawnGenerator.GeneratePawn(request);
            p.health.RemoveAllHediffs();
            if (p.apparel != null)
            {
                string[] off = l.S("off", "").Split(',');
                foreach (Apparel a in p.apparel.WornApparel.Where(a => l.F("bare", 0) > 0 || off.Contains(a.def.defName)).ToList()) { p.apparel.Remove(a); }
                foreach (string name in l.S("wear", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) { p.apparel.Wear((Apparel)ThingMaker.MakeThing(Def(name), GenStuff.DefaultStuffFor(Def(name))), false); }
            }
            if (l.S("weapon") is string weapon && p.equipment != null)
            {
                p.equipment.DestroyAllEquipment();
                if (weapon != "none") { p.equipment.AddEquipment((ThingWithComps)Make(Def(weapon))); }
            }
            log.Add(l[1] + ": " + string.Join(",", p.apparel?.WornApparel.Select(a => a.def.defName) ?? new string[0]) + " | " + p.equipment?.Primary?.def.defName);
            return p;
        }

        /// <summary>Colours of the clothes. The Studio dresses its actors in copies that lose Fortified's paint, so this runs before every picture.</summary>
        private static void Paint(Line l)
        {
            Pawn p = (Pawn)things[l[1]];
            Fortified.FFF_FactionPaintDef look = l.S("paint") is string paint ? DefDatabase<Fortified.FFF_FactionPaintDef>.GetNamed(paint) : null;
            foreach (Apparel a in p.apparel?.WornApparel ?? new List<Apparel>())
            {
                // Colours that the game picks at random are fixed here: the walker in army green, the rest as tint=r,g,b says.
                if (a.def.defName.Contains("Avenger")) { a.SetColor(new ColorInt(106, 120, 104).ToColor, false); }
                else if (look != null && a.GetComp<Fortified.CompPaintable>() is Fortified.CompPaintable c)
                {
                    c.color1 = look.color1.ToColor;
                    c.color2 = look.color2.ToColor;
                    c.color3 = look.color3.ToColor;
                    c.camoDef = look.camoDef;
                    c.Notify_ColorChanged();
                }
                else if (l.S("tint") is string tint) { a.SetColor(Rgb(tint), false); }
            }
            p.Drawer.renderer.SetAllGraphicsDirty();
        }

        // ---------------------------------------------------------------- what the Studio does with it

        private static readonly Dictionary<string, AnimationActor> actors = new Dictionary<string, AnimationActor>();

        private static AnimationActor Actor(AnimationManager studio, string id)
        {
            AnimationActor a = studio.Scene.Actors.Find(x => x.ThingId == things[id].ThingID) ?? studio.AddActor(things[id], history: false, rebuild: false);
            actors[id] = a;
            return a;
        }

        private static void Pose(AnimationManager studio, string id, Line l, float? x, float? z)
        {
            AnimationActor a = Actor(studio, id);
            a.IdleAnimation = false;
            a.Hidden = l.F("ghost", 0f) > 0;
            KeyValue v = a.Initial;
            if (x != null) { v.X = Origin.x + x.Value; }
            if (z != null) { v.Z = Origin.z + z.Value; }
            v.Scale = l.F("scale", 1f);
            v.WeaponScale = l.F("gunscale", 1f);
            v.Angle = l.F("angle", v.Angle);
            v.RenderLayer = (int)l.F("layer", 0f);
            AnimationTrack track = studio.Scene.Tracks.First(t => t.ActorId == a.Id && t.Kind == TrackKind.Transform);
            track.Keys.Clear();
            track.Put(0, v);
        }

        private static void Cue(AnimationManager studio, string id, double time, AnimationAction action)
        {
            AnimationActor a = id == null ? null : Actor(studio, id);
            AnimationTrack track = studio.Scene.Tracks.FirstOrDefault(t => t.Kind == TrackKind.Event && t.ActorId == (a?.Id ?? "")) ?? studio.AddTrack(a?.Id ?? "", TrackKind.Event, history: false);
            action.MapId = Map.uniqueID;
            track.Keys.Add(new Keyframe { TrackId = track.Id, Time = time, Action = action });
            track.Sort();
        }

        private static void Direct(AnimationManager studio, Line l)
        {
            switch (l[0])
            {
                case "pawn" when things[l[1]] is Pawn sleeper && l.S("bed") is string id:       // bed=<id> berth=<n>: asleep in it
                    Building_Bed bed = (Building_Bed)things[id];
                    sleeper.Position = bed.GetSleepingSlotPos((int)l.F("berth", 0f));
                    sleeper.Notify_Teleported();
                    Job sleep = JobMaker.MakeJob(JobDefOf.LayDown, bed);
                    sleep.forceSleep = true;
                    sleeper.jobs.StartJob(sleep, JobCondition.InterruptForced);
                    log.Add(l[1] + " in bed: " + (sleeper.CurrentBed() == bed));
                    break;
                case "pawn" when things[l[1]] is Pawn own && l.Keys.ContainsKey("paint"):
                    // The Studio draws its actors itself, and then clothes with Fortified's paint come out below the skin: the game draws these.
                    standing[own] = new Vector2(Origin.x + l.F(4), Origin.z + l.F(5));
                    own.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture), JobCondition.InterruptForced);       // without a job no weapon is drawn
                    own.Rotation = Facing(l[6]);
                    break;
                case "pawn":
                    Pose(studio, l[1], l, l.F(4), l.F(5));
                    break;
                case "thing":
                case "put":
                    if (l.Keys.ContainsKey("scale") || l.Keys.ContainsKey("angle") || l.Keys.ContainsKey("layer")) { Pose(studio, l[1], l, l.F(3), l.F(4)); }
                    break;
                case "aim" when things[l[1]] is Pawn soldier && standing.ContainsKey(soldier):
                    soldier.stances.SetStance(new Stance_Warmup(6000, Cell(l.F(2), l.F(3)), soldier.equipment.PrimaryEq.PrimaryVerb));
                    break;
                case "aim":             // aim <id> <x> <z> [from=0]
                case "shoot":           // shoot <id> <x> <z> [from=1 burst=0]
                    Cue(studio, l[1], l.F("from", l[0] == "aim" ? 0f : 1f), new AnimationAction
                    {
                        Name = l[0].ToUpperInvariant(), TargetMode = TargetMode.Position, X = Origin.x + l.F(2), Z = Origin.z + l.F(3), Duration = l.F("for", 15f), BurstShots = (int)l.F("burst", 0f), FaceTarget = l.F("face", 1f) > 0,
                    });
                    break;
                case "explosion":       // explosion <x> <z> <radius> <time> [damage=Bomb]
                    Cue(studio, null, l.F(4), new AnimationAction { Name = "EXPLOSION", DefName = l.S("damage", "Bomb"), TargetMode = TargetMode.Position, X = Origin.x + l.F(1), Z = Origin.z + l.F(2), Radius = l.F(3), Amount = 1f });
                    break;
                case "camera":          // camera <x> <z> <half height in cells>
                    studio.AddTrack("", TrackKind.Camera, history: false).Put(0, new KeyValue { X = Origin.x + l.F(1), Z = Origin.z + l.F(2), Size = l.F(3), CameraMapId = Map.uniqueID });
                    break;
                case "hour":            // hour <0-24>
                    studio.AddTrack("", TrackKind.TimeOfDay, history: false).Put(0, new KeyValue { Number = l.F(1) });
                    break;
                case "weather":         // weather <def>
                    studio.AddTrack("", TrackKind.Weather, history: false).Put(0, new KeyValue { Text = l[1], Number = 0f });
                    break;
            }
        }
    }
}
