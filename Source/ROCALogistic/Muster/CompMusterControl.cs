using System.Collections.Generic;
using RimWorld;
using Verse;

namespace ROCALogistic
{
    public class CompProperties_MusterControl : CompProperties
    {
        public CompProperties_MusterControl()
        {
            compClass = typeof(CompMusterControl);
        }
    }

    /// <summary>
    /// Placed on the muster spot. Holds the automatic-muster switch and offers
    /// a "begin muster now" gizmo for off-schedule roll calls.
    /// </summary>
    public class CompMusterControl : ThingComp
    {
        public bool autoMuster = true;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref autoMuster, "autoMuster", defaultValue: true);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (!parent.Spawned || parent.Faction != Faction.OfPlayer || !ModsConfig.IdeologyActive)
            {
                yield break;
            }

            Precept_Ritual ritual = MorningMusterUtility.FindMusterRitual();

            var toggle = new Command_Toggle
            {
                defaultLabel = "ROCA_MusterAutoToggle".Translate(),
                defaultDesc = "ROCA_MusterAutoToggleDesc".Translate(),
                icon = TexCommand.GatherSpotActive,
                isActive = () => autoMuster,
                toggleAction = () => autoMuster = !autoMuster,
            };
            if (ritual == null)
            {
                toggle.Disable("ROCA_MusterNoPrecept".Translate());
            }
            yield return toggle;

            var startNow = new Command_Action
            {
                defaultLabel = "ROCA_MusterNow".Translate(),
                defaultDesc = "ROCA_MusterNowDesc".Translate(),
                icon = TexCommand.SquadAttack,
                action = () => ritual?.ShowRitualBeginWindow(parent),
            };
            if (ritual == null)
            {
                startNow.Disable("ROCA_MusterNoPrecept".Translate());
            }
            else
            {
                string reason = ritual.behavior?.CanStartRitualNow(parent, ritual);
                if (!reason.NullOrEmpty())
                {
                    startNow.Disable(reason);
                }
            }
            yield return startNow;
        }

        public override string CompInspectStringExtra()
        {
            if (!ModsConfig.IdeologyActive)
            {
                return null;
            }
            if (MorningMusterUtility.FindMusterRitual() == null)
            {
                return "ROCA_MusterNoPrecept".Translate();
            }
            return (autoMuster ? "ROCA_MusterModeAuto" : "ROCA_MusterModeManual").Translate();
        }
    }
}
