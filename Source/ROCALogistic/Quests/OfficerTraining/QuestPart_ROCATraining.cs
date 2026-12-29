using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>The training transport: lands and waits for the trainee. Letters come from ROCA_OfficerTrainingLetters.</summary>
    public class QuestPart_ROCATrainingShuttle : QuestPart_ROCASpawnPickupShuttle
    {
        public string courseName;

        protected override RulePackDef LetterPack => ROCA_QuestDefOf.ROCA_OfficerTrainingLetters;

        protected override string[] LetterVars()
        {
            return new[]
            {
                "traineeName", passenger?.LabelShort ?? "?",
                "issuerFactionName", issuerFactionName ?? "?",
                "askerName", askerName ?? "?",
                "courseName", courseName ?? "?",
            };
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref courseName, "courseName");
        }
    }

    /// <summary>
    /// Graduation (fires when the course countdown ends): promote → course skill XP (maybe a passion) →
    /// remove one bad trait → graduation letter → complete the lend part and fly the trainee home.
    /// With no bad trait to correct, extra XP is given instead, so a model soldier doesn't come out behind.
    /// </summary>
    public class QuestPart_ROCATrainingGraduation : QuestPart
    {
        public string inSignal;
        public Faction faction;
        public Pawn trainee;
        public ROCA_RankDef targetRank;
        public ROCA_BranchDef targetBranch;
        public SkillDef courseSkill;
        public string courseName;
        public float skillXp = 35000f;
        public float passionUpgradeChance = 0.25f;
        public float noTraitBonusXpFactor = 0.5f;
        public string outSignalFail;

        /// <summary>Above 0: an in-service course of this many days, which are credited instead of a rank.</summary>
        public int refresherDays;

        private bool done;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag != inSignal || done)
            {
                return;
            }
            done = true;

            if (trainee == null || trainee.Dead || faction == null)
            {
                if (!outSignalFail.NullOrEmpty())
                {
                    Find.SignalManager.SendSignal(new Signal(outSignalFail));
                }
                return;
            }

            if (refresherDays > 0)
            {
                GraduateRefresher();
                SendHome();
                return;
            }

            // ---- 1. promotion -------------------------------------------------
            // The days away were already counted when the soldier was let go (ROCATimeInRank.DaysMissing);
            // crediting them here would be pointless, as the new rank starts from zero.
            ROCA_RankDef current = ROCARankUtil.GetRank(trainee);
            string oldRankLabel = current != null
                ? ROCAOfficerTrainingUtil.RankLabel(current, ROCARankUtil.GetBranch(trainee))
                : "ROCA_Training_NoRank".Translate().ToString();
            // DESIGN §4.4: no promotions once the Defense Mobilization Command has collapsed.
            bool dmcCollapsed = WorldComponent_DMC.Get?.collapsed ?? false;
            if (!dmcCollapsed && targetRank != null && (current == null || targetRank.rankOrder > current.rankOrder))
            {
                ROCARankUtil.Promote(trainee, targetRank, targetBranch ?? ROCARankUtil.GetBranch(trainee));
            }
            ROCA_RankDef now = ROCARankUtil.GetRank(trainee);
            string newRankLabel = now != null ? ROCAOfficerTrainingUtil.RankLabel(now, ROCARankUtil.GetBranch(trainee)) : oldRankLabel;

            // ---- 2. correct a bad trait ---------------------------------------
            bool removedTrait = TryRemoveNegativeTrait(out string traitLabel);

            // ---- 3. course skill XP -------------------------------------------
            float xp = skillXp * (removedTrait ? 1f : 1f + Mathf.Max(0f, noTraitBonusXpFactor));
            SkillRecord record = courseSkill != null ? trainee.skills?.GetSkill(courseSkill) : null;
            if (record != null && !record.TotallyDisabled)
            {
                // A fixed course award: ignores the learn-rate multiplier and the daily cap.
                record.Learn(xp, direct: true, ignoreLearnRate: true);
                if (record.passion == Passion.None)
                {
                    if (Rand.Chance(passionUpgradeChance))
                    {
                        record.passion = Passion.Minor;
                    }
                }
                else if (record.passion == Passion.Minor && Rand.Chance(passionUpgradeChance * 0.5f))
                {
                    record.passion = Passion.Major;
                }
            }

            // ---- 4. graduation letter -----------------------------------------
            string[] vars =
            {
                "traineeName", trainee.LabelShort,
                "issuerFactionName", faction.Name ?? "?",
                "oldRank", oldRankLabel,
                "newRank", newRankLabel,
                "courseName", courseName ?? "?",
                "skillName", courseSkill?.LabelCap.ToString() ?? "?",
                "traitName", traitLabel ?? "?",
            };
            string key = removedTrait ? "graduateLetter" : "graduateNoTraitLetter";
            RulePackDef pack = ROCA_QuestDefOf.ROCA_OfficerTrainingLetters;
            Find.LetterStack.ReceiveLetter(
                ROCAQuestText.Resolve(pack, key + "Label", vars),
                ROCAQuestText.Resolve(pack, key + "Text", vars),
                LetterDefOf.PositiveEvent, trainee, faction, quest);

            // ---- 5. send home -------------------------------------------------
            SendHome();
        }

        private void GraduateRefresher()
        {
            string courseText = courseName ?? "?";
            bool credited = ROCATimeInRank.Give(new[] { trainee }, refresherDays, courseText, message: false).Count > 0;
            Hediff_ROCARank h = ROCARankUtil.RankHediff(trainee);
            if (h != null)
            {
                h.refresherTaken = true;
            }
            string[] vars =
            {
                "traineeName", trainee.LabelShort,
                "issuerFactionName", faction.Name ?? "?",
                "courseName", courseText,
                "courseDays", refresherDays.ToString(),
            };
            RulePackDef pack = ROCA_QuestDefOf.ROCA_OfficerTrainingLetters;
            string text = ROCAQuestText.Resolve(pack, "refresherLetterText", vars);
            if (credited)
            {
                text += "\n\n" + "ROCA_Credit_Message".Translate(courseText.CapitalizeFirst(), trainee.LabelShort, refresherDays) + "\n" + h.TimeInRankText;
            }
            Find.LetterStack.ReceiveLetter(ROCAQuestText.Resolve(pack, "refresherLetterLabel", vars), text, LetterDefOf.PositiveEvent, trainee, faction, quest);
        }

        private void SendHome()
        {
            QuestPart_LendColonistsToFaction lend = quest.PartsListForReading.OfType<QuestPart_LendColonistsToFaction>().FirstOrDefault();
            if (lend != null && lend.State == QuestPartState.Enabled)
            {
                // Complete(SignalArgs) is protected (DMS used a publicizer); call it reflectively.
                // It fires the lend part's completion signal (= quest success) and would send everyone home by drop pod:
                // take them off its list first and fly them back instead.
                Map map = lend.returnMap?.Map ?? Find.AnyPlayerHomeMap;
                List<Thing> lent = lend.LentColonistsListForReading;
                List<Thing> home = map == null ? new List<Thing>() : lent.ToList();
                lent.RemoveAll(home.Contains);
                LendComplete.Invoke(lend, new object[] { new SignalArgs() });
                if (home.Count > 0)
                {
                    ROCATransports.Deliver(map, home);
                }
            }
        }

        private static readonly System.Reflection.MethodInfo LendComplete =
            HarmonyLib.AccessTools.Method(typeof(QuestPart_LendColonistsToFaction), "Complete", new[] { typeof(SignalArgs) });

        private bool TryRemoveNegativeTrait(out string label)
        {
            label = null;
            TraitSet traits = trainee.story?.traits;
            if (traits == null)
            {
                return false;
            }
            QuestNode_Root_ROCAOfficerTraining config = QuestNode_Root_ROCAOfficerTraining.Config;
            List<ROCATraitEntry> whitelist = config?.removableTraits;
            bool heuristic = config?.alsoRemoveNegativeValueTraits ?? false;

            List<Trait> pool = new List<Trait>();
            foreach (Trait t in traits.allTraits)
            {
                if (t?.def == null || t.sourceGene != null || t.Suppressed || t.ScenForced)
                {
                    continue; // gene traits: RemoveTrait would pull the gene too
                }
                TraitDegreeData data = t.CurrentData;
                if (data == null)
                {
                    continue;
                }
                if (ROCATraitEntry.AnyMatch(whitelist, t) || (heuristic && data.marketValueFactorOffset < 0f))
                {
                    pool.Add(t);
                }
            }
            if (pool.Count == 0)
            {
                return false;
            }
            Trait pick = pool.RandomElement();
            label = pick.LabelCap;
            traits.RemoveTrait(pick, unsuppressConflicts: true);
            return true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignal, "inSignal");
            Scribe_References.Look(ref faction, "faction");
            Scribe_References.Look(ref trainee, "trainee");
            Scribe_Defs.Look(ref targetRank, "targetRank");
            Scribe_Defs.Look(ref targetBranch, "targetBranch");
            Scribe_Defs.Look(ref courseSkill, "courseSkill");
            Scribe_Values.Look(ref courseName, "courseName");
            Scribe_Values.Look(ref skillXp, "skillXp", 35000f);
            Scribe_Values.Look(ref passionUpgradeChance, "passionUpgradeChance", 0.25f);
            Scribe_Values.Look(ref noTraitBonusXpFactor, "noTraitBonusXpFactor", 0.5f);
            Scribe_Values.Look(ref outSignalFail, "outSignalFail");
            Scribe_Values.Look(ref refresherDays, "refresherDays");
            Scribe_Values.Look(ref done, "done");
        }
    }

    /// <summary>
    /// Hostility watch during training. Polls every 250 ticks (catches every route to hostility, not just one signal).
    /// - Trainee not yet aboard → cancelled, the trainee stays home.
    /// - Trainee at the course → removed from the lend list, kidnapped by the command, quest fails.
    /// Deliberately never calls lend.Complete(): that would count as a successful return.
    /// </summary>
    public class QuestPart_ROCATrainingWatch : QuestPartActivable
    {
        public Faction faction;
        public Pawn trainee;
        public Pawn asker;
        public string outSignalCaptured;
        public string outSignalAborted;

        private bool resolved;

        private const int CheckIntervalTicks = 250;

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (resolved || faction == null || Find.TickManager.TicksGame % CheckIntervalTicks != 0)
            {
                return;
            }
            if (faction.RelationKindWith(Faction.OfPlayer) != FactionRelationKind.Hostile)
            {
                return;
            }
            resolved = true;

            RulePackDef pack = ROCA_QuestDefOf.ROCA_OfficerTrainingLetters;
            QuestPart_LendColonistsToFaction lend = quest?.PartsListForReading.OfType<QuestPart_LendColonistsToFaction>().FirstOrDefault();
            bool aboard = lend != null && lend.State == QuestPartState.Enabled && trainee != null && !trainee.Dead
                          && lend.LentColonistsListForReading.Contains(trainee);

            if (aboard)
            {
                Find.LetterStack.ReceiveLetter(
                    ROCAQuestText.Resolve(pack, "capturedLetterLabel", LetterVars()),
                    ROCAQuestText.Resolve(pack, "capturedLetterText", LetterVars()),
                    LetterDefOf.NegativeEvent, null, faction, quest);

                lend.LentColonistsListForReading.Remove(trainee);
                // KidnappedPawnsTracker.Kidnap uses kidnapper.Named(...) internally and cannot take null.
                Pawn kidnapper = asker != null && !asker.Destroyed ? asker : faction.leader;
                if (kidnapper != null && !kidnapper.Destroyed)
                {
                    faction.kidnapped.Kidnap(trainee, kidnapper);
                }
                else
                {
                    trainee.SetFaction(faction);
                }
                Find.SignalManager.SendSignal(new Signal(outSignalCaptured));
            }
            else
            {
                Find.LetterStack.ReceiveLetter(
                    ROCAQuestText.Resolve(pack, "abortLetterLabel", LetterVars()),
                    ROCAQuestText.Resolve(pack, "abortLetterText", LetterVars()),
                    LetterDefOf.NegativeEvent, null, faction, quest);
                Find.SignalManager.SendSignal(new Signal(outSignalAborted));
            }
            Complete();
        }

        private string[] LetterVars()
        {
            return new[]
            {
                "traineeName", trainee?.LabelShort ?? "?",
                "issuerFactionName", faction?.Name ?? "?",
                "askerName", asker?.LabelShort ?? "?",
                "playerFactionName", Faction.OfPlayer?.Name ?? "?",
            };
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref faction, "faction");
            Scribe_References.Look(ref trainee, "trainee");
            Scribe_References.Look(ref asker, "asker");
            Scribe_Values.Look(ref outSignalCaptured, "outSignalCaptured");
            Scribe_Values.Look(ref outSignalAborted, "outSignalAborted");
            Scribe_Values.Look(ref resolved, "resolved");
        }
    }
}
