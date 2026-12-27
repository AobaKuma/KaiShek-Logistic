using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Put on a flammable TerrainDef, or on a TerrainTemplateDef for all its colours: a fire on it gives off tox gas for as long as the floor burns.
    /// On a flammable ThingDef: so does every fire in a cell the thing covers, also while it is packed up.
    /// </summary>
    public class ModExtension_ToxicWhenBurning : DefModExtension
    {
        /// <summary>Gas from a fire of size 1 at every check (150 ticks). 255 fills one cell.</summary>
        public float gasPerFire = 80f;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors())
            {
                yield return e;
            }
            if (gasPerFire <= 0f)
            {
                yield return "gasPerFire must be above 0";
            }
        }
    }

    public static class ToxicFloors
    {
        /// <summary>
        /// The game makes a floor for every structure colour out of a TerrainTemplateDef (TerrainDefGenerator_Carpet), but leaves its mod
        /// extensions behind. That happens before this assembly can patch it, so they are handed on afterwards, once at startup.
        /// </summary>
        public static void CopyToColours()
        {
            foreach (TerrainTemplateDef template in DefDatabase<TerrainTemplateDef>.AllDefs)
            {
                ModExtension_ToxicWhenBurning ext = template.GetModExtension<ModExtension_ToxicWhenBurning>();
                if (ext == null)
                {
                    continue;
                }
                foreach (ColorDef color in DefDatabase<ColorDef>.AllDefs.Where(c => c.colorType == ColorType.Structure))
                {
                    TerrainDef floor = DefDatabase<TerrainDef>.GetNamedSilentFail(template.defName + color.defName.Replace("Structure_", ""));
                    if (floor != null && !floor.HasModExtension<ModExtension_ToxicWhenBurning>())
                    {
                        (floor.modExtensions ??= new List<DefModExtension>()).Add(ext);
                    }
                }
            }
        }
    }

    public static class ToxicFumes
    {
        /// <summary>
        /// Tox gas at a cell. The game only has tox gas with Biotech; without it, whoever is near and in the same room breathes the fumes.
        /// </summary>
        public static void Release(IntVec3 at, Map map, int amount)
        {
            if (amount <= 0)
            {
                return;
            }
            if (ModsConfig.BiotechActive)
            {
                GasUtility.AddGas(at, map, GasType.ToxGas, amount);
                return;
            }
            float radius = Mathf.Clamp(Mathf.Sqrt(amount / 40f), 1.9f, 8.9f);
            Room room = at.GetRoom(map);
            foreach (Pawn p in GenRadial.RadialDistinctThingsAround(at, map, radius, true).OfType<Pawn>().ToList())
            {
                if (p.GetRoom() == room)
                {
                    ToxicUtility.DoPawnToxicDamage(p);
                }
            }
        }
    }
}

namespace ROCALogistic.HarmonyPatches
{
    /// <summary>Fires do their work every 150 ticks here; a fire attached to a pawn or a thing (parent) does not burn the floor or what stands there.</summary>
    [HarmonyPatch(typeof(Fire), "DoComplexCalcs")]
    public static class Patch_ToxicWhenBurning
    {
        public static void Postfix(Fire __instance)
        {
            if (__instance.parent != null || !__instance.Spawned)
            {
                return;
            }
            Map map = __instance.Map;
            IntVec3 at = __instance.Position;
            ModExtension_ToxicWhenBurning ext = at.GetTerrain(map).GetModExtension<ModExtension_ToxicWhenBurning>();
            float gas = ext != null && at.TerrainFlammableNow(map) ? ext.gasPerFire : 0f;
            foreach (Thing t in at.GetThingList(map))
            {
                gas += t.GetInnerIfMinified()?.def.GetModExtension<ModExtension_ToxicWhenBurning>()?.gasPerFire ?? 0f;
            }
            if (gas > 0f)
            {
                ToxicFumes.Release(at, map, GenMath.RoundRandom(gas * __instance.fireSize));
            }
        }
    }
}
