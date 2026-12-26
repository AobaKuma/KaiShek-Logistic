using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Promotion training quest (晉升受訓), ported from DMS and rebuilt on the ROCA rank system.
    ///
    /// Promoting into a rank that carries <see cref="ROCA_TrainingExtension"/> (corporal, i.e. soldier to NCO;
    /// second lieutenant, i.e. NCO to officer; and major) generates this quest instead of promoting on the spot.
    ///
    /// Flow: accept → transport lands → trainee boards and leaves (lent to the garrison command) → N days of
    /// course → graduation: promotion + course skill XP + one bad trait removed → returned by drop pod.
    /// If the colony turns hostile to the command during the course, the trainee is detained and the quest fails.
    ///
    /// Slate input (from <see cref="ROCAOfficerTrainingUtil.RequestTraining"/>): trainee, targetRank, targetBranch.
    /// </summary>
    public class QuestNode_Root_ROCAOfficerTraining : QuestNode
    {
        public FactionDef commandFactionDef;
        public TransportShipDef transportShipDef;
        /// <summary>The training-command officer who signs the course notice.</summary>
        public PawnKindDef askerKind;
        public float boardingDeadlineDays = 2f;
        /// <summary>The colony must keep at least this many free colonists (don't ship off the last one).</summary>
        public int minFreeColonists = 2;

        /// <summary>Bad traits the course may correct.</summary>
        public List<ROCATraitEntry> removableTraits = new List<ROCATraitEntry>();

        /// <summary>Beyond the whitelist, also treat traits with a negative market value offset as bad (covers other mods).</summary>
        public bool alsoRemoveNegativeValueTraits = true;

        /// <summary>
        /// An in-service course (在職進修): no new rank and nothing else to learn, but the days away count twice toward the
        /// time in rank. Once per rank, from <see cref="refresherMinRank"/> upward.
        /// </summary>
        public bool refresher;
        public IntRange refresherDays = new IntRange(8, 12);
        public ROCA_RankDef refresherMinRank;

        /// <summary>Lets quest parts read settings back from the def instead of saving them.</summary>
        public static QuestNode_Root_ROCAOfficerTraining Config =>
            ROCA_QuestDefOf.ROCA_OfficerTraining?.root as QuestNode_Root_ROCAOfficerTraining;

        public Faction Command => commandFactionDef != null ? Find.FactionManager.FirstFactionOfDef(commandFactionDef) : null;

        private QuestGen_Pawns.GetPawnParms AskerParms(Faction command)
        {
            return new QuestGen_Pawns.GetPawnParms
            {
                mustBeOfKind = askerKind,
                mustBeOfFaction = command,
                canGeneratePawn = true,
                ifWorldPawnThenMustBeFree = true,
            };
        }

        /// <summary>Why the pawn cannot be sent to training right now. Shared by the promotion menu and TestRun.</summary>
        public AcceptanceReport CanSendToTraining(Pawn trainee, ROCA_RankDef rank)
        {
            Faction command = Command;
            if (command == null || command.defeated)
            {
                return "ROCA_Training_NoCommand".Translate();
            }
            if (command.HostileTo(Faction.OfPlayer))
            {
                return "ROCA_Training_CommandHostile".Translate(command.Name);
            }
            if (transportShipDef?.shipThing == null || !transportShipDef.shipThing.HasComp(typeof(CompShuttle)))
            {
                return false;
            }
            if (!refresher && (rank?.GetModExtension<ROCA_TrainingExtension>() is not ROCA_TrainingExtension ext || !ext.courses.Any(c => c?.skill != null)))
            {
                return false;
            }
            if (trainee == null || trainee.Dead || trainee.Downed || !trainee.Spawned || trainee.IsPrisoner)
            {
                return "ROCA_Block_Incapable".Translate();
            }
            if (trainee.Faction == null || !trainee.Faction.IsPlayer)
            {
                return false;
            }
            Map map = trainee.MapHeld;
            if (map == null || !map.IsPlayerHome)
            {
                return "ROCA_Training_NotAtHome".Translate();
            }
            if (map.mapPawns.FreeColonistsSpawnedCount < minFreeColonists)
            {
                return "ROCA_Training_TooFewColonists".Translate(minFreeColonists);
            }
            if (ROCAOfficerTrainingUtil.GetActiveTraining(trainee) != null)
            {
                return "ROCA_Training_AlreadyScheduled".Translate();
            }
            return true;
        }

        protected override bool TestRunInt(Slate slate)
        {
            if (!slate.TryGet("trainee", out Pawn trainee) || !slate.TryGet("targetRank", out ROCA_RankDef rank))
            {
                return false;
            }
            if (!CanSendToTraining(trainee, rank).Accepted)
            {
                return false;
            }
            return QuestGen_Pawns.GetPawnTest(AskerParms(Command), out _);
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            Quest quest = QuestGen.quest;
            if (!slate.TryGet("trainee", out Pawn trainee) || !slate.TryGet("targetRank", out ROCA_RankDef rank))
            {
                return;
            }
            slate.TryGet("targetBranch", out ROCA_BranchDef branch);
            Faction command = Command;
            Map map = trainee.MapHeld;
            if (command == null || map == null)
            {
                return;
            }

            ROCA_TrainingExtension ext = refresher ? null : rank.GetModExtension<ROCA_TrainingExtension>();
            int trainingDays = (ext?.trainingDaysRange ?? refresherDays).RandomInRange;
            ROCATrainingCourse course = ext != null ? PickCourse(ext, trainee, branch) : null;
            string courseName = course?.ResolvedLabel ?? "ROCA_Refresher_Course".Translate().ToString();
            string newRankLabel = ROCAOfficerTrainingUtil.RankLabel(rank, branch);

            Pawn asker = QuestGen_Pawns.GetPawn(quest, AskerParms(command));

            // ---- slate text variables ----------------------------------------
            slate.Set("map", map);
            slate.Set("asker", asker);
            slate.Set("trainee", trainee);
            slate.Set("issuerFactionName", command.Name);
            slate.Set("playerFactionName", Faction.OfPlayer.Name);
            slate.Set("newRank", newRankLabel);
            slate.Set("courseName", courseName);
            slate.Set("courseSkill", course?.skill.LabelCap.ToString() ?? "");
            slate.Set("trainingDays", trainingDays);

            // ---- signals -----------------------------------------------------
            string inSignal = slate.Get<string>("inSignal");
            string shuttleTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("shuttle");
            string sigSent = QuestGenUtility.HardcodedSignalWithQuestID("shuttle.SentSatisfied");
            string sigShuttleDestroyed = QuestGenUtility.HardcodedSignalWithQuestID("shuttle.Destroyed");
            string sigBoardDeadline = QuestGenUtility.HardcodedSignalWithQuestID("boardDeadline");
            string sigGraduate = QuestGenUtility.HardcodedSignalWithQuestID("graduate");
            string sigReturned = QuestGenUtility.HardcodedSignalWithQuestID("returned");
            string sigDied = QuestGenUtility.HardcodedSignalWithQuestID("traineeDied");
            string sigCaptured = QuestGenUtility.HardcodedSignalWithQuestID("captured");
            string sigAborted = QuestGenUtility.HardcodedSignalWithQuestID("aborted");
            string sigFail = QuestGenUtility.HardcodedSignalWithQuestID("failAll");

            // Shuttle Thing built now; it only lands on acceptance.
            Thing shuttle = ThingMaker.MakeThing(transportShipDef.shipThing);
            CompShuttle shuttleComp = shuttle.TryGetComp<CompShuttle>();
            if (shuttleComp == null)
            {
                return;
            }
            shuttleComp.requiredPawns.Add(trainee);
            shuttleComp.acceptColonists = false;
            QuestUtility.AddQuestTag(shuttle, shuttleTag);

            // ---- 1. accepted → transport lands -------------------------------
            quest.AddPart(new QuestPart_ROCATrainingShuttle
            {
                inSignal = inSignal,
                mapParent = map.Parent,
                transportShipDef = transportShipDef,
                shuttle = shuttle,
                passenger = trainee,
                issuerFactionName = command.Name,
                askerName = asker.LabelShort,
                courseName = courseName,
            });

            // ---- 2. boarding deadline ----------------------------------------
            QuestPart_Delay boardDelay = new QuestPart_Delay
            {
                inSignalEnable = inSignal,
                inSignalDisable = sigSent,
                delayTicks = (int)(boardingDeadlineDays * GenDate.TicksPerDay),
                isBad = true,
                expiryInfoPart = "ROCA_Training_BoardDeadline".Translate(),
                expiryInfoPartTip = "ROCA_Training_BoardDeadlineTip".Translate(),
            };
            boardDelay.outSignalsCompleted.Add(sigBoardDeadline);
            quest.AddPart(boardDelay);

            // ---- 3. boarded → lent to the command ----------------------------
            // The timer is the real course length (the quest tab shows "returns in N days" from it), plus an hour
            // so sigGraduate always fires first; the automatic return is only a fallback.
            QuestPart_LendColonistsToFaction lend = new QuestPart_LendColonistsToFaction
            {
                inSignalEnable = sigSent,
                shuttle = shuttle,
                lendColonistsToFaction = command,
                returnLentColonistsInTicks = trainingDays * GenDate.TicksPerDay + GenDate.TicksPerHour,
                returnMap = map.Parent,
                outSignalColonistsDied = sigDied,
            };
            lend.outSignalsCompleted.Add(sigReturned);
            quest.AddPart(lend);

            // ---- 4. course countdown → graduation ----------------------------
            QuestPart_Delay trainDelay = new QuestPart_Delay
            {
                inSignalEnable = sigSent,
                delayTicks = trainingDays * GenDate.TicksPerDay,
                expiryInfoPart = "ROCA_Training_CourseInfo".Translate(),
            };
            trainDelay.outSignalsCompleted.Add(sigGraduate);
            quest.AddPart(trainDelay);

            quest.AddPart(new QuestPart_ROCATrainingGraduation
            {
                inSignal = sigGraduate,
                faction = command,
                trainee = trainee,
                refresherDays = refresher ? trainingDays : 0,
                targetRank = refresher ? null : rank,
                targetBranch = branch,
                courseSkill = course?.skill,
                courseName = courseName,
                skillXp = ext?.skillXp ?? 0f,
                passionUpgradeChance = ext?.passionUpgradeChance ?? 0f,
                noTraitBonusXpFactor = ext?.noTraitBonusXpFactor ?? 0f,
                outSignalFail = sigFail,
            });

            // ---- 5. hostility watch (detained / cancelled) -------------------
            quest.AddPart(new QuestPart_ROCATrainingWatch
            {
                inSignalEnable = inSignal,
                faction = command,
                trainee = trainee,
                asker = asker,
                outSignalCaptured = sigCaptured,
                outSignalAborted = sigAborted,
            });

            // ---- 6. missed-transport letter ----------------------------------
            string[] letterVars =
            {
                "traineeName", trainee.LabelShort,
                "issuerFactionName", command.Name,
                "askerName", asker.LabelShort,
                "courseName", courseName,
            };
            quest.AddPart(new QuestPart_Letter
            {
                inSignal = sigBoardDeadline,
                letter = LetterMaker.MakeLetter(
                    ROCAQuestText.Resolve(ROCA_QuestDefOf.ROCA_OfficerTrainingLetters, "missedLetterLabel", letterVars),
                    ROCAQuestText.Resolve(ROCA_QuestDefOf.ROCA_OfficerTrainingLetters, refresher ? "refresherMissedLetterText" : "missedLetterText", letterVars),
                    LetterDefOf.NegativeEvent, null, null, quest),
            });

            // ---- 7. failure sources ------------------------------------------
            quest.AddPart(new QuestPart_Pass { inSignal = sigBoardDeadline, outSignal = sigFail });
            quest.AddPart(new QuestPart_Pass { inSignal = sigShuttleDestroyed, outSignal = sigFail });
            quest.AddPart(new QuestPart_Pass { inSignal = sigDied, outSignal = sigFail });
            quest.AddPart(new QuestPart_Pass { inSignal = sigCaptured, outSignal = sigFail });
            quest.AddPart(new QuestPart_Pass { inSignal = sigAborted, outSignal = sigFail });

            // ---- 8. shuttle cleanup ------------------------------------------
            quest.AddPart(new QuestPart_SendShuttleAway { inSignal = sigFail, shuttle = shuttle, dropEverything = true });
            quest.AddPart(new QuestPart_SendShuttleAwayOnCleanup { shuttle = shuttle, dropEverything = true });

            Reward_ROCADisplay.AddRow(quest, new Reward_ROCAPromotion
            {
                pawnName = trainee.LabelShort,
                rankLabel = newRankLabel,
                skill = course?.skill,
                skillXp = ext?.skillXp ?? 0f,
                creditDays = refresher ? trainingDays : 0,
            });

            // ---- 9. endings --------------------------------------------------
            quest.AddPart(new QuestPart_QuestEnd { inSignal = sigReturned, outcome = QuestEndOutcome.Success });
            quest.AddPart(new QuestPart_QuestEnd { inSignal = sigFail, outcome = QuestEndOutcome.Fail });
        }

        private static ROCATrainingCourse PickCourse(ROCA_TrainingExtension ext, Pawn trainee, ROCA_BranchDef branch)
        {
            List<ROCATrainingCourse> pool = ext.courses.Where(c => c?.skill != null && (c.branch == null || c.branch == branch)).ToList();
            if (pool.Count == 0)
            {
                pool = ext.courses.Where(c => c?.skill != null).ToList();
            }
            // Prefer a course the trainee can actually learn from.
            List<ROCATrainingCourse> usable = pool.Where(c => trainee.skills?.GetSkill(c.skill)?.TotallyDisabled == false).ToList();
            return (usable.Count > 0 ? usable : pool).RandomElementByWeight(c => Mathf.Max(0.001f, c.weight));
        }
    }

    /// <summary>Entry points used by the promotion menu.</summary>
    public static class ROCAOfficerTrainingUtil
    {
        public static bool RequiresTraining(ROCA_RankDef rank) => rank?.GetModExtension<ROCA_TrainingExtension>() != null;

        public static string RankLabel(ROCA_RankDef rank, ROCA_BranchDef branch)
        {
            if (rank == null)
            {
                return "?";
            }
            return branch != null && rank.requiresBranch
                ? "ROCA_RankLabelWithBranch".Translate(rank.LabelCap, branch.label).ToString()
                : rank.LabelCap.ToString();
        }

        /// <summary>The pawn's training quest that is still pending or running, if any.</summary>
        public static Quest GetActiveTraining(Pawn pawn)
        {
            List<Quest> quests = Find.QuestManager.QuestsListForReading;
            for (int i = 0; i < quests.Count; i++)
            {
                Quest q = quests[i];
                if (q.State != QuestState.NotYetAccepted && q.State != QuestState.Ongoing)
                {
                    continue;
                }
                foreach (QuestPart part in q.PartsListForReading)
                {
                    if (part is QuestPart_ROCATrainingGraduation g && g.trainee == pawn)
                    {
                        return q;
                    }
                }
            }
            return null;
        }

        public static AcceptanceReport CanRequest(Pawn pawn, ROCA_RankDef rank)
        {
            QuestNode_Root_ROCAOfficerTraining config = QuestNode_Root_ROCAOfficerTraining.Config;
            if (config == null)
            {
                return false;
            }
            return config.CanSendToTraining(pawn, rank);
        }

        /// <summary>Generates the training quest and sends the "new quest" letter. The player accepts it in the quest tab.</summary>
        public static void RequestTraining(Pawn pawn, ROCA_RankDef rank, ROCA_BranchDef branch) =>
            Request(ROCA_QuestDefOf.ROCA_OfficerTraining, CanRequest(pawn, rank), pawn, rank, branch);

        public static QuestNode_Root_ROCAOfficerTraining RefresherConfig =>
            (QuestNode_Root_ROCAOfficerTraining)ROCA_QuestDefOf.ROCA_RefresherTraining.root;

        /// <summary>Whether the soldier may attend the in-service course, and gains anything from it.</summary>
        public static AcceptanceReport CanRequestRefresher(Pawn pawn)
        {
            QuestNode_Root_ROCAOfficerTraining config = RefresherConfig;
            Hediff_ROCARank h = ROCARankUtil.RankHediff(pawn);
            if (h?.rank == null)
            {
                return false;
            }
            AcceptanceReport dmc = WorldComponent_DMC.CanEnlistOrPromote();
            if (!dmc.Accepted)
            {
                return dmc;
            }
            if (h.rank.rankOrder < config.refresherMinRank.rankOrder)
            {
                return "ROCA_Refresher_RankTooLow".Translate(config.refresherMinRank.label);
            }
            if (h.refresherTaken)
            {
                return "ROCA_Refresher_Taken".Translate();
            }
            if (ROCATimeInRank.NextRanks(h.rank).All(t => ROCATimeInRank.DaysMissing(h, t) <= 0f))
            {
                return "ROCA_Refresher_NotNeeded".Translate();
            }
            return config.CanSendToTraining(pawn, h.rank);
        }

        public static void RequestRefresher(Pawn pawn) =>
            Request(ROCA_QuestDefOf.ROCA_RefresherTraining, CanRequestRefresher(pawn), pawn, ROCARankUtil.GetRank(pawn), ROCARankUtil.GetBranch(pawn));

        private static void Request(QuestScriptDef def, AcceptanceReport can, Pawn pawn, ROCA_RankDef rank, ROCA_BranchDef branch)
        {
            if (def == null || !can.Accepted)
            {
                if (!can.Reason.NullOrEmpty())
                {
                    Messages.Message(can.Reason, pawn, MessageTypeDefOf.RejectInput, historical: false);
                }
                return;
            }
            Slate slate = new Slate();
            slate.Set("trainee", pawn);
            slate.Set("targetRank", rank);
            slate.Set("targetBranch", branch);
            slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(pawn.MapHeld));
            if (!def.CanRun(slate, pawn.MapHeld))
            {
                Messages.Message("ROCA_Training_CannotArrange".Translate(), pawn, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
            if (quest != null)
            {
                QuestUtility.SendLetterQuestAvailable(quest);
            }
        }
    }
}
