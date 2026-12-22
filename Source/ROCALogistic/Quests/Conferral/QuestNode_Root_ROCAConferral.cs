using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Conferral quest (司令部授階): nobody in the colony outranks the new rank, so the Defense Mobilization Command
    /// flies in an officer who does. Flow: accept → liaison transport lands → the officer waits at the assembly
    /// ground → the player starts the ceremony → the rank is conferred → the party flies out.
    /// Slate input (from <see cref="ROCAConferralUtil.Request"/>): candidate, targetRank, targetBranch.
    /// </summary>
    public class QuestNode_Root_ROCAConferral : QuestNode
    {
        public TransportShipDef transportShipDef;
        public PawnKindDef officerKind;
        public PawnKindDef escortKind;
        public int escortCount = 2;
        /// <summary>How long the officer waits for the ceremony after landing.</summary>
        public float stayDays = 1f;

        protected override bool TestRunInt(Slate slate)
        {
            return slate.TryGet("candidate", out Pawn candidate) && slate.TryGet("targetRank", out ROCA_RankDef _)
                && ROCAConferralUtil.CanRequest(candidate).Accepted;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            Quest quest = QuestGen.quest;
            Faction faction = WorldComponent_DMC.Get?.Faction;
            if (faction == null || !slate.TryGet("candidate", out Pawn candidate) || !slate.TryGet("targetRank", out ROCA_RankDef rank))
            {
                return;
            }
            slate.TryGet("targetBranch", out ROCA_BranchDef branch);

            Pawn officer = quest.GeneratePawn(officerKind, faction);
            ROCARankUtil.SetRank(officer, ROCAConferralUtil.PresiderRankFor(rank), null);
            List<Pawn> escorts = new List<Pawn>();
            for (int i = 0; i < escortCount; i++)
            {
                escorts.Add(quest.GeneratePawn(escortKind, faction));
            }

            int stayTicks = (int)(stayDays * GenDate.TicksPerDay);
            slate.Set("asker", officer);
            slate.Set("askerRank", ROCARankUtil.GetRank(officer).label);
            slate.Set("candidate", candidate);
            slate.Set("issuerFactionName", faction.Name);
            slate.Set("oldRank", ROCAOfficerTrainingUtil.RankLabel(ROCARankUtil.GetRank(candidate), ROCARankUtil.GetBranch(candidate)));
            slate.Set("newRank", ROCAOfficerTrainingUtil.RankLabel(rank, branch));
            slate.Set("escortCount", escortCount);
            slate.Set("stayPeriod", stayTicks.ToStringTicksToPeriod());

            Reward_ROCADisplay.AddRow(quest, new Reward_ROCAPromotion
            {
                pawnName = candidate.LabelShort,
                rankLabel = ROCAOfficerTrainingUtil.RankLabel(rank, branch),
            });
            quest.AddPart(new QuestPart_ROCAConferralRequirements { candidate = candidate, rank = rank, branch = branch });
            quest.AddPart(new QuestPart_RequirementsToAcceptNoDanger { mapPawn = candidate, dangerTo = Faction.OfPlayer });
            quest.AddPart(new QuestPart_ROCAConferral
            {
                inSignalEnable = slate.Get<string>("inSignal"),
                candidate = candidate,
                rank = rank,
                branch = branch,
                officer = officer,
                party = new List<Pawn> { officer }.Concat(escorts).ToList(),
                transportShipDef = transportShipDef,
                stayTicks = stayTicks,
            });
        }
    }

    public static class ROCAConferralUtil
    {
        /// <summary>An officer promotion that no soldier of the colony has the rank to confer.</summary>
        public static bool RequiresConferral(Pawn candidate, ROCA_RankDef target) =>
            target != null && target.track == ROCARankTrack.Officer && !ROCAOfficerTrainingUtil.RequiresTraining(target)
            && !ROCACeremonyUtil.RequiresCeremony(candidate, target);

        /// <summary>The next officer rank above the one conferred, or the highest there is.</summary>
        public static ROCA_RankDef PresiderRankFor(ROCA_RankDef target)
        {
            List<ROCA_RankDef> officers = ROCARankUtil.RanksAscending.Where(r => r.track == ROCARankTrack.Officer).ToList();
            return officers.FirstOrDefault(r => r.rankOrder > target.rankOrder) ?? officers.Last();
        }

        public static Thing AssemblyGroundOn(Map map) =>
            map?.listerBuildings.allBuildingsColonist.FirstOrDefault(b => b.TryGetComp<CompAssemblyGround>() != null);

        /// <summary>Conferral quests that are offered or under way.</summary>
        public static IEnumerable<QuestPart_ROCAConferral> Open()
        {
            foreach (Quest q in Find.QuestManager.QuestsListForReading)
            {
                if (q.State != QuestState.NotYetAccepted && q.State != QuestState.Ongoing)
                {
                    continue;
                }
                foreach (QuestPart part in q.PartsListForReading)
                {
                    if (part is QuestPart_ROCAConferral c)
                    {
                        yield return c;
                    }
                }
            }
        }

        public static IEnumerable<QuestPart_ROCAConferral> Ongoing() => Open().Where(c => c.quest.State == QuestState.Ongoing);

        /// <summary>The visiting officer has come to promote exactly this pawn.</summary>
        public static bool IsConferring(Pawn presider, Pawn candidate) =>
            presider.Faction != Faction.OfPlayer && Ongoing().Any(c => c.officer == presider && c.candidate == candidate);

        public static AcceptanceReport CanRequest(Pawn candidate)
        {
            if (WorldComponent_DMC.Get?.Faction == null)
            {
                return "ROCA_Conferral_CannotArrange".Translate();
            }
            if (candidate == null || !candidate.Spawned || !candidate.Map.IsPlayerHome)
            {
                return "ROCA_Training_NotAtHome".Translate();
            }
            if (AssemblyGroundOn(candidate.Map) == null)
            {
                return "ROCA_Conferral_NoGround".Translate();
            }
            if (Open().Any(c => c.candidate == candidate))
            {
                return "ROCA_Conferral_AlreadyScheduled".Translate();
            }
            return true;
        }

        /// <summary>Generates the quest and sends the "new quest" letter. The player accepts it in the quest tab.</summary>
        public static void Request(Pawn candidate, ROCA_RankDef rank, ROCA_BranchDef branch)
        {
            QuestScriptDef def = ROCA_QuestDefOf.ROCA_OfficerConferral;
            Slate slate = new Slate();
            slate.Set("candidate", candidate);
            slate.Set("targetRank", rank);
            slate.Set("targetBranch", branch);
            AcceptanceReport can = CanRequest(candidate);
            if (can.Accepted)
            {
                slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(candidate.Map));
            }
            if (!can.Accepted || !def.CanRun(slate, candidate.Map))
            {
                Messages.Message(can.Reason.NullOrEmpty() ? "ROCA_Conferral_CannotArrange".Translate().ToString() : can.Reason,
                    candidate, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            QuestUtility.SendLetterQuestAvailable(QuestUtility.GenerateQuestAndMakeAvailable(def, slate));
        }
    }
}
