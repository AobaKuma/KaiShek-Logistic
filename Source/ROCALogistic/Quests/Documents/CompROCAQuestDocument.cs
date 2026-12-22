using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Grammar;

namespace ROCALogistic
{
    public class CompProperties_ROCAQuestDocument : CompProperties
    {
        /// <summary>Default work, in ticks at 100% research speed. Quests override it per document.</summary>
        public float workAmount = 1000f;

        /// <summary>Grammar contexts a document's name/description is drawn from.</summary>
        [NoTranslate]
        public List<string> contexts = new List<string> { "supply", "combat", "personnel" };

        public CompProperties_ROCAQuestDocument()
        {
            compClass = typeof(CompROCAQuestDocument);
        }
    }

    /// <summary>
    /// Staff paperwork item (司令部文書). Processed at a research bench; when finished it vanishes and signals its quest.
    /// Destroying it any other way signals failure. Ported from DMS CompQuestWorkable.
    /// </summary>
    public class CompROCAQuestDocument : ThingComp
    {
        private float progress;
        private bool isCompleted;
        private float workAmount = -1f;
        private string labelOverride;
        private string descriptionOverride;

        private static ThingDef[] ownerThingDefs;

        public CompProperties_ROCAQuestDocument Props => (CompProperties_ROCAQuestDocument)props;

        public static ThingDef[] OwnerThingDefs =>
            ownerThingDefs ??= DefDatabase<ThingDef>.AllDefs
                .Where(d => d.comps != null && d.comps.Any(c => typeof(CompROCAQuestDocument).IsAssignableFrom(c.compClass)))
                .ToArray();

        public float WorkAmount
        {
            get
            {
                if (workAmount < 0f)
                {
                    workAmount = Props.workAmount;
                }
                return workAmount;
            }
        }

        public void SetWorkAmount(float amount) => workAmount = Mathf.Max(1f, amount);

        public float ProgressPercent => progress / WorkAmount;
        public bool IsCompleted => isCompleted;

        public override string TransformLabel(string label) => labelOverride ?? label;
        public override string GetDescriptionPart() => descriptionOverride;

        public override void PostPostMake()
        {
            base.PostPostMake();
            InitializeText();
        }

        public override void Initialize(CompProperties props)
        {
            base.Initialize(props);
            InitializeText();
        }

        /// <summary>Rolls a document title and summary from ROCA_QuestDocumentRules, seeded per item.</summary>
        private void InitializeText()
        {
            if (labelOverride != null || ROCA_QuestDefOf.ROCA_QuestDocumentRules == null)
            {
                return;
            }
            int seed = parent.thingIDNumber;
            if (seed <= 0)
            {
                seed = parent.GetHashCode() ^ Find.TickManager.TicksGame;
            }
            Rand.PushState(seed ^ 741852963);
            try
            {
                GrammarRequest request = default;
                request.Includes.Add(ROCA_QuestDefOf.ROCA_QuestDocumentRules);
                request.Constants.Add("context", Props.contexts.NullOrEmpty() ? "supply" : Props.contexts.RandomElement());
                labelOverride = NameGenerator.GenerateName(request, rootKeyword: "docName");
                descriptionOverride = NameGenerator.GenerateName(request, rootKeyword: "docDesc");
            }
            finally
            {
                Rand.PopState();
            }
        }

        public void DoWork(float amount, Pawn worker)
        {
            if (isCompleted)
            {
                return;
            }
            progress += amount;
            if (progress >= WorkAmount)
            {
                progress = WorkAmount;
                ProcessCompleted(worker);
            }
        }

        private void ProcessCompleted(Pawn worker)
        {
            if (isCompleted)
            {
                return;
            }
            isCompleted = true;
            if (parent.questTags != null)
            {
                QuestUtility.SendQuestTargetSignals(parent.questTags, "Processed", parent.Named("SUBJECT"), worker.Named("ACTIVATOR"));
                parent.questTags.Clear();
            }
            parent.Destroy(DestroyMode.Vanish);
        }

        public override void PostSplitOff(Thing piece)
        {
            base.PostSplitOff(piece);
            if (parent.questTags != null && piece.questTags == null)
            {
                piece.questTags = new List<string>(parent.questTags);
            }
            CompROCAQuestDocument comp = piece.TryGetComp<CompROCAQuestDocument>();
            if (comp != null)
            {
                comp.workAmount = workAmount;
                comp.labelOverride = labelOverride;
                comp.descriptionOverride = descriptionOverride;
            }
        }

        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            base.PostDestroy(mode, previousMap);
            // Processed documents clear their tags first, so only real losses get here.
            if (mode != DestroyMode.QuestLogic && parent.questTags != null && parent.questTags.Count > 0)
            {
                QuestUtility.SendQuestTargetSignals(parent.questTags, "Destroyed", parent.Named("SUBJECT"));
            }
        }

