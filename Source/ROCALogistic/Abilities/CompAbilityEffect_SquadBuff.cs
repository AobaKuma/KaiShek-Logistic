using RimWorld;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Shared squad-wide buff effect for 火力援護 (fire support) and 衝鋒前進 (charge).
    /// Applies <see cref="hediffDef"/> to living allies within <see cref="radius"/> of the caster.
    /// Requires at least one squadmate nearby.
    /// </summary>
    public class CompProperties_AbilitySquadBuff : CompProperties_AbilityEffect
    {
        public HediffDef hediffDef;
        public float radius = 9.9f;
        public int durationTicks = 10000;
        public bool includeCaster = true;
        public bool requireSquadmate = true;

        public CompProperties_AbilitySquadBuff()
        {
            compClass = typeof(CompAbilityEffect_SquadBuff);
        }
    }

    public class CompAbilityEffect_SquadBuff : CompAbilityEffect
    {
        public new CompProperties_AbilitySquadBuff Props => (CompProperties_AbilitySquadBuff)props;

        // The ability casts on click with no targeting step, so the requirement shows on the button.
        public override bool GizmoDisabled(out string reason)
        {
            if (!Valid(new LocalTargetInfo(parent.pawn)))
            {
                reason = "ROCA_Squad_NoMates".Translate();
                return true;
            }
            return base.GizmoDisabled(out reason);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn caster = parent.pawn;
            foreach (Pawn p in ROCAAbilityUtil.NearbyAllies(caster, Props.radius, Props.includeCaster))
            {
                if (Props.hediffDef != null)
                {
                    ROCAAbilityUtil.GiveOrRefreshHediff(p, Props.hediffDef, Props.durationTicks);
                }
            }
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest) => Valid(target);

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!Props.requireSquadmate)
            {
                return true;
            }
            Pawn caster = parent.pawn;
            foreach (Pawn _ in ROCAAbilityUtil.NearbyAllies(caster, Props.radius, includeCaster: false))
            {
                return true;
            }
            if (throwMessages)
            {
                Messages.Message("ROCA_Squad_NoMates".Translate(), caster, MessageTypeDefOf.RejectInput, historical: false);
            }
            return false;
        }
    }
}
