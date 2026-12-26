using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// QuestNode_Root_Bossgroup for an enemy that is not the mechanoid hive: the group belongs to NORIMCO, walks in from
    /// the map edge, and the last boss to fall leaves one piece of intelligence (vanilla puts the reward on the race,
    /// so every ordinary raider of that kind would drop it).
    /// </summary>
    public class QuestNode_Root_ROCABossgroup : QuestNode
    {
        /// <summary>Time to prepare: arrives after the first, held back at most until the second while visitors are on the map.</summary>
        public IntRange earliestTicks = new IntRange(30000, 50000);
        public int latestTicks = 60000;

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            Quest quest = QuestGen.quest;
            Map map = slate.Get<Map>("map");
            BossgroupDef def = slate.Get<BossgroupDef>("bossgroup");
            int waveIndex = slate.Get("wave", 0);
            BossGroupWave wave = def.GetWave(waveIndex);
            Faction faction = ROCABossgroups.EnemyFaction;
            string bossLabel = def.boss.kindDef.label;

            // Only the leaders exist from the start, because the other parts follow them. The escorts are made on arrival.
            List<Pawn> bosses = new List<Pawn>();
            for (int i = 0; i < wave.bossCount; i++)
            {
                Pawn p = ROCABossgroups.Generate(def.boss.kindDef, faction, map.Tile);
                Find.WorldPawns.PassToWorld(p);
                bosses.Add(p);
            }

            slate.Set("mapParent", map.Parent);
            string arrives = QuestGen.GenerateNewSignal("BossgroupArrives");
            QuestPart_BossgroupArrives wait = new QuestPart_BossgroupArrives
            {
                mapParent = map.Parent,
                bossgroupDef = def,
                minDelay = earliestTicks.RandomInRange,
                maxDelay = latestTicks,
                inSignalEnable = slate.Get<string>("inSignal")
            };
            wait.outSignalsCompleted.Add(arrives);
            quest.AddPart(wait);
            QuestPart_ROCABossgroupArrival arrival = new QuestPart_ROCABossgroupArrival
            {
                inSignal = arrives,
                mapParent = map.Parent,
                arrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn,
                sendStandardLetter = false,
                bossgroup = def,
                wave = waveIndex,
                faction = faction
            };
            arrival.pawns.AddRange(bosses);
            quest.AddPart(arrival);

            quest.Letter(LetterDefOf.NeutralEvent, relatedFaction: faction, label: "ROCA_Boss_CalledLabel".Translate(bossLabel).CapitalizeFirst(),
                text: "ROCA_Boss_CalledText".Translate(faction.NameColored, bossLabel, def.GetWaveDescription(waveIndex)));
            // Biotech's own letter, when there is one.
            LetterDef letter = DefDatabase<LetterDef>.GetNamedSilentFail("Bossgroup") ?? LetterDefOf.ThreatBig;
            quest.Letter(letter, arrives, relatedFaction: faction, lookTargets: bosses, label: "ROCA_Boss_ArrivedLabel".Translate(bossLabel).CapitalizeFirst(),
                text: "ROCA_Boss_ArrivedText".Translate(faction.NameColored, def.LeaderDescription, def.GetWaveDescription(waveIndex)));
            quest.Alert("ROCA_Boss_Alert".Translate(bossLabel).CapitalizeFirst(), "ROCA_Boss_AlertText".Translate(bossLabel, def.GetWaveDescription(waveIndex)),
                critical: true, inSignalDisable: arrives);

            QuestPart_ROCABossgroup lord = new QuestPart_ROCABossgroup { faction = faction, mapParent = map.Parent, inSignal = arrives };
            lord.pawns.AddRange(bosses);
            lord.bosses.AddRange(bosses);
            quest.AddPart(lord);

            QuestPart_ROCABossgroupOutcome outcome = new QuestPart_ROCABossgroupOutcome { bossgroup = def, faction = faction, mapParent = map.Parent, inSignalEnable = arrives };
            outcome.bosses.AddRange(bosses);
            quest.AddPart(outcome);
            quest.End(QuestEndOutcome.Unknown, 0, null, QuestGenUtility.HardcodedSignalWithQuestID("mapParent.Destroyed"));
        }

        protected override bool TestRunInt(Slate slate) =>
            slate.Exists("map") && slate.TryGet("bossgroup", out BossgroupDef def) && def != null && ROCABossgroups.EnemyFaction != null;
    }
}
