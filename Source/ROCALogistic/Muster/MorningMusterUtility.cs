using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace ROCALogistic
{
    /// <summary>
    /// Shared logic for the morning muster: def lookups, finding the muster
    /// spot/ritual, and the fully-guarded automatic ritual start
    /// (modelled on vanilla PregnancyUtility.RitualAssignmentsForBirth,
    /// which starts a ritual without Dialog_BeginRitual).
    /// </summary>
    public static class MorningMusterUtility
    {
        public const string SpotDefName = "ROCA_MusterSpot";
        public const string PreceptDefName = "ROCA_Ritual_MorningMuster";
        public const string SpeakerRoleId = "speaker";
        private const int MinParticipants = 2; // speaker + at least one soldier in line

        private static ThingDef cachedSpotDef;

        /// <summary>Null when Ideology is not active (defs are load-folder gated).</summary>
        public static ThingDef SpotDef =>
            cachedSpotDef ?? (cachedSpotDef = DefDatabase<ThingDef>.GetNamedSilentFail(SpotDefName));

        /// <summary>First player-faction muster spot on the map, or null.</summary>
        public static Thing FindMusterSpot(Map map)
        {
            if (map == null || SpotDef == null)
            {
                return null;
            }
            List<Thing> spots = map.listerThings.ThingsOfDef(SpotDef);
            for (int i = 0; i < spots.Count; i++)
            {
                if (spots[i].Spawned && spots[i].Faction == Faction.OfPlayer)
                {
                    return spots[i];
                }
            }
            return null;
        }

        /// <summary>The morning-muster ritual precept in any player ideo, or null.</summary>
        public static Precept_Ritual FindMusterRitual()
        {
            if (!ModsConfig.IdeologyActive || Faction.OfPlayer?.ideos == null)
            {
                return null;
            }
            foreach (Ideo ideo in Faction.OfPlayer.ideos.AllIdeos)
            {
                foreach (Precept precept in ideo.PreceptsListForReading)
                {
                    if (precept is Precept_Ritual r && r.def.defName == PreceptDefName)
                    {
                        return r;
                    }
                }
            }
            return null;
        }

        /// <summary>
        /// Attempts to start the muster ritual immediately at the given spot.
        /// Returns true only when the ritual lord was actually created.
        /// Never throws; any failure returns false so the caller can fall back
        /// to the manual obligation flow.
        /// </summary>
        public static bool TryAutoStartMuster(Precept_Ritual ritual, Thing spot)
        {
            try
            {
                if (ritual?.behavior == null || spot == null || !spot.Spawned)
                {
                    return false;
                }
                Map map = spot.Map;
                TargetInfo target = spot;

                // Vanilla validation first (already running, blacklisted layer, ...).
                if (ritual.behavior.CanStartRitualNow(target, ritual) != null)
                {
                    return false;
                }

                List<Pawn> attendees = map.mapPawns.FreeColonistsSpawned
                    .Where(p => CanAttend(p, spot))
                    .ToList();
                if (attendees.Count < MinParticipants)
                {
                    return false;
                }

                Pawn speaker = PickSpeaker(ritual, attendees, target);
                if (speaker == null)
                {
                    return false;
                }

                var assignments = new RitualRoleAssignments(ritual, target);
                assignments.Setup(
                    allPawns: attendees,
                    nonAssignablePawns: new List<Pawn>(),
                    forcedRoles: new Dictionary<string, Pawn> { { SpeakerRoleId, speaker } },
                    requiredPawns: null,
                    selectedPawn: speaker);
                assignments.FillPawns(null, target);
                if (!assignments.AnyPawnAssigned(SpeakerRoleId))
                {
                    return false;
                }

                ritual.behavior.TryExecuteOn(target, speaker, ritual, null, assignments, playerForced: true);

                // TryExecuteOn fails silently; confirm the lord really exists.
                bool started = Find.IdeoManager.GetActiveRituals(map)
                    .Any(l => l.Ritual == ritual);
                if (started)
                {
                    Messages.Message(
                        "ROCA_MusterStarted".Translate(speaker.LabelShort),
                        new LookTargets(spot),
                        MessageTypeDefOf.NeutralEvent);
                }
                return started;
            }
            catch (Exception e)
            {
                Log.Error($"[ROCA] Auto muster start failed, falling back to manual obligation: {e}");
                return false;
            }
        }

        private static bool CanAttend(Pawn p, Thing spot)
        {
            return !p.Dead
                && !p.Downed
                && !p.InMentalState
                && !p.Drafted
                && !p.IsPrisoner
                && p.GetLord() == null
                && !p.IsQuestLodger()
                && p.health.capacities.CapableOf(PawnCapacityDefOf.Moving)
                && p.CanReach(spot, PathEndMode.Touch, Danger.Some);
        }

        private static Pawn PickSpeaker(Precept_Ritual ritual, List<Pawn> attendees, TargetInfo target)
        {
            RitualRole role = ritual.behavior.def.roles?
                .FirstOrDefault(r => r.id == SpeakerRoleId);

            IEnumerable<Pawn> eligible = attendees;
            if (role != null)
            {
                eligible = attendees.Where(p =>
                    role.AppliesToPawn(p, out _, target, null, null, ritual, skipReason: true));
            }
            // Duty officer: the ideo leader if present, otherwise the loudest voice.
            return eligible
                .OrderByDescending(p => ritual.ideo.GetRole(p) is Precept_RoleSingle ? 1 : 0)
                .ThenByDescending(p => p.GetStatValue(StatDefOf.SocialImpact))
                .FirstOrDefault();
        }
    }
}