        public override bool AllowStackWith(Thing other) => false;

        public override string CompInspectStringExtra()
        {
            if (isCompleted)
            {
                return "ROCA_Document_Completed".Translate();
            }
            // Stored in ticks; shown in vanilla work units (ticks ÷ 60), like bills and construction.
            return "ROCA_Document_Progress".Translate() + ": " + progress.ToStringWorkAmount() + " / " + WorkAmount.ToStringWorkAmount();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref progress, "progress", 0f);
            Scribe_Values.Look(ref isCompleted, "isCompleted", false);
            Scribe_Values.Look(ref workAmount, "workAmount", -1f);
            Scribe_Values.Look(ref labelOverride, "labelOverride");
            Scribe_Values.Look(ref descriptionOverride, "descriptionOverride");
        }
    }

    /// <summary>Carries a document to a research bench and works on it there.</summary>
    public class JobDriver_ROCAProcessDocument : JobDriver
    {
        /// <summary>Same segment length as vanilla research: the job ends so the pawn re-checks priorities.</summary>
        private const int JobEndInterval = 4000;

        private Thing TargetDoc => job.GetTarget(TargetIndex.A).Thing;
        private Thing TargetBench => job.GetTarget(TargetIndex.B).Thing;
        private CompROCAQuestDocument Doc => TargetDoc?.TryGetComp<CompROCAQuestDocument>();

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetDoc, job, 10, 1, null, errorOnFailed)
                && pawn.Reserve(TargetBench, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedNullOrForbidden(TargetIndex.A);
            this.FailOnDespawnedNullOrForbidden(TargetIndex.B);
            this.FailOn(() => Doc == null || Doc.IsCompleted);

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch).FailOnSomeonePhysicallyInteracting(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.InteractionCell).FailOnDespawnedNullOrForbidden(TargetIndex.B);

            Toil work = ToilMaker.MakeToil("ROCA_ProcessDocument");
            work.tickAction = () =>
            {
                pawn.rotationTracker.FaceTarget(TargetBench);
                Doc.DoWork(pawn.GetStatValue(StatDefOf.ResearchSpeed), pawn);
                pawn.skills?.Learn(SkillDefOf.Intellectual, 0.1f);
                if (Doc.IsCompleted)
                {
                    ReadyForNextToil();
                }
            };
            work.FailOnCannotTouch(TargetIndex.B, PathEndMode.InteractionCell);
            work.WithEffect(EffecterDefOf.Research, TargetIndex.B);
            work.WithProgressBar(TargetIndex.A, () => Doc?.ProgressPercent ?? 0f, false, -0.5f);
            // Normal work runs in segments (progress stays on the document); a forced job runs to completion.
            if (job.playerForced)
            {
                work.defaultCompleteMode = ToilCompleteMode.Never;
            }
            else
            {
                work.defaultCompleteMode = ToilCompleteMode.Delay;
                work.defaultDuration = JobEndInterval;
            }
            work.activeSkill = () => SkillDefOf.Intellectual;
            yield return work;

            // Leave it by the bench, so the next segment picks the same document back up.
            yield return Toils_General.Do(() =>
            {
                if (pawn.carryTracker.CarriedThing != null)
                {
                    pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out _);
                }
            });
        }
    }

    public class WorkGiver_ROCAProcessDocument : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.ClosestTouch;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            return CompROCAQuestDocument.OwnerThingDefs.Where(d => d.alwaysHaulable).SelectMany(pawn.Map.listerThings.ThingsOfDef);
        }

        public override bool ShouldSkip(Pawn pawn, bool forced = false)
        {
            foreach (ThingDef d in CompROCAQuestDocument.OwnerThingDefs)
            {
                if (pawn.Map.listerThings.ThingsOfDef(d).Count > 0)
                {
                    return false;
                }
            }
            return true;
        }

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (t.IsForbidden(pawn) || !pawn.CanReserve(t, 10, 1, null, forced))
            {
                return false;
            }
            CompROCAQuestDocument comp = t.TryGetComp<CompROCAQuestDocument>();
            return comp != null && !comp.IsCompleted && FindBench(pawn) != null;
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            Thing bench = FindBench(pawn);
            if (bench == null)
            {
                return null;
            }
            Job job = JobMaker.MakeJob(ROCA_QuestDefOf.ROCA_ProcessQuestDocument, t, bench);
            job.count = 1;
            return job;
        }

        private static Thing FindBench(Pawn pawn)
        {
            return GenClosest.ClosestThingReachable(pawn.Position, pawn.Map,
                ThingRequest.ForGroup(ThingRequestGroup.BuildingArtificial), PathEndMode.InteractionCell, TraverseParms.For(pawn),
                validator: t => t is Building_ResearchBench && !t.IsForbidden(pawn) && pawn.CanReserve(t));
        }
    }
}
