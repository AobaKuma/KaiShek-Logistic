using HarmonyLib;
using RimWorld;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Severity levels of the night-vision hediff, matching the minSeverity of its stages and render nodes:
    /// stowed (nothing drawn), worn (goggles drawn) and active (worn in the dark: glow drawn, stat bonus applies).
    /// </summary>
    public class HediffCompProperties_NightVision : HediffCompProperties
    {
        public float stowedSeverity = 0.1f;
        public float wornSeverity = 0.5f;
        public float activeSeverity = 1f;

        /// <summary>Active while the light at the wearer's cell is below this.</summary>
        public float maxGlow = 0.5f;

        public HediffCompProperties_NightVision()
        {
            compClass = typeof(HediffComp_NightVision);
        }
    }

    /// <summary>Puts the goggles on while the wearer is drafted and switches them on in the dark.</summary>
    public class HediffComp_NightVision : HediffComp
    {
        public HediffCompProperties_NightVision Props => (HediffCompProperties_NightVision)props;

        /// <summary>Only the player drafts pawns; anyone else wears the goggles while on combat duty.</summary>
        private bool ShouldWear => Pawn.Spawned && !Pawn.Dead
            && (Pawn.Faction == Faction.OfPlayerSilentFail ? Pawn.Drafted : PawnRenderUtility.CarryWeaponOpenly(Pawn));

        public override void CompPostPostAdd(DamageInfo? dinfo) => Refresh();

        public override void CompPostTickInterval(ref float severityAdjustment, int delta) => Refresh();

        public override void Notify_PawnKilled() => SetSeverity(Props.stowedSeverity);

        public void Refresh()
        {
            SetSeverity(!ShouldWear ? Props.stowedSeverity
                : Pawn.Map.glowGrid.GroundGlowAt(Pawn.Position) < Props.maxGlow ? Props.activeSeverity
                : Props.wornSeverity);
        }

        private void SetSeverity(float severity)
        {
            if (parent.Severity == severity)
            {
                return;
            }
            parent.Severity = severity;
            Pawn.Drawer.renderer.SetAllGraphicsDirty();
        }
    }

    /// <summary>A hediff render node drawn only while the hediff's severity is at least <see cref="minSeverity"/>.</summary>
    public class PawnRenderNodeProperties_HediffSeverity : PawnRenderNodeProperties
    {
        public float minSeverity;

        public PawnRenderNodeProperties_HediffSeverity()
        {
            workerClass = typeof(PawnRenderNodeWorker_HediffSeverity);
        }
    }

    public class PawnRenderNodeWorker_HediffSeverity : PawnRenderNodeWorker_Hediff
    {
        public override bool CanDrawNow(PawnRenderNode node, PawnDrawParms parms)
        {
            return node.hediff != null
                && node.hediff.Severity >= ((PawnRenderNodeProperties_HediffSeverity)node.Props).minSeverity
                && base.CanDrawNow(node, parms);
        }
    }

    /// <summary>Refreshes at once, so drafting while paused shows the goggles without waiting for a tick.</summary>
    [HarmonyPatch(typeof(Pawn_DraftController), nameof(Pawn_DraftController.Drafted), MethodType.Setter)]
    public static class Patch_Drafted_NightVision
    {
        public static void Postfix(Pawn_DraftController __instance)
        {
            if (__instance.pawn?.health?.hediffSet?.hediffs == null)
            {
                return;
            }
            foreach (Hediff hediff in __instance.pawn.health.hediffSet.hediffs)
            {
                if (hediff.TryGetComp<HediffComp_NightVision>() is { } comp)
                {
                    comp.Refresh();
                    return;
                }
            }
        }
    }
}
