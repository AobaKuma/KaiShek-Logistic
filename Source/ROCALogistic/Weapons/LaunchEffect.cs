using System.Collections.Generic;
using System.Reflection;
using Fortified;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// What a heavy weapon throws out each time it fires, on the weapon's def (or on the ability that fires).
    /// On the weapon and not on the projectile (CompProperties_ProjectileEffecter), because Combat Extended's projectiles cannot carry that comp.
    /// </summary>
    public class LaunchEffectExtension : DefModExtension
    {
        /// <summary>Flame and smoke, at the breech.</summary>
        public EffecterDef blast;
        /// <summary>Kicked up around the shooter; nothing on floors and water.</summary>
        public EffecterDef dust;
        /// <summary>Cells from the middle of the weapon's picture back to the breech. Negative: in front, at the muzzle.</summary>
        public float breech;
        public float scale = 1f;
    }

    [HarmonyPatch]
    public static class Patch_LaunchEffect
    {
        // The effecters take their direction and distances from a cell this far along the line of fire, so they look the same at every range.
        private const float AimLength = 40f;
        // PawnRenderUtility draws a held gun this far in front of the pawn.
        private const float HeldDistance = 0.4f;

        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Verb_LaunchProjectile), "TryCastShot");
            yield return AccessTools.Method(typeof(Verb_CastAbility), "TryCastShot");
            if (AccessTools.TypeByName("CombatExtended.Verb_LaunchProjectileCE") is { } ce)
            {
                yield return AccessTools.Method(ce, "TryCastShot");
            }
        }

        public static void Postfix(Verb __instance, bool __result)
        {
            if (!__result || __instance.Caster is not { Spawned: true } caster) { return; }
            ThingWithComps weapon = __instance.EquipmentSource;
            Def source = __instance is IAbilityVerb { Ability: { } ability } ? ability.def : weapon?.def;
            if (source?.GetModExtension<LaunchEffectExtension>() is { } effect)
            {
                Play(effect, caster, weapon, __instance.CurrentTarget.CenterVector3);
            }
        }

        private static void Play(LaunchEffectExtension effect, Thing caster, Thing weapon, Vector3 target)
        {
            Vector3 aim = (target - caster.DrawPos).Yto0().normalized;
            if (aim == Vector3.zero) { return; }
            TargetInfo from = new TargetInfo(caster.Position, caster.Map);
            TargetInfo to = new TargetInfo(caster.Position + (aim * AimLength).ToIntVec3(), caster.Map);
            Trigger(effect.blast, from, to, effect.scale, WeaponPos(caster, weapon, aim) - aim * effect.breech - from.CenterVector3);
            TerrainDef ground = caster.Position.GetTerrain(caster.Map);
            if (!ground.IsFloor && !ground.IsWater)
            {
                Trigger(effect.dust, from, to, effect.scale, Vector3.zero);
            }
        }

        private static void Trigger(EffecterDef def, TargetInfo from, TargetInfo to, float scale, Vector3 offset)
        {
            if (def == null) { return; }
            Effecter effecter = def.Spawn();
            effecter.scale = scale;
            effecter.offset = offset.Yto0();
            effecter.Trigger(from, to);
            effecter.Cleanup();
        }

        private static Vector3 WeaponPos(Thing caster, Thing weapon, Vector3 aim)
        {
            if (caster is not Pawn pawn || weapon is null or Apparel) { return caster.DrawPos; }
            return pawn.TryGetComp<CompVehicleWeapon>() is { } mount ? pawn.DrawPos + mount.GetOffsetByRot() : pawn.DrawPos + aim * HeldDistance;
        }
    }
}
