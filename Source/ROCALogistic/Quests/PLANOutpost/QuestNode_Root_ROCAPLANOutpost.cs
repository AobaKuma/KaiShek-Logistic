using System.Collections.Generic;
using System.Linq;
using Fortified;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.AI.Group;
using Verse.Grammar;

namespace ROCALogistic
{
    /// <summary>
    /// One PLAN installation the outpost quest can roll: its site part, weight, points floor, letter keys,
    /// and what clearing it is worth to the Defense Mobilization Command.
    /// Adapted from DMS's DMS_InstallationOption.
    /// </summary>
    public class ROCAOutpostOption
    {
        public SitePartDef sitePartDef;
        public float weight = 1f;

        /// <summary>Not rolled below this many raid points, so the larger installations wait for the mid game.</summary>
        public float minPoints = 0f;

        /// <summary>Value of the grammar constant "installation"; defaults to the site part's defName.</summary>
        [NoTranslate] public string tag;

        [NoTranslate] public string expiredLetterLabelKey;
        [NoTranslate] public string expiredLetterTextKey;
        [NoTranslate] public string clearedLetterLabelKey;
        [NoTranslate] public string clearedLetterTextKey;

        /// <summary>Front progress the DMC gains when the installation is cleared.</summary>
        public float frontGain;

        /// <summary>Merit the DMC credits when the installation is cleared.</summary>
        public int merit;

        /// <summary>M8: the DMC only credits <see cref="noOfficerFactor"/> of the reward unless an officer is on the site when it falls.</summary>
        public bool requireOfficer;
        public float noOfficerFactor = 0.5f;

        /// <summary>M10: a boss the installation is built around, spawned with the garrison when the site map is generated.</summary>
        public PawnKindDef commanderKind;
        public HediffDef commanderHediff;
    }

    /// <summary>
    /// Raid on a PLAN forward installation. Rolls one installation by weight among those the raid points allow
    /// and hands it to FFF's timed hostile site root (site generation, expiry, entry countdown, cleared letter).
    /// On top of that, clearing the site moves the DMC front and credits merit, the only legitimate merit source.
    /// Adapted from DMS's QuestNode_Root_DMS_RandomInstallation.
    /// </summary>
    public class QuestNode_Root_ROCAPLANOutpost : QuestNode_Root_FFF_TimedHostileSite
    {
        public List<ROCAOutpostOption> installations;

        /// <summary>Also list the loot on the site as a reward.</summary>
        public bool showCampLoot;

        private const string InstallationConstant = "installation";
        private const string DMCConstant = "dmcActive";

        private IEnumerable<ROCAOutpostOption> Eligible(float points)
        {
            if (installations == null)
            {
                yield break;
            }
            foreach (ROCAOutpostOption o in installations)
            {
                if (o?.sitePartDef != null && o.weight > 0f && points >= o.minPoints)
                {
                    yield return o;
                }
            }
        }

        private static float PointsFrom(Slate slate) => slate.Get("points", StorytellerUtility.DefaultSiteThreatPointsNow());

        /// <summary>
        /// Not before the colony has joined the command: NORIMCO is no enemy until then.
        /// The base test needs a sitePartDef; borrow the first eligible one. No Rand while testing.
        /// </summary>
        protected override bool TestRunInt(Slate slate)
        {
            if (!WorldComponent_DMC.NorimcoHostile)
            {
                return false;
            }
            ROCAOutpostOption first = Eligible(PointsFrom(slate)).FirstOrDefault();
            if (first == null)
            {
                return false;
            }
            sitePartDef = first.sitePartDef;
            return base.TestRunInt(slate);
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            if (!Eligible(PointsFrom(slate)).TryRandomElementByWeight(o => o.weight, out ROCAOutpostOption pick))
            {
                Log.Error("[ROCA] QuestNode_Root_ROCAPLANOutpost: no eligible installation; quest generation aborted.");
                return;
            }

            sitePartDef = pick.sitePartDef;
            if (!pick.expiredLetterLabelKey.NullOrEmpty()) expiredLetterLabelKey = pick.expiredLetterLabelKey;
            if (!pick.expiredLetterTextKey.NullOrEmpty()) expiredLetterTextKey = pick.expiredLetterTextKey;
            if (!pick.clearedLetterLabelKey.NullOrEmpty()) clearedLetterLabelKey = pick.clearedLetterLabelKey;
            if (!pick.clearedLetterTextKey.NullOrEmpty()) clearedLetterTextKey = pick.clearedLetterTextKey;

            string tag = pick.tag.NullOrEmpty() ? pick.sitePartDef.defName : pick.tag;
            bool dmcActive = WorldComponent_DMC.Get?.Active ?? false;
            Dictionary<string, string> constants = new Dictionary<string, string>
            {
                { InstallationConstant, tag },
                { DMCConstant, dmcActive ? "True" : "False" },
            };
            QuestGen.AddQuestNameConstants(constants);
            QuestGen.AddQuestDescriptionConstants(constants);
            // Added before the base parts so it hears the cleared signal before the quest ends.
            if (pick.frontGain != 0f || pick.merit > 0)
            {
                QuestGen.quest.AddPart(new QuestPart_ROCADMCMissionReward
                {
                    inSignal = QuestGenUtility.HardcodedSignalWithQuestID("site.AllEnemiesDefeated"),
                    front = pick.frontGain,
                    merit = pick.merit,
                    reason = "ROCA_PLANOutpost_MissionReason".Translate(pick.sitePartDef.label).ToString(),
                    requireOfficer = pick.requireOfficer,
                    noOfficerFactor = pick.noOfficerFactor,
                });
            }
            if (pick.commanderKind != null)
            {
                QuestGen.quest.AddPart(new QuestPart_ROCAPLANCommander
                {
                    inSignal = QuestGenUtility.HardcodedSignalWithQuestID("site.MapGenerated"),
                    kind = pick.commanderKind,
                    hediff = pick.commanderHediff,
                });
                QuestGen.AddQuestDescriptionRules(new List<Rule> { new Rule_String("commanderLabel", pick.commanderKind.label) });
            }
            QuestGen.AddQuestDescriptionRules(new List<Rule>
            {
                new Rule_String("noOfficerPercent", pick.noOfficerFactor.ToStringPercent()),
            });

            if (dmcActive && (pick.frontGain > 0f || pick.merit > 0))
            {
                Map map = QuestGen.slate.Get<Map>("map") ?? QuestGen_Get.GetMap(false, null);
                DMCRewardChoice.Add(QuestGen.quest, map, pick.frontGain, pick.merit,
                    QuestGenUtility.HardcodedSignalWithQuestID("site.AllEnemiesDefeated"), pick.requireOfficer ? pick.noOfficerFactor : 1f, showCampLoot);
            }
            else if (showCampLoot)
            {
                Reward_ROCADisplay.AddRow(QuestGen.quest, new Reward_CampLoot());
            }

            base.RunInt();
        }
    }

