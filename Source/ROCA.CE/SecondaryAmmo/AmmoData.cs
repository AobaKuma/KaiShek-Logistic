using CombatExtended;
using Verse;

namespace ROCALogistic.CE
{
    /// <summary>Magazine state of the launcher that is not currently in use.</summary>
    public class AmmoData : IExposable
    {
        public int curMagCount;

        public AmmoDef selectedAmmo;

        public AmmoData()
        {
        }

        public AmmoData(int curMagCount, AmmoDef selectedAmmo)
        {
            this.curMagCount = curMagCount;
            this.selectedAmmo = selectedAmmo;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref curMagCount, "magCount");
            Scribe_Defs.Look(ref selectedAmmo, "selectedAmmo");
        }

        public override string ToString() => $"Magazine: {curMagCount}, Ammo: {selectedAmmo?.defName ?? "null"}";
    }
}
