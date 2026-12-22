using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ROCALogistic
{
    // ====================================================================== 扛箱搬運 (DESIGN_LogisticsQuest.md §3.4)
    //
    // A storage crate is moved whole: the player gives it a move order (a target spot, or the cargo lifter), a hauler
    // walks to it, shoulders it, and carries it there at a speed set by the crate's mass against the hauler's body
    // size. If the job is interrupted, the crate is set back down as a building next to the hauler rather than left
    // lying around as a 1×1 item. (Vanilla uninstall/reinstall still works; this is the quicker route.)

    [DefOf]
    public static class ROCA_CarryDefOf
    {
        public static JobDef ROCA_CarryCrate;

        static ROCA_CarryDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(ROCA_CarryDefOf));
        }
    }

    public static class ROCACrateCarry
    {
        /// <summary>Ticks to shoulder or set down a crate.</summary>
        public const int HandleTicks = 90;

        private static List<ThingDef> crateDefs;

        public static List<ThingDef> CrateDefs => crateDefs ??= DefDatabase<ThingDef>.AllDefs
            .Where(d => d.HasComp(typeof(CompROCAStoredCargo))).ToList();

        public static Thing Inner(Thing t) => t is MinifiedThing m ? m.InnerThing : t;

        public static bool IsCrate(Thing t) => Inner(t)?.TryGetComp<CompROCAStoredCargo>() != null;

        /// <summary>Move speed multiplier for a pawn carrying a crate: heavy crates slow small haulers more.</summary>
        public static float SpeedFactor(Pawn pawn)
        {
            Thing carried = pawn?.carryTracker?.CarriedThing;
            if (carried == null || !IsCrate(carried))
            {
                return 1f;
            }
            float mass = Inner(carried).GetStatValue(StatDefOf.Mass);
            return Mathf.Clamp(1f - 0.0065f * mass / Mathf.Max(0.3f, pawn.BodySize), 0.3f, 1f);
        }

        /// <summary>Whether a crate of this size can be set down here: walkable, no other building, blueprint or pawn in the way.</summary>
        public static bool FootprintFree(Map map, IntVec3 cell, Rot4 rot, IntVec2 size, Thing ignore = null, Pawn ignorePawn = null)
        {
            foreach (IntVec3 c in GenAdj.OccupiedRect(cell, rot, size))
            {
                if (!c.InBounds(map) || !c.Walkable(map) || c.Fogged(map))
                {
                    return false;
                }
                foreach (Thing t in c.GetThingList(map))
                {
                    if (t == ignore || t == ignorePawn)
                    {
                        continue;
                    }
                    if (t is Pawn || t.def.category == ThingCategory.Building || t.def.IsBlueprint || t.def.IsFrame)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        /// <summary>Sets the crate down as a building at the nearest spot it fits, or drops it uninstalled if none does.</summary>
        public static void PlaceNear(Thing crate, IntVec3 near, Rot4 rot, Map map, Pawn carrier = null)
        {
            foreach (IntVec3 c in GenRadial.RadialCellsAround(near, 8f, true))
            {
                if (FootprintFree(map, c, rot, crate.def.size, ignorePawn: null)
                    && (carrier == null || !GenAdj.OccupiedRect(c, rot, crate.def.size).Contains(carrier.Position)))
                {
                    GenSpawn.Spawn(crate, c, map, rot);
                    return;
                }
            }
            GenPlace.TryPlaceThing(crate.MakeMinified(), near, map, ThingPlaceMode.Near);
        }
    }

    /// <summary>Slows a pawn carrying a storage crate (patched into MoveSpeed).</summary>
    public class StatPart_ROCACarriedCargo : StatPart
    {
        public override void TransformValue(StatRequest req, ref float val)
        {
            if (req.HasThing && req.Thing is Pawn pawn)
            {
                val *= ROCACrateCarry.SpeedFactor(pawn);
            }
        }

        public override string ExplanationPart(StatRequest req)
        {
            if (req.HasThing && req.Thing is Pawn pawn)
            {
                float f = ROCACrateCarry.SpeedFactor(pawn);
                if (f < 1f)
                {
                    return "ROCA_Carry_StatPart".Translate() + ": x" + f.ToStringPercent();
                }
            }
            return null;
        }
    }

    public class WorkGiver_ROCACarryCrate : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override Danger MaxPathDanger(Pawn pawn) => Danger.Deadly;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            foreach (ThingDef d in ROCACrateCarry.CrateDefs)
            {
                foreach (Thing t in pawn.Map.listerThings.ThingsOfDef(d))
                {
                    if (t.TryGetComp<CompROCAStoredCargo>()?.HasMoveOrder == true)
                    {
                        yield return t;
                    }
                }
            }
        }

        public override bool ShouldSkip(Pawn pawn, bool forced = false) => !PotentialWorkThingsGlobal(pawn).Any();

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            CompROCAStoredCargo comp = t.TryGetComp<CompROCAStoredCargo>();
            if (comp == null || !comp.HasMoveOrder || t.IsForbidden(pawn) || !pawn.CanReserve(t, 1, -1, null, forced))
            {
                return false;
            }
            if (comp.moveOnto != null)
            {
                return comp.moveOnto.Spawned && pawn.CanReach(comp.moveOnto, PathEndMode.Touch, Danger.Deadly);
            }
            return ROCACrateCarry.FootprintFree(t.Map, comp.moveCell, comp.moveRot, t.def.size, t)
                && pawn.CanReach(comp.moveCell, PathEndMode.Touch, Danger.Deadly);
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            CompROCAStoredCargo comp = t.TryGetComp<CompROCAStoredCargo>();
            Job job = JobMaker.MakeJob(ROCA_CarryDefOf.ROCA_CarryCrate, t, comp.moveOnto != null ? (LocalTargetInfo)comp.moveOnto : comp.moveCell);
            job.count = 1;
            return job;
        }
    }

    public class JobDriver_ROCACarryCrate : JobDriver
    {
        private Rot4 rot;

        private Thing Crate => job.GetTarget(TargetIndex.A).Thing;
        private CompROCAStoredCargo Comp => Crate?.TryGetComp<CompROCAStoredCargo>();
        private bool OntoLifter => job.GetTarget(TargetIndex.B).HasThing;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(Crate, job, 1, -1, null, errorOnFailed);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref rot, "rot");
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            AddFinishAction(condition =>
            {
                // Interrupted while carrying: set the crate down where we are, as a building.
                if (pawn.carryTracker?.CarriedThing is MinifiedThing m && ROCACrateCarry.IsCrate(m) && pawn.Spawned)
                {
                    Thing inner = m.InnerThing;
                    pawn.carryTracker.innerContainer.Remove(m);
                    m.GetDirectlyHeldThings().Remove(inner);
                    m.Destroy();
                    ROCACrateCarry.PlaceNear(inner, pawn.Position, rot, pawn.Map, pawn);
                }
            });

            Toil gotoCrate = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            gotoCrate.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            gotoCrate.FailOn(() => Comp == null || !Comp.HasMoveOrder);
            yield return gotoCrate;

            Toil shoulder = Toils_General.Wait(ROCACrateCarry.HandleTicks, TargetIndex.A);
            shoulder.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            shoulder.WithProgressBarToilDelay(TargetIndex.A);
            yield return shoulder;

            Toil pickUp = ToilMaker.MakeToil("ROCA_ShoulderCrate");
            pickUp.initAction = () =>
            {
                Thing crate = Crate;
                rot = Comp.moveOnto == null ? Comp.moveRot : crate.Rotation;
                IntVec3 from = crate.Position;
                Rot4 fromRot = crate.Rotation;
                MinifiedThing m = crate.MakeMinified();
                if (m == null)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                if (!pawn.carryTracker.innerContainer.TryAdd(m))
                {
                    m.GetDirectlyHeldThings().Remove(crate);
                    m.Destroy();
                    ROCACrateCarry.PlaceNear(crate, from, fromRot, pawn.Map, pawn);
                    EndJobWith(JobCondition.Incompletable);
                }
            };
            yield return pickUp;

            if (OntoLifter)
            {
                Toil gotoLifter = Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);
                gotoLifter.FailOnDespawnedNullOrForbidden(TargetIndex.B);
                yield return gotoLifter;
            }
            else
            {
                Toil gotoSpot = ToilMaker.MakeToil("ROCA_GotoCrateSpot");
                gotoSpot.initAction = () =>
                {
                    IntVec3 dest = job.GetTarget(TargetIndex.B).Cell;
                    CellRect rect = GenAdj.OccupiedRect(dest, rot, Crate.def.size);
                    IntVec3 stand = rect.ExpandedBy(1).EdgeCells
                        .Where(c => c.InBounds(pawn.Map) && c.Standable(pawn.Map) && pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly))
                        .OrderBy(c => c.DistanceToSquared(pawn.Position)).FirstOrFallback(IntVec3.Invalid);
                    if (!stand.IsValid)
                    {
                        EndJobWith(JobCondition.Incompletable);
                        return;
                    }
                    pawn.pather.StartPath(stand, PathEndMode.OnCell);
                };
                gotoSpot.defaultCompleteMode = ToilCompleteMode.PatherArrival;
                yield return gotoSpot;
            }

            Toil setDown = Toils_General.Wait(ROCACrateCarry.HandleTicks);
            setDown.WithProgressBarToilDelay(TargetIndex.B);
            yield return setDown;

            Toil place = ToilMaker.MakeToil("ROCA_SetDownCrate");
            place.initAction = () =>
            {
                if (!(pawn.carryTracker.CarriedThing is MinifiedThing m) || !ROCACrateCarry.IsCrate(m))
                {
                    return;
                }
                Thing inner = m.InnerThing;
                CompROCAStoredCargo comp = inner.TryGetComp<CompROCAStoredCargo>();
                if (OntoLifter)
                {
                    Thing lifter = job.GetTarget(TargetIndex.B).Thing;
                    CompROCASupplyRequest pod = lifter.TryGetComp<CompROCASupplyRequest>();
                    if (pod == null || !pawn.carryTracker.innerContainer.TryTransferToContainer(m, pod.GetDirectlyHeldThings()))
                    {
                        return; // the finish action sets it down here
                    }
                }
                else
                {
                    pawn.carryTracker.innerContainer.Remove(m);
                    m.GetDirectlyHeldThings().Remove(inner);
                    m.Destroy();
                    IntVec3 dest = job.GetTarget(TargetIndex.B).Cell;
                    if (ROCACrateCarry.FootprintFree(pawn.Map, dest, rot, inner.def.size, ignorePawn: null)
                        && !GenAdj.OccupiedRect(dest, rot, inner.def.size).Contains(pawn.Position))
                    {
                        GenSpawn.Spawn(inner, dest, pawn.Map, rot);
                    }
                    else
                    {
                        ROCACrateCarry.PlaceNear(inner, dest, rot, pawn.Map, pawn);
                    }
                }
                comp?.CancelMove();
            };
            yield return place;
        }
    }
}
