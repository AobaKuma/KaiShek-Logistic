using System.Collections.Generic;
using System.Linq;
using Fortified;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>Front-line situation bands (戰況分段), from best to worst.</summary>
    public enum DMCFrontBand
    {
        Advantage,
        Stalemate,
        Disadvantage,
        Critical,
        Collapsed,
    }

    /// <summary>
    /// Global tuning for the Defense Mobilization Command (singleton: ROCA_DMC_Settings).
    /// See DESIGN_DefenseMobilizationCommand.md §4.
    /// </summary>
    public class ROCA_DMCSettingsDef : Def
    {
        public float frontMax = 1000f;
        public float frontInitial = 500f;

        /// <summary>Length of one "operational month" in days.</summary>
        public float decayPeriodDays = 15f;

        /// <summary>Cooldown of a support call made through a support unit, relative to the same call as an officer's own.</summary>
        public float unitSupportCooldownFactor = 2f;

        /// <summary>Supply requisition (DESIGN_SupplyRequisition.md): level that opens it, days between requests, days until delivery.</summary>
        public int supplyMinCooperationLevel = 2;
        public float supplyCooldownDays = 30f;

        /// <summary>Ammunition is requested separately: days between requests, and the rounds every unit type may ask for
        /// besides its own ammo slots (filled in by the Combat Extended patch; the base game's guns use none).</summary>
        public float ammoCooldownDays = 30f;
        public List<ROCA_SupplySlot> ammoSlots = new List<ROCA_SupplySlot>();
        public FloatRange supplyDeliveryDays = new FloatRange(7f, 15f);

        /// <summary>Crates from small to large; the first one big enough is used.</summary>
        public List<ROCA_SupplyCrateOption> supplyCrates = new List<ROCA_SupplyCrateOption>();

        /// <summary>Anything at least this heavy (kg) only fits the largest crate.</summary>
        public float supplyHeavyMass = 50f;

        /// <summary>What a colonist is given on enlisting for the first time, and its paint.</summary>
        public List<ThingDefCountClass> enlistmentIssue = new List<ThingDefCountClass>();
        public FFF_FactionPaintDef enlistmentPaint;

        /// <summary>Whether service ends at the age limit of each rank (<see cref="ROCA_RankDef.maxServiceAge"/>), the highest age at which
        /// a colonist may enlist, and how many years ahead the player is told of a discharge.</summary>
        public bool serviceLimits = true;
        public int enlistAgeMax = 32;
        public float serviceAgeWarnYears = 1f;

        /// <summary>Base front loss per operational month. Replaced by cooperation levels in phase B.</summary>
        public float monthlyDecay = 40f;

        /// <summary>Decay multiplier by storyteller threat scale. Null = 1.</summary>
        public SimpleCurve decayByThreatScale;

        public float bandAdvantage = 750f;
        public float bandStalemate = 400f;
        public float bandDisadvantage = 150f;

        /// <summary>Support-call cooldown multipliers by front band (stalemate and disadvantage use 1).</summary>
        public float supportCooldownAdvantage = 0.8f;
        public float supportCooldownCritical = 1.5f;

        /// <summary>Front events rolled each operational month (DESIGN §4.3).</summary>
        public float eventOffensiveChance = 0.2f;
        public FloatRange eventOffensiveLoss = new FloatRange(60f, 120f);
        public float eventCounterChance = 0.1f;
        public float eventCounterChanceAdvantage = 0.2f;
        public FloatRange eventCounterGain = new FloatRange(40f, 80f);
        public float eventSupplyChance = 0.1f;
        public float eventSupplyDecayFactor = 1.3f;
        public float eventSupplyDonationFactor = 1.5f;

        /// <summary>Missions on offer each time the comms console's order board is renewed. With fewer kinds available some are offered twice.</summary>
        public int boardMissionCount = 6;

        /// <summary>Mission reward multipliers when the front is in disadvantage / critical (DESIGN §4.2).</summary>
        public float missionRewardDisadvantage = 1.25f;
        public float missionRewardCritical = 1.5f;

        /// <summary>The reward choices every mission offers; the first is the standard one.</summary>
        public List<DMCRewardOption> missionRewardOptions = new List<DMCRewardOption>
        {
            new DMCRewardOption(),
            new DMCRewardOption { front = 0.5f, merit = 1.5f },
            new DMCRewardOption { front = 0.6f, merit = 0.5f, supplies = true },
        };

        /// <summary>
        /// Rewards and penalties to the front are told to the player in words only: below the first value "slight",
        /// then "partial", "considerable" and "massive".
        /// </summary>
        public List<float> frontDegreeThresholds = new List<float> { 25f, 80f, 150f };

        /// <summary>The word for a front gain or loss of this size (the sign does not matter).</summary>
        public static string FrontDegree(float amount)
        {
            ROCA_DMCSettingsDef settings = Settings;
            float size = Mathf.Round(Mathf.Abs(amount));
            int degree = settings.frontDegreeThresholds.Count(t => size >= t);
            return ("ROCA_DMC_FrontDegree" + Mathf.Min(degree, 3)).Translate();
        }

        /// <summary>Market value of the supplies paid for each point of front or merit given up.</summary>
        public float missionRewardSilverPerPoint = 20f;

        /// <summary>Donations (DESIGN §7.4): points = market value × category × quality ÷ divisor.</summary>
        public float donationDivisor = 25f;
        public float donationFactorRanged = 1f;
        public float donationFactorMelee = 0.6f;
        public float donationFactorApparel = 0.8f;
        public float donationFactorAmmo = 0.5f;
        public float donationFactorGrenade = 0.7f;

        /// <summary>Donated points per month count in full up to (monthly attrition × this factor)...</summary>
        public float donationThresholdFactor = 1f;

        /// <summary>...and at this efficiency beyond it.</summary>
        public float donationOverflowEfficiency = 0.35f;

        /// <summary>PLAN raid points on player maps by front band (DESIGN §4.2, §4.4); off via mod settings.</summary>
        public float planRaidFactorDisadvantage = 1.1f;
        public float planRaidFactorCritical = 1.15f;
        public float planRaidFactorCollapsed = 1.2f;

        /// <summary>Merit multiplier when a colonist soldier died on the mission's map.</summary>
        public float meritCasualtyFactor = 0.8f;

        /// <summary>M3: mean days until a wounded lodger asks to stay for good, by mood (0–1). Below the first point nobody asks;
        /// no points = never. The defaults are those of vanilla's refugees.</summary>
        public SimpleCurve casualtyJoinMtbDaysByMood = new SimpleCurve
        {
            new CurvePoint(0.5f, 60f),
            new CurvePoint(1f, 15f),
        };

        /// <summary>Credit toward the time in rank (DESIGN_ProgressionFlow.md §6.2): how much of the standard it may cover,
        /// days per mission tier (from tier 1), and days for the last hit on a notable enemy.
        /// The days for the first victory over a boss group are on that BossgroupDef.</summary>
        public float creditCapFraction = 2f / 3f;
        public List<float> creditMissionDays = new List<float>();
        public List<ROCA_KillCredit> creditKills = new List<ROCA_KillCredit>();

        /// <summary>Apparel counts as armour from these ratings. Combat Extended uses other units (mm RHA / MPa) and patches them.</summary>
        public float donationApparelMinArmorSharp = 0.2f;
        public float donationApparelMinArmorBlunt = 0.2f;

        /// <summary>If false the front never drops below 1 and the DMC cannot be destroyed.</summary>
        public bool collapseEnabled = true;

        public static ROCA_DMCSettingsDef Settings => ROCA_DMC_DefOf.ROCA_DMC_Settings;

        public float DifficultyFactor
        {
            get
            {
                if (decayByThreatScale == null || Find.Storyteller?.difficulty == null)
                {
                    return 1f;
                }
                return decayByThreatScale.Evaluate(Find.Storyteller.difficulty.threatScale);
            }
        }

        public DMCFrontBand BandFor(float front)
        {
            if (front <= 0f)
            {
                return DMCFrontBand.Collapsed;
            }
            if (front >= bandAdvantage)
            {
                return DMCFrontBand.Advantage;
            }
            if (front >= bandStalemate)
            {
                return DMCFrontBand.Stalemate;
            }
            if (front >= bandDisadvantage)
            {
                return DMCFrontBand.Disadvantage;
            }
            return DMCFrontBand.Critical;
        }
    }

    [DefOf]
    public static class ROCA_DMC_DefOf
    {
        public static FactionDef ROCA_DefenseMobilization;
        public static ROCA_DMCSettingsDef ROCA_DMC_Settings;
        public static RulePackDef ROCA_PlayerFaction;

        static ROCA_DMC_DefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(ROCA_DMC_DefOf));
        }
    }
}
