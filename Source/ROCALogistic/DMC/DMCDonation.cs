using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace ROCALogistic
{
    /// <summary>One item within trade-beacon range and what the DMC thinks of it.</summary>
    public class DMCDonationEntry
    {
        public Thing thing;
        public AcceptanceReport accepted;
        public float points;
    }

    /// <summary>
    /// Donations (DESIGN §7): weapons and military equipment in orbital trade beacon range are taken
    /// by the DMC's logistics shuttle and push the front. No merit, and diminishing returns past the
    /// month's attrition, so donations can hold the line but not win it.
    /// </summary>
    public static class DMCDonation
    {
        private static ROCA_DMCSettingsDef S => ROCA_DMCSettingsDef.Settings;

        private static ThingCategoryDef grenades;
        private static ThingCategoryDef ammo;
        private static bool categoriesLooked;

        private static void LookUpCategories()
        {
            if (categoriesLooked)
            {
                return;
            }
            categoriesLooked = true;
            grenades = DefDatabase<ThingCategoryDef>.GetNamedSilentFail("Grenades");
            ammo = DefDatabase<ThingCategoryDef>.GetNamedSilentFail("Ammo"); // Combat Extended only
        }

        /// <summary>Category multiplier; 0 = not military equipment at all.</summary>
        public static float CategoryFactor(Thing t)
        {
            LookUpCategories();
            ThingDef def = t.def;
            if (grenades != null && def.IsWithinCategory(grenades))
            {
                return S.donationFactorGrenade;
            }
            if (ammo != null && def.IsWithinCategory(ammo))
            {
                return S.donationFactorAmmo;
            }
            if (def.IsRangedWeapon)
            {
                return S.donationFactorRanged;
            }
            if (def.IsMeleeWeapon)
            {
                // Clubs, knives of stone and the like are no use at the front.
                return def.techLevel >= TechLevel.Medieval ? S.donationFactorMelee : 0f;
            }
            if (def.IsApparel)
            {
                bool military = def.apparel?.tags != null && def.apparel.tags.Any(tag => tag.StartsWith("ROCA"));
                bool armour = t.GetStatValue(StatDefOf.ArmorRating_Sharp) >= S.donationApparelMinArmorSharp || t.GetStatValue(StatDefOf.ArmorRating_Blunt) >= S.donationApparelMinArmorBlunt;
                return military || armour ? S.donationFactorApparel : 0f;
            }
            return 0f;
        }

        public static float QualityFactor(Thing t)
        {
            if (!t.TryGetQuality(out QualityCategory q))
            {
                return 1f;
            }
            switch (q)
            {
                case QualityCategory.Good:
                    return 1.15f;
                case QualityCategory.Excellent:
                    return 1.3f;
                case QualityCategory.Masterwork:
                    return 1.5f;
                case QualityCategory.Legendary:
                    return 1.8f;
                default:
                    return 1f;
            }
        }

        /// <summary>Whether the DMC takes this item at the given cooperation level, and why not.</summary>
        public static AcceptanceReport Evaluate(Thing t, ROCA_CooperationLevelDef level)
        {
            if (CategoryFactor(t) <= 0f)
            {
                return "ROCA_DMC_Reject_NotMilitary".Translate();
            }
            if (CompBiocodable.IsBiocoded(t))
            {
                return "ROCA_DMC_Reject_Biocoded".Translate();
            }
            if (t.TryGetComp<CompBladelinkWeapon>() != null)
            {
                return "ROCA_DMC_Reject_Persona".Translate();
            }
            if (ModsConfig.IdeologyActive && CompRelicContainer.IsRelic(t))
            {
                return "ROCA_DMC_Reject_Relic".Translate();
            }
            if (!t.questTags.NullOrEmpty())
            {
                return "ROCA_DMC_Reject_Quest".Translate();
            }
            ROCA_DonationStandard d = level?.donation;
            if (d == null)
            {
                return true;
            }
            if (t.def.techLevel < d.minTechLevel)
            {
                return "ROCA_DMC_Reject_Tech".Translate(d.minTechLevel.ToStringHuman(), t.def.techLevel.ToStringHuman());
            }
            bool hasQuality = t.TryGetQuality(out QualityCategory q);
            if (!hasQuality && ROCA_UnitTypeDef.IssuesAnywhere(t.GetInnerIfMinified().def))
            {
                // Shells, folded guns and the like carry no quality that could tell the command's own issue from the colony's work.
                return "ROCA_DMC_Reject_OwnIssue".Translate();
            }
            if (hasQuality && q < d.minQuality)
            {
                return "ROCA_DMC_Reject_Quality".Translate(d.minQuality.GetLabel(), q.GetLabel());
            }
            if (d.minHitPointsPct > 0f && t.def.useHitPoints && t.MaxHitPoints > 0)
            {
                float pct = t.HitPoints / (float)t.MaxHitPoints;
                if (pct < d.minHitPointsPct)
                {
                    return "ROCA_DMC_Reject_HP".Translate(d.minHitPointsPct.ToStringPercent(), pct.ToStringPercent());
                }
            }
            if (!d.allowTainted && t is Apparel a && a.WornByCorpse)
            {
                return "ROCA_DMC_Reject_Tainted".Translate();
            }
            return true;
        }

        /// <summary>Front points before monthly diminishing returns.</summary>
        public static float RawPoints(Thing t)
        {
            return t.MarketValue * t.stackCount * CategoryFactor(t) * QualityFactor(t) / Mathf.Max(1f, S.donationDivisor);
        }

        /// <summary>Everything in powered trade-beacon range on the map, evaluated.</summary>
        public static List<DMCDonationEntry> Candidates(Map map, ROCA_CooperationLevelDef level)
        {
            List<DMCDonationEntry> list = new List<DMCDonationEntry>();
            if (map == null)
            {
                return list;
            }
            foreach (Thing t in TradeUtility.AllLaunchableThingsForTrade(map))
            {
                if (CategoryFactor(t) <= 0f)
                {
                    continue; // not equipment: not listed at all (non-military goods go to supply missions)
                }
                AcceptanceReport r = Evaluate(t, level);
                list.Add(new DMCDonationEntry { thing = t, accepted = r, points = r.Accepted ? RawPoints(t) : 0f });
            }
            return list.OrderByDescending(e => e.accepted.Accepted).ThenByDescending(e => e.points).ThenBy(e => e.thing.def.label).ToList();
        }

        public static bool HasPoweredBeacon(Map map) => map != null && Building_OrbitalTradeBeacon.AllPowered(map).Any();

        /// <summary>
        /// Splits raw points into what counts this month: full value up to the month's threshold,
        /// <see cref="ROCA_DMCSettingsDef.donationOverflowEfficiency"/> beyond it.
        /// </summary>
        public static float Effective(float raw, float donatedThisMonth, float threshold)
        {
            float full = Mathf.Clamp(threshold - donatedThisMonth, 0f, raw);
            return full + (raw - full) * S.donationOverflowEfficiency;
        }

        /// <summary>Takes the items, pushes the front, sends a receipt. Returns the effective points.</summary>
        public static float Donate(List<Thing> things, WorldComponent_DMC c)
        {
            if (c == null || !c.Active || things.NullOrEmpty())
            {
                return 0f;
            }
            float raw = 0f;
            int count = 0;
            List<string> lines = new List<string>();
            foreach (Thing t in things)
            {
                if (t == null || t.Destroyed || !Evaluate(t, c.level).Accepted)
                {
                    continue;
                }
                raw += RawPoints(t);
                count += t.stackCount;
                lines.Add("  - " + t.LabelCap);
                t.Destroy();
            }
            if (count == 0)
            {
                return 0f;
            }
            float eff = c.RecordDonation(raw);
            SoundDefOf.ExecuteTrade.PlayOneShotOnCamera();
            Find.LetterStack.ReceiveLetter("ROCA_DMC_DonationReceiptLabel".Translate(),
                "ROCA_DMC_DonationReceiptText".Translate(count, eff.ToString("0.#"), raw.ToString("0.#"), string.Join("\n", lines),
                    Mathf.RoundToInt(c.front), Mathf.RoundToInt(S.frontMax)),
                LetterDefOf.PositiveEvent);
            return eff;
        }
    }

    /// <summary>State and drawing of the "Donate" tab of <see cref="Dialog_DMC"/>.</summary>
    public class DMCDonationPanel
    {
        private const float RowHeight = 30f;

        private readonly Map map;
        private List<DMCDonationEntry> entries;
        private readonly HashSet<Thing> chosen = new HashSet<Thing>();
        private Vector2 scroll;

        public DMCDonationPanel(Map map)
        {
            this.map = map;
        }

        private void Refresh(WorldComponent_DMC c)
        {
            entries = DMCDonation.Candidates(map, c.level);
            chosen.RemoveWhere(t => t.Destroyed || !entries.Any(e => e.thing == t && e.accepted.Accepted));
        }

        public void Draw(Rect rect, WorldComponent_DMC c)
        {
            float y = rect.y;
            if (!DMCDonation.HasPoweredBeacon(map))
            {
                Dialog_DMC.Line(rect, ref y, "ROCA_DMC_DonateNoBeacon".Translate(), new Color(1f, 0.55f, 0.45f));
                return;
            }
            if (entries == null)
            {
                Refresh(c);
            }

            float threshold = c.DonationThreshold;
            Dialog_DMC.Line(rect, ref y, "ROCA_DMC_DonateMonth".Translate(c.donatedThisMonth.ToString("0"), threshold.ToString("0")), Color.white,
                "ROCA_DMC_DonateMonthTip".Translate(ROCA_DMCSettingsDef.Settings.donationOverflowEfficiency.ToStringPercent()));

            float raw = entries.Where(e => chosen.Contains(e.thing)).Sum(e => e.points);
            float eff = DMCDonation.Effective(raw, c.donatedThisMonth, threshold);
            y += 4f;

            Rect buttons = new Rect(rect.x, rect.yMax - 34f, rect.width, 34f);
            Rect outRect = new Rect(rect.x, y, rect.width, buttons.y - y - 6f);
            if (entries.Count == 0)
            {
                GUI.color = Color.gray;
                Widgets.Label(outRect, "ROCA_DMC_DonateNothing".Translate());
                GUI.color = Color.white;
            }
            else
            {
                Rect view = new Rect(0f, 0f, outRect.width - 16f, entries.Count * RowHeight);
                Widgets.BeginScrollView(outRect, ref scroll, view);
                for (int i = 0; i < entries.Count; i++)
                {
                    DrawRow(new Rect(0f, i * RowHeight, view.width, RowHeight), entries[i], i);
                }
                Widgets.EndScrollView();
            }

            if (Widgets.ButtonText(new Rect(buttons.x, buttons.y, 140f, buttons.height), "ROCA_DMC_DonateRefresh".Translate()))
            {
                Refresh(c);
            }
            if (Widgets.ButtonText(new Rect(buttons.x + 150f, buttons.y, 140f, buttons.height), "ROCA_DMC_DonateSelectAll".Translate()))
            {
                foreach (DMCDonationEntry e in entries.Where(e => e.accepted.Accepted))
                {
                    chosen.Add(e.thing);
                }
            }
            Rect confirm = new Rect(buttons.xMax - 220f, buttons.y, 220f, buttons.height);
            if (chosen.Count > 0)
            {
                TooltipHandler.TipRegion(confirm, "ROCA_DMC_DonateSelected".Translate(chosen.Count, raw.ToString("0.#"), eff.ToString("0.#")));
            }
            if (chosen.Count == 0)
            {
                GUI.color = Color.gray;
                Widgets.ButtonText(confirm, "ROCA_DMC_DonateConfirm".Translate(eff.ToString("0.#")), active: false);
                GUI.color = Color.white;
            }
            else if (Widgets.ButtonText(confirm, "ROCA_DMC_DonateConfirm".Translate(eff.ToString("0.#"))))
            {
                List<Thing> things = chosen.ToList();
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("ROCA_DMC_DonateConfirmText".Translate(things.Count, eff.ToString("0.#")), () =>
                {
                    DMCDonation.Donate(things, c);
                    chosen.Clear();
                    Refresh(c);
                }));
            }
        }

        private void DrawRow(Rect row, DMCDonationEntry e, int i)
        {
            if (i % 2 == 1)
            {
                Widgets.DrawLightHighlight(row);
            }
            Widgets.InfoCardButton(row.x + 2f, row.y + 3f, e.thing);
            Widgets.ThingIcon(new Rect(row.x + 28f, row.y + 1f, 28f, 28f), e.thing);
            Rect labelRect = new Rect(row.x + 62f, row.y, row.width * 0.5f - 62f, row.height);
            Rect infoRect = new Rect(labelRect.xMax + 6f, row.y, row.width - labelRect.xMax - 40f, row.height);
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(labelRect, e.thing.LabelCap.Truncate(labelRect.width));
            if (e.accepted.Accepted)
            {
                Widgets.Label(infoRect, "ROCA_DMC_DonatePoints".Translate(e.points.ToString("0.#")));
                bool on = chosen.Contains(e.thing);
                bool was = on;
                Widgets.Checkbox(new Vector2(row.xMax - 28f, row.y + 3f), ref on);
                if (on != was)
                {
                    if (on)
                    {
                        chosen.Add(e.thing);
                    }
                    else
                    {
                        chosen.Remove(e.thing);
                    }
                }
            }
            else
            {
                GUI.color = new Color(1f, 0.55f, 0.45f);
                Widgets.Label(infoRect, e.accepted.Reason.Truncate(infoRect.width));
                GUI.color = Color.white;
                TooltipHandler.TipRegion(infoRect, e.accepted.Reason);
            }
            Text.Anchor = TextAnchor.UpperLeft;
        }
    }
}
