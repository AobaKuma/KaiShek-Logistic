using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace ROCALogistic
{
    /// <summary>
    /// Worn radio set. Provides a mobile comms menu (gizmo) and, via the trade-beacon
    /// Harmony patch, makes goods near the wearer tradeable. See <see cref="HarmonyPatches.Patch_MobileTradeBeacon"/>.
    /// </summary>
    public class CompRadioBackpack : ThingComp
    {
        public CompProperties_RadioBackpack Props => (CompProperties_RadioBackpack)props;

        private Apparel ParentApparel => parent as Apparel;
        public Pawn Wearer => ParentApparel?.Wearer;

        public float TradeBeaconRadius => Props.tradeBeaconRadius;

        /// <summary>
        /// FFF electronic warfare: an active jammer on the map blocks all comms, field radios included
        /// (FFF already disables comms consoles the same way). False when FFF's EW feature is off.
        /// </summary>
        public static bool CommsJammed(Map map) => Fortified.MapComponent_EWControl.For(map)?.CommsJammed == true;

        public override IEnumerable<Gizmo> CompGetWornGizmosExtra()
        {
            foreach (Gizmo g in base.CompGetWornGizmosExtra())
            {
                yield return g;
            }

            Pawn wearer = Wearer;
            if (wearer == null || !wearer.IsColonistPlayerControlled)
            {
                yield break;
            }

            Command_Action cmd = new Command_Action
            {
                defaultLabel = "ROCA_Radio_OpenComms".Translate(),
                defaultDesc = "ROCA_Radio_OpenCommsDesc".Translate(),
                icon = parent.def.uiIcon,
                action = () => OpenComms(wearer),
            };
            if (CommsJammed(wearer.MapHeld))
            {
                cmd.Disable("ROCA_Radio_Jammed".Translate());
            }
            yield return cmd;
        }

        private void OpenComms(Pawn pawn)
        {
            if (pawn.Map == null)
            {
                Messages.Message("ROCA_Radio_NoSignal".Translate(), pawn, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            if (!pawn.health.capacities.CapableOf(PawnCapacityDefOf.Talking))
            {
                Messages.Message("ROCA_Radio_CannotTalk".Translate(pawn.LabelShortCap), pawn, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            List<ICommunicable> targets = pawn.Map.passingShipManager.passingShips.Cast<ICommunicable>()
                .Concat(Find.FactionManager.AllFactionsVisibleInViewOrder
                    .Where(f => !f.temporary && !f.IsPlayer)
                    .Cast<ICommunicable>())
                .ToList();
            // The hidden Defense Mobilization Command is reachable by field radio too.
            Faction dmc = WorldComponent_DMC.Get?.Faction;
            if (dmc != null)
            {
                targets.Add(dmc);
            }

            if (targets.Count == 0)
            {
                Messages.Message("ROCA_Radio_NoTargets".Translate(), pawn, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            List<FloatMenuOption> options = new List<FloatMenuOption>();
            foreach (ICommunicable target in targets)
            {
                ICommunicable localTarget = target;
                options.Add(new FloatMenuOption(localTarget.GetCallLabel(), () => localTarget.TryOpenComms(pawn)));
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }
    }
}
