using System.Collections.Generic;
using Fortified;
using RimWorld;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// 機械體發射巡飛彈的技能效果。FFF 的 Verb_LaunchManPortableLoiter 只能由穿戴的發射具使用（彈數與裝配設定都在 CompManPortableSAM），
    /// 機械體沒有衣物，所以改由技能把同樣的升空與再入請求交給 FFF；飛行、導引、盤旋與引爆都是 FFF 的程式。
    /// 飛彈由同一技能的 <see cref="CompProperties_AbilityMissileAmmo.ammoDef"/> 決定。
    /// </summary>
    public class CompProperties_AbilityLaunchLoiter : CompProperties_AbilityEffect
    {
        /// <summary>導引頭只在指定點周圍這個半徑（格）內找目標。</summary>
        public float seekRadius = 12f;

        /// <summary>升空彈離開畫面後，再過多少 tick 再入。</summary>
        public int reentryDelayTicks = 90;

        public CompProperties_AbilityLaunchLoiter()
        {
            compClass = typeof(CompAbilityEffect_LaunchLoiter);
        }

        public override IEnumerable<string> ConfigErrors(AbilityDef parentDef)
        {
            foreach (string e in base.ConfigErrors(parentDef))
            {
                yield return e;
            }
            CompProperties_AbilityMissileAmmo ammo = null;
            foreach (AbilityCompProperties c in parentDef.comps)
            {
                ammo ??= c as CompProperties_AbilityMissileAmmo;
            }
            MissileBodyDef body = ammo?.ammoDef?.GetModExtension<MissileItemExtension>()?.body;
            if (body?.launchProjectile == null || body.incomingSkyfaller == null)
            {
                yield return "CompProperties_AbilityLaunchLoiter needs a CompProperties_AbilityMissileAmmo whose ammoDef has a missile body with launchProjectile and incomingSkyfaller.";
            }
        }
    }

    public class CompAbilityEffect_LaunchLoiter : CompAbilityEffect
    {
        public new CompProperties_AbilityLaunchLoiter Props => (CompProperties_AbilityLaunchLoiter)props;

        private MissileBodyDef Body => parent.CompOfType<CompAbilityEffect_MissileAmmo>().Props.ammoDef.GetModExtension<MissileItemExtension>().body;

        private bool UnderThickRoof => parent.pawn.Spawned && MissileImpactUtility.UnderThickRoof(parent.pawn.Position, parent.pawn.Map);

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn pawn = parent.pawn;
            MissileBodyDef body = Body;
            MapComponent_MissileLaunchQueue.Launch(pawn.Map, new PendingMissileLaunch
            {
                def = body.launchProjectile,
                cell = pawn.Position,
                // FFF 的升空彈沿這個方向離場。士兵瞄準時會轉向目標，履帶車的車體不會，所以不能用 pawn.Rotation。
                rotation = Rot4.FromAngleFlat((target.Cell - pawn.Position).AngleFlat),
                launcher = pawn,
                reentry = new LocalReentry
                {
                    config = MissileConfig.NewWithDefaults(body),
                    incomingDef = body.incomingSkyfaller,
                    aimCell = target.Cell,
                    seekRadius = Props.seekRadius,
                    origin = pawn.Position,
                    faction = pawn.Faction,
                    launcher = pawn,
                    delayTicks = Props.reentryDelayTicks,
                },
            });
        }

        public override bool GizmoDisabled(out string reason)
        {
            reason = UnderThickRoof ? "FFF.ManPortableSAM.ThickRoof".Translate().ToString() : null;
            return reason != null;
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (UnderThickRoof)
            {
                if (throwMessages)
                {
                    Messages.Message("FFF.ManPortableSAM.ThickRoof".Translate(), parent.pawn, MessageTypeDefOf.RejectInput, historical: false);
                }
                return false;
            }
            return base.Valid(target, throwMessages);
        }

        /// <summary>
        /// AI 只對導引頭看得到的目標發射：露天的生物；建築與屋頂下的人都不行，否則飛彈只會盤旋到時間用完。
        /// 原版 Pawn_AbilityTracker.AICastableAbilities 會再拿施放者自己問一次，那一次也必須拒絕，條件才有效。
        /// 玩家的車不自動發射：彈藥要自己製作，由玩家決定何時用。
        /// </summary>
        public override bool AICanTargetNow(LocalTargetInfo target)
        {
            Pawn pawn = parent.pawn;
            return target.Pawn is { Spawned: true } victim && victim != pawn && pawn.Faction != Faction.OfPlayer
                && !UnderThickRoof && !victim.Map.roofGrid.Roofed(victim.Position);
        }

        /// <summary>導引頭的搜尋範圍：這一圈內的敵人都可能被選為目標。</summary>
        public override void DrawEffectPreview(LocalTargetInfo target)
        {
            if (target.IsValid)
            {
                GenDraw.DrawRadiusRing(target.Cell, Props.seekRadius);
            }
        }
    }
}
