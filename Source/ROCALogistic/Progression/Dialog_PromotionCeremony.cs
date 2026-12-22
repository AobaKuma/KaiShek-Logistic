using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;
using PromotionOption = ROCALogistic.ROCARankUtil.PromotionOption;
using PromotionRoute = ROCALogistic.ROCARankUtil.PromotionRoute;

namespace ROCALogistic
{
    /// <summary>One of the two single-pawn roles of a promotion ceremony.</summary>
    public class CeremonyRole : ILordJobRole
    {
        private readonly string labelKey;

        public CeremonyRole(string labelKey)
        {
            this.labelKey = labelKey;
        }

        public int MaxCount => 1;
        public int MinCount => 1;
        public TaggedString Label => labelKey.Translate();
        public TaggedString LabelCap => Label.CapitalizeFirst();
        public TaggedString CategoryLabel => Label;
        public TaggedString CategoryLabelCap => LabelCap;
    }

    /// <summary>
    /// Who does what in the ceremony being planned. Eligibility is worked out once: the window pauses the game.
    /// The roles depend on each other (the presider must outrank the candidate's new rank), which
    /// <see cref="Reconcile"/> settles after each change.
    /// </summary>
    public class CeremonyAssignments : ILordJobAssignmentsManager<CeremonyRole>, ILordJobCandidatePool
    {
        public readonly CeremonyRole presiderRole = new CeremonyRole("ROCA_Ceremony_RolePresider");
        public readonly CeremonyRole candidateRole = new CeremonyRole("ROCA_Ceremony_RoleCandidate");

        private readonly List<Pawn> soldiers;
        private readonly Dictionary<Pawn, List<PromotionOption>> optionsByPawn = new Dictionary<Pawn, List<PromotionOption>>();
        private readonly Dictionary<Pawn, string> candidateBlocker = new Dictionary<Pawn, string>();
        private readonly List<Pawn> spectators = new List<Pawn>();
        private readonly QuestPart_ROCAConferral conferral;
        private Pawn optionOwner;

        public Pawn Presider { get; private set; }
        public Pawn Candidate { get; private set; }

        /// <summary>The promotion to confer. Only meaningful while there is a candidate.</summary>
        public PromotionOption Option { get; private set; }

        public CeremonyAssignments(Map map, Pawn candidate, PromotionOption? option)
        {
            soldiers = ROCARankUtil.SoldiersOn(map).ToList();
            foreach (Pawn p in soldiers)
            {
                List<PromotionOption> eligible = new List<PromotionOption>();
                string blocker = null;
                foreach (PromotionOption o in ROCARankUtil.PromotionOptions(p))
                {
                    List<string> blockers = ROCARankUtil.FullBlockers(p, o, out PromotionRoute route);
                    if (route != PromotionRoute.Ceremony)
                    {
                        continue;
                    }
                    if (blockers.Count == 0)
                    {
                        eligible.Add(o);
                    }
                    else
                    {
                        blocker ??= blockers[0];
                    }
                }
                optionsByPawn[p] = eligible;
                candidateBlocker[p] = blocker ?? "ROCA_Ceremony_NoCeremonyRank".Translate(p.LabelShort).ToString();
            }

            Candidate = candidate != null && OptionsFor(candidate).Count > 0
                ? candidate
                : soldiers.FirstOrDefault(p => OptionsFor(p).Count > 0);
            Reconcile();
            if (option.HasValue && Candidate == candidate)
            {
                SelectOption(option.Value);
            }
            foreach (Pawn p in soldiers)
            {
                if (!PawnParticipating(p))
                {
                    TryAssignSpectate(p);
                }
            }
        }

        /// <summary>A conferral by a visiting officer: both roles are fixed by the order, only the attendees are open.</summary>
        public CeremonyAssignments(QuestPart_ROCAConferral conferral)
        {
            this.conferral = conferral;
            List<Pawn> present = ROCARankUtil.SoldiersOn(conferral.officer.Map).ToList();
            soldiers = present.Prepend(conferral.officer).ToList();
            Presider = conferral.officer;
            Candidate = conferral.candidate;
            Option = new PromotionOption { rank = conferral.rank, branch = conferral.branch };
            optionsByPawn[Candidate] = new List<PromotionOption> { Option };
            foreach (Pawn p in present)
            {
                TryAssignSpectate(p);
            }
        }

        public List<PromotionOption> OptionsFor(Pawn p) =>
            p != null && optionsByPawn.TryGetValue(p, out List<PromotionOption> list) ? list : new List<PromotionOption>();

        public void SelectOption(PromotionOption option)
        {
            Option = option;
            Reconcile();
        }

