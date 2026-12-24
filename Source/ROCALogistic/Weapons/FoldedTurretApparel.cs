using System.Collections.Generic;
using Fortified;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>On a worn folded turret (<see cref="Apparel_FoldedTurret"/>): the building it is set up as.</summary>
    public class ModExtension_FoldedTurret : DefModExtension
    {
        public ThingDef turret;

        public override IEnumerable<string> ConfigErrors()
        {
            if (turret?.GetCompProperties<CompProperties_FoldIntoApparel>() == null)
            {
                yield return nameof(ModExtension_FoldedTurret) + " needs a turret with " + nameof(CompProperties_FoldIntoApparel);
            }
        }
    }

    /// <summary>On the turret: what it becomes when a soldier picks it up.</summary>
    public class CompProperties_FoldIntoApparel : CompProperties_UseEffect
    {
        public ThingDef apparel;

        public CompProperties_FoldIntoApparel()
        {
            compClass = typeof(CompFoldIntoApparel);
        }
    }

    /// <summary>
    /// The wearable counterpart of FFF's CompMinifyToInventory: picking the turret up puts it on the soldier.
    /// It goes into the inventory instead when that would cost them something they already wear.
    /// </summary>
    public class CompFoldIntoApparel : CompUseEffect
    {
        public ThingDef ApparelDef => ((CompProperties_FoldIntoApparel)props).apparel;

        public override AcceptanceReport CanBeUsedBy(Pawn p) => CompMinifyToInventory.CanPickUp(parent, p);

        public override void DoEffect(Pawn usedBy)
        {
            if (!parent.Spawned || !CanBeUsedBy(usedBy).Accepted)
            {
                return;
            }
            IntVec3 spot = parent.Position;
            Map map = parent.Map;
            Apparel_FoldedTurret folded = Apparel_FoldedTurret.Fold(parent, ApparelDef);
            if (usedBy.apparel != null && EquipmentUtility.CanEquip(folded, usedBy) && ApparelUtility.HasPartsToWear(usedBy, folded.def)
                && usedBy.apparel.CanWearWithoutDroppingAnything(folded.def))
            {
                usedBy.apparel.Wear(folded, dropReplacedApparel: false);
                usedBy.outfits?.forcedHandler.SetForced(folded, true); // an order, so an outfit policy does not take it off again
            }
            else if (usedBy.inventory?.innerContainer.TryAdd(folded) != true)
            {
                GenPlace.TryPlaceThing(folded, spot, map, ThingPlaceMode.Near);
            }
        }
    }

    /// <summary>
    /// A folded turret worn like any other gear. FFF's own folded turrets are MinifiedThings, which can be held or stowed but never worn.
    /// This keeps the turret itself inside, with its loaded round, and hands it to a <see cref="MinifiedThingDeployable"/>
    /// to be set up, so the button and the rules are FFF's. Condition and paint are the apparel's while it is folded.
    /// </summary>
    public class Apparel_FoldedTurret : Apparel, IGizmoGiver
    {
        private Building turret; // null until it has been set up once

        public ThingDef TurretDef => def.GetModExtension<ModExtension_FoldedTurret>().turret;

        public static Apparel_FoldedTurret Fold(ThingWithComps building, ThingDef apparelDef)
        {
            Apparel_FoldedTurret folded = (Apparel_FoldedTurret)ThingMaker.MakeThing(apparelDef);
            building.DeSpawnOrDeselect();
            folded.turret = (Building)building;
            folded.HitPoints = Rescale(building, folded);
            CopyPaint(building, folded);
            return folded;
        }

        private static int Rescale(Thing from, Thing to) =>
            Mathf.Clamp(Mathf.RoundToInt((float)from.HitPoints / from.MaxHitPoints * to.MaxHitPoints), 1, to.MaxHitPoints);

        private static void CopyPaint(ThingWithComps from, ThingWithComps to)
        {
            if (from.GetComp<CompPaintable>() is not { } a || to.GetComp<CompPaintable>() is not { } b)
            {
                return;
            }
            b.color1 = a.color1;
            b.color2 = a.color2;
            b.color3 = a.color3;
            b.camoDef = a.camoDef;
            b.brightness = a.brightness;
            b.initialized = true; // the faction's colours do not replace it when it is set up
            b.Notify_ColorChanged();
        }

        /// <summary>From the back or, as FFF looks for it there, from the inventory.</summary>
        public Gizmo GetGizmoForPawn(Pawn pawn)
        {
            if (!DeployUtility.CanOperateDeployable(pawn))
            {
                return null;
            }
            Command_Target command = new Command_Target
            {
                defaultLabel = "ROCA_SetUpTurret".Translate(TurretDef.label),
                defaultDesc = "ROCA_SetUpTurretDesc".Translate(),
                icon = TurretDef.uiIcon,
                targetingParams = DeployUtility.TargetParam(pawn),
                action = target => Deploy(target.Cell, pawn)
            };
            if (!pawn.Drafted)
            {
                command.Disable("FFF.DisabledUndrafted".Translate());
            }
            return command;
        }

        public override IEnumerable<Gizmo> GetWornGizmos()
        {
            foreach (Gizmo g in base.GetWornGizmos())
            {
                yield return g;
            }
            if (Wearer is { IsColonistPlayerControlled: true } pawn && Find.Selector.SingleSelectedThing == pawn && GetGizmoForPawn(pawn) is { } deploy)
            {
                yield return deploy;
            }
        }

        /// <summary>Sets it up on the cell next to the pawn, who then mans it.</summary>
        public bool Deploy(IntVec3 cell, Pawn pawn)
        {
            if (Destroyed || pawn?.Map == null)
            {
                return false;
            }
            turret ??= (Building)ThingMaker.MakeThing(TurretDef);
            turret.HitPoints = Rescale(this, turret);
            CopyPaint(this, turret);
            MinifiedThingDeployable packed = (MinifiedThingDeployable)ThingMaker.MakeThing(ROCA_FoldedTurret_DefOf.FFF_MinifiedTurret);
            packed.InnerThing = turret;
            if (!packed.Deploy(cell, pawn))
            {
                packed.GetDirectlyHeldThings().Remove(turret);
                packed.Destroy();
                return false;
            }
            turret = null;
            Destroy();
            return true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref turret, "turret");
        }
    }

    [DefOf]
    public static class ROCA_FoldedTurret_DefOf
    {
        public static ThingDef FFF_MinifiedTurret;

        static ROCA_FoldedTurret_DefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(ROCA_FoldedTurret_DefOf));
    }
}
