using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Radio traffic with the Defense Mobilization Command: the comms-menu entry, first contact and
    /// enlistment. Once in contact, calls open <see cref="Dialog_DMC"/>.
    /// </summary>
    public static class DMCComms
    {
        public static FloatMenuOption MenuOption(Faction dmc, Pawn negotiator, Action call)
        {
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            string label = "ROCA_DMC_Call".Translate(dmc.Name);
            if (c != null && c.collapsed)
            {
                return new FloatMenuOption(label + " (" + "ROCA_DMC_NoResponse".Translate() + ")", null, dmc.def.FactionIcon, dmc.Color);
            }
            if (c != null && !c.contacted)
            {
                // Before joining the colony only knows the open recruitment broadcast, not the command channel.
                label = "ROCA_DMC_AnswerBroadcast".Translate(dmc.Name);
            }
            return new FloatMenuOption(label, call, dmc.def.FactionIcon, dmc.Color, MenuOptionPriority.InitiateSocial);
        }

        public static void OpenComms(Pawn negotiator, Faction dmc)
        {
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            if (c == null)
            {
                return;
            }
            DiaNode root;
            if (c.collapsed)
            {
                root = new DiaNode("ROCA_DMC_DeadChannel".Translate());
                root.options.Add(SignOff());
            }
            else if (!c.contacted)
            {
                root = BroadcastTree(negotiator, dmc);
            }
            else
            {
                // Once in contact, every call opens the full command screen.
                Find.WindowStack.Add(new Dialog_DMC(negotiator));
                return;
            }
            Dialog_Negotiation dialog = new Dialog_Negotiation(negotiator, dmc, root, radioMode: true)
            {
                soundAmbient = SoundDefOf.RadioComms_Ambience,
            };
            Find.WindowStack.Add(dialog);
        }

        // ================================================================== first contact

        /// <summary>
        /// Answering the recruitment broadcast: the Talent Recruitment Center sends a recruiter to the
        /// colony. Joining itself only happens face to face (DESIGN §3.1).
        /// </summary>
        private static DiaNode BroadcastTree(Pawn negotiator, Faction dmc)
        {
            WorldComponent_DMCRecruitment r = WorldComponent_DMCRecruitment.Get;
            DiaNode identity = new DiaNode("ROCA_DMC_Contact1".Translate(negotiator.Named("PAWN"), dmc.Name));
            if (r == null)
            {
                identity.options.Add(SignOff());
                return identity;
            }
            if (r.VisitActive)
            {
                DiaNode here = new DiaNode("ROCA_DMC_BroadcastRecruiterHere".Translate(r.Recruiter.Named("RECRUITER")));
                here.options.Add(SignOff());
                return here;
            }
            if (r.Banned)
            {
                DiaNode banned = new DiaNode("ROCA_DMC_BroadcastBanned".Translate(r.BanDaysLeft.ToString("0")));
                banned.options.Add(SignOff());
                return banned;
            }
            if (r.requested)
            {
                DiaNode onWay = new DiaNode("ROCA_DMC_BroadcastOnTheWay".Translate(Mathf.Max(1f, r.DaysUntilVisit).ToString("0.#")));
                onWay.options.Add(SignOff());
                return onWay;
            }
            identity.options.Add(new DiaOption("ROCA_DMC_RequestRecruiter".Translate())
            {
                action = () =>
                {
                    float days = r.RequestVisit();
                    Messages.Message("ROCA_DMC_RecruiterRequested".Translate(Mathf.Max(1f, days).ToString("0.#")), MessageTypeDefOf.PositiveEvent, false);
                },
                resolveTree = true,
            });
            identity.options.Add(SignOff("ROCA_DMC_NotNow"));
            return identity;
        }

        private static DiaOption SignOff(string key = "ROCA_DMC_SignOff")
        {
            return new DiaOption(key.Translate()) { resolveTree = true };
        }

        // ================================================================== enlistment

        /// <summary>Player colonists who could report for duty now.</summary>
        public static IEnumerable<Pawn> EnlistCandidates() => Civilians().Where(p => EnlistBlocker(p) == null);

        /// <summary>Why this colonist can never report for duty as things stand, or null. Soldiers already serving are not judged by it.</summary>
        public static string EnlistBlocker(Pawn p)
        {
            if (DMCServiceAge.TooOldToEnlist(p))
            {
                return "ROCA_DMC_EnlistTooOld".Translate(ROCA_DMCSettingsDef.Settings.enlistAgeMax);
            }
            return CannotFight(p) ? "ROCA_DMC_EnlistNonviolent".Translate().ToString() : null;
        }

        public static bool CannotFight(Pawn p) => p.WorkTagIsDisabled(WorkTags.Violent);

        /// <summary>Every colonist without a rank, including those who may not enlist.</summary>
        public static IEnumerable<Pawn> Civilians()
        {
            foreach (Map m in Find.Maps)
            {
                foreach (Pawn p in m.mapPawns.FreeColonistsSpawned)
                {
                    if (p.RaceProps.Humanlike && !p.IsSlave && !p.IsPrisoner && !ROCARankUtil.IsSoldier(p))
                    {
                        yield return p;
                    }
                }
            }
        }

        /// <summary>Enlists them as privates and drops their first issue. Returns how many got one.</summary>
        public static int Enlist(IEnumerable<Pawn> pawns)
        {
            List<Pawn> recruits = pawns.Where(p => !ROCARankUtil.IsSoldier(p) && EnlistBlocker(p) == null).ToList();
            foreach (Pawn p in recruits)
            {
                ROCARankUtil.Enlist(p);
            }
            return DMCIssue.IssueToRecruits(recruits);
        }

        public static void OpenEnlistWindow()
        {
            List<Pawn> pawns = EnlistCandidates().ToList();
            if (pawns.Count > 0)
            {
                Find.WindowStack.Add(new Dialog_DMCEnlist(pawns));
            }
            else if (Civilians().Any())
            {
                Messages.Message("ROCA_DMC_EnlistNoneFit".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }
    }

    /// <summary>Pick which colonists report to the DMC as privates. Adults are ticked by default.</summary>
    public class Dialog_DMCEnlist : Window
    {
        private const float RowHeight = 32f;

        private readonly List<Pawn> pawns;
        private readonly HashSet<Pawn> chosen;
        private Vector2 scroll;

        public override Vector2 InitialSize => new Vector2(460f, 520f);

        public Dialog_DMCEnlist(List<Pawn> pawns)
        {
            this.pawns = pawns;
            chosen = new HashSet<Pawn>(pawns.Where(p => p.DevelopmentalStage.Adult()));
            forcePause = true;
            absorbInputAroundWindow = true;
            doCloseX = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 36f), "ROCA_DMC_EnlistTitle".Translate());
            Text.Font = GameFont.Small;
            Rect desc = new Rect(inRect.x, inRect.y + 40f, inRect.width, 24f);
            float y = desc.y;
            Dialog_DMC.Line(desc, ref y, "ROCA_DMC_EnlistDesc".Translate(ROCARankUtil.LowestRank?.LabelCap ?? "") + (DMCServiceAge.Enabled ? "ROCA_DMC_EnlistAge".Translate(ROCA_DMCSettingsDef.Settings.enlistAgeMax).ToString() : ""), Color.white,
                ROCA_DMCSettingsDef.Settings.enlistmentIssue.NullOrEmpty() ? null : "ROCA_DMC_EnlistIssueDesc".Translate(DMCIssue.EnlistmentIssueText()).ToString());

            Rect outRect = new Rect(inRect.x, desc.yMax + 6f, inRect.width, inRect.height - desc.yMax - 50f);
            Rect viewRect = new Rect(0f, 0f, outRect.width - 16f, pawns.Count * RowHeight);
            Widgets.BeginScrollView(outRect, ref scroll, viewRect);
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                Rect row = new Rect(0f, i * RowHeight, viewRect.width, RowHeight);
                if (i % 2 == 1)
                {
                    Widgets.DrawLightHighlight(row);
                }
                Widgets.ThingIcon(new Rect(row.x + 2f, row.y + 2f, 28f, 28f), p);
                bool on = chosen.Contains(p);
                bool was = on;
                Widgets.CheckboxLabeled(new Rect(row.x + 36f, row.y, row.width - 40f, row.height), p.LabelShortCap, ref on);
                if (on != was)
                {
                    if (on)
                    {
                        chosen.Add(p);
                    }
                    else
                    {
                        chosen.Remove(p);
                    }
                }
            }
            Widgets.EndScrollView();

            Rect buttons = new Rect(inRect.x, inRect.yMax - 38f, inRect.width, 38f);
            if (Widgets.ButtonText(buttons.LeftHalf().ContractedBy(4f), "CancelButton".Translate()))
            {
                Close();
            }
            if (Widgets.ButtonText(buttons.RightHalf().ContractedBy(4f), "ROCA_DMC_EnlistConfirm".Translate(chosen.Count)))
            {
                int issued = DMCComms.Enlist(chosen);
                if (chosen.Count > 0)
                {
                    Messages.Message("ROCA_DMC_Enlisted".Translate(chosen.Count, ROCARankUtil.LowestRank?.label ?? ""),
                        new LookTargets(chosen), MessageTypeDefOf.PositiveEvent);
                    if (issued > 0)
                    {
                        Messages.Message("ROCA_DMC_EnlistIssued".Translate(issued), MessageTypeDefOf.PositiveEvent, false);
                    }
                }
                Close();
            }
        }
    }
}
