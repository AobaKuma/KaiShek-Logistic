using Fortified;
using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Body of a mech whose kind has swimmingGraphicData: the game swaps to that picture on water cells, as it does for swimming animals.
    /// Fortified only paints the land picture, so the swimming one takes the mech's paint here.
    /// </summary>
    public class PawnRenderNode_SwimmingMechBody : PawnRenderNode_AnimalPart_Body
    {
        public PawnRenderNode_SwimmingMechBody(Pawn pawn, PawnRenderNodeProperties props, PawnRenderTree tree) : base(pawn, props, tree) { }

        protected override IEnumerable<(GraphicStateDef state, Graphic graphic)> StateGraphicsFor(Pawn pawn)
        {
            CompPaintable paint = pawn.TryGetComp<CompPaintable>();
            foreach ((GraphicStateDef state, Graphic graphic) in base.StateGraphicsFor(pawn))
            {
                bool painted = state == GraphicStateDefOf.Swimming && graphic != null && paint != null && !paint.IsBlank;
                yield return (state, painted ? paint.PaintGraphic(graphic) : graphic);
            }
        }
    }

    /// <summary>
    /// The dark band along the waterline, from "[swimming texPath]Water". A layer of its own: the paint shader clips everything under half alpha.
    /// </summary>
    public class PawnRenderNode_SwimmingMechWater : PawnRenderNode_AnimalPart
    {
        /// <summary>Whether the pawn was in the water when the tree's draw requests were last collected.</summary>
        internal bool collectedInWater;

        /// <summary>The tree keeps its draw requests until the pawn turns or changes posture, so walking straight in or out of the water has to ask for new ones.</summary>
        public override bool RecacheRequested => base.RecacheRequested || tree.pawn.DrawNonHumanlikeSwimmingGraphic != collectedInWater;

        public PawnRenderNode_SwimmingMechWater(Pawn pawn, PawnRenderNodeProperties props, PawnRenderTree tree) : base(pawn, props, tree) { }

        public override Graphic GraphicFor(Pawn pawn)
        {
            GraphicData swimming = pawn.ageTracker.CurKindLifeStage.swimmingGraphicData;
            return swimming == null ? null : GraphicDatabase.Get<Graphic_Multi>(swimming.texPath + "Water", ShaderDatabase.Transparent, swimming.drawSize, Color.white);
        }
    }

    public class PawnRenderNodeWorker_SwimmingMechWater : PawnRenderNodeWorker
    {
        public override void AppendDrawRequests(PawnRenderNode node, PawnDrawParms parms, List<PawnGraphicDrawRequest> requests)
        {
            bool inWater = parms.pawn.DrawNonHumanlikeSwimmingGraphic;
            ((PawnRenderNode_SwimmingMechWater)node).collectedInWater = inWater;
            if (inWater) { base.AppendDrawRequests(node, parms, requests); }
        }
    }
}
