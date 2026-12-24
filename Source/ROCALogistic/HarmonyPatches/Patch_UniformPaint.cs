using System.Collections.Generic;
using Fortified;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// On a <see cref="PawnKindDef"/>: the FFF paint its generated pawns get on the listed apparel.
    /// FFF applies its paint presets to a pawn or building by faction, never to what a pawn wears.
    /// </summary>
    public class ModExtension_UniformPaint : DefModExtension
    {
        /// <summary>Only the colours, camo and brightness set directly on the def are used, not its options list.</summary>
        public FFF_FactionPaintDef paint;

        public List<ThingDef> apparel = new List<ThingDef>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors())
            {
                yield return error;
            }
            if (paint == null)
            {
                yield return nameof(ModExtension_UniformPaint) + " has no paint";
            }
            if (apparel.NullOrEmpty())
            {
                yield return nameof(ModExtension_UniformPaint) + " lists no apparel";
            }
        }

        public void ApplyTo(Pawn pawn)
        {
            if (paint == null || apparel == null || pawn.apparel == null)
            {
                return;
            }
            foreach (Apparel worn in pawn.apparel.WornApparel)
            {
                if (apparel.Contains(worn.def))
                {
                    Apply(paint, worn);
                }
            }
        }

        /// <summary>Paints one item; does nothing without a paint or on an item that cannot be painted.</summary>
        public static void Apply(FFF_FactionPaintDef paint, Thing thing)
        {
            if (paint == null || thing.TryGetComp<CompPaintable>() is not { } comp)
            {
                return;
            }
            comp.color1 = paint.color1.ToColor;
            comp.color2 = paint.color2.ToColor;
            comp.color3 = paint.color3.ToColor;
            comp.camoDef = paint.camoDef;
            comp.brightness = paint.brightness;
            comp.Notify_ColorChanged();
        }
    }
}

namespace ROCALogistic.HarmonyPatches
{
    [HarmonyPatch(typeof(PawnApparelGenerator), nameof(PawnApparelGenerator.GenerateStartingApparelFor))]
    public static class Patch_UniformPaint
    {
        public static void Postfix(Pawn pawn)
        {
            pawn.kindDef?.GetModExtension<ModExtension_UniformPaint>()?.ApplyTo(pawn);
        }
    }
}
