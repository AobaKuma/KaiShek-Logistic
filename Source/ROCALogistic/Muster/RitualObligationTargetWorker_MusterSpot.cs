using System.Collections.Generic;
using RimWorld;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Obligation target filter that only accepts the ROCA muster spot.
    /// Modelled on vanilla RitualObligationTargetWorker_AnyRitualSpot.
    /// </summary>
    public class RitualObligationTargetWorker_MusterSpot : RitualObligationTargetWorker_AnyGatherSpot
    {
        public RitualObligationTargetWorker_MusterSpot()
        {
        }

        public RitualObligationTargetWorker_MusterSpot(RitualObligationTargetFilterDef def)
            : base(def)
        {
        }

        public override IEnumerable<TargetInfo> GetTargets(RitualObligation obligation, Map map)
        {
            ThingDef spotDef = MorningMusterUtility.SpotDef;
            if (spotDef == null)
            {
                yield break;
            }
            List<Thing> spots = map.listerThings.ThingsOfDef(spotDef);
            for (int i = 0; i < spots.Count; i++)
            {
                yield return spots[i];
            }
        }

        protected override RitualTargetUseReport CanUseTargetInternal(TargetInfo target, RitualObligation obligation)
        {
            if (!target.HasThing || MorningMusterUtility.SpotDef == null)
            {
                return false;
            }
            return target.Thing.def == MorningMusterUtility.SpotDef;
        }

        public override IEnumerable<string> GetTargetInfos(RitualObligation obligation)
        {
            yield return MorningMusterUtility.SpotDef?.label ?? "muster spot";
        }
    }
}
