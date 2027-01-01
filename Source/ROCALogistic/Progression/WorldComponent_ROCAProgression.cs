using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Keeps which boss groups have been beaten, and brings saves made with an older research tree up to date
    /// (DESIGN_ProgressionFlow.md §7.4), once per save.
    /// A project counts as finished while its progress is at least its cost, so raising a cost would undo finished
    /// research, and items moved to new projects would be lost.
    /// </summary>
    public class WorldComponent_ROCAProgression : WorldComponent
    {
        public const int CurrentVersion = 4;

        /// <summary>Start of the package id. Also covers "aoba.roca.armory", the id up to 2027-01-02, which older saves still list.</summary>
        private const string PackageId = "aoba.roca";

        /// <summary>A project of the first tree: what it cost, and what now covers the items it unlocked.</summary>
        private static readonly (string project, float oldCost, string[] nowAlso)[] FirstTree =
        {
            ("ROCA_Research_A", 250f, new[] { "ROCA_FieldComms", "ROCA_SquadSupport" }),
            ("ROCA_Research_B", 500f, new[] { "ROCA_NewRifle", "ROCA_FieldAirDefense", "ROCA_WalkerFrame" }),
            ("ROCA_Research_C", 500f, new[] { "ROCA_HeavySupport", "ROCA_AntiArmorOps", "ROCA_PrecisionGuided", "ROCA_WalkerArmament" }),
            ("ROCA_BDU", 100f, new string[0]),
            ("ROCA_VestGear", 300f, new string[0]),
            ("ROCA_VestGearAdv", 300f, new string[0]),
        };

        /// <summary>With Combat Extended these weapons used to need vanilla research only.</summary>
        private static readonly (string project, string[] nowAlso)[] FirstTreeCE =
        {
            ("BlowbackOperation", new[] { "ROCA_Research_A" }),
            ("PrecisionRifling", new[] { "ROCA_Research_A", "ROCA_Research_B", "ROCA_NewRifle" }),
        };

        private static readonly AccessTools.FieldRef<ResearchManager, Dictionary<ResearchProjectDef, float>> Progress =
            AccessTools.FieldRefAccess<ResearchManager, Dictionary<ResearchProjectDef, float>>("progress");

        /// <summary>Version of the research tree and of the carrier's weapons this save was last brought up to. 0 = made before this component existed.</summary>
        private int version;

        private List<BossgroupDef> beaten = new List<BossgroupDef>();

        /// <summary>How often a group was called after its intelligence had been analyzed; its waves climb with this.</summary>
        private Dictionary<BossgroupDef, int> repeatCalls = new Dictionary<BossgroupDef, int>();

        public WorldComponent_ROCAProgression(World world) : base(world)
        {
        }

        public static WorldComponent_ROCAProgression Get => Find.World?.GetComponent<WorldComponent_ROCAProgression>();

        public bool Beaten(BossgroupDef def) => beaten.Contains(def);

        public int RepeatCalls(BossgroupDef def) => repeatCalls.TryGetValue(def, 0);

        public void Notify_BossgroupCalled(BossgroupDef def)
        {
            if (ROCABossgroups.Repeating(def))
            {
                repeatCalls[def] = RepeatCalls(def) + 1;
            }
        }

        /// <summary>Pays out the first victory. Returns the line for the letter, or null when there is nothing to pay.</summary>
        public string Notify_BossgroupDefeated(BossgroupDef def, Map map)
        {
            if (beaten.Contains(def))
            {
                return null;
            }
            beaten.Add(def);
            DefModExtension_ROCABossgroup ext = ROCABossgroups.Ext(def);
            WorldComponent_DMC dmc = WorldComponent_DMC.Get;
            if (dmc == null || !dmc.Active || !ROCARankUtil.AllSoldiers().Any())
            {
                return null;
            }
            string reason = "ROCA_Boss_LogReason".Translate(def.boss.kindDef.label);
            dmc.AddFront(ext.frontReward, reason);
            dmc.AddMerit(ext.meritReward, reason);
            string text = "ROCA_Boss_DefeatedReward".Translate(ROCA_DMCSettingsDef.FrontDegree(ext.frontReward), ext.meritReward);
            List<Pawn> credited = ROCATimeInRank.Give(ROCARankUtil.SoldiersOn(map), ext.creditDays, reason, message: false);
            if (credited.Count > 0)
            {
                text += "\n" + "ROCA_Credit_Message".Translate(reason, credited.Select(p => p.LabelShort).ToCommaList(true), ext.creditDays.ToString("0.#"));
            }
            return text;
        }

        public override void FinalizeInit(bool fromLoad)
        {
            base.FinalizeInit(fromLoad);
            int from = version;
            version = CurrentVersion;
            // A save that never had this mod has nothing to bring over.
            if (fromLoad && from < CurrentVersion && ScribeMetaHeaderUtility.loadedModIdsList?.Any(id => id.ToLowerInvariant().StartsWith(PackageId)) == true)
            {
                LongEventHandler.ExecuteWhenFinished(() =>
                {
                    if (from < 1)
                    {
                        MigrateFirstTree(ModsConfig.IsActive("CETeam.CombatExtended"));
                    }
                    if (from < 2)
                    {
                        MigrateIntelligence();
                    }
                    GiveMissingMechAbilities();
                });
            }
        }

        /// <summary>
        /// Before version 3 the machine gun carrier had no loitering munitions, before version 4 the armored walker no smoke grenades. A pawn
        /// only gets the abilities of its kind when it is generated, so mechs already in the save are given theirs here, loaded like a new one.
        /// </summary>
        public static void GiveMissingMechAbilities()
        {
            PawnKindDef[] kinds = { DefDatabase<PawnKindDef>.GetNamed("ROCA_Mech_MGCarrier"), DefDatabase<PawnKindDef>.GetNamed("ROCA_Mech_ArmouredWalker") };
            foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_Alive.Where(p => kinds.Contains(p.kindDef) && p.abilities != null).ToList())
            {
                foreach (AbilityDef def in pawn.kindDef.abilities.Where(a => pawn.abilities.GetAbility(a) == null))
                {
                    pawn.abilities.GainAbility(def);
                }
            }
        }

        /// <summary>
        /// Before the boss groups existed (version 2) research and cooperation had no such lock: whoever is past one keeps what lies behind it.
        /// Runs after <see cref="MigrateFirstTree"/>, which settles which projects count as finished.
        /// </summary>
        public static void MigrateIntelligence()
        {
            int level = WorldComponent_DMC.Get?.level?.level ?? 0;
            bool second = DefDatabase<ResearchProjectDef>.GetNamed("ROCA_Research_C").IsFinished || level >= 5;
            bool first = second || DefDatabase<ResearchProjectDef>.GetNamed("ROCA_Research_B").IsFinished || level >= 3;
            foreach ((int stage, bool past) in new[] { (1, first), (2, second) })
            {
                BossgroupDef group = ROCABossgroups.OfStage(stage);
                if (past && group != null && !ROCABossgroups.Analyzed(group))
                {
                    ROCABossgroups.MarkAnalyzed(group.rewardDef);
                    Verse.Log.Message("[ROCA] Older save past stage " + stage + ": " + group.rewardDef.defName + " counts as analyzed.");
                }
            }
        }

        public static void MigrateFirstTree(bool combatExtended)
        {
            HashSet<ResearchProjectDef> done = new HashSet<ResearchProjectDef>();
            void Add(string defName)
            {
                // Silent: the walker projects only exist with Exosuit Framework.
                if (DefDatabase<ResearchProjectDef>.GetNamedSilentFail(defName) is ResearchProjectDef p)
                {
                    done.Add(p);
                }
            }

            foreach ((string project, float oldCost, string[] nowAlso) in FirstTree)
            {
                if (DefDatabase<ResearchProjectDef>.GetNamedSilentFail(project) is ResearchProjectDef p && p.ProgressReal >= oldCost)
                {
                    Add(project);
                    nowAlso.Do(Add);
                }
            }
            if (combatExtended)
            {
                foreach ((string project, string[] nowAlso) in FirstTreeCE)
                {
                    if (DefDatabase<ResearchProjectDef>.GetNamedSilentFail(project)?.IsFinished == true)
                    {
                        nowAlso.Do(Add);
                    }
                }
            }
            done.RemoveWhere(p => p.IsFinished);
            if (done.Count == 0)
            {
                return;
            }
            // Not FinishProject: that would also finish every prerequisite, such as fabrication.
            foreach (ResearchProjectDef p in done)
            {
                Progress(Find.ResearchManager)[p] = p.Cost;
            }
            ResearchProjectDef current = Find.ResearchManager.GetProject();
            if (current != null && done.Contains(current))
            {
                Find.ResearchManager.StopProject(current);
            }
            Verse.Log.Message("[ROCA] Research from an older version carried over: " + done.Select(p => p.defName).ToCommaList());
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref version, "rocaProgressionVersion");
            Scribe_Collections.Look(ref beaten, "rocaBeatenBossgroups", LookMode.Def);
            Scribe_Collections.Look(ref repeatCalls, "rocaRepeatBossgroupCalls", LookMode.Def, LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                beaten ??= new List<BossgroupDef>();
                beaten.RemoveAll(d => d == null);
                repeatCalls ??= new Dictionary<BossgroupDef, int>();
            }
        }
    }
}
