using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// 砲塔煙霧彈發射具：一次齊射數枚，落點排成與發射方向垂直的一列，形成一道煙幕。
    /// 玩家指定煙幕的中心；其他陣營的機體自己發射時，煙幕落在它與敵人之間。
    /// </summary>
    public class CompProperties_AbilitySmokeSalvo : CompProperties_AbilityEffect
    {
        public ThingDef projectileDef;

        /// <summary>一次齊射的枚數。</summary>
        public int count = 4;

        /// <summary>相鄰落點的間距（格）。</summary>
        public float spacing = 3f;

        /// <summary>AI：煙幕離自己最遠幾格；敵人較近時落在兩者中間。</summary>
        public float aiScreenDistance = 6f;

        /// <summary>AI：最近這段時間內受過遠程傷害才發射。</summary>
        public int aiShotWithinTicks = 600;

        /// <summary>AI：總生命低於這個比例才發射。煙幕也會妨礙自己射擊，不能一中彈就用。</summary>
        public float aiMaxHealth = 0.75f;

        public CompProperties_AbilitySmokeSalvo()
        {
            compClass = typeof(CompAbilityEffect_SmokeSalvo);
        }

        public override IEnumerable<string> ConfigErrors(AbilityDef parentDef)
        {
            foreach (string e in base.ConfigErrors(parentDef))
            {
                yield return e;
            }
            if (projectileDef?.projectile == null)
            {
                yield return "CompProperties_AbilitySmokeSalvo needs a projectileDef.";
            }
        }
    }

    public class CompAbilityEffect_SmokeSalvo : CompAbilityEffect
    {
        public new CompProperties_AbilitySmokeSalvo Props => (CompProperties_AbilitySmokeSalvo)props;

        /// <summary>每枚煙霧彈的落點。</summary>
        public IEnumerable<IntVec3> Landing(IntVec3 center)
        {
            Pawn pawn = parent.pawn;
            Vector3 middle = center.ToVector3Shifted();
            Vector3 ahead = (center - pawn.Position).ToVector3();
            if (ahead == Vector3.zero)
            {
                ahead = pawn.Rotation.FacingCell.ToVector3();
            }
            Vector3 across = ahead.normalized.RotatedBy(90f);
            for (int i = 0; i < Props.count; i++)
            {
                yield return (middle + across * ((i - (Props.count - 1) / 2f) * Props.spacing)).ToIntVec3().ClampInsideMap(pawn.Map);
            }
        }

        /// <summary>AI 的煙幕中心：自己與敵人之間。</summary>
        private IntVec3 ScreenCell(LocalTargetInfo target)
        {
            Pawn pawn = parent.pawn;
            Thing enemy = pawn.mindState.enemyTarget is { Spawned: true } t ? t : target.Thing;
            Vector3 toEnemy = enemy == null || enemy == pawn ? pawn.Rotation.FacingCell.ToVector3() * 2f * Props.aiScreenDistance : (enemy.Position - pawn.Position).ToVector3();
            return (pawn.Position.ToVector3Shifted() + toEnemy.normalized * Mathf.Min(Props.aiScreenDistance, toEnemy.magnitude / 2f)).ToIntVec3().ClampInsideMap(pawn.Map);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn pawn = parent.pawn;
            foreach (IntVec3 cell in Landing(pawn.Faction == Faction.OfPlayer ? target.Cell : ScreenCell(target)).ToList())
            {
                ((Projectile)GenSpawn.Spawn(Props.projectileDef, pawn.Position, pawn.Map)).Launch(pawn, pawn.DrawPos, cell, cell, ProjectileHitFlags.IntendedTarget);
            }
        }

        /// <summary>
        /// 正遭受射擊、已有相當損傷，而且還沒有煙霧掩護時才發射。與目標無關：敵人在射程外時，原版會改以施放者自己為目標。
        /// 玩家的機體不自動發射，由玩家決定何時用。
        /// </summary>
        public override bool AICanTargetNow(LocalTargetInfo target)
        {
            Pawn pawn = parent.pawn;
            int shot = pawn.mindState.lastRangedHarmTick;
            return pawn.Spawned && pawn.Faction != Faction.OfPlayer
                && shot > 0 && Find.TickManager.TicksGame < shot + Props.aiShotWithinTicks
                && pawn.health.summaryHealth.SummaryHealthPercent <= Props.aiMaxHealth
                && !pawn.Position.AnyGas(pawn.Map, GasType.BlindSmoke);
        }

        public override void DrawEffectPreview(LocalTargetInfo target)
        {
            if (target.IsValid)
            {
                float radius = Props.projectileDef.projectile.explosionRadius;
                GenDraw.DrawFieldEdges(Landing(target.Cell).SelectMany(c => GenRadial.RadialCellsAround(c, radius, useCenter: true)).Where(c => c.InBounds(parent.pawn.Map)).Distinct().ToList());
            }
        }
    }
}
