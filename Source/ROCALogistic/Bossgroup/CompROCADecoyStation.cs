using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ROCALogistic
{
    public class CompProperties_ROCADecoyStation : CompProperties
    {
        public JobDef job;
        public int operateTicks = 900;
        [NoTranslate] public string iconPath;

        public CompProperties_ROCADecoyStation()
        {
            compClass = typeof(CompROCADecoyStation);
        }
    }

    /// <summary>
    /// The decoy station: a soldier keys up a false unit, the boss group that hunts such targets comes for it, and the
    /// station is spent. One building for every stage; research decides which targets it can imitate.
    /// </summary>
    public class CompROCADecoyStation : ThingComp
    {
        /// <summary>What the operator on the way was told to broadcast.</summary>
        private BossgroupDef selected;

        public CompProperties_ROCADecoyStation Props => (CompProperties_ROCADecoyStation)props;

        public BossgroupDef Selected => selected;

        public AcceptanceReport CanBroadcast(BossgroupDef def)
        {
            if (def == null || !parent.Spawned)
            {
                return false;
            }
            if (!parent.Map.IsPlayerHome)
            {
                return "ROCA_Boss_NotHome".Translate();
            }
            AcceptanceReport call = ROCABossgroups.CanCall(def);
            if (!call.Accepted)
            {
                return call;
            }
            if (parent.TryGetComp<CompPowerTrader>() is CompPowerTrader power && !power.PowerOn)
            {
                return "NoPower".Translate();
            }
            return true;
        }

        public AcceptanceReport CanOperate(Pawn p, BossgroupDef def)
        {
            AcceptanceReport broadcast = CanBroadcast(def);
            if (!broadcast.Accepted)
            {
                return broadcast;
            }
            if (!p.IsColonistPlayerControlled || !p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))
            {
                return "Incapable".Translate();
            }
            if (!p.CanReach(parent, PathEndMode.InteractionCell, Danger.Deadly))
            {
                return "NoPath".Translate();
            }
            if (!p.CanReserve(parent))
            {
                return "Reserved".Translate();
            }
            return true;
        }

        private static string OptionLabel(BossgroupDef def) => "ROCA_Boss_Option".Translate(def.LabelCap, def.boss.kindDef.label);

        private static FloatMenuOption Option(BossgroupDef def, AcceptanceReport report, System.Action action)
        {
            string label = OptionLabel(def);
            return report.Accepted ? new FloatMenuOption(label, action) : new FloatMenuOption(label + " (" + report.Reason + ")", null);
        }

        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn selPawn)
        {
            if (!selPawn.IsColonistPlayerControlled)
            {
                yield break;
            }
            foreach (BossgroupDef def in ROCABossgroups.All)
            {
                FloatMenuOption option = Option(def, CanOperate(selPawn, def), () => Confirm(selPawn, def));
                yield return option.Disabled ? option : FloatMenuUtility.DecoratePrioritizedTask(option, selPawn, parent);
            }
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (parent.Faction != Faction.OfPlayer)
            {
                yield break;
            }
            yield return new Command_Action
            {
                defaultLabel = "ROCA_Boss_Command".Translate(),
                defaultDesc = "ROCA_Boss_CommandDesc".Translate(),
                icon = Props.iconPath.NullOrEmpty() ? parent.def.uiIcon : ContentFinder<Texture2D>.Get(Props.iconPath),
                action = () => Find.WindowStack.Add(new FloatMenu(ROCABossgroups.All.Select(def => Option(def, CanBroadcast(def), () => ChooseOperator(def))).ToList()))
            };
        }

        private void ChooseOperator(BossgroupDef def)
        {
            Find.Targeter.BeginTargeting(TargetingParameters.ForColonist(), t =>
            {
                AcceptanceReport report = t.Pawn == null ? (AcceptanceReport)false : CanOperate(t.Pawn, def);
                if (report.Accepted)
                {
                    Confirm(t.Pawn, def);
                }
                else if (!report.Reason.NullOrEmpty())
                {
                    Messages.Message(report.Reason.CapitalizeFirst(), t.Pawn, MessageTypeDefOf.RejectInput, false);
                }
            });
        }

        public string ConfirmText(BossgroupDef def)
        {
            string text = "ROCA_Boss_Confirm".Translate(def.LabelCap, ROCABossgroups.EnemyFaction?.NameColored ?? "", def.GetWaveDescription(ROCABossgroups.WaveFor(def)), def.rewardDef.label);
            if (ROCABossgroups.Repeating(def))
            {
                text += "\n\n" + "ROCA_Boss_ConfirmAnalyzed".Translate(def.rewardDef.label);
            }
            return text;
        }

        private void Confirm(Pawn p, BossgroupDef def)
        {
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(ConfirmText(def), () => Order(p, def), destructive: true));
        }

        public void Order(Pawn p, BossgroupDef def)
        {
            if (CanOperate(p, def).Accepted)
            {
                selected = def;
                p.jobs.TryTakeOrderedJob(JobMaker.MakeJob(Props.job, parent), JobTag.Misc);
            }
        }

        /// <summary>Sends the call and uses up the station.</summary>
        public void Broadcast()
        {
            BossgroupDef def = selected;
            if (!CanBroadcast(def).Accepted)
            {
                return;
            }
            Map map = parent.Map;
            int wave = ROCABossgroups.WaveFor(def);
            WorldComponent_ROCAProgression.Get?.Notify_BossgroupCalled(def);
            FleckMaker.ThrowSmoke(parent.DrawPos, map, 2f);
            FleckMaker.ThrowMicroSparks(parent.DrawPos, map);
            parent.Destroy();
            def.Worker.Resolve(map, wave);
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Defs.Look(ref selected, "selected");
        }
    }

    public class JobDriver_ROCAOperateDecoy : JobDriver
    {
        private CompROCADecoyStation Station => TargetThingA?.TryGetComp<CompROCADecoyStation>();

        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Station == null || !Station.CanBroadcast(Station.Selected).Accepted);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);
            int ticks = Station?.Props.operateTicks ?? 900;
            Toil operate = Toils_General.WaitWith(TargetIndex.A, ticks, useProgressBar: true, face: TargetIndex.A);
            operate.FailOnCannotTouch(TargetIndex.A, PathEndMode.InteractionCell);
            yield return operate;
            yield return Toils_General.Do(() => Station?.Broadcast());
        }
    }
}
