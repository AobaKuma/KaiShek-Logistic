using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>On an apparel def: moves the wearer's head and body, so a pilot sits in the cockpit of the frame drawn around them.</summary>
    public class PilotOffsetExt : DefModExtension
    {
        public DrawData drawData;
    }

    /// <summary>Added to the head and body nodes of the humanlike render tree (1.7/Exosuit/Patches/ROCA_Avenger_Pilot.xml).</summary>
    public class PawnRenderSubWorker_PilotOffset : PawnRenderSubWorker
    {
        public override void TransformOffset(PawnRenderNode node, PawnDrawParms parms, ref Vector3 offset, ref Vector3 pivot)
        {
            List<Apparel> worn = parms.pawn.apparel?.WornApparel;
            if (worn == null) { return; }
            for (int i = 0; i < worn.Count; i++)
            {
                PilotOffsetExt ext = worn[i].def.GetModExtension<PilotOffsetExt>();
                if (ext?.drawData != null)
                {
                    offset += ext.drawData.OffsetForRot(parms.facing);
                    return;
                }
            }
        }
    }
}
