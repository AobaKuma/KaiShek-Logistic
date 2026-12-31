using Fortified;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>Sub-turret on a hull that several pawn kinds use at different sizes: offsets and gun are given for one size and follow the rest.</summary>
    public class PawnRenderNodeProperties_HullTurret : PawnRenderNodeProperties
    {
        /// <summary>drawSize of the body that the offsets and the weapon's drawSize were measured on.</summary>
        public float hullDrawSize = 1f;

        public float ScaleOn(Pawn pawn)
        {
            Graphic body = pawn.Drawer.renderer.BodyGraphic;
            return body == null ? 1f : body.drawSize.x / hullDrawSize;
        }
    }

    public class PawnRenderNodeWorker_HullTurret : PawnRenderNodeWorker_SubTurretGun
    {
        private static float Scale(PawnRenderNode node, PawnDrawParms parms) => ((PawnRenderNodeProperties_HullTurret)node.Props).ScaleOn(parms.pawn);

        public override Vector3 OffsetFor(PawnRenderNode node, PawnDrawParms parms, out Vector3 pivot) => base.OffsetFor(node, parms, out pivot) * Scale(node, parms);

        public override Vector3 ScaleFor(PawnRenderNode node, PawnDrawParms parms) => base.ScaleFor(node, parms) * Scale(node, parms);
    }
}
