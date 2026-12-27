using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Fortified;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// One weapon in the balance table (dev mode): what it does, what it costs and how hard it is to get.
    /// Everything is read from the defs when the table opens, so an edited XML shows after a restart without touching this.
    /// The indices are relative to the assault rifle (100); the weights are the constants below.
    /// </summary>
    public class WeaponBalanceEntry
    {
        public const string ReferenceDef = "Gun_AssaultRifle";
        public const float ShooterSkill = 8f;
        public static readonly int[] Distances = { 12, 24 }; // 24: just inside the 24.9 of the short weapons

        private const float TypicalArmor = 0.5f; // half of the comparison is against unarmoured targets, half against this
        private const float ResearchFull = 8000f, SkillFull = 15f, ValueFull = 1200f, BuyValueFull = 2000f; // what counts as 100% of each part
        private const float HeavyPenalty = 15f; // only some pawns can hold it

        public readonly ThingDef def;    // the gun in the hands, or the turret
        public readonly ThingDef gun;    // has the verb
        public readonly ThingDef item;   // what is crafted, bought or issued
        public readonly bool turret, oneUse; // oneUse: thrown away after one shot, so a rate of fire means nothing
        public readonly VerbProperties verb;

        public readonly float damage, penetration, warmup, cooldown, cycle, range;
        public readonly int burst;

        public readonly float materials, workHours, value, research;
        public readonly int skill, supplyLevel; // supplyLevel 0 = not issued
        public readonly bool craftable, buyable;
        public readonly float bodySize; // 0 = anyone
        public readonly string costText, researchText, supplyText;

        public float[] measured; // DPS at each of Distances, then against a group at the last one; null = not measured

        private WeaponBalanceEntry(ThingDef def)
        {
            this.def = def;
            turret = def.building?.turretGunDef != null;
            gun = turret ? def.building.turretGunDef : def;
            verb = gun.Verbs[0];
            oneUse = typeof(Verb_ShootOneUse).IsAssignableFrom(verb.verbClass);
            ProjectileProperties p = verb.defaultProjectile.projectile;
            damage = p.GetDamageAmount((Thing)null);
            penetration = p.GetArmorPenetration((Thing)null);
            burst = Mathf.Max(1, verb.burstShotCount);
            range = verb.range;
            warmup = turret ? def.building.turretBurstWarmupTime.Average : verb.warmupTime;
            cooldown = !turret ? gun.GetStatValueAbstract(StatDefOf.RangedWeapon_Cooldown) : def.building.turretBurstCooldownTime >= 0f ? def.building.turretBurstCooldownTime : verb.defaultCooldownTime;
            cycle = Mathf.Max(0.1f, warmup + cooldown + (burst - 1) * verb.ticksBetweenBurstShots / 60f);

            item = turret ? def.GetCompProperties<CompProperties_FoldIntoApparel>()?.apparel ?? def.GetCompProperties<CompProperties_EmplacedGun>()?.gun ?? def
                : typeof(MinifiedThing).IsAssignableFrom(def.thingClass) ? DefDatabase<ThingDef>.AllDefs.FirstOrDefault(d => d.minifiedDef == def) ?? def : def;
            ThingDef stuff = GenStuff.DefaultStuffFor(item);
            value = item.GetStatValueAbstract(StatDefOf.MarketValue, stuff);
            List<ThingDefCountClass> cost = item.CostListAdjusted(stuff);
            materials = cost.Sum(c => c.thingDef.BaseMarketValue * c.count);
            costText = string.Join(", ", cost.Select(c => c.LabelCap));

            RecipeDef recipe = DefDatabase<RecipeDef>.AllDefs.FirstOrDefault(r => r.ProducedThingDef == item && !r.AllRecipeUsers.EnumerableNullOrEmpty());
            HashSet<ResearchProjectDef> needed = new HashSet<ResearchProjectDef>();
            craftable = recipe != null || item.BuildableByPlayer;
            if (recipe != null)
            {
                AddResearch(needed, recipe.researchPrerequisite);
                recipe.researchPrerequisites?.ForEach(r => AddResearch(needed, r));
                // The bench that takes the least research.
                List<HashSet<ResearchProjectDef>> benches = recipe.AllRecipeUsers.Where(b => b.BuildableByPlayer).Select(b =>
                {
                    HashSet<ResearchProjectDef> set = new HashSet<ResearchProjectDef>();
                    b.researchPrerequisites?.ForEach(r => AddResearch(set, r));
                    return set;
                }).ToList();
                if (benches.Count > 0) { needed.UnionWith(benches.MinBy(b => b.Except(needed).Sum(r => r.baseCost))); }
                skill = recipe.skillRequirements.NullOrEmpty() ? 0 : recipe.skillRequirements.Max(s => s.minLevel);
                workHours = recipe.WorkAmountTotal(null) / GenDate.TicksPerHour;
            }
            else if (item.BuildableByPlayer)
            {
                item.researchPrerequisites?.ForEach(r => AddResearch(needed, r));
                skill = item.constructionSkillPrerequisite;
                workHours = item.GetStatValueAbstract(StatDefOf.WorkToBuild, stuff) / GenDate.TicksPerHour;
            }
            research = needed.Sum(r => r.baseCost);
            researchText = string.Join(", ", needed.OrderBy(r => r.baseCost).Select(r => r.LabelCap.ToString()));

            foreach (ROCA_UnitTypeDef unit in ROCA_UnitTypeDef.Ordered)
            {
                foreach (ROCA_SupplyItem i in unit.supplySlots.SelectMany(s => s.items).Where(i => i.thingDef == item))
                {
                    int level = Mathf.Max(i.minCooperationLevel, unit.minCooperationLevel);
                    if (supplyLevel == 0 || level < supplyLevel)
                    {
                        supplyLevel = level;
                        supplyText = unit.LabelCap;
                    }
                }
            }
            buyable = item.tradeability.TraderCanSell() && DefDatabase<TraderKindDef>.AllDefs.Any(t => t.stockGenerators.Any(g => !g.GetType().Name.StartsWith("StockGenerator_Buy") && g.HandlesThingDef(item)));
            bodySize = turret ? 0f : def.GetModExtension<HeavyEquippableExtension>()?.EquippableDef?.EquippableBaseBodySize ?? 0f;
        }

        private static void AddResearch(HashSet<ResearchProjectDef> set, ResearchProjectDef r)
        {
            if (r == null || !set.Add(r)) { return; }
            r.prerequisites?.ForEach(p => AddResearch(set, p));
            r.hiddenPrerequisites?.ForEach(p => AddResearch(set, p));
        }

        public static List<WeaponBalanceEntry> All()
        {
            HashSet<ThingDef> turretGuns = DefDatabase<ThingDef>.AllDefs.Select(d => d.building?.turretGunDef).Where(g => g != null).ToHashSet();
            List<WeaponBalanceEntry> list = new List<WeaponBalanceEntry>();
            foreach (ThingDef d in DefDatabase<ThingDef>.AllDefs)
            {
                ThingDef gun = d.building?.turretGunDef ?? (d.IsRangedWeapon && d.equipmentType == EquipmentType.Primary && !turretGuns.Contains(d) ? d : null);
                ProjectileProperties p = gun?.Verbs.FirstOrDefault()?.defaultProjectile?.projectile;
                if (p?.damageDef == null || !p.damageDef.harmsHealth) { continue; }
                list.Add(new WeaponBalanceEntry(d));
            }
            return list;
        }

        /// <summary>Damage per second before armour that the shooting rules lead one to expect, for a soldier with Shooting 8. Single target, no cover.</summary>
        public float Expected(float distance)
        {
            if (distance > range || distance < verb.minRange) { return 0f; }
            float hit;
            float blast = verb.defaultProjectile.projectile.explosionRadius;
            float miss = verb.ForcedMissRadius > 0.5f ? VerbUtility.CalculateAdjustedForcedMiss(verb.ForcedMissRadius, new IntVec3((int)distance, 0, 0)) : 0f;
            if (miss > 0.5f)
            {
                hit = Mathf.Min(1f, (float)GenRadial.NumCellsInRadius(blast) / GenRadial.NumCellsInRadius(miss));
            }
            else
            {
                float shooter = turret ? def.GetStatValueAbstract(StatDefOf.ShootingAccuracyTurret) : StatDefOf.ShootingAccuracyPawn.postProcessCurve.Evaluate(ShooterSkill);
                hit = ShotReport.HitFactorFromShooter(null, distance, shooter) * GunAccuracy(distance);
            }
            return damage * burst / cycle * hit;
        }

        private float GunAccuracy(float d)
        {
            float touch = gun.GetStatValueAbstract(StatDefOf.AccuracyTouch), close = gun.GetStatValueAbstract(StatDefOf.AccuracyShort), medium = gun.GetStatValueAbstract(StatDefOf.AccuracyMedium), far = gun.GetStatValueAbstract(StatDefOf.AccuracyLong);
            return d <= 3f ? touch : d <= 12f ? Mathf.Lerp(touch, close, (d - 3f) / 9f) : d <= 25f ? Mathf.Lerp(close, medium, (d - 12f) / 13f) : Mathf.Lerp(medium, far, (d - 25f) / 15f);
        }

        /// <summary>What is left of a hit on average: the game rolls against the armour that is not penetrated, and halves or stops the damage.</summary>
        private float ArmorFactor => (1f + 1f - 0.75f * Mathf.Clamp01(TypicalArmor - penetration)) / 2f;

        /// <summary>Firepower against the reference, 100 = the same. Uses the measurements when both have them.</summary>
        public float Strength(WeaponBalanceEntry reference)
        {
            float[] mine = measured, its = reference.measured;
            if (mine == null || its == null)
            {
                mine = Distances.Select(d => Expected(d)).ToArray();
                its = Distances.Select(d => reference.Expected(d)).ToArray();
            }
            float ratio = 0f;
            for (int i = 0; i < mine.Length; i++) { ratio += mine[i] / Mathf.Max(0.01f, its[i]); }
            return 100f * ratio / mine.Length * ArmorFactor / reference.ArmorFactor * Mathf.Sqrt(range / reference.range);
        }

        public float CraftScore => craftable ? 40f * Mathf.Min(1f, research / ResearchFull) + 20f * Mathf.Min(1f, skill / SkillFull) + 40f * Mathf.Min(1f, value / ValueFull) : -1f;
        public float SupplyScore => supplyLevel > 0 ? 20f * supplyLevel : -1f;
        public float BuyScore => buyable ? 25f + 75f * Mathf.Min(1f, value / BuyValueFull) : -1f;

        /// <summary>0 = at hand from the start, 100 = end of the game; the easiest way counts. -1 = no way to get it.</summary>
        public float Difficulty
        {
            get
            {
                List<float> ways = new[] { CraftScore, SupplyScore, BuyScore }.Where(s => s >= 0f).ToList();
                return ways.Count == 0 ? -1f : ways.Min() + (bodySize > 1f ? HeavyPenalty : 0f);
            }
        }

        /// <summary>Firepower for its difficulty, 100 = as good a deal as the reference. Half of the price is fixed: every weapon also takes a soldier to use it.</summary>
        public float Worth(WeaponBalanceEntry reference) =>
            Difficulty < 0f || oneUse ? -1f : Strength(reference) / (0.5f + 0.5f * Difficulty / Mathf.Max(1f, reference.Difficulty));

        public static string WriteCsv(IEnumerable<WeaponBalanceEntry> entries, WeaponBalanceEntry reference)
        {
            StringBuilder sb = new StringBuilder("def,label,mod,turret,oneUse,damage,penetration,burst,warmup,cooldown,cycle,range,expected12,expected24,measured12,measured24,measuredGroup24,materials,workHours,marketValue,skill,research,supplyLevel,buyable,bodySize,strength,craftScore,supplyScore,buyScore,difficulty,worth\n");
            foreach (WeaponBalanceEntry e in entries)
            {
                object[] cells =
                {
                    e.def.defName, "\"" + e.def.label.Replace("\"", "\"\"") + "\"", "\"" + e.def.modContentPack?.Name + "\"", e.turret, e.oneUse, e.damage, e.penetration, e.burst, e.warmup, e.cooldown, e.cycle, e.range,
                    e.Expected(12f), e.Expected(24f), e.measured?[0], e.measured?[1], e.measured?[2], e.materials, e.workHours, e.value, e.skill, e.research, e.supplyLevel, e.buyable, e.bodySize,
                    e.Strength(reference), e.CraftScore, e.SupplyScore, e.BuyScore, e.Difficulty, e.Worth(reference)
                };
                sb.AppendLine(string.Join(",", cells.Select(c => c is float f ? f.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : c?.ToString())));
            }
            string path = Path.Combine(GenFilePaths.SaveDataFolderPath, "ROCA_WeaponBalance.csv");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            return path;
        }
    }
}
