using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace ROCALogistic
{
    /// <summary>The great bronze that falls from the sky (Anomaly only): what gathers around it when it awakens, and what comes when it is called.</summary>
    public class CompProperties_LivingBronze : CompProperties_Obelisk
    {
        public PawnKindDef guardKind;
        public PawnKindDef guardAllyKind;

        // Awakened: the raid points buy living bronzes. The great one stays where it is.
        public float raidPointsFactor = 0.85f;
        public IntRange raidGuards = new IntRange(2, 24);

        // Called by the player.
        public float allyPointsFactor = 0.35f;
        public FloatRange allyPoints = new FloatRange(300f, 2500f);
        public IntRange allyGuards = new IntRange(2, 12);
        public int allyTicks = 30000;

        public CompProperties_LivingBronze()
        {
            compClass = typeof(CompLivingBronze);
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string e in base.ConfigErrors(parentDef)) { yield return e; }
            if (guardKind == null || guardAllyKind == null)
            {
                yield return "CompProperties_LivingBronze needs both pawn kinds.";
            }
        }
    }

    /// <summary>
    /// Works like a vanilla obelisk: activity rises when it is neglected or damaged, suppression lowers it, study unlocks notes.
    /// At full activity bronzes appear around it one by one and attack the colony, then it falls asleep again and its activity starts over.
    /// </summary>
    public class CompLivingBronze : CompObelisk
    {
        private int guardsLeft;
        private int nextRiseTick;
        private Lord lord;

        public new CompProperties_LivingBronze Props => (CompProperties_LivingBronze)props;

        // Studying and suppressing have no side effect: nothing comes unless the player calls it.
        protected override float InteractionEffectChanceMTBDays => float.PositiveInfinity;

        public override void OnActivityActivated()
        {
            base.OnActivityActivated();
            warmupComplete = false;       // it may be set from the time before
            if (parent.Map == null)
            {
                return;
            }
            float points = StorytellerUtility.DefaultThreatPointsNow(parent.Map) * Props.raidPointsFactor;
            guardsLeft = GuardsFor(points, Props.guardKind, Props.raidGuards);
            Find.LetterStack.ReceiveLetter("ROCA_BronzeAwakens_Label".Translate(), "ROCA_BronzeAwakens_Text".Translate(), LetterDefOf.ThreatBig, parent);
        }

        public override void CompTick()
        {
            base.CompTick();
            if (!activated || !warmupComplete || !parent.Spawned || Find.TickManager.TicksGame < nextRiseTick)
            {
                return;
            }
            if (guardsLeft > 0)
            {
                guardsLeft--;
                nextRiseTick = Find.TickManager.TicksGame + Rand.RangeInclusive(15, 60);
                EffecterDefOf.ObeliskSpark.Spawn(parent.Position, parent.Map).Cleanup();
                JoinAssault(SpawnBronze(Props.guardKind, Faction.OfEntities, parent.Map));
            }
            else
            {
                FallAsleep();
            }
        }

        /// <summary>All of them are out: the great bronze stays where it is, and its activity rises from nothing again.</summary>
        private void FallAsleep()
        {
            activated = false;
            ActivityComp.EnterPassiveState();
        }

        /// <summary>The player calls the bronzes: they fight for the colony by themselves and go back when nobody is left to fight.</summary>
        public override void TriggerInteractionEffect(Pawn interactor, bool triggeredByPlayer = false)
        {
            lastInteractionEffectTick = Find.TickManager.TicksGame;
            Map map = parent.Map;
            float points = Props.allyPoints.ClampToRange(StorytellerUtility.DefaultThreatPointsNow(map) * Props.allyPointsFactor);
            int until = Find.TickManager.TicksGame + Props.allyTicks;
            List<Pawn> allies = new List<Pawn>();
            for (int i = GuardsFor(points, Props.guardAllyKind, Props.allyGuards); i > 0; i--)
            {
                allies.Add(SpawnBronze(Props.guardAllyKind, Faction.OfPlayer, map));
            }
            foreach (Pawn ally in allies)
            {
                ally.GetComp<CompLivingBronzeBody>().StayUntil(until);
            }
            EffecterDefOf.ObeliskSpark.Spawn(parent.Position, map).Cleanup();
            Find.LetterStack.ReceiveLetter("ROCA_BronzeCalled_Label".Translate(),
                "ROCA_BronzeCalled_Text".Translate(interactor.Named("PAWN"), allies.Count.Named("COUNT"), Props.allyTicks.ToStringTicksToPeriod().Named("TIME")),
                LetterDefOf.PositiveEvent, allies);
        }

        private static int GuardsFor(float points, PawnKindDef kind, IntRange limits)
        {
            return Mathf.Clamp(Mathf.FloorToInt(points / kind.combatPower), limits.min, limits.max);
        }

        /// <summary>One bronze beside the great one, where it can walk away from it.</summary>
        private Pawn SpawnBronze(PawnKindDef kind, Faction faction, Map map)
        {
            if (!CellFinder.TryFindRandomCellNear(parent.Position, map, 9, c => c.Standable(map) && !c.Fogged(map) && map.reachability.CanReach(c, parent, PathEndMode.Touch, TraverseParms.For(TraverseMode.PassDoors)), out IntVec3 cell, 200))
            {
                cell = CellFinder.RandomClosewalkCellNear(parent.Position, map, 9);
            }
            Pawn bronze = PawnGenerator.GeneratePawn(kind, faction);
            GenSpawn.Spawn(bronze, cell, map, Rot4.South);
            EffecterDefOf.Skip_ExitNoDelay.Spawn(cell, map).Cleanup();
            return bronze;
        }

        private void JoinAssault(Pawn bronze) => AssaultLord(bronze.Map).AddPawn(bronze);

        private Lord AssaultLord(Map map)
        {
            // The lord goes away with its last pawn, so it may have to be made again.
            if (lord == null || !map.lordManager.lords.Contains(lord))
            {
                lord = LordMaker.MakeNewLord(Faction.OfEntities, new LordJob_AssaultColony(Faction.OfEntities, canKidnap: false, canTimeoutOrFlee: false, sappers: false, useAvoidGridSmart: false, canSteal: false), map);
            }
            return lord;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref guardsLeft, "guardsLeft", 0);
            Scribe_Values.Look(ref nextRiseTick, "nextRiseTick", 0);
            Scribe_References.Look(ref lord, "assaultLord");
        }
    }

    /// <summary>Calls the bronzes. Vanilla's trigger opens at the second study note; this one needs the whole study.</summary>
    public class CompBronzeSummonInteractor : CompObeliskTriggerInteractor
    {
        private CompLivingBronze Bronze => parent.GetComp<CompLivingBronze>();

        public override AcceptanceReport CanInteract(Pawn activateBy = null, bool checkOptionalItems = true)
        {
            if (!Bronze.StudyFinished)
            {
                return false;
            }
            AcceptanceReport report = base.CanInteract(activateBy, checkOptionalItems);
            // With nobody to fight they would turn around at once, and the call would be spent for nothing.
            if (report.Accepted && parent.Spawned && !GenHostility.AnyHostileActiveThreatToPlayer(parent.Map))
            {
                return "ROCA_BronzeNoEnemies".Translate();
            }
            return report;
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            return Bronze.StudyFinished ? base.CompGetGizmosExtra() : new Gizmo[0];
        }

        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn selPawn)
        {
            return Bronze.StudyFinished ? base.CompFloatMenuOptions(selPawn) : new FloatMenuOption[0];
        }
    }
}
