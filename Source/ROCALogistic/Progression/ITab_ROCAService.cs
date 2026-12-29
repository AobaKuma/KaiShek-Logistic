using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// 軍籍 tab on any pawn with a ROCA rank. Laid out like vanilla's character card: 17px margin, Medium title over
    /// a row of 22px chips, then two columns of sections with tip-coloured titles, all in the Small font.
    /// Left: what comes next (promotion, unit strength, career). Right: what the rank gives (abilities, supports, effects).
    /// Registered on every humanlike race at startup (see <see cref="ROCAServiceTabInjector"/>).
    /// </summary>
    public class ITab_ROCAService : ITab
    {
        private const float Margin = 17f;
        private const float LeftWidth = 290f;
        private const float RightWidth = 230f;
        private const float RowHeight = 22f;
        private const float RowGap = 4f;
        private const float TitleHeight = 24f;
        private const float SectionGap = 14f;
        private const float RowLabelWidth = 90f;
        private const float AbilityIconSize = 32f;
        private const float ScrollBarWidth = 16f;

        private static readonly Color OkColor = new Color(0.55f, 0.85f, 0.5f);

        // Promotion and support checks scan every soldier and nearby radios, and the tab is redrawn several times a frame.
        // Real time, not ticks: the tab must also refresh while paused.
        private const float RefreshSeconds = 0.5f;

        private Vector2 scrollPos;
        private float lastContentHeight;

        private Pawn shownPawn;
        private ROCA_RankDef shownRank;
        private ROCA_BranchDef shownBranch;
        private float nextRefresh;
        private int soldiers;
        private readonly List<PromotionRow> promotionRows = new List<PromotionRow>();
        private readonly List<SupportRow> supportRows = new List<SupportRow>();

        private struct PromotionRow
        {
            public ROCA_RankDef rank;
            public string label;
            public string tip;
            public List<string> blockers;
        }

        private struct SupportRow
        {
            public string label;
            public string tip;
            public string status;
            public bool ready;
        }

        public ITab_ROCAService()
        {
            size = new Vector2(Margin * 3f + LeftWidth + RightWidth + ScrollBarWidth, 530f);
            labelKey = "ROCA_TabService";
        }

        private Pawn Pawn => SelPawn;

        public override bool IsVisible => ROCARankUtil.RankHediff(Pawn)?.rank != null;

        public override void OnOpen()
        {
            base.OnOpen();
            nextRefresh = 0f;
        }

        public override void Notify_ClearingAllMapsMemory()
        {
            base.Notify_ClearingAllMapsMemory();
            shownPawn = null;
        }

        /// <summary>Recomputes the expensive rows every half second, or at once for another pawn, rank or branch.</summary>
        private void Refresh(Pawn pawn, Hediff_ROCARank h)
        {
            if (pawn == shownPawn && h.rank == shownRank && h.branch == shownBranch && Time.realtimeSinceStartup < nextRefresh)
            {
                return;
            }
            shownPawn = pawn;
            shownRank = h.rank;
            shownBranch = h.branch;
            nextRefresh = Time.realtimeSinceStartup + RefreshSeconds;
            soldiers = ROCARankUtil.ColonySoldierCount();

            promotionRows.Clear();
            foreach (ROCARankUtil.PromotionOption o in ROCARankUtil.PromotionOptions(pawn))
            {
                bool choosingBranch = o.rank.requiresBranch && h.branch == null && o.branch != null;
                List<string> blockers = ROCARankUtil.FullBlockers(pawn, o, out ROCARankUtil.PromotionRoute route);
                string label = ROCARankUtil.OptionLabel(pawn, o, route);
                string tip = string.Join("\n\n", new[]
                {
                    label,
                    choosingBranch ? o.branch.description : null,
                    ROCARankUtil.RouteDescription(route),
                    blockers.Count == 0 ? "ROCA_Tab_EligibleDesc".Translate().ToString() : null, // read-only: ordered at the assembly ground
                }.Where(s => !s.NullOrEmpty()));
                promotionRows.Add(new PromotionRow { rank = o.rank, label = label, tip = tip, blockers = blockers });
            }

            supportRows.Clear();
            foreach (ROCA_SupportDef s in ROCARankUtil.GrantedSupports(pawn))
            {
                AcceptanceReport can = ROCARankUtil.CanCallSupport(pawn, s);
                string status = can.Accepted ? "ROCA_Tab_Ready".Translate().ToString() : can.Reason ?? "";
                supportRows.Add(new SupportRow
                {
                    label = s.LabelCap,
                    status = status,
                    ready = can.Accepted,
                    tip = s.LabelCap.AsTipTitle() + "\n\n" + s.description + "\n\n" + status + "\n"
                        + "ROCA_Support_CooldownInfo".Translate((s.cooldownDays * WorldComponent_DMC.SupportCooldownFactor).ToString("0.#")),
                });
            }
        }

        protected override void FillTab()
        {
            Pawn pawn = Pawn;
            Hediff_ROCARank h = ROCARankUtil.RankHediff(pawn);
            if (h?.rank == null)
            {
                return;
            }
            Refresh(pawn, h);
            Rect outer = new Rect(0f, 0f, size.x, size.y).ContractedBy(Margin);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Widgets.BeginGroup(outer);
            float headerBottom = DrawHeader(outer.width, h);

            Rect body = new Rect(0f, headerBottom + Margin, outer.width, outer.height - headerBottom - Margin);
            Rect view = new Rect(0f, 0f, body.width - ScrollBarWidth, lastContentHeight);
            Widgets.BeginScrollView(body, ref scrollPos, view);

            float leftY = 0f;
            Rect left = new Rect(0f, 0f, LeftWidth, 0f);
            DrawPromotion(left, ref leftY);
            DrawStrength(left, ref leftY);
            DrawCareer(left, ref leftY, h);

            float rightY = 0f;
            Rect right = new Rect(LeftWidth + Margin, 0f, RightWidth, 0f);
            DrawAbilities(right, ref rightY, h);
            DrawSupports(right, ref rightY);
            DrawPassives(right, ref rightY, h);

            lastContentHeight = Mathf.Max(leftY, rightY) - SectionGap;
            Widgets.EndScrollView();
            Widgets.EndGroup();
        }

        // ---------------------------------------------------------------- building blocks

        /// <summary>Insignia, rank name, and the track / branch / time in rank as chips. Returns the bottom.</summary>
        private static float DrawHeader(float width, Hediff_ROCARank h)
        {
            Rect insignia = new Rect(0f, 0f, 84f, 56f);
            ROCAInsignia.Draw(insignia, h.rank);
            float x = insignia.xMax + 12f;

            Rect title = new Rect(x, 0f, width - x - 24f, 30f); // clear of the close button
            Text.Font = GameFont.Medium;
            Widgets.Label(title, h.rank.LabelCap.ToString().Truncate(title.width));
            Text.Font = GameFont.Small;
            TooltipHandler.TipRegion(title, h.rank.description);

            List<Chip> chips = new List<Chip>
            {
                new Chip((h.rank.track == ROCARankTrack.Officer ? "ROCA_Tab_TrackOfficer" : "ROCA_Tab_TrackEnlisted").Translate()),
            };
            if (h.branch != null)
            {
                chips.Add(new Chip(h.branch.LabelCap, h.branch.description) { icon = h.branch.Icon });
            }
            chips.Add(new Chip(h.TimeInRankText, "ROCA_Tab_TimeInRankTip".Translate(ROCA_DMCSettingsDef.Settings.creditCapFraction.ToStringPercent("0"))));
            if (DMCServiceAge.Bound(h))
            {
                float left = DMCServiceAge.YearsLeft(h.pawn, h.rank);
                chips.Add(new Chip("ROCA_Tab_ServiceAge".Translate(h.rank.maxServiceAge),
                    "ROCA_Tab_ServiceAgeTip".Translate(h.rank.maxServiceAge, ROCARankUtil.YearsText(Mathf.Max(0f, left))))
                {
                    color = left <= ROCA_DMCSettingsDef.Settings.serviceAgeWarnYears ? ColorLibrary.Orange : Color.white,
                });
            }
            DrawChips(new Rect(x, 34f, width - x, RowHeight), chips);
            return insignia.yMax;
        }

        /// <summary>A small label on vanilla's stack-element background, with an optional icon or insignia in front.</summary>
        private class Chip
        {
            public readonly string label;
            public readonly string tip;
            public Texture2D icon;
            public ROCA_RankDef insignia;
            public Color color = Color.white;

            public Chip(string label, string tip = null)
            {
                this.label = label;
                this.tip = tip;
            }

            public float IconWidth => insignia != null ? 33f : icon != null ? RowHeight : 0f;

            public float Width => Text.CalcSize(label).x + 10f + IconWidth;
        }

        private static float DrawChips(Rect rect, List<Chip> chips)
        {
            // The rect's height only seeds the row count; rows wrap as needed.
            rect.height = Mathf.Max(rect.height, chips.Count * (RowHeight + RowGap));
            return GenUI.DrawElementStack(rect, RowHeight, chips, delegate (Rect r, Chip c)
            {
                GUI.color = CharacterCardUtility.StackElementBackground;
                GUI.DrawTexture(r, BaseContent.WhiteTex);
                GUI.color = Color.white;
                if (Mouse.IsOver(r))
                {
                    Widgets.DrawHighlight(r);
                }
                if (c.insignia != null)
                {
                    ROCAInsignia.Draw(new Rect(r.x, r.y, 33f, RowHeight), c.insignia);
                }
                else if (c.icon != null)
                {
                    GUI.DrawTexture(new Rect(r.x + 1f, r.y + 1f, 20f, 20f), c.icon);
                }
                GUI.color = c.color;
                Widgets.Label(new Rect(r.x + c.IconWidth + 5f, r.y, r.width - c.IconWidth - 5f, r.height), c.label);
                GUI.color = Color.white;
                if (!c.tip.NullOrEmpty())
                {
                    TooltipHandler.TipRegion(r, c.tip);
                }
            }, c => c.Width, RowGap, 5f, allowOrderOptimization: false).height;
        }

        private static void Title(Rect column, ref float y, string key)
        {
            Widgets.Label(new Rect(column.x, y, column.width, 30f), key.Translate().AsTipTitle());
            y += TitleHeight;
        }

        private static void Line(Rect column, ref float y, string text, Color color)
        {
            float height = Mathf.Max(RowHeight, Text.CalcHeight(text, column.width));
            GUI.color = color;
            Widgets.Label(new Rect(column.x, y, column.width, height), text);
            GUI.color = Color.white;
            y += height;
        }

        /// <summary>A label with its value in a second column, like the backstory rows on the character card.</summary>
        private static void Row(Rect column, ref float y, string labelKey, string value)
        {
            Widgets.Label(new Rect(column.x, y, RowLabelWidth, RowHeight), labelKey.Translate());
            Rect valueColumn = new Rect(column.x + RowLabelWidth, 0f, column.width - RowLabelWidth, 0f);
            Line(valueColumn, ref y, value, Color.white);
        }

        private static void None(Rect column, ref float y) => Line(column, ref y, "ROCA_Tab_None".Translate(), Color.gray);

        // ---------------------------------------------------------------- left column

        private void DrawPromotion(Rect column, ref float y)
        {
            Title(column, ref y, "ROCA_Tab_Promotion");
            if (promotionRows.Count == 0)
            {
                Line(column, ref y, "ROCA_Promote_Max".Translate(), Color.gray);
            }
            foreach (PromotionRow p in promotionRows)
            {
                Rect row = new Rect(column.x, y, column.width, RowHeight);
                ROCAInsignia.Draw(new Rect(row.x, row.y, 33f, RowHeight), p.rank);
                Rect text = new Rect(row.x + 41f, row.y, row.width - 41f, row.height);
                if (Mouse.IsOver(row))
                {
                    Widgets.DrawHighlight(row);
                }
                TooltipHandler.TipRegion(row, p.tip);
                Widgets.Label(text, p.label.Truncate(text.width));
                y += RowHeight;

                Rect detail = new Rect(text.x, 0f, text.width, 0f);
                if (p.blockers.Count == 0)
                {
                    Line(detail, ref y, "ROCA_Tab_Eligible".Translate(), OkColor);
                }
                foreach (string b in p.blockers)
                {
                    Line(detail, ref y, b, ColorLibrary.RedReadable);
                }
                y += RowGap;
            }
            y += SectionGap;
        }

        private void DrawStrength(Rect column, ref float y)
        {
            Title(column, ref y, "ROCA_Tab_Strength");
            Row(column, ref y, "ROCA_Tab_RowSoldiers", soldiers.ToString());
            float top = y;
            Row(column, ref y, "ROCA_Tab_RowLimit", ROCARankUtil.PromotionLimit(soldiers));
            Dialog_DMC.Tip(new Rect(column.x, top, column.width, y - top), ROCARankUtil.PromotionLimitTip(soldiers));
            ROCA_RankDef next = ROCARankUtil.RanksAscending.FirstOrDefault(r => r.requiredColonySoldiers > soldiers);
            if (next != null)
            {
                Row(column, ref y, "ROCA_Tab_RowNextRank", "ROCA_Tab_NextRankValue".Translate(next.LabelCap, next.requiredColonySoldiers));
            }
            y += SectionGap;
        }

        private static void DrawCareer(Rect column, ref float y, Hediff_ROCARank h)
        {
            Title(column, ref y, "ROCA_Tab_Career");
            List<Chip> chips = h.history.Append(h.rank).Distinct().OrderBy(r => r.rankOrder)
                .Select(r => new Chip(r.LabelCap, r.LabelCap + "\n\n" + r.description)
                {
                    insignia = r,
                    color = r == h.rank ? Color.white : Color.gray,
                }).ToList();
            y += DrawChips(new Rect(column.x, y, column.width, RowHeight), chips) + SectionGap;
        }

        // ---------------------------------------------------------------- right column

        private static void DrawAbilities(Rect column, ref float y, Hediff_ROCARank h)
        {
            Title(column, ref y, "ROCA_Tab_Abilities");
            List<AbilityDef> abilities = ROCARankUtil.GrantedAbilities(h).ToList();
            if (abilities.Count == 0)
            {
                None(column, ref y);
            }
            else
            {
                Rect stack = new Rect(column.x, y, column.width, abilities.Count * (AbilityIconSize + RowGap));
                y += GenUI.DrawElementStack(stack, AbilityIconSize, abilities, delegate (Rect r, AbilityDef a)
                {
                    if (Mouse.IsOver(r))
                    {
                        Widgets.DrawHighlight(r);
                    }
                    if (Widgets.ButtonImage(r, a.uiIcon, doMouseoverSound: false))
                    {
                        Find.WindowStack.Add(new Dialog_InfoCard(a));
                    }
                    TooltipHandler.TipRegion(r, a.LabelCap.AsTipTitle() + "\n\n" + a.description + "\n\n"
                        + "ClickToLearnMore".Translate().Colorize(ColoredText.SubtleGrayColor));
                }, a => AbilityIconSize, allowOrderOptimization: false).height;
            }
            y += SectionGap;
        }

        private void DrawSupports(Rect column, ref float y)
        {
            Title(column, ref y, "ROCA_Tab_Supports");
            if (supportRows.Count == 0)
            {
                None(column, ref y);
            }
            foreach (SupportRow s in supportRows)
            {
                Rect row = new Rect(column.x, y, column.width, RowHeight);
                if (Mouse.IsOver(row))
                {
                    Widgets.DrawHighlight(row);
                }
                Rect label = new Rect(row.x, row.y, row.width * 0.6f, row.height);
                Rect state = new Rect(label.xMax, row.y, row.width - label.width, row.height);
                Widgets.Label(label, s.label.Truncate(label.width));
                GUI.color = s.ready ? OkColor : Color.gray;
                Text.Anchor = TextAnchor.UpperRight;
                Widgets.Label(state, s.status.Truncate(state.width));
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                TooltipHandler.TipRegion(row, s.tip);
                y += RowHeight;
            }
            y += SectionGap;
        }

        private static void DrawPassives(Rect column, ref float y, Hediff_ROCARank h)
        {
            Title(column, ref y, "ROCA_Tab_Passive");
            HediffStage stage = h.CurStage;
            List<string> lines = new List<string>();
            foreach (StatModifier m in stage?.statOffsets ?? new List<StatModifier>())
            {
                lines.Add(m.stat.LabelCap + ": " + m.stat.ValueToString(m.value, ToStringNumberSense.Offset));
            }
            foreach (StatModifier m in stage?.statFactors ?? new List<StatModifier>())
            {
                lines.Add(m.stat.LabelCap + ": x" + m.value.ToStringPercent());
            }
            if (lines.Count == 0)
            {
                None(column, ref y);
            }
            foreach (string line in lines)
            {
                Line(column, ref y, line, Color.white);
            }
            y += SectionGap;
        }
    }

    /// <summary>Adds the 軍籍 tab to every humanlike race (vanilla and modded) once defs are loaded.</summary>
    [StaticConstructorOnStartup]
    public static class ROCAServiceTabInjector
    {
        static ROCAServiceTabInjector()
        {
            System.Type tabType = typeof(ITab_ROCAService);
            InspectTabBase shared = InspectTabManager.GetSharedInstance(tabType);
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (def.race == null || !def.race.Humanlike)
                {
                    continue;
                }
                def.inspectorTabs ??= new List<System.Type>();
                if (!def.inspectorTabs.Contains(tabType))
                {
                    def.inspectorTabs.Add(tabType);
                }
                def.inspectorTabsResolved ??= new List<InspectTabBase>();
                if (!def.inspectorTabsResolved.Contains(shared))
                {
                    def.inspectorTabsResolved.Add(shared);
                }
            }
        }
    }
}
