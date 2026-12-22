using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace ROCALogistic
{
    [StaticConstructorOnStartup]
    public static class DMCTex
    {
        public static readonly Texture2D BarBg = SolidColorMaterials.NewSolidColorTexture(new Color(0.12f, 0.12f, 0.12f));
        public static readonly Texture2D Advantage = SolidColorMaterials.NewSolidColorTexture(new Color(0.30f, 0.62f, 0.32f));
        public static readonly Texture2D Stalemate = SolidColorMaterials.NewSolidColorTexture(new Color(0.62f, 0.60f, 0.30f));
        public static readonly Texture2D Disadvantage = SolidColorMaterials.NewSolidColorTexture(new Color(0.75f, 0.45f, 0.20f));
        public static readonly Texture2D Critical = SolidColorMaterials.NewSolidColorTexture(new Color(0.75f, 0.18f, 0.16f));
        public static readonly Texture2D Merit = SolidColorMaterials.NewSolidColorTexture(new Color(0.30f, 0.45f, 0.70f));

        public static Texture2D ForBand(DMCFrontBand band)
        {
            switch (band)
            {
                case DMCFrontBand.Advantage:
                    return Advantage;
                case DMCFrontBand.Stalemate:
                    return Stalemate;
                case DMCFrontBand.Disadvantage:
                    return Disadvantage;
                default:
                    return Critical;
            }
        }

        public static Color ColorFor(DMCFrontBand band)
        {
            switch (band)
            {
                case DMCFrontBand.Advantage:
                    return new Color(0.45f, 0.85f, 0.45f);
                case DMCFrontBand.Stalemate:
                    return new Color(0.90f, 0.85f, 0.45f);
                case DMCFrontBand.Disadvantage:
                    return new Color(0.95f, 0.60f, 0.30f);
                default:
                    return new Color(0.95f, 0.35f, 0.30f);
            }
        }
    }

    /// <summary>
    /// The Defense Mobilization Command screen (DESIGN §8): situation, cooperation, orders,
    /// donations and personnel. Opened by calling the DMC on a comms console or radio set.
    /// </summary>
    public class Dialog_DMC : Window
    {
        private enum Tab
        {
            Front,
            Cooperation,
            Orders,
            Donate,
            Personnel,
        }

        private const float RowH = 26f;
        private static readonly Color Dim = new Color(1f, 1f, 1f, 0.6f);
        private static readonly Color Good = new Color(0.55f, 0.85f, 0.55f);
        private static readonly Color Bad = new Color(0.95f, 0.45f, 0.40f);

        private readonly Pawn negotiator;
        private Tab tab = Tab.Front;
        private Vector2 scrollLog;
        private Vector2 scrollPersonnel;

        public override Vector2 InitialSize => new Vector2(860f, 660f);

        public Dialog_DMC(Pawn negotiator)
        {
            this.negotiator = negotiator;
            forcePause = true;
            absorbInputAroundWindow = true;
            doCloseX = true;
            closeOnClickedOutside = false;
            soundAmbient = SoundDefOf.RadioComms_Ambience;
        }

        private static WorldComponent_DMC C => WorldComponent_DMC.Get;
        private static ROCA_DMCSettingsDef S => ROCA_DMCSettingsDef.Settings;

        public override void DoWindowContents(Rect inRect)
        {
            WorldComponent_DMC c = C;
            if (c == null || !c.Active)
            {
                Close();
                return;
            }

            // header
            Rect header = new Rect(inRect.x, inRect.y, inRect.width, 34f);
            Text.Font = GameFont.Medium;
            Widgets.Label(header, c.Faction?.Name ?? ROCA_DMC_DefOf.ROCA_DefenseMobilization.LabelCap.ToString());
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = DMCTex.ColorFor(c.Band);
            Widgets.Label(header, "ROCA_DMC_StatusHeader".Translate(WorldComponent_DMC.BandLabel(c.Band)));
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            if (negotiator != null)
            {
                GUI.color = Dim;
                Widgets.Label(new Rect(inRect.x, header.yMax - 4f, inRect.width, 22f), "ROCA_DMC_OnTheLine".Translate(negotiator.LabelShortCap));
                GUI.color = Color.white;
            }

            // tabs
            Rect body = new Rect(inRect.x, header.yMax + 52f, inRect.width, inRect.height - header.yMax - 52f);
            List<TabRecord> tabs = new List<TabRecord>
            {
                MakeTab(Tab.Front, "ROCA_DMC_Tab_Front"),
                MakeTab(Tab.Cooperation, "ROCA_DMC_Tab_Coop"),
                MakeTab(Tab.Orders, "ROCA_DMC_Tab_Orders"),
                MakeTab(Tab.Donate, "ROCA_DMC_Tab_Donate"),
                MakeTab(Tab.Personnel, "ROCA_DMC_Tab_Personnel"),
            };
            Widgets.DrawMenuSection(body);
            TabDrawer.DrawTabs(body, tabs);
            Rect content = body.ContractedBy(12f);
            switch (tab)
            {
                case Tab.Front:
                    DrawFront(content, c);
                    break;
                case Tab.Cooperation:
                    DrawCooperation(content, c);
                    break;
                case Tab.Orders:
                    DrawOrders(content, c);
                    break;
                case Tab.Donate:
                    DrawDonate(content, c);
                    break;
                case Tab.Personnel:
                    DrawPersonnel(content, c);
                    break;
            }
        }

        private TabRecord MakeTab(Tab t, string key) => new TabRecord(key.Translate(), () => tab = t, tab == t);

        // ================================================================== front

        private void DrawFront(Rect rect, WorldComponent_DMC c)
        {
            float y = rect.y;

            // the bar, with band thresholds marked
            Rect bar = new Rect(rect.x, y, rect.width, 30f);
            Widgets.FillableBar(bar, Mathf.Clamp01(c.FrontPct), DMCTex.ForBand(c.Band), DMCTex.BarBg, doBorder: true);
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(bar, Mathf.RoundToInt(c.front) + " / " + Mathf.RoundToInt(S.frontMax));
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Tiny;
            foreach ((float v, DMCFrontBand band) in new[]
                     {
                         (S.bandDisadvantage, DMCFrontBand.Critical),
                         (S.bandStalemate, DMCFrontBand.Disadvantage),
                         (S.bandAdvantage, DMCFrontBand.Stalemate),
                     })
            {
                float x = bar.x + bar.width * (v / S.frontMax);
                Widgets.DrawLineVertical(x, bar.y, bar.height + 6f);
                GUI.color = Dim;
                Widgets.Label(new Rect(x + 2f, bar.yMax, 80f, 18f), Mathf.RoundToInt(v).ToString());
                GUI.color = Color.white;
            }
            Text.Font = GameFont.Small;
            y = bar.yMax + 24f;

            // numbers
            Line(rect, ref y, "ROCA_DMC_StatusDecay".Translate(c.MonthlyDecay.ToString("0"), S.decayPeriodDays.ToString("0"), c.DailyDecay.ToString("0.#")));
            Line(rect, ref y, "ROCA_DMC_StatusForecast".Translate(c.ForecastDays.ToString("0")),
                c.Band == DMCFrontBand.Critical ? Bad : Color.white);
            if (c.InGrace)
            {
                Line(rect, ref y, "ROCA_DMC_StatusGrace".Translate(c.GraceDaysLeft.ToString("0")), Good);
            }
            Line(rect, ref y, ("ROCA_DMC_BandEffect_" + c.Band).Translate(), Dim);
            y += 8f;

            // log
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x, y, rect.width, 30f), "ROCA_DMC_StatusLog".Translate());
            Text.Font = GameFont.Small;
            y += 32f;
            Rect outRect = new Rect(rect.x, y, rect.width, rect.yMax - y);
            IReadOnlyList<DMCLogEntry> log = c.Log;
            Rect view = new Rect(0f, 0f, outRect.width - 16f, log.Count * RowH);
            Widgets.BeginScrollView(outRect, ref scrollLog, view);
            for (int i = 0; i < log.Count; i++)
            {
                DMCLogEntry e = log[i];
                Rect row = new Rect(0f, i * RowH, view.width, RowH);
                if (i % 2 == 1)
                {
                    Widgets.DrawLightHighlight(row);
                }
                GUI.color = Dim;
                Widgets.Label(new Rect(row.x + 4f, row.y + 3f, 150f, RowH), GenDate.DateShortStringAt(GenDate.TickGameToAbs(e.tick), Vector2.zero));
                GUI.color = Color.white;
                Widgets.Label(new Rect(row.x + 158f, row.y + 3f, row.width - 240f, RowH), e.text);
                if (e.delta != 0f)
                {
                    GUI.color = e.delta > 0f ? Good : Bad;
                    Text.Anchor = TextAnchor.UpperRight;
                    Widgets.Label(new Rect(row.xMax - 80f, row.y + 3f, 76f, RowH), e.delta.ToString("+0;-0"));
                    Text.Anchor = TextAnchor.UpperLeft;
                    GUI.color = Color.white;
                }
            }
            Widgets.EndScrollView();
        }

        // ================================================================== cooperation

        private void DrawCooperation(Rect rect, WorldComponent_DMC c)
        {
            float y = rect.y;
            ROCA_CooperationLevelDef cur = c.level;
            ROCA_CooperationLevelDef next = c.NextLevel;

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x, y, rect.width, 30f), WorldComponent_DMC.LevelLabel(cur));
            Text.Font = GameFont.Small;
            y += 32f;
            if (cur != null && !cur.description.NullOrEmpty())
            {
                Line(rect, ref y, cur.description, Dim);
            }

            // merit bar toward the next level
            Rect bar = new Rect(rect.x, y + 4f, rect.width, 24f);
            float target = next?.meritRequired ?? Mathf.Max(1, c.merit);
            Widgets.FillableBar(bar, Mathf.Clamp01(c.merit / target), DMCTex.Merit, DMCTex.BarBg, doBorder: true);
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(bar, next != null
                ? "ROCA_DMC_StatusMeritNext".Translate(c.merit, next.meritRequired)
                : "ROCA_DMC_StatusMeritMax".Translate(c.merit));
            Text.Anchor = TextAnchor.UpperLeft;
            y = bar.yMax + 8f;

            Line(rect, ref y, "ROCA_DMC_StatusCaps".Translate(WorldComponent_DMC.CapsText(cur)));
            Line(rect, ref y, "ROCA_DMC_DonationStandard".Translate(DonationText(cur)));
            y += 6f;

            // level table
            DrawLevelTable(rect, ref y, c);
            y += 10f;

            // next level request
            if (next == null)
            {
                Line(rect, ref y, "ROCA_DMC_LevelMax".Translate().CapitalizeFirst(), Dim);
                return;
            }
            Line(rect, ref y, "ROCA_DMC_NextPreview".Translate(WorldComponent_DMC.LevelLabel(next),
                c.MonthlyDecay.ToString("0"), c.MonthlyDecayAt(next).ToString("0"),
                c.ForecastDays.ToString("0"), c.ForecastDaysAt(next).ToString("0")));
            Line(rect, ref y, "ROCA_DMC_NextRequirements".Translate(next.meritRequired, Mathf.RoundToInt(next.minFrontToRequest),
                next.requiredRankHeld != null ? next.requiredRankHeld.LabelCap.ToString() : "-"), Dim);
            Rect btn = new Rect(rect.x, y + 4f, 320f, 34f);
            AcceptanceReport can = c.CanRequestLevelUp();
            if (can.Accepted)
            {
                if (Widgets.ButtonText(btn, "ROCA_DMC_RequestLevelUp".Translate(WorldComponent_DMC.LevelLabel(next))))
                {
                    ConfirmLevelUp(c, next);
                }
            }
            else
            {
                Widgets.ButtonText(btn, "ROCA_DMC_RequestLevelUp".Translate(WorldComponent_DMC.LevelLabel(next)), active: false);
                GUI.color = Dim;
                Widgets.Label(new Rect(btn.xMax + 10f, btn.y + 7f, rect.width - btn.width - 10f, 24f), can.Reason);
                GUI.color = Color.white;
            }
        }

        private static void DrawLevelTable(Rect rect, ref float y, WorldComponent_DMC c)
        {
            float[] cols = { 0f, 0.30f, 0.42f, 0.56f, 0.78f };
            string[] heads =
            {
                "ROCA_DMC_Col_Level".Translate(), "ROCA_DMC_Col_Merit".Translate(), "ROCA_DMC_Col_Decay".Translate(),
                "ROCA_DMC_Col_Enlisted".Translate(), "ROCA_DMC_Col_Officer".Translate(),
            };
            GUI.color = Dim;
            for (int i = 0; i < cols.Length; i++)
            {
                Widgets.Label(new Rect(rect.x + rect.width * cols[i] + 4f, y, rect.width * 0.25f, RowH), heads[i]);
            }
            GUI.color = Color.white;
            y += RowH;
            foreach (ROCA_CooperationLevelDef lv in ROCA_CooperationLevelDef.Ordered)
            {
                Rect row = new Rect(rect.x, y, rect.width, RowH - 2f);
                if (lv == c.level)
                {
                    Widgets.DrawHighlightSelected(row);
                }
                else if (c.level != null && lv.level < c.level.level)
                {
                    GUI.color = Dim;
                }
                string[] vals =
                {
                    WorldComponent_DMC.LevelLabel(lv),
                    lv.meritRequired.ToString(),
                    c.MonthlyDecayAt(lv).ToString("0"),
                    lv.enlistedRankCap != null ? lv.enlistedRankCap.LabelCap.ToString() : "-",
                    lv.officerRankCap != null ? lv.officerRankCap.LabelCap.ToString() : "ROCA_DMC_NoCommission".Translate().ToString(),
                };
                for (int i = 0; i < cols.Length; i++)
                {
                    float w = (i + 1 < cols.Length ? cols[i + 1] : 1f) - cols[i];
                    Widgets.Label(new Rect(rect.x + rect.width * cols[i] + 4f, y + 2f, rect.width * w - 6f, RowH), vals[i].Truncate(rect.width * w - 6f));
                }
                GUI.color = Color.white;
                y += RowH;
            }
        }

        private static void ConfirmLevelUp(WorldComponent_DMC c, ROCA_CooperationLevelDef next)
        {
            string text = "ROCA_DMC_LevelUpConfirm".Translate(
                WorldComponent_DMC.LevelLabel(next), next.description,
                WorldComponent_DMC.CapsText(c.level), WorldComponent_DMC.CapsText(next),
                c.MonthlyDecay.ToString("0"), c.MonthlyDecayAt(next).ToString("0"),
                c.ForecastDays.ToString("0"), c.ForecastDaysAt(next).ToString("0"));
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(text, () => c.RequestLevelUp(), destructive: true));
        }

        public static string DonationText(ROCA_CooperationLevelDef lv)
        {
            if (lv == null)
            {
                return "-";
            }
            ROCA_DonationStandard d = lv.donation;
            List<string> parts = new List<string>
            {
                "ROCA_DMC_Donation_Quality".Translate(d.minQuality.GetLabel()),
                "ROCA_DMC_Donation_Tech".Translate(d.minTechLevel.ToStringHuman()),
            };
            if (d.minHitPointsPct > 0f)
            {
                parts.Add("ROCA_DMC_Donation_HP".Translate(d.minHitPointsPct.ToStringPercent()));
            }
            if (!d.allowTainted)
            {
                parts.Add("ROCA_DMC_Donation_NoTainted".Translate());
            }
            return string.Join("; ", parts);
        }

        // ================================================================== donations / orders (later phases)

        // ================================================================== orders

        private Vector2 ordersScroll;

        private void DrawOrders(Rect rect, WorldComponent_DMC c)
        {
            WorldComponent_DMCMissions m = WorldComponent_DMCMissions.Get;
            if (m == null)
            {
                return;
            }
            float y = rect.y;
            Line(rect, ref y, "ROCA_DMC_OrdersTiming".Translate(m.DaysUntilOrder.ToString("0.#"), m.DaysUntilBoardRefresh.ToString("0.#")));
            Line(rect, ref y, "ROCA_DMC_OrdersRewardNote".Translate(WorldComponent_DMCMissions.BandRewardFactor(c.Band).ToStringPercent(),
                WorldComponent_DMC.BandLabel(c.Band), c.level?.missionTier ?? 0), Dim);
            y += 6f;

            Rect outRect = new Rect(rect.x, y, rect.width, rect.yMax - y);
            float rowH = 34f;
            int active = m.Records.Count;
            float viewH = 30f + Mathf.Max(1, m.Board.Count) * rowH + 40f + Mathf.Max(1, active) * rowH;
            Rect view = new Rect(0f, 0f, outRect.width - 16f, viewH);
            Widgets.BeginScrollView(outRect, ref ordersScroll, view);
            float vy = 0f;

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, vy, view.width, 30f), "ROCA_DMC_OrdersBoard".Translate());
            Text.Font = GameFont.Small;
            vy += 30f;
            if (m.Board.Count == 0)
            {
                GUI.color = Dim;
                Widgets.Label(new Rect(0f, vy, view.width, rowH), "ROCA_DMC_OrdersBoardEmpty".Translate());
                GUI.color = Color.white;
                vy += rowH;
            }
            float boardFactor = WorldComponent_DMCMissions.RewardFactor(true);
            foreach (DMCBoardOffer offer in m.Board.ToList())
            {
                Rect row = new Rect(0f, vy, view.width, rowH);
                Widgets.DrawLightHighlight(row);
                DefModExtension_DMCMission ext = offer.def.GetModExtension<DefModExtension_DMCMission>();
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(row.x + 6f, row.y, row.width * 0.32f, row.height),
                    WorldComponent_DMCMissions.MissionLabel(offer.def) + " (T" + (ext?.tier ?? 0) + ")");
                string reward = ext == null ? "-" : "ROCA_DMC_OrdersReward".Translate(ROCA_DMCSettingsDef.FrontDegree(ext.frontReward * boardFactor),
                    Mathf.RoundToInt(ext.meritReward * boardFactor), ROCA_DMCSettingsDef.FrontDegree(ext.frontPenaltyOnFail)).ToString();
                if (ext != null && ext.paysOwnReward)
                {
                    reward = "ROCA_DMC_OrdersRewardOwn".Translate(ROCA_DMCSettingsDef.FrontDegree(ext.frontPenaltyOnFail));
                }
                Widgets.Label(new Rect(row.x + row.width * 0.33f, row.y, row.width * 0.45f, row.height), reward);
                Text.Anchor = TextAnchor.UpperLeft;
                if (Widgets.ButtonText(new Rect(row.xMax - 130f, row.y + 3f, 124f, row.height - 6f), "ROCA_DMC_OrdersTake".Translate()))
                {
                    AcceptanceReport r = m.TakeFromBoard(offer);
                    if (r.Accepted)
                    {
                        Messages.Message("ROCA_DMC_OrdersTaken".Translate(), MessageTypeDefOf.PositiveEvent, false);
                    }
                    else if (!r.Reason.NullOrEmpty())
                    {
                        Messages.Message(r.Reason, MessageTypeDefOf.RejectInput, false);
                    }
                }
                vy += rowH + 2f;
            }

            vy += 8f;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, vy, view.width, 30f), "ROCA_DMC_OrdersActive".Translate());
            Text.Font = GameFont.Small;
            vy += 30f;
            if (active == 0)
            {
                GUI.color = Dim;
                Widgets.Label(new Rect(0f, vy, view.width, rowH), "ROCA_DMC_OrdersActiveEmpty".Translate());
                GUI.color = Color.white;
            }
            foreach (DMCMissionRecord rec in m.Records.ToList())
            {
                Quest q = WorldComponent_DMCMissions.QuestById(rec.questId);
                if (q == null)
                {
                    continue;
                }
                Rect row = new Rect(0f, vy, view.width, rowH);
                Text.Anchor = TextAnchor.MiddleLeft;
                string state = q.State == QuestState.NotYetAccepted ? "ROCA_DMC_OrdersStateOffered".Translate() : "ROCA_DMC_OrdersStateOngoing".Translate();
                Widgets.Label(new Rect(row.x + 6f, row.y, row.width - 140f, row.height), q.name + " — " + state);
                Text.Anchor = TextAnchor.UpperLeft;
                if (Widgets.ButtonText(new Rect(row.xMax - 130f, row.y + 3f, 124f, row.height - 6f), "ROCA_DMC_OrdersView".Translate()))
                {
                    Close();
                    Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Quests);
                    (MainButtonDefOf.Quests.TabWindow as MainTabWindow_Quests)?.Select(q);
                }
                vy += rowH + 2f;
            }
            Widgets.EndScrollView();
        }

        private DMCDonationPanel donatePanel;

        private void DrawDonate(Rect rect, WorldComponent_DMC c)
        {
            float y = rect.y;
            Line(rect, ref y, "ROCA_DMC_DonationStandard".Translate(DonationText(c.level)));
            Line(rect, ref y, "ROCA_DMC_DonateHowTo".Translate(), Dim);
            y += 4f;
            donatePanel ??= new DMCDonationPanel(negotiator?.MapHeld ?? Find.CurrentMap);
            donatePanel.Draw(new Rect(rect.x, y, rect.width, rect.yMax - y), c, (r, yy, text, col) =>
            {
                Line(r, ref yy, text, col);
                return yy;
            });
        }

        private static void DrawPending(Rect rect, string text)
        {
            GUI.color = Dim;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(rect, text);
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
        }

        // ================================================================== personnel

        private void DrawPersonnel(Rect rect, WorldComponent_DMC c)
        {
            float y = rect.y;
            int soldiers = ROCARankUtil.ColonySoldierCount();
            ROCA_RankDef byStrE = ROCARankUtil.HighestAttainable(ROCARankTrack.Enlisted, soldiers);
            ROCA_RankDef byStrO = ROCARankUtil.HighestAttainable(ROCARankTrack.Officer, soldiers);
            Line(rect, ref y, "ROCA_Record_Soldiers".Translate(soldiers));
            Line(rect, ref y, "ROCA_Record_MaxRank".Translate(byStrE != null ? byStrE.LabelCap.ToString() : "-",
                byStrO != null ? byStrO.LabelCap.ToString() : "-"));
            Line(rect, ref y, "ROCA_Record_CoopCap".Translate(WorldComponent_DMC.LevelLabel(c.level), WorldComponent_DMC.CapsText(c.level)));
            Line(rect, ref y, "ROCA_DMC_CapNote".Translate(), Dim);
            y += 6f;

            List<Pawn> enlisted = ROCARankUtil.AllSoldiers()
                .OrderByDescending(p => ROCARankUtil.GetRank(p)?.rankOrder ?? -1).ThenBy(p => p.LabelShort).ToList();
            List<Pawn> candidates = DMCComms.EnlistCandidates().ToList();

            Rect btn = new Rect(rect.x, y, 260f, 30f);
            if (candidates.Count > 0)
            {
                if (Widgets.ButtonText(btn, "ROCA_DMC_EnlistPersonnel".Translate(candidates.Count)))
                {
                    DMCComms.OpenEnlistWindow();
                }
            }
            else
            {
                Widgets.ButtonText(btn, "ROCA_DMC_EnlistPersonnel".Translate(0), active: false);
            }
            y = btn.yMax + 8f;

            Rect outRect = new Rect(rect.x, y, rect.width, rect.yMax - y);
            int rows = enlisted.Count + candidates.Count + (candidates.Count > 0 ? 1 : 0);
            Rect view = new Rect(0f, 0f, outRect.width - 16f, rows * RowH);
            Widgets.BeginScrollView(outRect, ref scrollPersonnel, view);
            float ry = 0f;
            int idx = 0;
            foreach (Pawn p in enlisted)
            {
                PawnRow(view, ref ry, idx++, p, ROCARankUtil.RankHediff(p)?.Label ?? "-", Color.white);
            }
            if (candidates.Count > 0)
            {
                GUI.color = Dim;
                Widgets.Label(new Rect(4f, ry + 3f, view.width, RowH), "ROCA_DMC_NotEnlisted".Translate());
                GUI.color = Color.white;
                ry += RowH;
                foreach (Pawn p in candidates)
                {
                    PawnRow(view, ref ry, idx++, p, "ROCA_DMC_Civilian".Translate(), Dim);
                }
            }
            Widgets.EndScrollView();
        }

        private void PawnRow(Rect view, ref float y, int idx, Pawn p, string right, Color color)
        {
            Rect row = new Rect(0f, y, view.width, RowH);
            if (idx % 2 == 1)
            {
                Widgets.DrawLightHighlight(row);
            }
            Widgets.ThingIcon(new Rect(row.x + 2f, row.y + 1f, 24f, 24f), p);
            GUI.color = color;
            Widgets.Label(new Rect(row.x + 32f, row.y + 3f, row.width * 0.45f, RowH), p.LabelShortCap);
            Widgets.Label(new Rect(row.x + row.width * 0.5f, row.y + 3f, row.width * 0.5f, RowH), right);
            GUI.color = Color.white;
            if (Widgets.ButtonInvisible(row))
            {
                Close();
                CameraJumper.TryJumpAndSelect(p);
            }
            TooltipHandler.TipRegion(row, "ROCA_DMC_JumpTo".Translate());
            y += RowH;
        }

        // ================================================================== helpers

        private static void Line(Rect rect, ref float y, string text) => Line(rect, ref y, text, Color.white);

        private static void Line(Rect rect, ref float y, string text, Color color)
        {
            float h = Text.CalcHeight(text, rect.width);
            GUI.color = color;
            Widgets.Label(new Rect(rect.x, y, rect.width, h), text);
            GUI.color = Color.white;
            y += h + 2f;
        }
    }
}