        /// <summary>A new candidate starts on their first open rank; a presider who may not confer the rank is replaced.</summary>
        public void Reconcile()
        {
            if (Candidate == null || conferral != null)
            {
                return;
            }
            bool candidateChanged = optionOwner != Candidate;
            if (candidateChanged)
            {
                optionOwner = Candidate;
                Option = OptionsFor(Candidate)[0];
            }
            // An empty presider slot stays empty if the player cleared it.
            bool replace = Presider == null ? candidateChanged : PresiderBlocker(Presider) != null;
            if (!replace)
            {
                return;
            }
            Pawn old = Presider;
            Presider = null;
            Pawn next = ROCACeremonyUtil.AvailablePresiders(Candidate, Option.rank).FirstOrDefault(soldiers.Contains);
            if (next != null)
            {
                TryUnassignAnyRole(next);
                Presider = next;
            }
            if (old != null)
            {
                TryAssignSpectate(old);
            }
        }

        private string PresiderBlocker(Pawn p)
        {
            // With no candidate, or when swapping the candidate over, anyone who could confer some open rank will do.
            IEnumerable<(Pawn pawn, ROCA_RankDef rank)> targets = Candidate != null && Candidate != p
                ? new[] { (Candidate, Option.rank) }
                : soldiers.Where(s => s != p).SelectMany(s => OptionsFor(s).Select(o => (s, o.rank)));
            string reason = null;
            foreach ((Pawn pawn, ROCA_RankDef rank) in targets)
            {
                AcceptanceReport can = ROCACeremonyUtil.CanPreside(p, pawn, rank);
                if (can.Accepted)
                {
                    return null;
                }
                reason = can.Reason.NullOrEmpty() ? reason : can.Reason;
            }
            return reason ?? "ROCA_Ceremony_NotSuperior".Translate(p.LabelShort).ToString();
        }

        private static string SpectatorBlocker(Pawn p)
        {
            AcceptanceReport can = ROCACeremonyUtil.CanAttend(p);
            return can.Accepted ? null : can.Reason;
        }

        private string RoleBlocker(Pawn p, CeremonyRole role)
        {
            if (conferral != null)
            {
                if (ForcedRole(p) != role)
                {
                    return "ROCA_Conferral_RoleFixed".Translate();
                }
                if (role == candidateRole)
                {
                    return conferral.CandidateBlocker();
                }
                AcceptanceReport can = ROCACeremonyUtil.CanPreside(p, Candidate, Option.rank);
                return can.Accepted ? null : can.Reason;
            }
            if (role == candidateRole)
            {
                return OptionsFor(p).Count > 0 ? null : candidateBlocker.TryGetValue(p);
            }
            return PresiderBlocker(p);
        }

        // ------------------------------------------------------------ ILordJobCandidatePool

        public List<Pawn> AllCandidatePawns => soldiers;
        public List<Pawn> NonAssignablePawns { get; } = new List<Pawn>();

        // ------------------------------------------------------------ ILordJobAssignmentsManager

        public bool SpectatorsAllowed => true;
        public List<Pawn> SpectatorsForReading => spectators;

        public IEnumerable<IGrouping<string, CeremonyRole>> RoleGroups() =>
            new[] { presiderRole, candidateRole }.GroupBy(r => r.Label.ToString());

        public Pawn FirstAssignedPawn(CeremonyRole role) => role == presiderRole ? Presider : role == candidateRole ? Candidate : null;

        public IEnumerable<Pawn> AssignedPawns(CeremonyRole role)
        {
            Pawn p = FirstAssignedPawn(role);
            return p == null ? Enumerable.Empty<Pawn>() : new[] { p };
        }

        public CeremonyRole ForcedRole(Pawn pawn) =>
            conferral == null ? null : pawn == conferral.officer ? presiderRole : pawn == conferral.candidate ? candidateRole : null;

        public bool Required(Pawn pawn) => ForcedRole(pawn) != null;

        public CeremonyRole RoleForPawn(Pawn pawn, bool includeForced = true) =>
            pawn == null ? null : pawn == Presider ? presiderRole : pawn == Candidate ? candidateRole : null;

        public bool PawnSpectating(Pawn pawn) => spectators.Contains(pawn);

        public bool PawnParticipating(Pawn pawn) => RoleForPawn(pawn) != null || PawnSpectating(pawn);

        public bool CanParticipate(Pawn pawn, out TaggedString reason)
        {
            reason = TaggedString.Empty;
            string spectate = SpectatorBlocker(pawn);
            if (spectate == null || RoleBlocker(pawn, candidateRole) == null || RoleBlocker(pawn, presiderRole) == null)
            {
                return true;
            }
            reason = spectate;
            return false;
        }

