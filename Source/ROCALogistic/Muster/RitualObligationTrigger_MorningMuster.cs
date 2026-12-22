using System;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// XML-facing properties for the daily morning-muster obligation trigger.
    /// </summary>
    public class RitualObligationTrigger_MorningMusterProperties : RitualObligationTriggerProperties
    {
        /// <summary>Local hour (0-23) at which the muster fires each day.</summary>
        public int triggerHour = 6;

        public RitualObligationTrigger_MorningMusterProperties()
        {
            triggerClass = typeof(RitualObligationTrigger_MorningMuster);
        }
    }

    /// <summary>
    /// Fires once per in-game day at <see cref="triggerHour"/> local time.
    /// If the muster spot is set to automatic, the ritual is started directly
    /// (no obligation); otherwise a normal ritual obligation (letter + gizmo)
    /// is created and expires at the next muster.
    /// Robustness: never throws out of Tick, never double-fires on the same
    /// day, and skips the day entirely when loading a save past the muster window.
    /// </summary>
    public class RitualObligationTrigger_MorningMuster : RitualObligationTrigger
    {
        private const int TicksPerHour = 2500;
        private const int TicksPerDay = 60000;

        public int triggerHour = 6;

        /// <summary>Absolute local day index of the last fire (or skip). -1 = never.</summary>
        private int lastFiredDay = -1;

        private bool errorLogged;

        public override string TriggerExtraDesc =>
            "ROCA_MusterTriggerDesc".Translate(triggerHour);

        public override void Init(RitualObligationTriggerProperties props)
        {
            base.Init(props);
            if (props is RitualObligationTrigger_MorningMusterProperties p)
            {
                triggerHour = p.triggerHour;
            }
        }

        public override void Tick()
        {
            try
            {
                MusterTick();
            }
            catch (Exception e)
            {
                // A throwing trigger would break ticking for the whole ideo. Log once, keep running.
                if (!errorLogged)
                {
                    errorLogged = true;
                    Log.Error($"[ROCA] MorningMuster trigger failed: {e}");
                }
            }
        }

        private void MusterTick()
        {
            if (ritual?.behavior == null || ritual.ideo == null)
            {
                return;
            }
            if (mustBePlayerIdeo && (Faction.OfPlayer?.ideos == null || !Faction.OfPlayer.ideos.Has(ritual.ideo)))
            {
                return;
            }
            Map map = Find.AnyPlayerHomeMap;
            if (map == null || !map.Tile.Valid)
            {
                return;
            }

            long localTicks = GenTicks.TicksAbs +
                GenDate.LocalTicksOffsetFromLongitude(Find.WorldGrid.LongLatOf(map.Tile).x);
            int dayIndex = (int)(localTicks / TicksPerDay);
            int tickOfDay = (int)(localTicks % TicksPerDay);

            if (dayIndex == lastFiredDay || tickOfDay < triggerHour * TicksPerHour)
            {
                return;
            }

            // Consume today regardless of what happens next: fire at most once per day.
            lastFiredDay = dayIndex;

            // More than an hour late (e.g. save loaded at noon): skip today instead of
            // ambushing the player with an off-schedule muster.
            if (tickOfDay >= (triggerHour + 1) * TicksPerHour)
            {
                return;
            }

            // Yesterday's unanswered roll call is void: a new day starts.
            ClearStaleObligations();

            Thing spot = MorningMusterUtility.FindMusterSpot(map);
            if (spot == null)
            {
                return; // No muster spot built: nothing to target, stay silent.
            }

            bool auto = spot.TryGetComp<CompMusterControl>()?.autoMuster ?? false;
            if (auto && MorningMusterUtility.TryAutoStartMuster(ritual, spot))
            {
                return;
            }

            // Manual mode, or auto-start could not proceed: fall back to the
            // vanilla obligation flow (letter + ritual gizmo on the spot).
            ritual.AddObligation(new RitualObligation(ritual, spot, expires: true));
        }

        private void ClearStaleObligations()
        {
            if (ritual.activeObligations == null)
            {
                return;
            }
            for (int i = ritual.activeObligations.Count - 1; i >= 0; i--)
            {
                ritual.RemoveObligation(ritual.activeObligations[i]);
            }
        }

        public override void CopyTo(RitualObligationTrigger other)
        {
            base.CopyTo(other);
            if (other is RitualObligationTrigger_MorningMuster t)
            {
                t.triggerHour = triggerHour;
                t.lastFiredDay = lastFiredDay;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref triggerHour, "triggerHour", 6);
            Scribe_Values.Look(ref lastFiredDay, "lastFiredDay", -1);
        }
    }
}
