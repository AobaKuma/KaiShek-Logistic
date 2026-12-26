using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>A danger label on a kind of storage cargo.</summary>
    public enum ROCACargoHazard : byte
    {
        /// <summary>有毒: leaks tox gas as soon as the crate has lost any hit points.</summary>
        Toxic,
        /// <summary>易燃: catches fire from any hit, and spreads the fire around it.</summary>
        Flammable,
        /// <summary>易蝕: loses hit points while it is warmer than <see cref="CompProperties_ROCACargoHazards.corrodeAbove"/>.</summary>
        Corrodible,
        /// <summary>易爆: may go off at any time once it is below <see cref="CompProperties_ROCACargoHazards.explodeBelow"/> hit points.</summary>
        Explosive,
    }

    /// <summary>
    /// Danger labels of a storage crate. Hit points here are the building's own, not the cargo integrity of the order.
    /// Needs tickerType Normal; Flammable also wants a high Flammability stat, Explosive a CompProperties_Explosive with
    /// startWickHitPointsPercent 0 (this comp decides when the wick is lit; dying by violence still sets it off).
    /// </summary>
    public class CompProperties_ROCACargoHazards : CompProperties
    {
        public List<ROCACargoHazard> hazards = new List<ROCACargoHazard>();

        /// <summary>Gas per cell of the crate at every check, from barely damaged to nearly destroyed. 255 fills one cell.</summary>
        public FloatRange gasPerCell = new FloatRange(40f, 300f);
        /// <summary>Gas per cell of the crate when it is destroyed.</summary>
        public int gasPerCellDestroyed = 1500;

        /// <summary>Chance that a hit starts a fire on the crate.</summary>
        public float igniteChanceOnHit = 0.25f;
        public float fireSpreadRadius = 2.9f;
        /// <summary>Flammable filth spilled by hits, by burning and by destruction. It carries the fire over bare floors.</summary>
        public ThingDef leakFilth;

        public float corrodeAbove = 20f;
        /// <summary>Share of the maximum hit points lost per hour while too warm.</summary>
        public float corrodePerHour = 0.01f;

        public float explodeBelow = 0.5f;
        /// <summary>Mean hours until it goes off, from just below the threshold (max) to nearly destroyed (min).</summary>
        public FloatRange explodeMtbHours = new FloatRange(1f, 12f);
        public float explodeChanceOnHit = 0.15f;

        public CompProperties_ROCACargoHazards()
        {
            compClass = typeof(CompROCACargoHazards);
        }

        public string Label(ROCACargoHazard h) => ("ROCA_Hazard_" + h).Translate();

        public string Explain(ROCACargoHazard h) => ("ROCA_Hazard_" + h + "Desc").Translate(corrodeAbove.ToStringTemperature("F0"), explodeBelow.ToStringPercent());

        public string Labels => string.Join("ROCA_Hazard_Separator".Translate(), hazards.Select(Label));

        public override IEnumerable<StatDrawEntry> SpecialDisplayStats(StatRequest req)
        {
            foreach (StatDrawEntry entry in base.SpecialDisplayStats(req))
            {
                yield return entry;
            }
            yield return new StatDrawEntry(StatCategoryDefOf.Building, "ROCA_Hazard_Stat".Translate(), Labels.CapitalizeFirst(),
                string.Join("\n\n", hazards.Select(h => Label(h).CapitalizeFirst() + ": " + Explain(h))), 5000);
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string e in base.ConfigErrors(parentDef))
            {
                yield return e;
            }
            if (parentDef.tickerType != TickerType.Normal)
            {
                yield return "CompROCACargoHazards requires Normal ticker type";
            }
            if (hazards.Contains(ROCACargoHazard.Explosive) != parentDef.HasComp(typeof(CompExplosive)))
            {
                yield return "the Explosive hazard and CompProperties_Explosive go together";
            }
        }
    }

    public class CompROCACargoHazards : ThingComp
    {
        private const int CheckInterval = 250;

        // One message each time a state begins.
        private bool leaking;
        private bool corroding;
        private bool unstable;
        /// <summary>Corrosion below one hit point, carried to the next check.</summary>
        private float corrosion;

        public CompProperties_ROCACargoHazards Props => (CompProperties_ROCACargoHazards)props;

        private float Damage => 1f - parent.HitPoints / (float)parent.MaxHitPoints;

        public bool Has(ROCACargoHazard h) => Props.hazards.Contains(h);

        public bool Leaking => Has(ROCACargoHazard.Toxic) && parent.HitPoints < parent.MaxHitPoints;

        public bool Corroding => Has(ROCACargoHazard.Corrodible) && parent.Spawned && parent.AmbientTemperature > Props.corrodeAbove;

        public bool Unstable => Has(ROCACargoHazard.Explosive) && parent.HitPoints < parent.MaxHitPoints * Props.explodeBelow;

        /// <summary>What is wrong with the crate right now, for the inspect pane and the alert.</summary>
        public IEnumerable<string> States
        {
            get
            {
                if (Corroding)
                {
                    yield return "ROCA_Hazard_Corroding".Translate(Props.corrodeAbove.ToStringTemperature("F0"));
                }
                if (Leaking)
                {
                    yield return "ROCA_Hazard_Leaking".Translate();
                }
                if (Unstable)
                {
                    yield return "ROCA_Hazard_Unstable".Translate();
                }
            }
        }

        /// <summary>Danger labels of a crate, or null.</summary>
        public static CompProperties_ROCACargoHazards For(ThingDef crate) => crate.GetCompProperties<CompProperties_ROCACargoHazards>();

        /// <summary>The labels and what they mean, for the quest description and the arrival letter. Empty for harmless cargo.</summary>
        public static string Note(ThingDef crate)
        {
            CompProperties_ROCACargoHazards p = For(crate);
            if (p == null)
            {
                return "";
            }
            StringBuilder sb = new StringBuilder("ROCA_Hazard_Note".Translate());
            foreach (ROCACargoHazard h in p.hazards)
            {
                sb.Append("\n  - ").Append("ROCA_Hazard_NoteLine".Translate(p.Label(h).CapitalizeFirst(), p.Explain(h)));
            }
            return sb.ToString();
        }

        public override void CompTickInterval(int delta)
        {
            if (parent.Spawned && parent.IsHashIntervalTick(CheckInterval, delta))
            {
                Check();
            }
        }

        /// <summary>Everything the labels do over time.</summary>
        public void Check()
        {
            Announce(ref corroding, Corroding, "ROCA_Hazard_CorrodingMessage");
            if (corroding)
            {
                corrosion += parent.MaxHitPoints * Props.corrodePerHour * CheckInterval / GenDate.TicksPerHour;
                int whole = Mathf.FloorToInt(corrosion);
                if (whole > 0)
                {
                    corrosion -= whole;
                    parent.TakeDamage(new DamageInfo(DamageDefOf.Deterioration, whole));
                    if (!parent.Spawned)
                    {
                        return;
                    }
                }
            }
            Announce(ref leaking, Leaking, "ROCA_Hazard_LeakingMessage");
            if (leaking)
            {
                ToxicFumes.Release(parent.OccupiedRect().RandomCell, parent.Map, Mathf.RoundToInt(Props.gasPerCell.LerpThroughRange(Damage) * parent.def.size.Area));
            }
            if (Has(ROCACargoHazard.Flammable) && parent.IsBurning())
            {
                SpreadFire();
            }
            Announce(ref unstable, Unstable, "ROCA_Hazard_UnstableMessage");
            if (unstable)
            {
                float left = parent.HitPoints / (parent.MaxHitPoints * Props.explodeBelow);
                if (Rand.MTBEventOccurs(Props.explodeMtbHours.LerpThroughRange(left), GenDate.TicksPerHour, CheckInterval))
                {
                    parent.GetComp<CompExplosive>()?.StartWick();
                }
            }
        }

        private void Announce(ref bool state, bool now, string key)
        {
            if (now && !state && parent.Faction == Faction.OfPlayer)
            {
                Messages.Message(key.Translate(parent.def.label).CapitalizeFirst(), parent, MessageTypeDefOf.NegativeEvent);
            }
            state = now;
        }

        private void SpreadFire()
        {
            Spill();
            Map map = parent.Map;
            IntVec3 cell = GenRadial.RadialCellsAround(parent.Position, Props.fireSpreadRadius + Mathf.Max(parent.def.size.x, parent.def.size.z) / 2f, false)
                .Where(c => c.InBounds(map) && FireUtility.ChanceToStartFireIn(c, map) > 0f && GenSight.LineOfSightToThing(c, parent, map))
                .RandomElementWithFallback(IntVec3.Invalid);
            if (cell.IsValid)
            {
                FireUtility.TryStartFireIn(cell, map, 0.3f, parent);
            }
        }

        private void Spill()
        {
            if (Props.leakFilth != null && GenAdj.CellsAdjacent8Way(parent).Where(c => c.InBounds(parent.Map) && !c.Impassable(parent.Map)).TryRandomElement(out IntVec3 c))
            {
                FilthMaker.TryMakeFilth(c, parent.Map, Props.leakFilth);
            }
        }

        public override void PostPostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
        {
            if (!parent.Spawned || parent.Destroyed || totalDamageDealt <= 0f || dinfo.Def == DamageDefOf.Deterioration)
            {
                return;
            }
            // Fire already burns on whatever it damages.
            if (Has(ROCACargoHazard.Flammable) && dinfo.Def != DamageDefOf.Flame && dinfo.Def.ExternalViolenceFor(parent))
            {
                Spill();
                if (Rand.Chance(Props.igniteChanceOnHit))
                {
                    FireUtility.TryStartFireIn(parent.OccupiedRect().RandomCell, parent.Map, 0.5f, dinfo.Instigator);
                }
            }
            if (Unstable && Rand.Chance(Props.explodeChanceOnHit))
            {
                parent.GetComp<CompExplosive>()?.StartWick(dinfo.Instigator);
            }
        }

        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            if (mode == DestroyMode.KillFinalize && previousMap != null && Has(ROCACargoHazard.Toxic) && ModsConfig.BiotechActive)
            {
                GasUtility.AddGas(parent.Position, previousMap, GasType.ToxGas, Props.gasPerCellDestroyed * parent.def.size.Area);
            }
        }

        public override string CompInspectStringExtra()
        {
            StringBuilder sb = new StringBuilder("ROCA_Hazard_Inspect".Translate(Props.Labels));
            foreach (string state in States)
            {
                sb.Append('\n').Append(state);
            }
            return sb.ToString();
        }

        public override void PostExposeData()
        {
            Scribe_Values.Look(ref leaking, "hazardLeaking");
            Scribe_Values.Look(ref corroding, "hazardCorroding");
            Scribe_Values.Look(ref unstable, "hazardUnstable");
            Scribe_Values.Look(ref corrosion, "hazardCorrosion");
        }
    }
}
