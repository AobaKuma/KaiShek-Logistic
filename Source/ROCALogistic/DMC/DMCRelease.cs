using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    // ====================================================================== mod settings (phase G)

    /// <summary>Player-facing switches for the Defense Mobilization Command. XML tuning stays in ROCA_DMC_Settings.</summary>
    public class ROCALogisticSettings : ModSettings
    {
        /// <summary>DESIGN §4.4: off = the front stops at 1 and the DMC is never destroyed.</summary>
        public bool dmcAllowCollapse = true;

        /// <summary>Extra multiplier on front attrition, on top of the storyteller curve.</summary>
        public float dmcDecayMultiplier = 1f;

        /// <summary>PLAN raids grow stronger as the front gives way (§4.2, §4.4).</summary>
        public bool dmcPlanPressure = true;

        /// <summary>After a collapse, DMC stragglers may turn up and ask to join (§4.4).</summary>
        public bool dmcRemnants = true;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref dmcAllowCollapse, "dmcAllowCollapse", true);
            Scribe_Values.Look(ref dmcDecayMultiplier, "dmcDecayMultiplier", 1f);
            Scribe_Values.Look(ref dmcPlanPressure, "dmcPlanPressure", true);
            Scribe_Values.Look(ref dmcRemnants, "dmcRemnants", true);
        }
    }

    public class ROCALogisticMod : Mod
    {
        public static ROCALogisticSettings Settings { get; private set; } = new ROCALogisticSettings();

        public ROCALogisticMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<ROCALogisticSettings>();
        }

        public override string SettingsCategory() => "ROCA_Settings_Category".Translate();

        public override void DoSettingsWindowContents(Rect inRect)
        {
            ROCALogisticSettings s = Settings;
            Listing_Standard l = new Listing_Standard();
            l.Begin(inRect);
            l.Label("ROCA_Settings_DMCHeader".Translate());
            l.GapLine();
            l.CheckboxLabeled("ROCA_Settings_AllowCollapse".Translate(), ref s.dmcAllowCollapse, "ROCA_Settings_AllowCollapseDesc".Translate());
            l.Gap(6f);
            l.Label("ROCA_Settings_DecayMultiplier".Translate(s.dmcDecayMultiplier.ToStringPercent()), -1f, "ROCA_Settings_DecayMultiplierDesc".Translate());
            s.dmcDecayMultiplier = Mathf.Round(l.Slider(s.dmcDecayMultiplier, 0f, 2f) * 20f) / 20f;
            l.Gap(6f);
            l.CheckboxLabeled("ROCA_Settings_PlanPressure".Translate(), ref s.dmcPlanPressure, "ROCA_Settings_PlanPressureDesc".Translate());
            l.CheckboxLabeled("ROCA_Settings_Remnants".Translate(), ref s.dmcRemnants, "ROCA_Settings_RemnantsDesc".Translate());
            l.End();
        }
    }

    // ====================================================================== PLAN pressure on raids

    /// <summary>
    /// PLAN raids on the player get stronger while the front is in disadvantage or critical, and more so
    /// once the DMC is gone and nothing ties PLAN forces down (DESIGN §4.2, §4.4, §9.3).
    /// AdjustedRaidPoints runs after the raid faction is resolved, so the faction is known here.
    /// </summary>
    [HarmonyPatch(typeof(IncidentWorker_Raid), nameof(IncidentWorker_Raid.AdjustedRaidPoints))]
    public static class Patch_IncidentWorker_Raid_AdjustedRaidPoints_DMC
    {
        public static void Postfix(ref float __result, Faction faction, IIncidentTarget target)
        {
            if (faction?.def != ROCA_DMCMission_DefOf.ROCA_PLAN || !ROCALogisticMod.Settings.dmcPlanPressure)
            {
                return;
            }
            if (!(target is Map map) || !map.IsPlayerHome)
            {
                return;
            }
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            if (c == null || !c.contacted)
            {
                return;
            }
            __result *= c.PlanRaidFactor;
        }
    }

    // ====================================================================== casualties on missions

    /// <summary>A colonist soldier killed on the map of an accepted DMC mission cuts that mission's merit (DESIGN §6.3).</summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    public static class Patch_Pawn_Kill_DMCCasualty
    {
        public static void Postfix(Pawn __instance)
        {
            if (__instance == null || !__instance.Dead || __instance.Faction != Faction.OfPlayerSilentFail || !ROCARankUtil.IsSoldier(__instance))
            {
                return;
            }
            WorldComponent_DMCMissions.Get?.Notify_SoldierKilled(__instance);
        }
    }

    // ====================================================================== collapse aftermath

    /// <summary>"潰散殘部" (DESIGN §4.4): a few days after the collapse, 1–3 DMC soldiers with their ranks reach a colony and join.</summary>
    public static class DMCRemnants
    {
        private static readonly string[] Kinds = { "ROCA_Gar_Reservist", "ROCA_Gar_Gunner", "ROCA_Gar_Sergeant", "ROCA_Gar_Officer" };

        /// <returns>false if it should be retried later (no map or entry cell right now).</returns>
        public static bool TryArrive()
        {
            Faction dmc = Find.FactionManager.FirstFactionOfDef(ROCA_DMC_DefOf.ROCA_DefenseMobilization);
            Map map = Find.Maps.Where(m => m.IsPlayerHome).RandomElementWithFallback();
            if (dmc == null || map == null)
            {
                return false;
            }
            if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entry, map, CellFinder.EdgeRoadChance_Friendly))
            {
                return false;
            }
            int count = Rand.RangeInclusive(1, 3);
            List<Pawn> pawns = new List<Pawn>();
            for (int i = 0; i < count; i++)
            {
                PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(i == 0 ? Kinds[Rand.RangeInclusive(2, 3)] : Kinds[Rand.RangeInclusive(0, 1)]);
                if (kind == null)
                {
                    continue;
                }
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, dmc, PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true));
                p.SetFaction(Faction.OfPlayer);
                ROCARankUtil.SetRank(p, RankFor(kind), null);
                GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(entry, map, 4), map);
                pawns.Add(p);
            }
            if (pawns.Count == 0)
            {
                return true;
            }
            string names = pawns.Select(p => p.NameShortColored.Resolve()).ToCommaList(true);
            Find.LetterStack.ReceiveLetter("ROCA_DMC_RemnantsLabel".Translate(), "ROCA_DMC_RemnantsText".Translate(names),
                LetterDefOf.PositiveEvent, new LookTargets(pawns));
            return true;
        }

        internal static ROCA_RankDef RankFor(PawnKindDef kind)
        {
            IEnumerable<ROCA_RankDef> pool;
            switch (kind.defName)
            {
                case "ROCA_Gar_Officer":
                case "ROCA_Gar_Pilot":
                    pool = ROCARankUtil.RanksAscending.Where(r => r.track == ROCARankTrack.Officer && r.rankOrder <= 11);
                    break;
                case "ROCA_Gar_Sergeant":
                    pool = ROCARankUtil.RanksAscending.Where(r => r.track == ROCARankTrack.Enlisted && r.rankOrder >= 3 && r.rankOrder <= 5);
                    break;
                default:
                    pool = ROCARankUtil.RanksAscending.Where(r => r.track == ROCARankTrack.Enlisted && r.rankOrder >= 1 && r.rankOrder <= 2);
                    break;
            }
            return pool.RandomElementWithFallback(ROCARankUtil.LowestRank);
        }
    }
}
