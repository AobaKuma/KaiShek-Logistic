using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// The ROCA rank system (independent of Royalty).
    /// <list type="bullet">
    /// <item>The colony's soldier head count caps the highest rank anyone may hold.</item>
    /// <item>Individuals also need time in rank (停年), skills, and a free billet (編制員額).</item>
    /// <item>Enlisted and officer tracks are separate; commissioning as an officer picks a branch.</item>
    /// <item>Ranks and branches grant abilities, passive stats and off-map support calls.</item>
    /// </list>
    /// </summary>
    [StaticConstructorOnStartup]
    public static class ROCARankUtil
    {
        // Placeholder art drawn from Source/Art/Icons/Command_*.svg (render with Source/Art/render_icons.ps1).
        internal static readonly Texture2D PromoteIcon = ContentFinder<Texture2D>.Get("UI/Commands/ROCA/Promote");
        internal static readonly Texture2D CeremonyIcon = ContentFinder<Texture2D>.Get("UI/Commands/ROCA/Ceremony");
        private static readonly Texture2D SupportIcon = ContentFinder<Texture2D>.Get("UI/Commands/ROCA/CallSupport");
        internal static readonly Texture2D DischargeIcon = ContentFinder<Texture2D>.Get("UI/Commands/ROCA/Discharge");

        private static List<ROCA_RankDef> ranksAscending;
        private static List<ROCA_BranchDef> branchesOrdered;

        public static List<ROCA_RankDef> RanksAscending =>
            ranksAscending ??= DefDatabase<ROCA_RankDef>.AllDefsListForReading.OrderBy(r => r.rankOrder).ToList();

        public static List<ROCA_BranchDef> Branches =>
            branchesOrdered ??= DefDatabase<ROCA_BranchDef>.AllDefsListForReading.OrderBy(b => b.order).ToList();

        public static ROCA_RankDef LowestRank => RanksAscending.FirstOrDefault(r => r.IsEntryRank);

        // ================================================================== queries

        public static Hediff_ROCARank RankHediff(Pawn p) =>
            p?.health?.hediffSet?.GetFirstHediffOfDef(ROCA_DefOf.ROCA_Hediff_SoldierRank) as Hediff_ROCARank;

        public static ROCA_RankDef GetRank(Pawn p) => RankHediff(p)?.rank;

        public static ROCA_BranchDef GetBranch(Pawn p) => RankHediff(p)?.branch;

        public static bool IsSoldier(Pawn p) => GetRank(p) != null;

        /// <summary>Enlisted and the colony's own: quest lodgers (e.g. the DMC's wounded) carry a rank but do not count here.</summary>
        internal static bool IsColonySoldier(Pawn p) => IsSoldier(p) && !p.IsQuestLodger();

        /// <summary>Free colonists on all maps and in caravans who are enlisted.</summary>
        public static IEnumerable<Pawn> AllSoldiers()
        {
            foreach (Map m in Find.Maps)
            {
                foreach (Pawn p in m.mapPawns.FreeColonists)
                {
                    if (IsColonySoldier(p))
                    {
                        yield return p;
                    }
                }
            }
            foreach (Caravan c in Find.WorldObjects.Caravans)
            {
                if (c.Faction != Faction.OfPlayer)
                {
                    continue;
                }
                foreach (Pawn p in c.PawnsListForReading)
                {
                    if (p.IsFreeColonist && IsColonySoldier(p))
                    {
                        yield return p;
                    }
                }
            }
        }

        public static int ColonySoldierCount() => AllSoldiers().Count();

        /// <summary>Highest rank of a track the current head count allows.</summary>
        public static ROCA_RankDef HighestAttainable(ROCARankTrack track, int soldiers)
        {
            return RanksAscending.LastOrDefault(r => r.track == track && r.requiredColonySoldiers <= soldiers);
        }

        /// <summary>The highest ranks open now: the lower of what the head count and the cooperation level allow.</summary>
        public static string PromotionLimit(int soldiers)
        {
            ROCA_CooperationLevelDef level = WorldComponent_DMC.Get?.level;
            ROCA_RankDef enlisted = HighestAttainable(ROCARankTrack.Enlisted, soldiers), officer = HighestAttainable(ROCARankTrack.Officer, soldiers);
            if (level != null)
            {
                enlisted = Lower(enlisted, level.enlistedRankCap);
                officer = Lower(officer, level.officerRankCap);
            }
            return "ROCA_DMC_CapsText".Translate(enlisted?.LabelCap.ToString() ?? "-", officer?.LabelCap.ToString() ?? "ROCA_DMC_NoCommission".Translate().ToString());
        }

        /// <summary>The two limits behind <see cref="PromotionLimit"/>.</summary>
        public static string PromotionLimitTip(int soldiers)
        {
            string tip = "ROCA_Record_MaxRank".Translate(HighestAttainable(ROCARankTrack.Enlisted, soldiers)?.LabelCap.ToString() ?? "-",
                HighestAttainable(ROCARankTrack.Officer, soldiers)?.LabelCap.ToString() ?? "-");
            ROCA_CooperationLevelDef level = WorldComponent_DMC.Get?.level;
            return level == null ? tip : tip + "\n" + "ROCA_Record_CoopCap".Translate(WorldComponent_DMC.LevelLabel(level), WorldComponent_DMC.CapsText(level));
        }

        private static ROCA_RankDef Lower(ROCA_RankDef a, ROCA_RankDef b) => a == null || b == null ? null : a.rankOrder <= b.rankOrder ? a : b;

        /// <summary>
        /// How many soldiers of this rank's track may hold this rank or above. -1 = unlimited.
        /// billetMin billets are always left on top of the <paramref name="seniors"/> (holders of higher ranks), so one
        /// soldier stuck at each rank for want of skills can never keep a second from reaching the highest open rank.
        /// </summary>
        public static int BilletAllowed(ROCA_RankDef rank, int soldiers, int seniors = 0)
        {
            if (rank.billetSoldiersPer <= 0)
            {
                return -1;
            }
            int n = soldiers / rank.billetSoldiersPer;
            if (rank.billetMax > 0)
            {
                n = Mathf.Min(n, rank.billetMax);
            }
            return Mathf.Max(n, seniors + rank.billetMin);
        }

        /// <summary>Soldiers of the rank's track holding it or above, or only above it.</summary>
        public static int BilletHolders(ROCA_RankDef rank, Pawn exclude, bool seniorsOnly = false)
        {
            int n = 0;
            foreach (Pawn p in AllSoldiers())
            {
                if (p == exclude)
                {
                    continue;
                }
                ROCA_RankDef r = GetRank(p);
                if (r != null && r.track == rank.track && (seniorsOnly ? r.rankOrder > rank.rankOrder : r.rankOrder >= rank.rankOrder))
                {
                    n++;
                }
            }
            return n;
        }

        // ================================================================== promotion

        public struct PromotionOption
        {
            public ROCA_RankDef rank;
            public ROCA_BranchDef branch;
        }

        public static IEnumerable<PromotionOption> PromotionOptions(Pawn pawn)
        {
            Hediff_ROCARank h = RankHediff(pawn);
            if (h?.rank == null)
            {
                yield break;
            }
            foreach (ROCA_RankDef r in RanksAscending)
            {
                if (r.promoteFrom == null || !r.promoteFrom.Contains(h.rank))
                {
                    continue;
                }
                if (r.requiresBranch && h.branch == null)
                {
                    foreach (ROCA_BranchDef b in Branches)
                    {
                        yield return new PromotionOption { rank = r, branch = b };
                    }
                }
                else
                {
                    yield return new PromotionOption { rank = r, branch = h.branch };
                }
            }
        }

        /// <summary>All reasons the pawn cannot take this promotion now. Empty = eligible.</summary>
        public static List<string> PromotionBlockers(Pawn pawn, ROCA_RankDef target, ROCA_BranchDef branch)
        {
            List<string> reasons = new List<string>();
            Hediff_ROCARank h = RankHediff(pawn);
            int soldiers = ColonySoldierCount();

            // Rank is granted by the Defense Mobilization Command: none while out of contact or after its collapse.
            AcceptanceReport dmc = WorldComponent_DMC.CanEnlistOrPromote();
            if (!dmc.Accepted)
            {
                reasons.Add(dmc.Reason);
            }
            else
            {
                // The cooperation level caps how high anyone may be promoted.
                AcceptanceReport coop = WorldComponent_DMC.CooperationAllows(target);
                if (!coop.Accepted)
                {
                    reasons.Add(coop.Reason);
                }
            }
            if (soldiers < target.requiredColonySoldiers)
            {
                reasons.Add("ROCA_Block_Soldiers".Translate(target.requiredColonySoldiers, soldiers));
            }
            string timeInRank = h != null ? ROCATimeInRank.Blocker(h, target) : null;
            if (timeInRank != null)
            {
                reasons.Add(timeInRank);
            }
            string serviceLimit = h != null ? DMCServiceAge.PromotionBlocker(h, target) : null;
            if (serviceLimit != null)
            {
                reasons.Add(serviceLimit);
            }
            IEnumerable<ROCA_SkillReq> skills = target.skillRequirements ?? Enumerable.Empty<ROCA_SkillReq>();
            if (target.track == ROCARankTrack.Officer && branch?.skillRequirements != null)
            {
                skills = skills.Concat(branch.skillRequirements);
            }
            foreach (ROCA_SkillReq req in skills)
            {
                if (req?.skill != null && !req.Satisfied(pawn))
                {
                    reasons.Add("ROCA_Block_Skill".Translate(req.skill.LabelCap, req.minLevel, req.CurrentLevel(pawn)));
                }
            }
            int allowed = BilletAllowed(target, soldiers, BilletHolders(target, pawn, seniorsOnly: true));
            if (allowed >= 0)
            {
                int holders = BilletHolders(target, pawn);
                if (holders >= allowed)
                {
                    reasons.Add("ROCA_Block_Billet".Translate(holders, allowed));
                }
            }
            if (pawn.Downed || pawn.InMentalState)
            {
                reasons.Add("ROCA_Block_Incapable".Translate());
            }
            return reasons;
        }

        public static void Promote(Pawn pawn, ROCA_RankDef rank, ROCA_BranchDef branch)
        {
            ROCA_RankDef old = GetRank(pawn);
            SetRank(pawn, rank, branch);
            if (old != null && old != rank)
            {
                Messages.Message("ROCA_PromotedMessage".Translate(pawn.LabelShort, RankHediff(pawn).Label, pawn.Named("PAWN")),
                    pawn, MessageTypeDefOf.PositiveEvent);
                if (ROCA_DefOf.ROCA_Thought_Promoted != null)
                {
                    pawn.needs?.mood?.thoughts?.memories?.TryGainMemory(ROCA_DefOf.ROCA_Thought_Promoted);
                }
            }
        }

        // ================================================================== grants

        private static IEnumerable<ROCA_RankDef> CareerRanks(Hediff_ROCARank h)
        {
            if (h == null)
            {
                yield break;
            }
            foreach (ROCA_RankDef r in h.history)
            {
                yield return r;
            }
            if (h.rank != null && !h.history.Contains(h.rank))
            {
                yield return h.rank;
            }
        }

        private static IEnumerable<ROCA_BranchGrant> ActiveBranchGrants(Hediff_ROCARank h)
        {
            if (h?.branch == null)
            {
                yield break;
            }
            foreach (ROCA_BranchGrant g in h.branch.grants)
            {
                if (g.Active(h.rank))
                {
                    yield return g;
                }
            }
        }

        /// <summary>Rounded down, so an unmet requirement never reads as met.</summary>
        public static string YearsText(float years) => (Mathf.Floor(years * 100f + 0.001f) / 100f).ToString("0.##");

        public static HashSet<AbilityDef> GrantedAbilities(Hediff_ROCARank h)
        {
            HashSet<AbilityDef> set = new HashSet<AbilityDef>();
            foreach (ROCA_RankDef r in CareerRanks(h))
            {
                set.AddRange(r.abilities);
            }
            foreach (ROCA_BranchGrant g in ActiveBranchGrants(h))
            {
                set.AddRange(g.abilities);
            }
            return set;
        }

        public static List<ROCA_SupportDef> GrantedSupports(Pawn pawn)
        {
            Hediff_ROCARank h = RankHediff(pawn);
            List<ROCA_SupportDef> list = new List<ROCA_SupportDef>();
            foreach (ROCA_RankDef r in CareerRanks(h))
            {
                foreach (ROCA_SupportDef s in r.supports)
                {
                    if (!list.Contains(s))
                    {
                        list.Add(s);
                    }
                }
            }
            foreach (ROCA_BranchGrant g in ActiveBranchGrants(h))
            {
                foreach (ROCA_SupportDef s in g.supports)
                {
                    if (!list.Contains(s))
                    {
                        list.Add(s);
                    }
                }
            }
            return list;
        }

        private static HashSet<AbilityDef> allSystemAbilities;

        private static HashSet<AbilityDef> AllSystemAbilities()
        {
            if (allSystemAbilities == null)
            {
                allSystemAbilities = new HashSet<AbilityDef>();
                foreach (ROCA_RankDef r in DefDatabase<ROCA_RankDef>.AllDefsListForReading)
                {
                    allSystemAbilities.AddRange(r.abilities);
                }
                foreach (ROCA_BranchDef b in DefDatabase<ROCA_BranchDef>.AllDefsListForReading)
                {
                    foreach (ROCA_BranchGrant g in b.grants)
                    {
                        allSystemAbilities.AddRange(g.abilities);
                    }
                }
            }
            return allSystemAbilities;
        }

        public static void SyncAbilities(Pawn pawn)
        {
            if (pawn?.abilities == null)
            {
                return;
            }
            HashSet<AbilityDef> should = GrantedAbilities(RankHediff(pawn));
            foreach (AbilityDef def in AllSystemAbilities())
            {
                bool has = pawn.abilities.GetAbility(def) != null;
                if (should.Contains(def))
                {
                    if (!has)
                    {
                        pawn.abilities.GainAbility(def);
                    }
                }
                else if (has)
                {
                    pawn.abilities.RemoveAbility(def);
                }
            }
        }

        // ================================================================== mutations

        public static void SetRank(Pawn pawn, ROCA_RankDef rank, ROCA_BranchDef branch)
        {
            if (pawn?.health == null || rank == null)
            {
                return;
            }
            Hediff_ROCARank h = RankHediff(pawn);
            if (h == null)
            {
                h = (Hediff_ROCARank)pawn.health.AddHediff(ROCA_DefOf.ROCA_Hediff_SoldierRank);
            }
            if (h.rank != null && !h.history.Contains(h.rank))
            {
                h.history.Add(h.rank);
            }
            h.rank = rank;
            if (rank.track == ROCARankTrack.Officer)
            {
                h.branch = branch ?? h.branch ?? Branches.FirstOrDefault();
            }
            else
            {
                h.branch = null;
            }
            h.tickRankAchieved = Find.TickManager.TicksGame;
            h.creditTicks = 0;
            h.refresherTaken = false;
            h.serviceAgeWarned = false; // another rank, another age limit
            h.Notify_RankChanged();
            SyncAbilities(pawn);
        }

        public static void Enlist(Pawn pawn)
        {
            if (LowestRank != null)
            {
                SetRank(pawn, LowestRank, null);
            }
        }

        public static void Discharge(Pawn pawn)
        {
            Hediff_ROCARank h = RankHediff(pawn);
            if (h != null)
            {
                pawn.health.RemoveHediff(h);
            }
            SyncAbilities(pawn);
        }

        /// <summary>Repairs records from older versions of the rank system on load.</summary>
        public static void FixupLoaded(Hediff_ROCARank h)
        {
            if (h.rank == null)
            {
                h.rank = LowestRank;
            }
            if (h.rank == null)
            {
                return;
            }
            if (h.rank.track == ROCARankTrack.Officer && h.branch == null)
            {
                h.branch = Branches.FirstOrDefault();
            }
            if (h.history.Count == 0)
            {
                // Old saves had no history: assume a normal career up this rank's own track.
                foreach (ROCA_RankDef r in RanksAscending)
                {
                    if (r.track == h.rank.track && r.rankOrder < h.rank.rankOrder)
                    {
                        h.history.Add(r);
                    }
                }
            }
            if (h.tickRankAchieved == -1)
            {
                h.tickRankAchieved = Find.TickManager?.TicksGame ?? 0;
            }
        }

        // ================================================================== support calls

        public static bool HasRadioAccess(Pawn pawn, ROCA_SupportDef s)
        {
            if (!s.requiresRadio)
            {
                return true;
            }
            Map map = pawn.MapHeld;
            if (map == null)
            {
                return false;
            }
            foreach (Pawn ally in ROCAAbilityUtil.NearbyAllies(pawn, s.radioRange, includeCaster: true))
            {
                if (ally.apparel == null)
                {
                    continue;
                }
                foreach (Apparel a in ally.apparel.WornApparel)
                {
                    if (a.TryGetComp<CompRadioBackpack>() != null)
                    {
                        return true;
                    }
                }
            }
            foreach (Building b in map.listerBuildings.allBuildingsColonist)
            {
                // CanUseCommsNow covers power, solar flares and FFF jamming.
                if (b is Building_CommsConsole console && console.CanUseCommsNow)
                {
                    return true;
                }
            }
            return false;
        }

        /// <param name="unit">The support unit it is asked of; null for a call the soldier has by rank or branch.</param>
        public static AcceptanceReport CanCallSupport(Pawn pawn, ROCA_SupportDef s, DMCSupportUnit unit = null)
        {
            Hediff_ROCARank h = RankHediff(pawn);
            if (h == null)
            {
                return false;
            }
            if (!pawn.Spawned || pawn.Downed || pawn.InMentalState)
            {
                return "ROCA_Block_Incapable".Translate();
            }
            if (WorldComponent_DMC.Get?.collapsed == true)
            {
                return "ROCA_Support_DMCCollapsed".Translate();
            }
            if (unit != null)
            {
                AcceptanceReport fromUnit = WorldComponent_DMC.Get?.CanCallUnitSupport(pawn, unit, s) ?? false;
                if (!fromUnit.Accepted)
                {
                    return fromUnit;
                }
            }
            else
            {
                int cd = h.CooldownTicksLeft(s);
                if (cd > 0)
                {
                    return "ROCA_Support_Cooldown".Translate(cd.ToStringTicksToPeriod());
                }
            }
            if (s.requiresRadio && CompRadioBackpack.CommsJammed(pawn.MapHeld))
            {
                return "ROCA_Support_Jammed".Translate();
            }
            if (!HasRadioAccess(pawn, s))
            {
                return "ROCA_Support_NoRadio".Translate();
            }
            return s.Worker.CanUseNow(pawn);
        }

        /// <summary>Every support call open to the soldier: by rank and branch, then those of the support units they command.</summary>
        public static List<(DMCSupportUnit unit, ROCA_SupportDef support)> SupportCalls(Pawn pawn)
        {
            List<(DMCSupportUnit, ROCA_SupportDef)> calls = GrantedSupports(pawn).Select(s => ((DMCSupportUnit)null, s)).ToList();
            if (WorldComponent_DMC.Get is WorldComponent_DMC c)
            {
                calls.AddRange(c.UnitSupports(pawn));
            }
            return calls;
        }

        public static void BeginCallSupport(Pawn pawn, ROCA_SupportDef s, DMCSupportUnit unit = null)
        {
            TargetingParameters tp = new TargetingParameters
            {
                canTargetLocations = true,
                canTargetPawns = false,
                canTargetBuildings = false,
                canTargetItems = false,
            };
            Map map = pawn.Map;
            Find.Targeter.BeginTargeting(tp, target =>
            {
                AcceptanceReport valid = s.Worker.ValidTarget(map, target.Cell);
                if (!valid.Accepted)
                {
                    if (!valid.Reason.NullOrEmpty())
                    {
                        Messages.Message(valid.Reason, MessageTypeDefOf.RejectInput, historical: false);
                    }
                    return;
                }
                AcceptanceReport can = CanCallSupport(pawn, s, unit);
                if (!can.Accepted)
                {
                    return;
                }
                if (s.Worker.Execute(pawn, target.Cell))
                {
                    if (unit != null)
                    {
                        unit.Notify_SupportUsed(s);
                    }
                    else
                    {
                        RankHediff(pawn)?.Notify_SupportUsed(s);
                    }
                }
            }, highlightAction: target =>
            {
                // Called from TargeterUpdate, so mesh drawing works here (not in OnGUI).
                if (target.IsValid)
                {
                    s.Worker.DrawTarget(map, target.Cell);
                }
            }, targetValidator: target => target.IsValid && s.Worker.ValidTarget(map, target.Cell).Accepted, caster: pawn, onGuiAction: target =>
            {
                // A click on such a cell does nothing, so say why beforehand.
                if (target.IsValid && s.Worker.ValidTarget(map, target.Cell) is { Accepted: false } no && !no.Reason.NullOrEmpty())
                {
                    Widgets.MouseAttachedLabel(no.Reason);
                }
            });
        }

        // ================================================================== UI

        // ---------------------------------------------------------------- promotion routes

        /// <summary>How a promotion is carried out.</summary>
        public enum PromotionRoute
        {
            /// <summary>Order from higher command, effective at once (enlisted and NCO ranks, within their tier).</summary>
            Direct,
            /// <summary>Training quest (soldier to NCO, NCO to officer, major); the rank is conferred on graduation.</summary>
            Training,
            /// <summary>Promotion ceremony presided by a superior officer in the colony.</summary>
            Ceremony,
            /// <summary>Quest: nobody in the colony outranks the new rank, so headquarters sends an officer to preside.</summary>
            Conferral,
        }

        public static PromotionRoute RouteFor(Pawn pawn, ROCA_RankDef rank)
        {
            if (ROCAOfficerTrainingUtil.RequiresTraining(rank))
            {
                return PromotionRoute.Training;
            }
            if (ROCACeremonyUtil.RequiresCeremony(pawn, rank))
            {
                return PromotionRoute.Ceremony;
            }
            return ROCAConferralUtil.RequiresConferral(pawn, rank) ? PromotionRoute.Conferral : PromotionRoute.Direct;
        }

        /// <summary>Eligibility blockers plus those of the route (only checked once the pawn is otherwise eligible).</summary>
        public static List<string> FullBlockers(Pawn pawn, PromotionOption o, out PromotionRoute route)
        {
            route = RouteFor(pawn, o.rank);
            List<string> blockers = PromotionBlockers(pawn, o.rank, o.branch);
            if (blockers.Count > 0)
            {
                return blockers;
            }
            if (route == PromotionRoute.Training)
            {
                AcceptanceReport can = ROCAOfficerTrainingUtil.CanRequest(pawn, o.rank);
                if (!can.Accepted)
                {
                    blockers.Add(can.Reason.NullOrEmpty() ? "ROCA_Training_CannotArrange".Translate().ToString() : can.Reason);
                }
            }
            else if (route == PromotionRoute.Ceremony)
            {
                blockers.AddRange(ROCACeremonyUtil.CeremonyBlockers(pawn, o.rank));
            }
            else if (route == PromotionRoute.Conferral)
            {
                AcceptanceReport can = ROCAConferralUtil.CanRequest(pawn);
                if (!can.Accepted)
                {
                    blockers.Add(can.Reason);
                }
            }
            return blockers;
        }

        public static string OptionLabel(Pawn pawn, PromotionOption o, PromotionRoute route)
        {
            string label = o.branch != null && o.rank.requiresBranch && GetBranch(pawn) == null
                ? "ROCA_RankLabelWithBranch".Translate(o.rank.LabelCap, o.branch.label).ToString()
                : o.rank.LabelCap.ToString();
            switch (route)
            {
                case PromotionRoute.Training:
                    return "ROCA_Training_MenuLabel".Translate(label).ToString();
                case PromotionRoute.Ceremony:
                    return "ROCA_Ceremony_MenuLabel".Translate(label).ToString();
                case PromotionRoute.Conferral:
                    return "ROCA_Conferral_MenuLabel".Translate(label).ToString();
                default:
                    return label;
            }
        }

        public static string RouteDescription(PromotionRoute route)
        {
            switch (route)
            {
                case PromotionRoute.Training:
                    return "ROCA_Training_MenuDesc".Translate();
                case PromotionRoute.Ceremony:
                    return "ROCA_Ceremony_MenuDesc".Translate();
                case PromotionRoute.Conferral:
                    return "ROCA_Conferral_MenuDesc".Translate();
                default:
                    return null;
            }
        }

        public static void ExecutePromotion(Pawn pawn, PromotionOption o, PromotionRoute route, Thing ground)
        {
            switch (route)
            {
                case PromotionRoute.Training:
                    ROCAOfficerTrainingUtil.RequestTraining(pawn, o.rank, o.branch);
                    break;
                case PromotionRoute.Ceremony:
                    ROCACeremonyUtil.OpenPlanner(pawn, o, ground);
                    break;
                case PromotionRoute.Conferral:
                    ROCAConferralUtil.Request(pawn, o.rank, o.branch);
                    break;
                default:
                    Promote(pawn, o.rank, o.branch);
                    break;
            }
        }

        // ---------------------------------------------------------------- assembly ground menus

        /// <summary>Soldiers present on the map, most senior first.</summary>
        public static IEnumerable<Pawn> SoldiersOn(Map map) =>
            map.mapPawns.FreeColonistsSpawned.Where(p => !p.IsSlave && IsColonySoldier(p)).OrderByDescending(p => GetRank(p).rankOrder);

        public struct EligiblePromotion
        {
            public Pawn pawn;
            public PromotionOption option;
            public PromotionRoute route;
        }

        /// <summary>Every promotion on the map with nothing blocking it right now.</summary>
        public static List<EligiblePromotion> EligiblePromotions(Map map)
        {
            List<EligiblePromotion> list = new List<EligiblePromotion>();
            foreach (Pawn p in SoldiersOn(map))
            {
                foreach (PromotionOption o in PromotionOptions(p))
                {
                    if (FullBlockers(p, o, out PromotionRoute route).Count == 0)
                    {
                        list.Add(new EligiblePromotion { pawn = p, option = o, route = route });
                    }
                }
            }
            return list;
        }

        private static string RosterLabel(Pawn p) => "ROCA_Assembly_RosterEntry".Translate(p.LabelShort, RankHediff(p).Label);

        /// <summary>Pick a soldier, then one of their next ranks.</summary>
        public static void OpenPromotionRoster(Thing ground)
        {
            HashSet<Pawn> eligible = EligiblePromotions(ground.Map).Select(e => e.pawn).ToHashSet();
            OpenMenu(SoldiersOn(ground.Map).OrderByDescending(p => eligible.Contains(p)).Select(p =>
                new FloatMenuOption(RosterLabel(p) + (eligible.Contains(p) ? " ★" : ""), () => OpenPromotionMenu(p, ground))));
        }

        public static void OpenCeremonyMenu(Thing ground)
        {
            if (Dialog_PromotionCeremony.Available)
            {
                Find.WindowStack.Add(new Dialog_PromotionCeremony(ground));
                return;
            }
            OpenMenu(EligiblePromotions(ground.Map).Where(e => e.route == PromotionRoute.Ceremony).Select(e =>
                new FloatMenuOption(e.pawn.LabelShort + " → " + OptionLabel(e.pawn, e.option, e.route),
                    () => ExecutePromotion(e.pawn, e.option, e.route, ground))));
        }

        public static void OpenDischargeMenu(Thing ground)
        {
            OpenMenu(SoldiersOn(ground.Map).Select(p => new FloatMenuOption(RosterLabel(p),
                () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "ROCA_DischargeConfirm".Translate(p.LabelShort, p.Named("PAWN")), () => Discharge(p), destructive: true)))));
        }

        private static void OpenMenu(IEnumerable<FloatMenuOption> options)
        {
            List<FloatMenuOption> list = options.ToList();
            if (list.Count > 0)
            {
                Find.WindowStack.Add(new FloatMenu(list));
            }
        }

        private static void OpenPromotionMenu(Pawn pawn, Thing ground)
        {
            List<FloatMenuOption> opts = new List<FloatMenuOption>();
            foreach (PromotionOption o in PromotionOptions(pawn))
            {
                PromotionOption opt = o;
                List<string> blockers = FullBlockers(pawn, opt, out PromotionRoute route);
                string label = OptionLabel(pawn, opt, route);
                FloatMenuOption fmo = blockers.Count == 0
                    ? new FloatMenuOption(label, () => ExecutePromotion(pawn, opt, route, ground),
                        opt.branch?.Icon ?? opt.rank.Icon ?? PromoteIcon, Color.white)
                    : new FloatMenuOption(label + " (" + blockers[0] + ")", null);
                string desc = opt.rank.description;
                if (opt.branch != null && opt.rank.requiresBranch && GetBranch(pawn) == null)
                {
                    desc = opt.branch.description + "\n\n" + desc;
                }
                string routeDesc = RouteDescription(route);
                if (!routeDesc.NullOrEmpty())
                {
                    desc += "\n\n" + routeDesc;
                }
                if (blockers.Count > 0)
                {
                    desc += "\n\n" + string.Join("\n", blockers.Select(b => "- " + b));
                }
                fmo.tooltip = desc;
                opts.Add(fmo);
            }
            if (opts.Count == 0)
            {
                opts.Add(new FloatMenuOption("ROCA_Promote_Max".Translate(), null));
            }
            else
            {
                opts.Add(RefresherOption(pawn));
            }
            Find.WindowStack.Add(new FloatMenu(opts));
        }

        /// <summary>The in-service course (在職進修): no promotion, but its days count twice toward the time in rank.</summary>
        private static FloatMenuOption RefresherOption(Pawn pawn)
        {
            QuestNode_Root_ROCAOfficerTraining course = ROCAOfficerTrainingUtil.RefresherConfig;
            AcceptanceReport can = ROCAOfficerTrainingUtil.CanRequestRefresher(pawn);
            string label = "ROCA_Refresher_MenuLabel".Translate();
            return new FloatMenuOption(can.Accepted ? label : label + " (" + can.Reason + ")", can.Accepted ? () => ROCAOfficerTrainingUtil.RequestRefresher(pawn) : (System.Action)null)
            {
                tooltip = "ROCA_Refresher_MenuDesc".Translate(course.refresherDays.min, course.refresherDays.max, course.refresherMinRank.label).ToString(),
            };
        }

        private static void OpenSupportMenu(Pawn pawn)
        {
            List<FloatMenuOption> opts = new List<FloatMenuOption>();
            foreach ((DMCSupportUnit unit, ROCA_SupportDef sup) in SupportCalls(pawn))
            {
                AcceptanceReport can = CanCallSupport(pawn, sup, unit);
                string label = unit != null ? "ROCA_DMC_SupportOption".Translate(sup.LabelCap, unit.Label).ToString() : sup.LabelCap.ToString();
                float days = unit != null ? DMCSupportUnit.CooldownDays(sup) : sup.cooldownDays * WorldComponent_DMC.SupportCooldownFactor;
                FloatMenuOption fmo = can.Accepted
                    ? new FloatMenuOption(label, () => BeginCallSupport(pawn, sup, unit))
                    : new FloatMenuOption(label + " (" + can.Reason + ")", null);
                fmo.tooltip = sup.description + "\n\n" + "ROCA_Support_CooldownInfo".Translate(days.ToString("0.#"));
                opts.Add(fmo);
            }
            Find.WindowStack.Add(new FloatMenu(opts));
        }

        /// <summary>
        /// What a soldier does personally: support calls. The service record is a tab (<see cref="ITab_ROCAService"/>);
        /// promotion, ceremonies and discharge are ordered at the assembly ground (<see cref="CompAssemblyGround"/>).
        /// </summary>
        public static IEnumerable<Gizmo> GetRankGizmos(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned || pawn.Faction != Faction.OfPlayer || !pawn.RaceProps.Humanlike)
            {
                yield break;
            }
            if (!pawn.IsColonist || pawn.IsPrisoner || pawn.IsSlave)
            {
                yield break;
            }

            Hediff_ROCARank h = RankHediff(pawn);
            if (h?.rank == null)
            {
                // Enlisting happens through the DMC (recruiter visit / comms console), not a gizmo.
                yield break;
            }

            List<(DMCSupportUnit unit, ROCA_SupportDef support)> supports = SupportCalls(pawn);
            if (supports.Count > 0)
            {
                Command_Action call = new Command_Action
                {
                    defaultLabel = "ROCA_CallSupport".Translate(),
                    defaultDesc = "ROCA_CallSupportDesc".Translate(),
                    icon = SupportIcon,
                    action = () => OpenSupportMenu(pawn),
                };
                if (!h.AnySupportReady(supports))
                {
                    call.Disable("ROCA_Support_NoneReady".Translate());
                }
                yield return call;
            }

            if (Prefs.DevMode)
            {
                yield return new Command_Action
                {
                    defaultLabel = "DEV: promote (no reqs)",
                    action = () =>
                    {
                        List<FloatMenuOption> opts = PromotionOptions(pawn)
                            .Select(o => new FloatMenuOption(o.rank.defName + (o.branch != null ? " / " + o.branch.defName : ""),
                                () => Promote(pawn, o.rank, o.branch)))
                            .ToList();
                        if (opts.Count > 0)
                        {
                            Find.WindowStack.Add(new FloatMenu(opts));
                        }
                    },
                };
                yield return new Command_Action
                {
                    defaultLabel = "DEV: +30 days in rank",
                    action = () => h.tickRankAchieved -= 30 * GenDate.TicksPerDay,
                };
                yield return new Command_Action
                {
                    defaultLabel = "DEV: +5 days credit",
                    action = () => h.creditTicks += 5 * GenDate.TicksPerDay,
                };
                yield return new Command_Action
                {
                    defaultLabel = "DEV: reset support cooldowns",
                    action = () => h.ResetCooldowns(),
                };
            }
        }
    }
}
