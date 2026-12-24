using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ROCALogistic
{
    /// <summary>
    /// 心戰喊話 — usable only when the player force on the map outnumbers the enemy.
    /// Hostiles within radius may break and flee (dropping their weapon), with a chance scaled
    /// by their wounds and the caster's Social skill.
    /// </summary>
    public class CompProperties_AbilitySurrender : CompProperties_AbilityEffect
    {
        public float radius = 12f;
        public float baseChance = 0.6f;

        public CompProperties_AbilitySurrender()
        {
            compClass = typeof(CompAbilityEffect_Surrender);
        }
    }

    public class CompAbilityEffect_Surrender : CompAbilityEffect
    {
        public new CompProperties_AbilitySurrender Props => (CompProperties_AbilitySurrender)props;

        // The ability casts on click with no targeting step, so the requirement shows on the button.
        public override bool GizmoDisabled(out string reason)
        {
            if (!Valid(new LocalTargetInfo(parent.pawn)))
            {
                reason = "ROCA_Surrender_Outnumbered".Translate();
                return true;
            }
            return base.GizmoDisabled(out reason);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn caster = parent.pawn;
            Map map = caster.Map;
            if (map == null)
            {
                return;
            }

            int social = caster.skills?.GetSkill(SkillDefOf.Social)?.Level ?? 0;
            float socialFactor = Mathf.Lerp(0.5f, 1.5f, Mathf.Clamp01(social / 20f));

            int count = 0;
            foreach (Pawn e in map.mapPawns.AllPawnsSpawned.ToList())
            {
                if (e.Dead || e.Downed || !e.RaceProps.Humanlike || !e.HostileTo(Faction.OfPlayer))
                {
                    continue;
                }
                if (e.Position.DistanceTo(caster.Position) > Props.radius)
                {
                    continue;
                }
                float hpPct = e.health.summaryHealth.SummaryHealthPercent;
                float chance = Mathf.Clamp01(Props.baseChance * (1f - hpPct * 0.5f) * socialFactor);
                if (!Rand.Chance(chance))
                {
                    continue;
                }
                if (e.equipment?.Primary != null)
                {
                    e.equipment.TryDropEquipment(e.equipment.Primary, out _, e.Position, forbid: false);
                }
                e.mindState?.mentalStateHandler?.TryStartMentalState(MentalStateDefOf.PanicFlee, "ROCA psy-war", forceWake: true);
                count++;
            }

            Messages.Message("ROCA_Surrender_Result".Translate(count), caster,
                count > 0 ? MessageTypeDefOf.PositiveEvent : MessageTypeDefOf.NeutralEvent, historical: false);
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest) => Valid(target);

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Pawn caster = parent.pawn;
            Map map = caster?.Map;
            if (map == null)
            {
                return false;
            }
            int allies = 0;
            int enemies = 0;
            foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
            {
                if (p.Dead || p.Downed || !p.RaceProps.Humanlike)
                {
                    continue;
                }
                if (p.Faction == Faction.OfPlayer)
                {
                    allies++;
                }
                else if (p.HostileTo(Faction.OfPlayer))
                {
                    enemies++;
                }
            }
            bool ok = allies > enemies;
            if (!ok && throwMessages)
            {
                Messages.Message("ROCA_Surrender_Outnumbered".Translate(), caster, MessageTypeDefOf.RejectInput, historical: false);
            }
            return ok;
        }
    }
}