    /// <summary>Credits the DMC with front progress and merit when its signal fires. Does nothing while the DMC is not active.</summary>
    public class QuestPart_ROCADMCMissionReward : QuestPart
    {
        public string inSignal;
        public float front;
        public int merit;
        public string reason;
        public bool requireOfficer;
        public float noOfficerFactor = 0.5f;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag != inSignal)
            {
                return;
            }
            WorldComponent_DMC dmc = WorldComponent_DMC.Get;
            if (dmc == null || !dmc.Active)
            {
                return;
            }
            // The reward option the quest was accepted for; without one (older saves) the installation's own values.
            Reward_ROCADMC chosen = DMCRewardChoice.Chosen(quest);
            float f = chosen?.front ?? front;
            int m = chosen?.merit ?? merit;
            if (requireOfficer && !OfficerOnSite())
            {
                f *= noOfficerFactor;
                m = Mathf.RoundToInt(m * noOfficerFactor);
                Messages.Message("ROCA_PLANOutpost_NoOfficer".Translate(noOfficerFactor.ToStringPercent()), MessageTypeDefOf.NegativeEvent);
            }
            dmc.AddFront(f, reason);
            dmc.AddMerit(m, reason);
            Messages.Message("ROCA_PLANOutpost_MissionCredited".Translate(reason, ROCA_DMCSettingsDef.FrontDegree(f), m),
                MessageTypeDefOf.PositiveEvent);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignal, "inSignal");
            Scribe_Values.Look(ref front, "front");
            Scribe_Values.Look(ref merit, "merit");
            Scribe_Values.Look(ref reason, "reason");
            Scribe_Values.Look(ref requireOfficer, "requireOfficer");
            Scribe_Values.Look(ref noOfficerFactor, "noOfficerFactor", 0.5f);
        }

        /// <summary>Any living officer of the colony on this quest's site map (downed counts: they led the assault).</summary>
        private bool OfficerOnSite()
        {
            Map map = SiteMap(quest);
            return map != null && map.mapPawns.FreeColonists.Any(p => !p.Dead && ROCARankUtil.GetRank(p)?.track == ROCARankTrack.Officer);
        }

        /// <summary>The map of the world object this quest tagged "site" (vanilla tag format Quest&lt;id&gt;.site), if it is open.</summary>
        public static Map SiteMap(Quest quest)
        {
            foreach (Map m in Find.Maps)
            {
                if (m.Parent?.questTags != null && m.Parent.questTags.Contains("Quest" + quest.id + ".site"))
                {
                    return m;
                }
            }
            return null;
        }
    }

    /// <summary>
    /// M10: when the site map is generated, spawns the PLAN regional command unit next to the garrison and puts it
    /// under the garrison's lord. The site only counts as cleared once it is dead or downed too.
    /// </summary>
    public class QuestPart_ROCAPLANCommander : QuestPart
    {
        public string inSignal;
        public PawnKindDef kind;
        public HediffDef hediff;
        private Pawn commander;

        public override IEnumerable<RimWorld.Planet.GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                if (commander != null && commander.Spawned)
                {
                    yield return commander;
                }
            }
        }

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag != inSignal || commander != null || kind == null)
            {
                return;
            }
            Map map = QuestPart_ROCADMCMissionReward.SiteMap(quest);
            Faction plan = Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);
            if (map == null || plan == null)
            {
                return;
            }
            List<Pawn> garrison = map.mapPawns.SpawnedPawnsInFaction(plan);
            IntVec3 near = garrison.Count > 0 ? garrison.RandomElement().Position : map.Center;
            if (!CellFinder.TryFindRandomCellNear(near, map, 10, c => c.Standable(map) && c.GetFirstPawn(map) == null, out IntVec3 cell))
            {
                cell = CellFinder.RandomClosewalkCellNear(near, map, 10);
            }
            commander = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, plan, PawnGenerationContext.NonPlayer, map.Tile));
            if (hediff != null)
            {
                commander.health.AddHediff(hediff);
            }
            GenSpawn.Spawn(commander, cell, map);
            Lord lord = garrison.Select(p => p.GetLord()).FirstOrDefault(l => l != null);
            if (lord != null)
            {
                lord.AddPawn(commander);
            }
            else
            {
                LordMaker.MakeNewLord(plan, new LordJob_DefendPoint(cell, 12f, 20f, false, false), map, new[] { commander });
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignal, "inSignal");
            Scribe_Defs.Look(ref kind, "kind");
            Scribe_Defs.Look(ref hediff, "hediff");
            Scribe_References.Look(ref commander, "commander");
        }
    }
}
