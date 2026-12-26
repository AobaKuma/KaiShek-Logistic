using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace ROCALogistic
{
    /// <summary>Base of the two alerts about storage crates: lists the crates it is about, each with its state.</summary>
    public abstract class Alert_ROCACrates : Alert
    {
        private readonly List<Thing> culprits = new List<Thing>();

        protected Alert_ROCACrates()
        {
            defaultPriority = AlertPriority.High;
        }

        protected abstract string TextKey { get; }

        protected abstract bool Concerns(Thing crate);

        protected abstract string Line(Thing crate);

        public override AlertReport GetReport()
        {
            culprits.Clear();
            foreach (Map map in Find.Maps)
            {
                culprits.AddRange(ROCACrates.CratesOn(map).Where(c => c.Faction == Faction.OfPlayer && Concerns(c)));
            }
            return AlertReport.CulpritsAre(culprits);
        }

        public override TaggedString GetExplanation() =>
            TextKey.Translate(culprits.Where(c => c.Spawned).Select(c => "  - " + Line(c)).ToLineList());
    }

    /// <summary>Stored cargo is losing integrity: the pallet or the room has to be improved.</summary>
    public class Alert_ROCACargoSpoiling : Alert_ROCACrates
    {
        public Alert_ROCACargoSpoiling()
        {
            defaultLabel = "ROCA_Storage_SpoilingAlertLabel".Translate();
        }

        protected override string TextKey => "ROCA_Storage_SpoilingAlertText";

        protected override bool Concerns(Thing crate) => crate.TryGetComp<CompROCAStoredCargo>().Spoiling;

        protected override string Line(Thing crate) =>
            "ROCA_Storage_SpoilingAlertLine".Translate(crate.def.label, crate.TryGetComp<CompROCAStoredCargo>().integrity.ToStringPercent()).CapitalizeFirst();
    }

    /// <summary>A crate is corroding, leaking or about to explode: the crate has to be repaired. Also for crates left over from an order.</summary>
    public class Alert_ROCADangerousCargo : Alert_ROCACrates
    {
        public Alert_ROCADangerousCargo()
        {
            defaultLabel = "ROCA_Hazard_AlertLabel".Translate();
        }

        protected override string TextKey => "ROCA_Hazard_AlertText";

        protected override bool Concerns(Thing crate) => crate.TryGetComp<CompROCACargoHazards>()?.States.Any() == true;

        protected override string Line(Thing crate) =>
            "ROCA_Hazard_AlertLine".Translate(crate.def.label, string.Join("ROCA_Hazard_Separator".Translate(), crate.TryGetComp<CompROCACargoHazards>().States)).CapitalizeFirst();
    }
}
