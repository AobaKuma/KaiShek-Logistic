using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// An off-map support call (呼叫支援) granted by rank or branch: supply drops, mortar/artillery
    /// fire, reinforcements. The parameters are shared; each worker reads the ones it needs.
    /// </summary>
    public class ROCA_SupportDef : Def
    {
        public Type workerClass = typeof(SupportWorker_Barrage);

        public float cooldownDays = 5f;

        /// <summary>Caller (or an ally within <see cref="radioRange"/>) must carry a radio, or the colony needs a powered comms console.</summary>
        public bool requiresRadio = true;
        public float radioRange = 12f;

        /// <summary>Radius drawn while targeting.</summary>
        public float targetingRadius = 3f;

        // ---- barrage ----
        /// <summary>Round fired from the map edge; its own projectile props decide damage, blast and smoke.</summary>
        public ThingDef projectileDef;
        public int shells = 6;
        public float scatterRadius = 4f;
        /// <summary>Time from the call until the first round lands (the launch is moved earlier to cover the flight).</summary>
        public int initialDelayTicks = 300;
        public int intervalTicks = 40;

        // ---- supply drop ----
        public List<ThingDefCountClass> things = new List<ThingDefCountClass>();

        // ---- reinforcement ----
        public FactionDef factionDef;
        public float points = 300f;

        // ---- air assault (with factionDef) ----
        public List<PawnKindDefCount> pawns = new List<PawnKindDefCount>();

        public string iconPath;

        [Unsaved]
        private SupportWorker workerInt;

        public SupportWorker Worker
        {
            get
            {
                if (workerInt == null)
                {
                    workerInt = (SupportWorker)Activator.CreateInstance(workerClass);
                    workerInt.def = this;
                }
                return workerInt;
            }
        }

        public int CooldownTicks => (int)(cooldownDays * GenDate.TicksPerDay);

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors())
            {
                yield return e;
            }
            if (workerClass == null || !typeof(SupportWorker).IsAssignableFrom(workerClass))
            {
                yield return "workerClass must derive from ROCALogistic.SupportWorker";
            }
            if (workerClass != null && typeof(SupportWorker_Barrage).IsAssignableFrom(workerClass)
                && (projectileDef == null || projectileDef.projectile == null))
            {
                yield return "barrage support needs a projectileDef with <projectile> properties";
            }
            if (workerClass != null && typeof(SupportWorker_AirAssault).IsAssignableFrom(workerClass)
                && (factionDef == null || pawns.NullOrEmpty()))
            {
                yield return "air assault support needs factionDef and pawns";
            }
        }
    }
}
