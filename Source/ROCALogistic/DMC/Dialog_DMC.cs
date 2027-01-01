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

        /// <summary>Mission tier marks 1 to 6, after those of Anomaly research (drawn by Source/Art/krita_mission_tiers.py).</summary>
        private static readonly Texture2D[] MissionTiers = Enumerable.Range(1, 6)
            .Select(i => ContentFinder<Texture2D>.Get("UI/ROCA_MissionTiers/Tier_" + i)).ToArray();

        public static Texture2D ForTier(int tier) => MissionTiers[Mathf.Clamp(tier, 1, MissionTiers.Length) - 1];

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
            Unit,
            Supply,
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

        public override Vector2 InitialSize => new Vector2(980f, 740f);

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
            // Clear of the close button in the corner.
            header.xMax -= 24f;
            string status = "ROCA_DMC_StatusHeader".Translate(WorldComponent_DMC.BandLabel(c.Band));
            Widgets.Label(header, status);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            float statusW = Text.CalcSize(status).x + 8f;
            Tip(new Rect(header.xMax - statusW, header.y + 5f, statusW, 24f), BandTip(c));

            // tabs
            Rect body = new Rect(inRect.x, header.yMax + 40f, inRect.width, inRect.height - header.yMax - 40f);
            List<TabRecord> tabs = new List<TabRecord>
            {
                MakeTab(Tab.Front, "ROCA_DMC_Tab_Front"),
                MakeTab(Tab.Cooperation, "ROCA_DMC_Tab_Coop"),
                MakeTab(Tab.Unit, "ROCA_DMC_Tab_Unit"),
                MakeTab(Tab.Supply, "ROCA_DMC_Tab_Supply"),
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
                case Tab.Unit:
                    (formationPanel ??= new DMCFormationPanel(negotiator?.MapHeld ?? Find.CurrentMap)).Draw(content, c);
                    break;
                case Tab.Supply:
                    (supplyPanel ??= new DMCSupplyPanel(negotiator?.MapHeld ?? Find.CurrentMap)).Draw(content, c);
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
            Line(rect, ref y, "ROCA_DMC_StatusDecay".Translate(c.MonthlyDecay.ToString("0")), Color.white,
                "ROCA_DMC_StatusDecayTip".Translate(S.decayPeriodDays.ToString("0"), c.DailyDecay.ToString("0.#")));
            Line(rect, ref y, "ROCA_DMC_StatusForecast".Translate(c.ForecastDays.ToString("0")),
                c.Band == DMCFrontBand.Critical ? Bad : Color.white);
            if (c.InGrace)
            {
                Line(rect, ref y, "ROCA_DMC_StatusGrace".Translate(c.GraceDaysLeft.ToString("0")), Good);
            }
            Line(rect, ref y, "ROCA_Stage_Line".Translate(ROCABossgroups.StageLabel, ROCABossgroups.NextStep), Color.white, "ROCA_Stage_Tip".Translate());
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
            Tip(new Rect(rect.x, y, rect.width, 30f), LevelTip(cur));
            y += 32f;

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

            y += 6f;

            // level table
            DrawLevelTable(rect, ref y, c);
            y += 10f;

            // next level request: the bar already says when there is none
            if (next == null)
            {
                return;
            }
            string terms = "ROCA_DMC_NextRequirements".Translate(next.meritRequired, Mathf.RoundToInt(next.minFrontToRequest),
                    next.requiredRankHeld != null ? next.requiredRankHeld.LabelCap.ToString() : "-")
                + (next.requiredIntel != null ? "\n" + "ROCA_DMC_NextRequirementIntel".Translate(next.requiredIntel.label) : TaggedString.Empty);
            Rect btn = new Rect(rect.x, y + 4f, 320f, 34f);
            if (ButtonWithReason(rect, btn, "ROCA_DMC_RequestLevelUp".Translate(WorldComponent_DMC.LevelLabel(next)), c.CanRequestLevelUp()))
            {
                ConfirmLevelUp(c, next);
            }
            TooltipHandler.TipRegion(btn, terms);
        }

        /// <summary>What a level means and which donations it accepts.</summary>
        private static string LevelTip(ROCA_CooperationLevelDef lv) =>
            lv == null ? null : lv.description + "\n\n" + "ROCA_DMC_DonationStandard".Translate(DonationText(lv));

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
                Tip(row, LevelTip(lv));
                y += RowH;
            }
        }

        private static void ConfirmLevelUp(WorldComponent_DMC c, ROCA_CooperationLevelDef next)
        {
            string text = "ROCA_DMC_LevelUpConfirm".Translate(
                WorldComponent_DMC.LevelLabel(next),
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

        // ================================================================== echelon and unit type

        private DMCFormationPanel formationPanel;

        /// <summary>An action button with the reason it is not available beside it.</summary>
        internal static bool ButtonWithReason(Rect rect, Rect btn, string label, AcceptanceReport can)
        {
            if (!can.Accepted && !can.Reason.NullOrEmpty())
            {
                GUI.color = Dim;
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(btn.xMax + 10f, btn.y, rect.xMax - btn.xMax - 10f, btn.height), can.Reason);
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
            }
            return ActionButton(btn, label, can.Accepted);
        }

        /// <summary>A button that is greyed out and does nothing while not allowed.</summary>
        internal static bool ActionButton(Rect rect, string label, bool allowed)
        {
            GUI.color = allowed ? Color.white : new Color(1f, 1f, 1f, 0.35f);
            bool clicked = Widgets.ButtonText(rect, label, active: allowed);
            GUI.color = Color.white;
            return clicked && allowed;
        }

        internal static void DrawRequirements(Rect rect, ref float y, IEnumerable<DMCRequirement> requirements)
        {
            foreach (DMCRequirement r in requirements)
            {
                Line(rect, ref y, "- " + r.text, r.met ? Good : Bad);
            }
        }

        internal static string ItemList(IEnumerable<ThingDef> defs)
        {
            string s = string.Join(", ", defs.Select(d => d.LabelCap.ToString()));
            return s.NullOrEmpty() ? "-" : s;
        }

        // ================================================================== donations / orders (later phases)

        // ================================================================== orders

        private const float TierIconSize = 32f;

        private Vector2 ordersScroll;

        /// <summary>What the tier badge means, and the difficulty the mission will show in the Quests tab.</summary>
        public static string MissionTierTip(QuestScriptDef def, DefModExtension_DMCMission ext)
        {
            return "ROCA_DMC_MissionTierTip".Translate(ext.tier, WorldComponent_DMCMissions.MissionStars(def));
        }

        private void DrawOrders(Rect rect, WorldComponent_DMC c)
        {
            WorldComponent_DMCMissions m = WorldComponent_DMCMissions.Get;
            if (m == null)
            {
                return;
            }
            float y = rect.y;
            Line(rect, ref y, "ROCA_DMC_OrdersTiming".Translate(m.DaysUntilOrder.ToString("0.#"), m.DaysUntilBoardRefresh.ToString("0.#")), Color.white,
                "ROCA_DMC_OrdersRewardNote".Translate(WorldComponent_DMCMissions.BandRewardFactor(c.Band).ToStringPercent(),
                    WorldComponent_DMC.BandLabel(c.Band)));
            y += 6f;

            Rect outRect = new Rect(rect.x, y, rect.width, rect.yMax - y);
            float rowH = 34f;
            List<Quest> issued = m.OpenQuests.ToList();
            int active = issued.Count;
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
                Widgets.Label(new Rect(0f, vy, view.width, rowH), "ROCA_Tab_None".Translate());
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
                Rect tierRect = new Rect(Mathf.Round(row.x + row.width * 0.33f - 16f - TierIconSize), row.y + (row.height - TierIconSize) / 2f, TierIconSize, TierIconSize);
                Rect nameRect = new Rect(row.x + 6f, row.y, tierRect.x - row.x - 12f, row.height);
                string name = WorldComponent_DMCMissions.MissionLabel(offer.def);
                Widgets.Label(nameRect, name.Truncate(nameRect.width));
                Rect rewardRect = new Rect(row.x + row.width * 0.33f, row.y, row.width * 0.45f, row.height);
                if (ext != null)
                {
                    GUI.DrawTexture(tierRect, DMCTex.ForTier(ext.tier));
                    if (Mouse.IsOver(tierRect))
                    {
                        Tip(tierRect, MissionTierTip(offer.def, ext));
                    }
                    Widgets.Label(rewardRect, ext.paysOwnReward ? "ROCA_DMC_OrdersRewardOwn".Translate() : "ROCA_DMC_OrdersReward".Translate(
                        ROCA_DMCSettingsDef.FrontDegree(ext.frontReward * boardFactor), Mathf.RoundToInt(ext.meritReward * boardFactor)));
                    Tip(rewardRect, "ROCA_DMC_OrdersFailTip".Translate(ROCA_DMCSettingsDef.FrontDegree(ext.frontPenaltyOnFail)));
                }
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
                Widgets.Label(new Rect(0f, vy, view.width, rowH), "ROCA_Tab_None".Translate());
                GUI.color = Color.white;
            }
            foreach (Quest q in issued)
            {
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

        private DMCSupplyPanel supplyPanel;
        private DMCDonationPanel donatePanel;

        private void DrawDonate(Rect rect, WorldComponent_DMC c)
        {
            float y = rect.y;
            Line(rect, ref y, "ROCA_DMC_DonationStandard".Translate(DonationText(c.level)), Color.white, "ROCA_DMC_DonateHowTo".Translate());
            y += 4f;
            donatePanel ??= new DMCDonationPanel(negotiator?.MapHeld ?? Find.CurrentMap);
            donatePanel.Draw(new Rect(rect.x, y, rect.width, rect.yMax - y), c);
        }

        // ================================================================== personnel

        private void DrawPersonnel(Rect rect, WorldComponent_DMC c)
        {
            float y = rect.y;
            int soldiers = ROCARankUtil.ColonySoldierCount();
            Line(rect, ref y, "ROCA_Record_Soldiers".Translate(soldiers));
            Line(rect, ref y, "ROCA_DMC_StatusCaps".Translate(ROCARankUtil.PromotionLimit(soldiers)), Color.white, ROCARankUtil.PromotionLimitTip(soldiers));
            y += 6f;

            List<Pawn> enlisted = ROCARankUtil.AllSoldiers()
                .OrderByDescending(p => ROCARankUtil.GetRank(p)?.rankOrder ?? -1).ThenBy(p => p.LabelShort).ToList();
            List<Pawn> civilians = DMCComms.Civilians().OrderBy(p => DMCComms.EnlistBlocker(p) != null).ToList(), candidates = civilians.Where(p => DMCComms.EnlistBlocker(p) == null).ToList();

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
            int rows = enlisted.Count + civilians.Count + (civilians.Count > 0 ? 1 : 0);
            Rect view = new Rect(0f, 0f, outRect.width - 16f, rows * RowH);
            Widgets.BeginScrollView(outRect, ref scrollPersonnel, view);
            float ry = 0f;
            int idx = 0;
            foreach (Pawn p in enlisted)
            {
                PawnRow(view, ref ry, idx++, p, ROCARankUtil.RankHediff(p)?.Label ?? "-", Color.white);
            }
            if (civilians.Count > 0)
            {
                GUI.color = Dim;
                Widgets.Label(new Rect(4f, ry + 3f, view.width, RowH), "ROCA_DMC_NotEnlisted".Translate());
                GUI.color = Color.white;
                ry += RowH;
                foreach (Pawn p in civilians)
                {
                    PawnRow(view, ref ry, idx++, p, DMCComms.EnlistBlocker(p) ?? "", Dim);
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
            y += RowH;
        }

        // ================================================================== helpers

        private static void Line(Rect rect, ref float y, string text) => Line(rect, ref y, text, Color.white);

        /// <summary>What the current front band changes; null when it changes nothing.</summary>
        private static string BandTip(WorldComponent_DMC c)
        {
            var effects = new List<string>();
            string key = "ROCA_DMC_BandEffect_" + c.Band;
            if (key.CanTranslate())
            {
                effects.Add(key.Translate());
            }
            if (ROCALogisticMod.Settings.dmcPlanPressure && c.PlanRaidFactor != 1f)
            {
                effects.Add("ROCA_DMC_BandEffect_Raids".Translate(c.PlanRaidFactor.ToString("0.##")));
            }
            return effects.Count > 0 ? string.Join("\n", effects) : null;
        }

        /// <summary>A line of text. With a tip, only the text itself is the hover area.</summary>
        internal static void Line(Rect rect, ref float y, string text, Color color, string tip = null)
        {
            float h = Text.CalcHeight(text, rect.width);
            if (!tip.NullOrEmpty())
            {
                Tip(new Rect(rect.x, y, Mathf.Min(rect.width, Text.CalcSize(text).x + 6f), h), tip);
            }
            GUI.color = color;
            Widgets.Label(new Rect(rect.x, y, rect.width, h), text);
            GUI.color = Color.white;
            y += h + 2f;
        }

        /// <summary>Details on hover, marked by the highlight vanilla uses for the same.</summary>
        internal static void Tip(Rect rect, string tip)
        {
            if (tip.NullOrEmpty())
            {
                return;
            }
            Widgets.DrawHighlightIfMouseover(rect);
            TooltipHandler.TipRegion(rect, tip);
        }
    }
}
