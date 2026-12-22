using System.Collections.Generic;
using RimWorld;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Shared helpers for the ROCA abilities (squad buffs, hediff refresh, etc.).
    /// </summary>
    public static class ROCAAbilityUtil
    {
        /// <summary>Living, non-downed pawns of the caster's faction within radius.</summary>
        public static IEnumerable<Pawn> NearbyAllies(Pawn caster, float radius, bool includeCaster)
        {
            if (caster?.Map == null)
            {
                yield break;
            }
            foreach (Pawn p in caster.Map.mapPawns.SpawnedPawnsInFaction(caster.Faction))
            {
                if (p == caster && !includeCaster)
                {
                    continue;
                }
                if (p.Dead || p.Downed)
                {
                    continue;
                }
                if (p.Position.DistanceTo(caster.Position) <= radius)
                {
                    yield return p;
                }
            }
        }

        /// <summary>Add the hediff if absent, then (re)set its disappear timer if it has one.</summary>
        public static void GiveOrRefreshHediff(Pawn p, HediffDef def, int disappearTicks)
        {
            if (p?.health == null)
            {
                return;
            }
            Hediff h = p.health.hediffSet.GetFirstHediffOfDef(def);
            if (h == null)
            {
                h = p.health.AddHediff(def);
            }
            HediffComp_Disappears dis = h.TryGetComp<HediffComp_Disappears>();
            if (dis != null)
            {
                dis.ticksToDisappear = disappearTicks;
            }
        }
    }
}
