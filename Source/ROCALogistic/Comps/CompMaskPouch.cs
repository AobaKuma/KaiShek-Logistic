using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Carried protective-mask pouch (面具攜行袋 T3-75).
    /// Worn on the Belt layer. Gives the wearer a toggle to deploy/stow a gas mask.
    /// While deployed it keeps <see cref="CompProperties_MaskPouch.hediffDef"/> on the wearer
    /// (rendered on the head, grants toxic protection). Reconciles every tick interval so the
    /// hediff is removed if the pouch is dropped, transferred, or stowed - preventing a "ghost"
    /// mask or wearing two masks at once.
    /// </summary>
    public class CompMaskPouch : ThingComp
    {
        private bool deployed;
        private int ticksUntilDeployed = -1;
        private Pawn appliedTo;

        public CompProperties_MaskPouch Props => (CompProperties_MaskPouch)props;

        private Apparel ParentApparel => parent as Apparel;
        private Pawn Wearer => ParentApparel?.Wearer;

        private static ApparelLayerDef FaceLayer => DefDatabase<ApparelLayerDef>.GetNamedSilentFail("ROCA_HeadOnSkin");

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref deployed, "deployed", false);
            Scribe_Values.Look(ref ticksUntilDeployed, "ticksUntilDeployed", -1);
            Scribe_References.Look(ref appliedTo, "appliedTo");
        }

        public override void CompTick()
        {
            base.CompTick();
            if (ticksUntilDeployed >= 0 || parent.IsHashIntervalTick(30))
            {
                Reconcile();
            }
        }

        private void Reconcile()
        {
            Pawn wearer = Wearer;

            // Mask must always follow the current wearer only.
            if (appliedTo != null && appliedTo != wearer)
            {
                RemoveHediffFrom(appliedTo);
                appliedTo = null;
            }

            if (!deployed || wearer == null)
            {
                if (appliedTo != null)
                {
                    RemoveHediffFrom(appliedTo);
                    appliedTo = null;
                }
                return;
            }

            if (ticksUntilDeployed > 0)
            {
                ticksUntilDeployed--;
                return;
            }

            ticksUntilDeployed = -1;
            if (GetHediff(wearer) == null)
            {
                wearer.health.AddHediff(Props.hediffDef);
            }
            appliedTo = wearer;
        }

        private Hediff GetHediff(Pawn p) => p?.health?.hediffSet?.GetFirstHediffOfDef(Props.hediffDef);

        private void RemoveHediffFrom(Pawn p)
        {
            Hediff h = GetHediff(p);
            if (h != null)
            {
                p.health.RemoveHediff(h);
            }
        }

        private bool WearerHasConflictingMask(Pawn pawn)
        {
            ApparelLayerDef layer = FaceLayer;
            if (layer == null || pawn?.apparel == null)
            {
                return false;
            }
            foreach (Apparel a in pawn.apparel.WornApparel)
            {
                if (a == parent)
                {
                    continue;
                }
                if (a.def.apparel?.layers != null && a.def.apparel.layers.Contains(layer))
                {
                    return true;
                }
            }
            return false;
        }

        private void SetDeployed(bool value)
        {
            if (value)
            {
                Pawn wearer = Wearer;
                if (wearer != null && WearerHasConflictingMask(wearer))
                {
                    Messages.Message("ROCA_MaskPouch_Conflict".Translate(wearer.LabelShortCap),
                        wearer, MessageTypeDefOf.RejectInput, historical: false);
                    return;
                }
                deployed = true;
                ticksUntilDeployed = Mathf.RoundToInt(Props.deploySeconds * 60f);
            }
            else
            {
                deployed = false;
                ticksUntilDeployed = -1;
                if (appliedTo != null)
                {
                    RemoveHediffFrom(appliedTo);
                    appliedTo = null;
                }
            }
        }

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

            bool donning = deployed && ticksUntilDeployed > 0;
            string label = deployed ? "ROCA_MaskPouch_Stow".Translate() : "ROCA_MaskPouch_Deploy".Translate();
            yield return new Command_Toggle
            {
                defaultLabel = label,
                defaultDesc = donning
                    ? "ROCA_MaskPouch_Donning".Translate((ticksUntilDeployed / 60f).ToString("0.0"))
                    : "ROCA_MaskPouch_Desc".Translate(),
                icon = parent.def.uiIcon,
                isActive = () => deployed,
                toggleAction = () => SetDeployed(!deployed),
            };
        }
    }
}
