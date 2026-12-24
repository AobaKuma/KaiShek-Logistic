using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>Root of ROCA_ReorganizationPaperwork: the player asked for it on the command screen, so it is accepted at once.</summary>
    public class QuestNode_Root_ROCAReorganization : QuestNode
    {
        protected override bool TestRunInt(Slate slate) => slate.Exists("reorgType");

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            QuestGen.quest.AddPart(new QuestPart_ROCAReorganization
            {
                inSignalEnable = slate.Get<string>("inSignal"),
                size = slate.Get<ROCA_EchelonDef>("reorgSize"),
                index = slate.Get<int>("reorgIndex"),
                type = slate.Get<ROCA_UnitTypeDef>("reorgType"),
                map = slate.Get<Map>("map"),
                docTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("ROCA_ReorgDoc"),
            });
        }
    }

    /// <summary>
    /// Drops the forms for a reorganisation and carries it out when all are processed. Losing one, or the
    /// player calling it off, leaves the unit as it was.
    /// </summary>
    public class QuestPart_ROCAReorganization : QuestPartActivable
    {
        public ROCA_EchelonDef size;
        public int index;
        public ROCA_UnitTypeDef type;
        public Map map;
        public string docTag;

        private List<Thing> docs = new List<Thing>();
        private int processed;

        public int Total => size?.reorganizeDocuments ?? 0;

        public int Processed => processed;

        public IReadOnlyList<Thing> Documents => docs;

        public override string ExpiryInfoPart => State == QuestPartState.Enabled ? "ROCA_Document_QuestProgress".Translate(processed, Total).ToString() : null;

        public override IEnumerable<RimWorld.Planet.GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                foreach (RimWorld.Planet.GlobalTargetInfo t in base.QuestLookTargets)
                {
                    yield return t;
                }
                foreach (Thing d in docs.Where(d => d != null && !d.Destroyed))
                {
                    yield return d;
                }
            }
        }

        protected override void Enable(SignalArgs receivedArgs)
        {
            base.Enable(receivedArgs);
            Map target = DMCIssue.HomeMap(map);
            if (target == null || size == null || type == null)
            {
                quest.End(QuestEndOutcome.Unknown, false, false);
                return;
            }
            for (int i = 0; i < Total; i++)
            {
                Thing doc = ThingMaker.MakeThing(ROCA_QuestDefOf.ROCA_QuestDocument);
                doc.TryGetComp<CompROCAQuestDocument>()?.SetWorkAmount(size.reorganizeWork / Total);
                QuestUtility.AddQuestTag(doc, docTag);
                docs.Add(doc);
            }
            IntVec3 spot = DropCellFinder.TradeDropSpot(target);
            // One group: separate pods would pick the same cell and crush each other's papers.
            DropPodUtility.DropThingGroupsNear(spot, target, new List<List<Thing>> { docs.ToList() }, forbid: false);
            Find.LetterStack.ReceiveLetter("ROCA_DMC_ReorganizeStartedLabel".Translate(),
                "ROCA_DMC_ReorganizeStartedText".Translate(Name, NewName, Total), LetterDefOf.NeutralEvent, new TargetInfo(spot, target), null, quest);
        }

        private string Name => WorldComponent_DMC.Get?.UnitName(size, index) ?? "";

        public string NewName => WorldComponent_DMC.TypeName(size, index, type);

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (State != QuestPartState.Enabled)
            {
                return;
            }
            if (signal.tag == docTag + ".Processed")
            {
                processed++;
                if (processed >= Total)
                {
                    Finish();
                }
            }
            else if (signal.tag == docTag + ".Destroyed")
            {
                Fail();
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            // Forms left behind on a map that is gone send no signal.
            if (Find.TickManager.TicksGame % GenDate.TicksPerHour == 0
                && (type == null || docs.Count(d => d != null && !d.Destroyed && (d.Spawned || d.ParentHolder != null)) < Total - processed))
            {
                Fail();
            }
        }

        public void Finish()
        {
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            if (State != QuestPartState.Enabled || c == null || !c.Active)
            {
                return;
            }
            string old = Name;
            c.SetType(size, index, type);
            Find.LetterStack.ReceiveLetter("ROCA_DMC_ReorganizeDoneLabel".Translate(NewName), "ROCA_DMC_ReorganizeDoneText".Translate(old, NewName), LetterDefOf.PositiveEvent);
            quest.End(QuestEndOutcome.Success, false);
        }

        private void Fail()
        {
            Find.LetterStack.ReceiveLetter("ROCA_DMC_ReorganizeFailedLabel".Translate(), "ROCA_DMC_ReorganizeFailedText".Translate(Name), LetterDefOf.NegativeEvent);
            quest.End(QuestEndOutcome.Fail, false);
        }

        /// <summary>Called off by the player, or the command is gone.</summary>
        public void Cancel() => quest.End(QuestEndOutcome.Unknown, false, false);

        public override void Cleanup()
        {
            base.Cleanup();
            // The form that was just completed removes itself after telling the quest.
            foreach (Thing d in docs.Where(d => d != null && !d.Destroyed && d.TryGetComp<CompROCAQuestDocument>()?.IsCompleted != true).ToList())
            {
                d.questTags?.Clear();
                d.Destroy(DestroyMode.QuestLogic);
            }
            docs.Clear();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            WorldComponent_DMC.LookOptionalDef(ref size, "size");
            Scribe_Values.Look(ref index, "index");
            WorldComponent_DMC.LookOptionalDef(ref type, "type");
            Scribe_References.Look(ref map, "map");
            Scribe_Values.Look(ref docTag, "docTag");
            Scribe_Values.Look(ref processed, "processed");
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                docs.RemoveAll(d => d == null || d.Destroyed);
            }
            Scribe_Collections.Look(ref docs, "docs", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                docs ??= new List<Thing>();
                docs.RemoveAll(d => d == null);
            }
        }
    }
}
