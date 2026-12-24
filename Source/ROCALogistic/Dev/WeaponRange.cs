using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace ROCALogistic
{
    /// <summary>
    /// The balance table's firing range: a soldier with Shooting 8 fires each weapon for the same time at human targets that take no harm,
    /// and the damage that reaches them is added up. It uses an empty strip of the current map and removes what it put there, but the game's clock runs on.
    /// </summary>
    public class WeaponRange
    {
        private const int Width = 37, Height = 7;

        private static readonly HashSet<Thing> targets = new HashSet<Thing>();
        private static float damage;
        private static Thing unharmed; // the soldier

        private readonly Map map;
        private readonly List<WeaponBalanceEntry> entries;
        private readonly int ticks;
        private readonly List<Thing> placed = new List<Thing>();
        private Pawn soldier;
        private int done;

        public string error;
        public WeaponBalanceEntry Current { get; private set; }
        public float Progress => (float)done / Math.Max(1, entries.Count * (WeaponBalanceEntry.Distances.Length + 1) * ticks);

        public WeaponRange(Map map, IEnumerable<WeaponBalanceEntry> entries, int seconds)
        {
            this.map = map;
            this.entries = entries.ToList();
            ticks = seconds * GenTicks.TicksPerRealSecond;
        }

        private static bool TakeDamagePrefix(Thing __instance, DamageInfo dinfo, ref DamageWorker.DamageResult __result)
        {
            bool target = targets.Contains(__instance);
            if (!target && __instance != unharmed) { return true; }
            if (target && dinfo.Def.harmsHealth) { damage += dinfo.Amount; }
            __result = new DamageWorker.DamageResult();
            return false;
        }

        private bool Free(IntVec3 c) =>
            c.InBounds(map) && !c.Fogged(map) && c.Standable(map) && c.GetTerrain(map).affordances.Contains(TerrainAffordanceDefOf.Light)
            && c.GetThingList(map).All(t => t is Filth || t is Mote || t is Plant { def: { plant: { IsTree: false } } } p && p.def.fillPercent < 0.01f);

        /// <summary>One game tick per step. Always run it to the end or dispose of it, so that everything is cleaned up.</summary>
        public IEnumerator<int> Run()
        {
            IntVec3 middle = map.AllCells.OrderBy(c => c.DistanceToSquared(map.Center)).Where(c => CellRect.CenteredOn(c, Width, Height).Cells.All(Free)).DefaultIfEmpty(IntVec3.Invalid).First();
            if (!middle.IsValid)
            {
                error = "ROCA_Balance_NoRoom".Translate(Width, Height);
                yield break;
            }
            Faction enemy = Find.FactionManager.AllFactionsVisible.FirstOrDefault(f => f.def.humanlikeFaction && !f.defeated && f.HostileTo(Faction.OfPlayer));
            if (enemy == null)
            {
                error = "ROCA_Balance_NoEnemy".Translate();
                yield break;
            }
            Harmony harmony = new Harmony("ROCA.WeaponRange");
            System.Reflection.MethodInfo method = AccessTools.Method(typeof(Thing), nameof(Thing.TakeDamage));
            harmony.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(WeaponRange), nameof(TakeDamagePrefix))));
            try
            {
                IntVec3 post = middle + new IntVec3(-16, 0, 0);
                soldier = Human(PawnKindDefOf.Colonist, Faction.OfPlayer);
                soldier.skills.GetSkill(SkillDefOf.Shooting).Level = (int)WeaponBalanceEntry.ShooterSkill;
                GenSpawn.Spawn(soldier, post, map);
                unharmed = soldier;
                soldier.drafter.Drafted = true;
                foreach (WeaponBalanceEntry e in entries)
                {
                    Current = e;
                    List<float> results = new List<float>();
                    int far = WeaponBalanceEntry.Distances.Last();
                    foreach ((int distance, int count) in WeaponBalanceEntry.Distances.Select(d => (d, 1)).Append((far, 5)))
                    {
                        Prepare(e, post, distance, count, enemy);
                        damage = 0f;
                        for (int i = 0; i < ticks; i++)
                        {
                            if (i % 60 == 0) { KeepGoing(e); }
                            Find.TickManager.DoSingleTick();
                            done++;
                            yield return done;
                        }
                        results.Add(damage / ticks * GenTicks.TicksPerRealSecond);
                        ClearLane();
                    }
                    e.measured = results.ToArray();
                }
            }
            finally
            {
                harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
                ClearLane();
                if (soldier is { Destroyed: false }) { soldier.Destroy(); }
                unharmed = null;
                Current = null;
            }
        }

        private void Prepare(WeaponBalanceEntry e, IntVec3 post, int distance, int count, Faction enemy)
        {
            soldier.jobs.StopAll();
            soldier.stances.CancelBusyStanceHard();
            soldier.Position = post;
            soldier.Notify_Teleported();
            // A group: one free cell between each man and the next.
            IntVec3[] group = { IntVec3.Zero, new IntVec3(0, 0, 2), new IntVec3(0, 0, -2), new IntVec3(2, 0, 1), new IntVec3(2, 0, -1) };
            foreach (IntVec3 o in group.Take(count))
            {
                Pawn man = Human(PawnKindDefOf.Drifter, enemy);
                Place(man, post + new IntVec3(distance, 0, 0) + o);
                man.stances.stunner.StunFor(ticks * 2, null, false);
                targets.Add(man);
            }
            if (e.turret)
            {
                Thing turret = ThingMaker.MakeThing(e.def, GenStuff.DefaultStuffFor(e.def));
                turret.SetFactionDirect(Faction.OfPlayer);
                Place(turret, post + new IntVec3(1 + (e.def.size.x - 1) / 2, 0, 0));
                turret.TryGetComp<CompRefuelable>()?.Refuel(9999f);
                if (turret.TryGetComp<CompPowerTrader>() is { } power) { power.PowerOn = true; }
                return;
            }
            ThingWithComps gun = (ThingWithComps)DMCIssue.Make(e.def, 1, QualityCategory.Normal, null).Single();
            soldier.equipment.AddEquipment(gun);
        }

        /// <summary>Cold, hunger, moods and births must not decide how good a gun is: everyone is kept as they were, and the soldier at the gun.</summary>
        private void KeepGoing(WeaponBalanceEntry e)
        {
            foreach (Pawn p in targets.OfType<Pawn>().Append(soldier))
            {
                p.health.RemoveAllHediffs();
                p.needs.AllNeeds.ForEach(n => n.CurLevelPercentage = 1f);
                if (p.InMentalState) { p.MentalState.RecoverFromState(); }
            }
            if (!soldier.Drafted) { soldier.drafter.Drafted = true; }
            Thing turret = e.turret ? placed.First(t => t.def == e.def) : null;
            JobDef needed = turret == null ? JobDefOf.AttackStatic : turret.TryGetComp<CompMannable>() != null ? JobDefOf.ManTurret : null;
            if (needed != null && soldier.CurJobDef != needed)
            {
                soldier.jobs.StartJob(JobMaker.MakeJob(needed, turret ?? targets.First()), JobCondition.InterruptForced);
            }
        }

        private void Place(Thing t, IntVec3 c)
        {
            GenSpawn.Spawn(t, c, map, Rot4.North, WipeMode.VanishOrMoveAside);
            placed.Add(t);
        }

        private void ClearLane()
        {
            targets.Clear();
            foreach (Thing t in placed.Where(t => !t.Destroyed)) { t.Destroy(); }
            placed.Clear();
            soldier?.equipment?.DestroyAllEquipment();
            foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).Where(t => t is Projectile p && p.Launcher is { } by && (by == soldier || by.Destroyed)).ToList()) { t.Destroy(); }
        }

        /// <summary>An average, healthy adult without anything on.</summary>
        private static Pawn Human(PawnKindDef kind, Faction faction)
        {
            Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer, forceGenerateNewPawn: true, canGeneratePawnRelations: false,
                mustBeCapableOfViolence: true, fixedBiologicalAge: 30f, fixedChronologicalAge: 30f, forcedXenotype: ModsConfig.BiotechActive ? XenotypeDefOf.Baseliner : null));
            p.apparel.DestroyAll();
            p.equipment.DestroyAllEquipment();
            p.health.RemoveAllHediffs();
            p.story.traits.allTraits.Clear();
            return p;
        }
    }
}
