using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Sets the challenge rating (stars) from threat points and the per-document work:
    /// total work = stars × workPerStar, split across the documents.
    /// </summary>
    public class QuestNode_ROCADocWorkload : QuestNode
    {
        public SlateRef<int> documentCount;
        public SimpleCurve pointsToChallengeRatingCurve;
        /// <summary>Total work per star (a researcher at 100% speed adds 1 point per tick).</summary>
        public float workPerStar = 90000f;

        [NoTranslate]
        public SlateRef<string> storeAs;

        protected override bool TestRunInt(Slate slate)
        {
            SetVars(slate);
            return true;
        }

        protected override void RunInt()
        {
            QuestGen.quest.challengeRating = SetVars(QuestGen.slate);
        }

        private int SetVars(Slate slate)
        {
            float points = slate.Get("points", 0f);
            int challengeRating = Mathf.Clamp(Mathf.RoundToInt(pointsToChallengeRatingCurve?.Evaluate(points) ?? 1f), 1, 3);
            slate.Set("challengeRating", challengeRating);
            int count = Mathf.Max(1, documentCount.GetValue(slate));
            slate.Set(storeAs.GetValue(slate), challengeRating * workPerStar / count);
            return challengeRating;
        }
    }

    /// <summary>
    /// Fails the test run unless a faction of factionDef exists, is not defeated and is not hostile to the player.
    /// Stores it as "issuerFaction" and its name as "issuerFactionName" for the description grammar.
    /// </summary>
    public class QuestNode_ROCARequireFaction : QuestNode
    {
        public FactionDef factionDef;

        private Faction Resolve()
        {
            Faction f = factionDef != null ? Find.FactionManager.FirstFactionOfDef(factionDef) : null;
            return f != null && !f.defeated && !f.HostileTo(Faction.OfPlayer) ? f : null;
        }

        protected override bool TestRunInt(Slate slate)
        {
            Faction f = Resolve();
            if (f == null)
            {
                return false;
            }
            slate.Set("issuerFaction", f);
            slate.Set("issuerFactionName", f.Name);
            return true;
        }

        protected override void RunInt()
        {
            Faction f = Resolve();
            if (f != null)
            {
                QuestGen.slate.Set("issuerFaction", f);
                QuestGen.slate.Set("issuerFactionName", f.Name);
            }
        }
    }

    /// <summary>Overrides one document's work amount, with random spread.</summary>
    public class QuestNode_ROCASetDocWork : QuestNode
    {
        public SlateRef<Thing> thing;
        public SlateRef<float> workAmount;
        public FloatRange randomFactor = new FloatRange(0.8f, 1.2f);

        protected override bool TestRunInt(Slate slate) => true;

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            thing.GetValue(slate)?.TryGetComp<CompROCAQuestDocument>()?.SetWorkAmount(workAmount.GetValue(slate) * randomFactor.RandomInRange);
        }
    }

    public class QuestNode_ROCATrackDoc : QuestNode
    {
        [NoTranslate]
        public SlateRef<string> inSignalEnable;
        [NoTranslate]
        public SlateRef<string> inSignalProcess;
        [NoTranslate]
        public SlateRef<string> outSignalComplete;

        public SlateRef<int> targetCount;

        protected override bool TestRunInt(Slate slate) => true;

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            QuestGen.quest.AddPart(new QuestPart_ROCATrackDoc
            {
                inSignalEnable = QuestGenUtility.HardcodedSignalWithQuestID(inSignalEnable.GetValue(slate)) ?? slate.Get<string>("inSignal"),
                inSignalProcess = QuestGenUtility.HardcodedSignalWithQuestID(inSignalProcess.GetValue(slate)),
                outSignalComplete = QuestGenUtility.HardcodedSignalWithQuestID(outSignalComplete.GetValue(slate)),
                targetCount = targetCount.GetValue(slate),
            });
        }
    }

    /// <summary>Counts processed documents and fires outSignalComplete when all are done.</summary>
    public class QuestPart_ROCATrackDoc : QuestPartActivable
    {
        public int targetCount;
        public int processedCount;
        public string inSignalProcess;
        public string outSignalComplete;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag != inSignalProcess || State != QuestPartState.Enabled)
            {
                return;
            }
            processedCount++;
            if (processedCount >= targetCount)
            {
                if (!outSignalComplete.NullOrEmpty())
                {
                    Find.SignalManager.SendSignal(new Signal(outSignalComplete));
                }
                Complete();
            }
        }

        public override string ExpiryInfoPart =>
            State == QuestPartState.Enabled ? "ROCA_Document_QuestProgress".Translate(processedCount, targetCount).ToString() : null;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref targetCount, "targetCount", 0);
            Scribe_Values.Look(ref processedCount, "processedCount", 0);
            Scribe_Values.Look(ref inSignalProcess, "inSignalProcess");
            Scribe_Values.Look(ref outSignalComplete, "outSignalComplete");
        }
    }

    /// <summary>
    /// Like QuestNode_Letter, but picks the letter text at random from several Keyed entries.
    /// Each text key may use {0} for the asker's full name.
    /// </summary>
    public class QuestNode_ROCARandomLetter : QuestNode
    {
        [NoTranslate]
        public SlateRef<string> inSignal;

        public LetterDef letterDef;

        [NoTranslate]
        public string labelKey;

        [NoTranslate]
        public List<string> textKeys = new List<string>();

        protected override bool TestRunInt(Slate slate) => true;

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            if (labelKey.NullOrEmpty() || textKeys.NullOrEmpty())
            {
                Log.Error("[ROCA] QuestNode_ROCARandomLetter: labelKey or textKeys not set.");
                return;
            }
            string askerName = slate.Get<Pawn>("asker")?.Name?.ToStringFull ?? "";
            ChoiceLetter letter = LetterMaker.MakeLetter(labelKey.Translate(), textKeys.RandomElement().Translate(askerName),
                letterDef ?? LetterDefOf.NeutralEvent, null, null, QuestGen.quest);
            QuestGen.quest.AddPart(new QuestPart_Letter
            {
                letter = letter,
                inSignal = QuestGenUtility.HardcodedSignalWithQuestID(inSignal.GetValue(slate)) ?? slate.Get<string>("inSignal"),
            });
        }
    }
}
