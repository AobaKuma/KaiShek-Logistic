using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// "Promotion ceremony available": an officer vacancy exists, a soldier qualifies for it,
    /// and a superior officer on the same map can preside. Recomputed every few seconds.
    /// </summary>
    public class Alert_ROCACeremonyAvailable : Alert
    {
        private const int RecheckTicks = 300;

        private int lastCheck = -99999;
        private readonly List<Pawn> candidates = new List<Pawn>();

        public Alert_ROCACeremonyAvailable()
        {
            defaultLabel = "ROCA_Ceremony_AlertLabel".Translate();
            defaultPriority = AlertPriority.Medium;
        }

        private void Recalc()
        {
            int now = Find.TickManager.TicksGame;
            if (now - lastCheck < RecheckTicks)
            {
                return;
            }
            lastCheck = now;
            candidates.Clear();
            foreach (Map map in Find.Maps)
            {
                if (!map.IsPlayerHome)
                {
                    continue;
                }
                // Copied: the game refills this shared list on every query, and FullBlockers queries it again.
                foreach (Pawn p in map.mapPawns.FreeColonistsSpawned.ToList())
                {
                    if (!ROCARankUtil.IsSoldier(p) || ROCACeremonyUtil.CeremonyOf(p) != null)
                    {
                        continue;
                    }
                    foreach (ROCARankUtil.PromotionOption o in ROCARankUtil.PromotionOptions(p))
                    {
                        // Route first: it rules out most soldiers without the head counts FullBlockers makes.
                        if (ROCARankUtil.RouteFor(p, o.rank) == ROCARankUtil.PromotionRoute.Ceremony
                            && ROCARankUtil.FullBlockers(p, o, out _).Count == 0)
                        {
                            candidates.Add(p);
                            break;
                        }
                    }
                }
            }
        }

        public override TaggedString GetExplanation()
        {
            Recalc();
            return "ROCA_Ceremony_AlertDesc".Translate(candidates.Select(p => "  - " + p.LabelShort).ToLineList());
        }

        public override AlertReport GetReport()
        {
            Recalc();
            return AlertReport.CulpritsAre(candidates);
        }
    }
}