        public string PawnNotAssignableReason(Pawn p, CeremonyRole role)
        {
            if (role != null)
            {
                return RoleBlocker(p, role);
            }
            if (!PawnSpectating(p) && spectators.Count >= ROCACeremonyUtil.MaxAttendees)
            {
                return "ROCA_Ceremony_FormationFull".Translate(ROCACeremonyUtil.MaxAttendees);
            }
            return SpectatorBlocker(p);
        }

        public bool TryAssignSpectate(Pawn pawn, Pawn insertBefore = null)
        {
            if (pawn == null || Required(pawn) || PawnNotAssignableReason(pawn, null) != null)
            {
                return false;
            }
            TryUnassignAnyRole(pawn);
            int index = insertBefore == null ? -1 : spectators.IndexOf(insertBefore);
            spectators.Insert(index < 0 ? spectators.Count : index, pawn);
            return true;
        }

        public bool TryAssign(Pawn pawn, CeremonyRole role, out PsychicRitualRoleDef.Reason reason,
            PsychicRitualRoleDef.Context context = PsychicRitualRoleDef.Context.Dialog_BeginPsychicRitual, Pawn insertBefore = null)
        {
            // The widget shows the text of PawnNotAssignableReason, not this.
            reason = PsychicRitualRoleDef.Reason.None;
            if (pawn == null || role == null || FirstAssignedPawn(role) != null || RoleBlocker(pawn, role) != null)
            {
                return false;
            }
            TryUnassignAnyRole(pawn);
            if (role == presiderRole)
            {
                Presider = pawn;
            }
            else
            {
                Candidate = pawn;
            }
            return true;
        }

        public bool TryUnassignAnyRole(Pawn pawn)
        {
            if (pawn == null || Required(pawn))
            {
                return false;
            }
            if (pawn == Presider)
            {
                Presider = null;
                return true;
            }
            if (pawn == Candidate)
            {
                Candidate = null;
                return true;
            }
            return spectators.Remove(pawn);
        }

        public void RemoveParticipant(Pawn pawn) => TryUnassignAnyRole(pawn);
    }

    /// <summary>Vanilla's drag-and-drop role list, with rank information in the tooltips.</summary>
    public class CeremonyRoleSelectionWidget : PawnRoleSelectionWidgetBase<CeremonyRole>
    {
        public CeremonyRoleSelectionWidget(CeremonyAssignments assignments) : base(assignments, assignments)
        {
            showIdeoIcon = false;
        }

        public override string SpectatorsLabel() => "ROCA_Ceremony_RoleAttendees".Translate();

        public override bool ShouldDrawHighlight(CeremonyRole role, Pawn pawn) =>
            role != null && !DragAndDropWidget.Dragging && assignments.FirstAssignedPawn(role) != pawn
            && assignments.PawnNotAssignableReason(pawn, role) == null;

        protected override string ExtraTipContents(Pawn pawn)
        {
            Hediff_ROCARank h = ROCARankUtil.RankHediff(pawn);
            return h?.rank == null ? null : h.Label + "\n" + h.TimeInRankText;
        }
    }

    /// <summary>
    /// Plans a promotion ceremony in the window vanilla rituals use: presider, candidate and attendees on the left,
    /// the promotion on the right. Needs any expansion (as the vanilla window does), not Ideology in particular.
    /// </summary>
    public class Dialog_PromotionCeremony : Dialog_BeginLordJob
    {
        private readonly Thing ground;
        private readonly CeremonyAssignments assignments;

        /// <summary>The same condition as ModLister.CheckAnyExpansion, which logs an error when it fails.</summary>
        public static bool Available => ModLister.RoyaltyInstalled || ModLister.IdeologyInstalled || ModLister.BiotechInstalled
            || ModLister.AnomalyInstalled || ModLister.OdysseyInstalled;

        public CeremonyAssignments Assignments => assignments;

        public Dialog_PromotionCeremony(Thing ground, Pawn candidate = null, PromotionOption? option = null)
            : this(ground, new CeremonyAssignments(ground.Map, candidate, option))
        {
        }

        public Dialog_PromotionCeremony(Thing ground, QuestPart_ROCAConferral conferral)
            : this(ground, new CeremonyAssignments(conferral))
        {
        }

        private Dialog_PromotionCeremony(Thing ground, CeremonyAssignments assignments)
            : base(new CeremonyRoleSelectionWidget(assignments))
        {
            this.ground = ground;
            this.assignments = assignments;
        }

        public override TaggedString HeaderLabel => "ROCA_Ceremony_WindowTitle".Translate();
        public override TaggedString DescriptionLabel => "ROCA_Ceremony_WindowDesc".Translate();
        public override TaggedString OkButtonLabel => "ROCA_Ceremony_Begin".Translate();
        public override Texture2D Icon => ROCARankUtil.CeremonyIcon;

