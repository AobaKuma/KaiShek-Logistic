using System.Collections.Generic;
using System.Reflection;
using Fortified;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// One support round: a real projectile launched from the map edge, queued on FFF's GameComponent_CAS.
    /// FFF's launcher handles both vanilla projectiles and CE ProjectileCE (via its CE pipeline).
    /// </summary>
    public class AirSupportData_ROCAShell : AirSupportData_LaunchProjectile
    {
        public override void Trigger()
        {
            if (map == null || map.Disposed || projectileDef == null)
            {
                return; // map left / def removed while the round was in the air
            }
            base.Trigger();
        }
    }

    /// <summary>Scheduling math for barrage rounds that fly in from the map edge.</summary>
    public static class SupportBarrageUtility
    {
        /// <summary>Elevation the CE shot is solved for (high-angle indirect fire).</summary>
        private const float CEShotAngleDeg = 60f;

        /// <summary>Bearing (degrees, 0 = +x) the rounds come from: over the caller's head, or random if they stand on the target.</summary>
        public static float EntryBearing(IntVec3 target, IntVec3 callerPos)
        {
            Vector3 d = (callerPos - target).ToVector3();
            if (!callerPos.IsValid || d.MagnitudeHorizontalSquared() < 9f)
            {
                return Rand.Range(0f, 360f);
            }
            return Mathf.Atan2(d.z, d.x) * Mathf.Rad2Deg;
        }

        /// <summary>Where a ray from the target along <paramref name="bearing"/> leaves the map.</summary>
        public static Vector3 EdgePoint(Map map, IntVec3 target, float bearing)
        {
            Vector3 p = target.ToVector3Shifted();
            float rad = bearing * Mathf.Deg2Rad;
            float dx = Mathf.Cos(rad), dz = Mathf.Sin(rad);
            float t = float.MaxValue;
            if (Mathf.Abs(dx) > 1e-4f)
            {
                t = Mathf.Min(t, ((dx > 0f ? map.Size.x - 0.51f : 0.51f) - p.x) / dx);
            }
            if (Mathf.Abs(dz) > 1e-4f)
            {
                t = Mathf.Min(t, ((dz > 0f ? map.Size.z - 0.51f : 0.51f) - p.z) / dz);
            }
            Vector3 o = p + new Vector3(dx, 0f, dz) * Mathf.Max(0f, t);
            o.y = 0f;
            return o;
        }

        /// <summary>
        /// Queue one round so it lands at <paramref name="impactTick"/> (or as soon after as the flight allows).
        /// </summary>
        public static void ScheduleRound(ROCA_SupportDef support, Map map, Thing caller, IntVec3 impact, int impactTick, float bearing)
        {
            ThingDef proj = support?.projectileDef;
            if (proj?.projectile == null || map == null)
            {
                return;
            }
            Vector3 origin = EdgePoint(map, impact, bearing);
            float range = Mathf.Max(1f, (impact.ToVector3Shifted() - origin).MagnitudeHorizontal());

            float configuredSpeed = -1f;
            int flightTicks;
            float g = CEGravityPerWidth(proj);
            if (g > 0f)
            {
                // CE ballistic shell: pick the muzzle speed whose high-angle solution is CEShotAngleDeg,
                // so every round reaches regardless of map size; flight = R / (v cos θ).
                float theta = CEShotAngleDeg * Mathf.Deg2Rad;
                configuredSpeed = Mathf.Sqrt(g * range / Mathf.Sin(2f * theta));
                flightTicks = Mathf.CeilToInt(range / (configuredSpeed * Mathf.Cos(theta)) * GenTicks.TicksPerRealSecond);
            }
            else
            {
                flightTicks = Mathf.CeilToInt(range / Mathf.Max(0.01f, proj.projectile.speed / 100f));
            }

            int now = Find.TickManager.TicksGame;
            GameComponent_CAS.AddData(new AirSupportData_ROCAShell
            {
                projectileDef = proj,
                map = map,
                target = impact,
                origin = origin,
                configuredSpeed = configuredSpeed,
                triggerTick = Mathf.Max(now + 1, impactTick - flightTicks),
                triggerer = caller,
                triggerFaction = caller?.Faction,
            });
        }

        private static readonly Dictionary<ThingDef, float> gravityCache = new Dictionary<ThingDef, float>();

        /// <summary>CE's ProjectilePropertiesCE.GravityPerWidth (cells/s²), or -1 for a vanilla projectile. Read by reflection: no CE reference.</summary>
        private static float CEGravityPerWidth(ThingDef proj)
        {
            if (gravityCache.TryGetValue(proj, out float g))
            {
                return g;
            }
            g = -1f;
            PropertyInfo p = proj.projectile.GetType().GetProperty("GravityPerWidth");
            if (p != null && p.PropertyType == typeof(float))
            {
                g = (float)p.GetValue(proj.projectile);
            }
            gravityCache[proj] = g;
            return g;
        }
    }
}
