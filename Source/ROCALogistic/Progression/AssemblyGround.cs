using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>Hides the building from the architect menu until the colony has at least one soldier.</summary>
    public class PlaceWorker_RequiresSoldier : PlaceWorker
    {
        public override bool IsBuildDesignatorVisible(BuildableDef def) => ROCARankUtil.AllSoldiers().Any();
    }

    public class CompProperties_AssemblyGround : CompProperties
    {
        public CompProperties_AssemblyGround()
        {
            compClass = typeof(CompAssemblyGround);
        }
    }

    /// <summary>
    /// The assembly ground (集合場): personnel orders for every soldier on the map are issued here -
    /// promotion, promotion ceremonies (held on the ground itself) and discharge.
    /// </summary>
    public class CompAssemblyGround : ThingComp
    {
        // Eligibility checks are quadratic in the number of soldiers and gizmos are rebuilt every frame.
        // Real time, not ticks: the counts must also refresh while paused.
        private const float RecountSeconds = 0.5f;

        private float nextRecount;
        private int soldierCount;
        private int eligibleCount;
        private int ceremonyCount;

        private void Recount()
        {
            if (Time.realtimeSinceStartup < nextRecount)
            {
                return;
            }
            nextRecount = Time.realtimeSinceStartup + RecountSeconds;
            List<ROCARankUtil.EligiblePromotion> eligible = ROCARankUtil.EligiblePromotions(parent.Map);
            soldierCount = ROCARankUtil.SoldiersOn(parent.Map).Count();
            eligibleCount = eligible.Select(e => e.pawn).Distinct().Count();
            ceremonyCount = eligible.Count(e => e.route == ROCARankUtil.PromotionRoute.Ceremony);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (!parent.Spawned || parent.Faction != Faction.OfPlayer)
            {
                yield break;
            }
            Recount();

            Command_Action promote = new Command_Action
            {
                defaultLabel = "ROCA_Promote".Translate() + (eligibleCount > 0 ? " (" + eligibleCount + ")" : ""),
                defaultDesc = "ROCA_PromoteDesc".Translate(),
                icon = ROCARankUtil.PromoteIcon,
                action = () => ROCARankUtil.OpenPromotionRoster(parent),
            };
            Command_Action ceremony = new Command_Action
            {
                defaultLabel = "ROCA_Ceremony_Gizmo".Translate() + (ceremonyCount > 0 ? " (" + ceremonyCount + ")" : ""),
                defaultDesc = "ROCA_Ceremony_GizmoDesc".Translate(),
                icon = ROCARankUtil.CeremonyIcon,
                action = () => ROCARankUtil.OpenCeremonyMenu(parent),
            };
            Command_Action discharge = new Command_Action
            {
                defaultLabel = "ROCA_Discharge".Translate(),
                defaultDesc = "ROCA_DischargeDesc".Translate(),
                icon = ROCARankUtil.DischargeIcon,
                action = () => ROCARankUtil.OpenDischargeMenu(parent),
            };
            if (soldierCount == 0)
            {
                string reason = "ROCA_Assembly_NoSoldiers".Translate();
                promote.Disable(reason);
                ceremony.Disable(reason);
                discharge.Disable(reason);
            }
            else if (ceremonyCount == 0)
            {
                ceremony.Disable("ROCA_Ceremony_NoCandidates".Translate());
            }
            yield return promote;
            yield return ceremony;
            yield return discharge;
            foreach (QuestPart_ROCAConferral conferral in ROCAConferralUtil.Ongoing())
            {
                if (conferral.OfficerWaiting && conferral.officer.Map == parent.Map)
                {
                    yield return conferral.BeginCommand();
                }
            }
        }
    }
}
