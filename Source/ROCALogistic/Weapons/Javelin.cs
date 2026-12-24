using System.Collections.Generic;
using Fortified;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// The Javelin launcher: FFF's portable missile launcher without its anti-air button, since the round is for ground targets only.
    /// Firing itself is <see cref="Verb_LaunchManPortableLoiter"/>: the missile climbs off the map and dives back on the target.
    /// XML: CompProperties_ManPortableSAM with this as compClass.
    /// </summary>
    public class CompJavelinLauncher : CompManPortableSAM
    {
        public override IEnumerable<Gizmo> CompGetWornGizmosExtra()
        {
            string antiAir = "FFF.ManPortableSAM.Fire".Translate();
            foreach (Gizmo g in base.CompGetWornGizmosExtra())
            {
                if (g is Command_Action c && c.defaultLabel == antiAir)
                {
                    continue;
                }
                yield return g;
            }
        }
    }

    /// <summary>
    /// A rising missile drawn at the same moment as its flame. FFF's flame trails the missile by one to two ticks, which opens a gap
    /// once a small missile gets fast. The effects read the pose at the start of each tick, so the last two of those are kept and drawn between.
    /// </summary>
    public class Projectile_MissileLaunchSynced : Projectile_MissileLaunch
    {
        private bool hasPose, drawing;
        private Vector3 lastPos, thisPos;
        private float lastNose, thisNose;

        protected override void Tick()
        {
            GetLaunchPose(out Vector3 pos, out float nose);
            lastPos = hasPose ? thisPos : pos;
            lastNose = hasPose ? thisNose : nose;
            thisPos = pos;
            thisNose = nose;
            hasPose = true;
            base.Tick();
        }

        /// <summary>Where the missile is drawn, which is not quite where it is: see the class.</summary>
        public void DrawnPose(out Vector3 pos, out float nose)
        {
            if (!hasPose)
            {
                GetLaunchPose(out pos, out nose);
                return;
            }
            float alpha = TickInterpolation.Alpha;
            pos = Vector3.Lerp(lastPos, thisPos, alpha);
            nose = Mathf.LerpAngle(lastNose, thisNose, alpha);
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            drawing = true;
            try
            {
                base.DrawAt(drawLoc, flip);
            }
            finally
            {
                drawing = false;
            }
        }

        protected sealed override void GetDrawPositionAndRotation(ref Vector3 drawLoc, out float extraRotation)
        {
            if (drawing && hasPose)
            {
                DrawnPose(out drawLoc, out float nose);
                extraRotation = nose - Rotation.AsAngle;
                return;
            }
            GetFlightPose(ref drawLoc, out extraRotation);
        }

        protected virtual void GetFlightPose(ref Vector3 drawLoc, out float extraRotation) => base.GetDrawPositionAndRotation(ref drawLoc, out extraRotation);
    }

    /// <summary>
    /// The Javelin on its way up. FFF's own ascent is made for vehicle launchers: it leaves along one of the four facings, with a nose angle
    /// that does not match the way it moves. This one is thrown out towards the target, lights its motor, pulls up and climbs off the top
    /// of the screen. It always moves where its nose points, so the missile, its flame and its smoke stay in one line.
    /// </summary>
    public class Projectile_JavelinLaunch : Projectile_MissileLaunchSynced
    {
        /// <summary>Ticks until the motor lights: delayTicks of the launch effect in the def.</summary>
        private const int Ignition = 14;
        private const int PullUpStart = 10, PullUpTicks = 38;
        /// <summary>How far the nose is already raised as it leaves the tube (part of the whole turn), and how far the climb leans to the target (degrees).</summary>
        private const float FirstRaise = 0.12f, ClimbLean = 20f;
        private const float MuzzleDistance = 0.9f;

        private int poseTick = -1;
        private Vector3 posePos;
        private float poseNose, poseStart;

        /// <summary>Compass direction of the target, 0 = north.</summary>
        private float TargetHeading
        {
            get
            {
                if (reentry != null && reentry.aimCell.IsValid && reentry.aimCell != Position)
                {
                    return (reentry.aimCell - Position).ToVector3().AngleFlat();
                }
                return angle;
            }
        }

        private static float SpeedAt(int tick)
        {
            if (tick < Ignition)
            {
                return Mathf.Lerp(0.15f, 0.05f, (float)tick / Ignition);
            }
            float burn = tick - Ignition;
            return 0.05f + 0.011f * burn + 0.0001f * burn * burn;
        }

        private void UpdatePose()
        {
            int now = TicksToImpact;
            float start = TargetHeading;
            if (poseTick == now && poseStart == start)
            {
                return;
            }
            float climb = ClimbLean * Mathf.Sin(start * Mathf.Deg2Rad), turn = Mathf.DeltaAngle(start, climb);
            Vector3 pos = this.TrueCenter() + Vector3Utility.HorizontalVectorFromAngle(start) * MuzzleDistance;
            float nose = start + turn * FirstRaise;
            for (int i = 1; i <= now; i++)
            {
                nose = start + turn * Mathf.Lerp(FirstRaise, 1f, Mathf.SmoothStep(0f, 1f, (float)(i - PullUpStart) / PullUpTicks));
                pos += Vector3Utility.HorizontalVectorFromAngle(nose) * SpeedAt(i);
            }
            poseTick = now;
            poseStart = start;
            posePos = pos;
            poseNose = nose;
        }

        public override Vector3 DrawPos
        {
            get
            {
                UpdatePose();
                return posePos;
            }
        }

        protected override void GetFlightPose(ref Vector3 drawLoc, out float extraRotation)
        {
            UpdatePose();
            drawLoc = posePos;
            extraRotation = poseNose - Rotation.AsAngle;
        }
    }

    /// <summary>
    /// The jet of a shaped charge: after the blast, one hit on the largest creature at the impact point, or else on the building there.
    /// </summary>
    public class WarheadEffect_ShapedCharge : WarheadEffect
    {
        public DamageDef damageDef;
        public int damageAmount = 100;
        /// <summary>Vanilla scale; with CE use FortifiedCE.ModExtension_CEExplosion.directArmorPenetration on the warhead.</summary>
        public float armorPenetration = 1f;
        public float radius = 1.5f;

        public override string EffectDescription(float N) => "ROCA_WarheadShapedCharge".Translate(damageAmount, damageDef.label);

        public override void Apply(MissileImpactContext context)
        {
            if (context.Map == null || !context.Center.InBounds(context.Map))
            {
                return;
            }
            if (Victim(context.Center, context.Map) is { } victim)
            {
                MissileDirectDamage.Apply(victim, new DamageInfo(damageDef, damageAmount,
                    MissileExplosion.DirectArmorPenetration(armorPenetration, damageDef), -1f, context.Instigator), context.Center);
            }
        }

        private Thing Victim(IntVec3 center, Map map)
        {
            Pawn best = null;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, radius, true))
            {
                if (!cell.InBounds(map))
                {
                    continue;
                }
                foreach (Thing t in cell.GetThingList(map))
                {
                    if (t is Pawn { Dead: false } p && (best == null || p.BodySize > best.BodySize))
                    {
                        best = p;
                    }
                }
            }
            return best ?? (Thing)center.GetEdifice(map);
        }

        public override IEnumerable<string> ConfigErrors(MissilePartDef parent)
        {
            if (damageDef == null)
            {
                yield return parent.defName + ": " + nameof(WarheadEffect_ShapedCharge) + " needs a damageDef";
            }
        }
    }
}