        protected override IEnumerable<string> BlockingIssues()
        {
            foreach (CeremonyRole role in new[] { assignments.presiderRole, assignments.candidateRole })
            {
                if (assignments.FirstAssignedPawn(role) == null)
                {
                    yield return "MessageLordJobNeedsAtLeastOneRolePawn".Translate(role.Label.Resolve());
                }
            }
            if (assignments.Presider == null || assignments.Candidate == null)
            {
                yield break;
            }
            string presider = assignments.PawnNotAssignableReason(assignments.Presider, assignments.presiderRole);
            if (presider != null)
            {
                yield return presider;
            }
            string candidate = assignments.PawnNotAssignableReason(assignments.Candidate, assignments.candidateRole);
            if (candidate != null)
            {
                yield return candidate;
            }
            AcceptanceReport spot = ROCACeremonyUtil.TryFindSpot(ground, assignments.Presider, assignments.Candidate, out _);
            if (!spot.Accepted)
            {
                yield return spot.Reason;
            }
        }

        public override void DoWindowContents(Rect inRect)
        {
            assignments.Reconcile();
            base.DoWindowContents(inRect);
        }

        /// <summary>Also reached with the accept key, which does not check <see cref="Dialog_BeginLordJob.CanBegin"/>.</summary>
        protected override void Start()
        {
            assignments.Reconcile();
            if (!CanBegin)
            {
                Messages.Message(WarningText, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }
            if (ROCACeremonyUtil.TryFindSpot(ground, assignments.Presider, assignments.Candidate, out IntVec3 spot).Accepted)
            {
                ROCACeremonyUtil.Begin(assignments.Presider, assignments.Candidate, assignments.Option.rank, assignments.Option.branch,
                    spot, ground.OccupiedRect(), assignments.SpectatorsForReading.ToList());
                Close();
            }
        }

        /// <summary>The ceremony has no quality roll, so the promotion itself takes the place of vanilla's quality factors.</summary>
        public override void DoRightColumn(ref RectDivider layout)
        {
            Rect rect = layout.NewCol(QualityOffsetListWidth);
            Pawn candidate = assignments.Candidate;
            Listing_Standard ls = new Listing_Standard();
            ls.Begin(rect);
            if (candidate == null)
            {
                GUI.color = Color.gray;
                ls.Label("ROCA_Ceremony_PickCandidate".Translate());
                GUI.color = Color.white;
                ls.End();
                return;
            }

            Hediff_ROCARank record = ROCARankUtil.RankHediff(candidate);
            ROCA_RankDef newRank = assignments.Option.rank;
            ls.Label("ROCA_Ceremony_PromotionOf".Translate(candidate.LabelShort));
            ls.Gap(4f);

            Rect insignia = ls.GetRect(88f);
            DrawRank(new Rect(insignia.x, insignia.y, 150f, insignia.height), record.rank);
            using (new TextBlock(GameFont.Medium, TextAnchor.MiddleCenter))
            {
                Widgets.Label(new Rect(insignia.x + 150f, insignia.y, 60f, 60f), "→");
            }
            DrawRank(new Rect(insignia.x + 210f, insignia.y, 150f, insignia.height), newRank);
            ls.Gap(6f);

            List<PromotionOption> options = assignments.OptionsFor(candidate);
            if (options.Count > 1)
            {
                foreach (PromotionOption o in options)
                {
                    bool selected = o.rank == newRank && o.branch == assignments.Option.branch;
                    if (ls.RadioButton(ROCARankUtil.OptionLabel(candidate, o, PromotionRoute.Direct), selected))
                    {
                        assignments.SelectOption(o);
                    }
                }
                ls.Gap(6f);
            }

            ls.GapLine();
            ls.Label("ROCA_Ceremony_Duration".Translate(JobDriver_PresidePromotion.CeremonyTicks.ToStringTicksToPeriod()));
            ls.Label("ROCA_Ceremony_AttendeeCount".Translate(assignments.SpectatorsForReading.Count, ROCACeremonyUtil.MaxAttendees));
            ls.Gap(6f);
            ls.Label(newRank.description);
            ls.End();
        }

        private static void DrawRank(Rect rect, ROCA_RankDef rank)
        {
            ROCAInsignia.Draw(new Rect(rect.x + (rect.width - 90f) / 2f, rect.y, 90f, 60f), rank);
            using (new TextBlock(TextAnchor.UpperCenter))
            {
                Widgets.Label(new Rect(rect.x, rect.y + 62f, rect.width, 26f), rank.LabelCap);
            }
        }
    }
}
