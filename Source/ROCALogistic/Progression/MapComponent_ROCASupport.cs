using System.Collections.Generic;
using Verse;

namespace ROCALogistic
{
    /// <summary>Legacy save data: one queued round from saves made before the move to FFF's GameComponent_CAS.</summary>
    public class PendingStrike : IExposable
    {
        public int tick;
        public IntVec3 cell;
        public ROCA_SupportDef support;
        public Pawn instigator;

        public void ExposeData()
        {
            Scribe_Values.Look(ref tick, "tick");
            Scribe_Values.Look(ref cell, "cell");
            Scribe_Defs.Look(ref support, "support");
            Scribe_References.Look(ref instigator, "instigator");
        }
    }

    /// <summary>
    /// Save-compatibility shim only. Support rounds are now edge-launched projectiles on FFF's GameComponent_CAS
    /// (<see cref="SupportBarrageUtility"/>); this hands over any rounds still pending in an older save, then stays idle.
    /// Kept so existing saves (which list this component on every map) load without errors.
    /// </summary>
    public class MapComponent_ROCASupport : MapComponent
    {
        private List<PendingStrike> pending;

        public MapComponent_ROCASupport(Map map) : base(map)
        {
        }

        public override void MapComponentTick()
        {
            // GameComponent_CAS only accepts data after its FinalizeInit, so migrate on the first tick, not at load.
            if (pending == null)
            {
                return;
            }
            float bearing = Rand.Range(0f, 360f);
            foreach (PendingStrike s in pending)
            {
                if (s?.support == null || !s.cell.InBounds(map))
                {
                    continue;
                }
                SupportBarrageUtility.ScheduleRound(s.support, map, s.instigator, s.cell, s.tick, bearing);
            }
            pending = null;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref pending, "rocaPendingStrikes", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && pending != null && pending.Count == 0)
            {
                pending = null;
            }
        }
    }
}
