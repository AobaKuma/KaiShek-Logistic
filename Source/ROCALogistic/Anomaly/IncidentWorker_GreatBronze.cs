using RimWorld;
using Verse;

namespace ROCALogistic
{
    public class GreatBronzeIncidentExtension : DefModExtension
    {
        public ThingDef bronze;
        public ThingDef skyfaller;
    }

    /// <summary>Vanilla's obelisk incident with our own skyfaller, so that a statue falls and not an obelisk.</summary>
    public class IncidentWorker_GreatBronze : IncidentWorker_Obelisk
    {
        private GreatBronzeIncidentExtension Ext => def.GetModExtension<GreatBronzeIncidentExtension>();

        public override ThingDef ObeliskDef => Ext.bronze;

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = (Map)parms.target;
            if (!TryFindCell(map, out IntVec3 cell))
            {
                return false;
            }
            Skyfaller falling = SkyfallerMaker.SpawnSkyfaller(Ext.skyfaller, ThingMaker.MakeThing(Ext.bronze), cell, map);
            falling.impactLetter = LetterMaker.MakeLetter(def.letterLabel, def.letterText, def.letterDef ?? LetterDefOf.NeutralEvent, new TargetInfo(cell, map));
            return true;
        }

        /// <summary>The same rules as vanilla's, which are private.</summary>
        private bool TryFindCell(Map map, out IntVec3 cell)
        {
            return CellFinderLoose.TryFindSkyfallerCell(Ext.skyfaller, map, Ext.bronze.terrainAffordanceNeeded, out cell, 10, alwaysAvoidColonists: true, extraValidator: x =>
            {
                if (x.DistanceToEdge(map) < 20f + map.Size.x * 0.1f)
                {
                    return false;
                }
                foreach (IntVec3 c in CellRect.CenteredOn(x, Ext.bronze.Size.x, Ext.bronze.Size.z))
                {
                    if (!c.InBounds(map) || !c.Standable(map) || !c.GetAffordances(map).Contains(Ext.bronze.terrainAffordanceNeeded))
                    {
                        return false;
                    }
                }
                return true;
            });
        }
    }
}
