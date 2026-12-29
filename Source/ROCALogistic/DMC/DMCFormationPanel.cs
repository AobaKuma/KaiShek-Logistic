using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// The "Unit" tab of <see cref="Dialog_DMC"/>: the order of battle as a chart, largest echelon on top.
    /// Each row holds the colony's own unit, with its commander, and three slots for support units beside it.
    /// Clicking a unit shows it on the right, where commanders are appointed and types chosen.
    /// </summary>
    public class DMCFormationPanel
    {
        private const float DetailWidth = 330f;
        private const float BoxH = 92f;
        private const float BoxGap = 10f;
        private const float TypeRowH = 26f;

        private static readonly Color Dim = new Color(1f, 1f, 1f, 0.6f);
        private static readonly Color Locked = new Color(1f, 1f, 1f, 0.3f);
        private static readonly Color Good = new Color(0.55f, 0.85f, 0.55f);
        private static readonly Color Warn = new Color(0.95f, 0.60f, 0.30f);
        private static readonly Color SymbolColor = new Color(1f, 1f, 1f, 0.13f);
        private static readonly Color LineColor = new Color(1f, 1f, 1f, 0.35f);

        private readonly Map map;
        private ROCA_EchelonDef selSize;
        private int selIndex = 1;
        private ROCA_UnitTypeDef candidate;
        private Vector2 scroll;
        private float detailHeight;

        public DMCFormationPanel(Map map)
        {
            this.map = map;
        }

        public void Select(ROCA_EchelonDef size, int index, ROCA_UnitTypeDef type = null)
        {
            selSize = size;
            selIndex = index;
            candidate = type;
            scroll = Vector2.zero;
        }

        public void Draw(Rect rect, WorldComponent_DMC c)
        {
            if (selSize == null)
            {
                Select(c.MainEchelon, 1);
            }
            DrawChart(new Rect(rect.x, rect.y, rect.width - DetailWidth - 16f, rect.height), c);

            Rect side = new Rect(rect.xMax - DetailWidth, rect.y, DetailWidth, rect.height);
            Widgets.DrawMenuSection(side);
            Rect outRect = side.ContractedBy(10f);
            Rect view = new Rect(0f, 0f, outRect.width - 16f, Mathf.Max(detailHeight, outRect.height));
            Widgets.BeginScrollView(outRect, ref scroll, view);
            float y = 0f;
            if (selIndex == 1)
            {
                DrawOwn(view, ref y, c);
            }
            else
            {
                DrawSupport(view, ref y, c);
            }
            detailHeight = y;
            Widgets.EndScrollView();
        }

        // ================================================================== chart

        private void DrawChart(Rect rect, WorldComponent_DMC c)
        {
            List<ROCA_EchelonDef> rows = ((IEnumerable<ROCA_EchelonDef>)ROCA_EchelonDef.Ordered).Reverse().ToList();
            float rowH = rect.height / rows.Count;
            float boxW = (rect.width - BoxGap * (WorldComponent_DMC.UnitsPerParent - 1)) / WorldComponent_DMC.UnitsPerParent;
            for (int r = 0; r < rows.Count; r++)
            {
                ROCA_EchelonDef e = rows[r];
                float y = rect.y + r * rowH;
                bool top = r == 0;
                bool supportOpen = c.SupportUnitsOpen(e);
                if (!top)
                {
                    // From the parent above (always the first box) down to this row's units.
                    float busY = y - (rowH - BoxH) / 2f, firstX = rect.x + boxW / 2f;
                    Color line = supportOpen ? LineColor : new Color(1f, 1f, 1f, 0.12f);
                    Widgets.DrawBoxSolid(new Rect(firstX, y - rowH + BoxH, 1f, rowH - BoxH), line);
                    Widgets.DrawBoxSolid(new Rect(firstX, busY, (boxW + BoxGap) * (WorldComponent_DMC.UnitsPerParent - 1), 1f), line);
                    for (int i = 1; i < WorldComponent_DMC.UnitsPerParent; i++)
                    {
                        Widgets.DrawBoxSolid(new Rect(firstX + i * (boxW + BoxGap), busY, 1f, y - busY), line);
                    }
                }
                for (int i = 1; i <= (top ? 1 : WorldComponent_DMC.UnitsPerParent); i++)
                {
                    DrawBox(new Rect(rect.x + (i - 1) * (boxW + BoxGap), y, boxW, BoxH), c, e, i);
                }
                if (top && c.CanNameBrigade)
                {
                    Rect name = new Rect(rect.x + boxW + BoxGap + 6f, y, rect.width - boxW - BoxGap - 6f, 30f);
                    Text.Font = GameFont.Medium;
                    Widgets.Label(name, Faction.OfPlayer.HasName ? Faction.OfPlayer.Name.Truncate(name.width) : "ROCA_DMC_BrigadeUnnamed".Translate().ToString());
                    Text.Font = GameFont.Small;
                    TooltipHandler.TipRegion(new Rect(name.x, name.yMax + 6f, 150f, 30f), "ROCA_DMC_NameBrigadeTip".Translate());
                    if (Dialog_DMC.ActionButton(new Rect(name.x, name.yMax + 6f, 150f, 30f), "ROCA_DMC_NameBrigade".Translate(), true))
                    {
                        Find.WindowStack.Add(new Dialog_NameBrigade(c));
                    }
                }
            }
        }

        private void DrawBox(Rect box, WorldComponent_DMC c, ROCA_EchelonDef e, int index)
        {
            bool own = index == 1;
            bool open = own ? c.Reached(e) : c.SupportUnitsOpen(e);
            DMCSupportUnit unit = own ? null : c.SupportUnit(e, index);
            ROCA_UnitTypeDef type = !open ? null : own ? c.UnitType : unit?.type;
            Widgets.DrawBoxSolid(box, new Color(1f, 1f, 1f, !open ? 0.02f : own ? 0.10f : unit != null ? 0.07f : 0.03f));
            DrawSymbol(box.ContractedBy(5f), type, e);
            GUI.color = !open ? new Color(1f, 1f, 1f, 0.15f) : own ? new Color(0.55f, 0.75f, 0.95f, 0.8f) : LineColor;
            Widgets.DrawBox(box);
            GUI.color = Color.white;
            if (selSize == e && selIndex == index)
            {
                Widgets.DrawHighlightSelected(box);
            }
            Widgets.DrawHighlightIfMouseover(box);

            Rect inner = box.ContractedBy(6f);
            GUI.color = open ? Color.white : Locked;
            Widgets.Label(new Rect(inner.x, inner.y - 2f, inner.width, 22f), e.NodeLabel(index).CapitalizeFirst().Truncate(inner.width));
            GUI.color = Color.white;
            Rect lower = new Rect(inner.x, inner.y + 20f, inner.width, inner.height - 20f);
            Text.Font = GameFont.Tiny;
            if (!open)
            {
                GUI.color = Locked;
                Widgets.Label(lower, "ROCA_DMC_NodeLocked".Translate((own ? e : e.Next).LabelCap));
            }
            else if (own)
            {
                DrawOwnBox(lower, c, e);
            }
            else if (unit == null)
            {
                GUI.color = Good;
                Widgets.Label(lower, "ROCA_DMC_NodeEmpty".Translate());
            }
            else
            {
                Widgets.Label(new Rect(lower.x, lower.y, lower.width, 20f), unit.Formation.label.CapitalizeFirst().Truncate(lower.width));
                int ready = unit.Formation.supports.Count(s => unit.CooldownTicksLeft(s) == 0);
                bool changing = Changing(e, index) != null;
                GUI.color = changing ? Warn : ready > 0 ? Good : Dim;
                Widgets.Label(new Rect(lower.x, lower.y + 20f, lower.width, lower.height - 20f), changing
                    ? "ROCA_DMC_NodeReorganizing".Translate()
                    : "ROCA_DMC_NodeSupport".Translate(ready, unit.Formation.supports.Count));
            }
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            if (Widgets.ButtonInvisible(box))
            {
                Select(e, index);
            }
        }

        /// <summary>The unit's NATO symbol with its size mark, faint behind the text.</summary>
        private static void DrawSymbol(Rect rect, ROCA_UnitTypeDef type, ROCA_EchelonDef size)
        {
            Texture2D symbol = type?.SymbolFor(size);
            if (symbol == null)
            {
                return;
            }
            GUI.color = SymbolColor;
            GUI.DrawTexture(rect, symbol, ScaleMode.ScaleToFit);
            if (!size.sizeMark.NullOrEmpty())
            {
                GUI.DrawTexture(rect, ContentFinder<Texture2D>.Get(size.sizeMark), ScaleMode.ScaleToFit);
            }
            GUI.color = Color.white;
        }

        private static void DrawOwnBox(Rect rect, WorldComponent_DMC c, ROCA_EchelonDef e)
        {
            Pawn commander = c.Commander(e);
            const float portrait = 44f;
            Rect text = new Rect(rect.x + portrait + 4f, rect.y, rect.width - portrait - 4f, rect.height);
            if (commander != null)
            {
                GUI.DrawTexture(new Rect(rect.x, rect.y + 8f, portrait, portrait), PortraitsCache.Get(commander, new Vector2(portrait, portrait), Rot4.South, new Vector3(0f, 0f, 0.1f), 1.25f));
            }
            else
            {
                text = rect;
            }
            Widgets.Label(new Rect(text.x, text.y, text.width, 20f), (e == c.MainEchelon ? c.UnitLabel : e.commanderTitle.CapitalizeFirst()).Truncate(text.width));
            GUI.color = commander != null ? Color.white : Warn;
            Widgets.Label(new Rect(text.x, text.y + 20f, text.width, 20f), commander != null
                ? commander.LabelShortCap.Truncate(text.width)
                : "ROCA_DMC_PostVacant".Translate(e.commanderTitle).ToString().Truncate(text.width));
            if (Changing(e, 1) != null)
            {
                GUI.color = Warn;
                Widgets.Label(new Rect(text.x, text.y + 38f, text.width, 20f), "ROCA_DMC_NodeReorganizing".Translate());
            }
            GUI.color = Color.white;
        }

        private static QuestPart_ROCAReorganization Changing(ROCA_EchelonDef e, int index) =>
            WorldComponent_DMC.PendingReorganization is QuestPart_ROCAReorganization r && r.size == e && r.index == index ? r : null;

        // ================================================================== details: the colony's own unit

        private void DrawOwn(Rect rect, ref float y, WorldComponent_DMC c)
        {
            string about = selSize.description;
            if (c.Reached(selSize) && selSize != c.MainEchelon)
            {
                about += "\n\n" + "ROCA_DMC_TypeFollows".Translate(c.MainEchelon.unitNoun, c.UnitLabel);
            }
            Heading(rect, ref y, selSize.LabelCap, about);
            if (!c.Reached(selSize))
            {
                if (selSize != c.Echelon?.Next)
                {
                    Line(rect, ref y, "ROCA_DMC_NodeLocked".Translate(selSize.LabelCap), Dim);
                    return;
                }
                Dialog_DMC.DrawRequirements(rect, ref y, selSize.Requirements(c));
                y += 6f;
                if (Dialog_DMC.ActionButton(new Rect(rect.x, y, 200f, 32f), "ROCA_DMC_EchelonPromote".Translate(selSize.LabelCap), c.CanPromoteEchelon().Accepted) && c.PromoteEchelon())
                {
                    Select(c.MainEchelon, 1);
                }
                y += 36f;
                return;
            }

            DrawCommander(rect, ref y, c);
            if (selSize == c.Echelon && c.Echelon.Next is ROCA_EchelonDef next)
            {
                Heading(rect, ref y, "ROCA_DMC_EchelonNext".Translate(next.LabelCap));
                Dialog_DMC.DrawRequirements(rect, ref y, next.Requirements(c));
                y += 4f;
                if (Dialog_DMC.ActionButton(new Rect(rect.x, y, 200f, 30f), "ROCA_DMC_EchelonPromote".Translate(next.LabelCap), c.CanPromoteEchelon().Accepted))
                {
                    c.PromoteEchelon();
                }
                y += 40f;
            }
            if (selSize == c.MainEchelon)
            {
                Heading(rect, ref y, "ROCA_DMC_TypeHeading".Translate(c.UnitLabel));
                DrawTypes(rect, ref y, c, ROCA_UnitTypeDef.Ordered.Where(u => !u.supportOnly), c.UnitType);
            }
        }

        private void DrawCommander(Rect rect, ref float y, WorldComponent_DMC c)
        {
            Pawn commander = c.Commander(selSize);
            string skills = string.Join(", ", selSize.commanderSkills.Select(s => s.skill.LabelCap + " " + s.minLevel));
            string requires = "ROCA_DMC_PostRequires".Translate(selSize.commanderRank?.LabelCap ?? "-", skills.NullOrEmpty() ? "-" : skills);
            Heading(rect, ref y, selSize.commanderTitle.CapitalizeFirst(), requires);
            if (commander != null)
            {
                Widgets.ThingIcon(new Rect(rect.x, y, 28f, 28f), commander);
                Widgets.Label(new Rect(rect.x + 34f, y + 3f, rect.width - 34f, 26f), (commander.LabelShortCap + "　" + ROCARankUtil.GetRank(commander)?.LabelCap.ToString()).Truncate(rect.width - 34f));
                y += 32f;
            }
            else
            {
                Line(rect, ref y, "ROCA_DMC_PostVacant".Translate(selSize.commanderTitle), Warn);
                Line(rect, ref y, requires, Dim);
            }
            y += 4f;
            if (Dialog_DMC.ActionButton(new Rect(rect.x, y, 130f, 30f), "ROCA_DMC_Appoint".Translate(), true))
            {
                Find.WindowStack.Add(new FloatMenu(AppointOptions(c, selSize)));
            }
            if (commander != null && Dialog_DMC.ActionButton(new Rect(rect.x + 138f, y, 130f, 30f), "ROCA_DMC_Relieve".Translate(), true))
            {
                c.Relieve(selSize);
            }
            y += 40f;
        }

        private static List<FloatMenuOption> AppointOptions(WorldComponent_DMC c, ROCA_EchelonDef e)
        {
            List<(FloatMenuOption option, bool ok, int rank)> options = new List<(FloatMenuOption, bool, int)>();
            foreach (Pawn p in ROCARankUtil.AllSoldiers().Where(p => c.Commander(e) != p))
            {
                AcceptanceReport can = c.CanAppoint(p, e);
                ROCA_RankDef rank = ROCARankUtil.GetRank(p);
                string label = p.LabelShortCap + "　" + rank.LabelCap;
                if (can.Accepted && c.PostOf(p) is ROCA_EchelonDef held)
                {
                    label += " " + "ROCA_DMC_AppointLeaves".Translate(held.commanderTitle);
                }
                options.Add((can.Accepted
                    ? new FloatMenuOption(label, () => c.Appoint(p, e), p, Color.white)
                    : new FloatMenuOption(label + " (" + can.Reason + ")", null, p, Color.white), can.Accepted, rank.rankOrder));
            }
            List<FloatMenuOption> list = options.OrderByDescending(o => o.ok).ThenByDescending(o => o.rank).Select(o => o.option).ToList();
            if (list.Count == 0)
            {
                list.Add(new FloatMenuOption("ROCA_DMC_SupplyNoSoldiers".Translate(), null));
            }
            return list;
        }

        // ================================================================== details: support units

        private void DrawSupport(Rect rect, ref float y, WorldComponent_DMC c)
        {
            DMCSupportUnit unit = c.SupportUnit(selSize, selIndex);
            string about = "ROCA_DMC_SupportUnitDesc".Translate();
            Pawn caller = c.SupportUnitsOpen(selSize) ? c.Commander(selSize.Next) : null;
            if (caller != null)
            {
                about += "\n\n" + "ROCA_DMC_SupportCaller".Translate(caller.LabelShortCap);
            }
            Heading(rect, ref y, unit != null ? unit.Label.CapitalizeFirst() : selSize.NodeLabel(selIndex).CapitalizeFirst(), about);
            if (!c.SupportUnitsOpen(selSize))
            {
                Line(rect, ref y, "ROCA_DMC_NodeLocked".Translate(selSize.Next.LabelCap), Dim);
                return;
            }
            if (unit != null)
            {
                foreach (ROCA_SupportDef s in unit.Formation.supports)
                {
                    int left = unit.CooldownTicksLeft(s);
                    string state = left > 0 ? "ROCA_Support_Cooldown".Translate(left.ToStringTicksToPeriod()) : "ROCA_DMC_SupportReady".Translate();
                    Line(rect, ref y, s.LabelCap.ToString() + ": " + state, left > 0 ? Dim : Good, SupportTip(s));
                }
                if (caller == null)
                {
                    Line(rect, ref y, "ROCA_DMC_PostVacant".Translate(selSize.Next.commanderTitle), Warn);
                }
                y += 8f;
            }
            Heading(rect, ref y, "ROCA_DMC_TypeChoose".Translate());
            DrawTypes(rect, ref y, c, ROCA_UnitTypeDef.Ordered.Where(u => u.FormationFor(selSize) != null), unit?.type);
        }

        private static string SupportTip(ROCA_SupportDef s) =>
            s.description + "\n\n" + "ROCA_Support_CooldownInfo".Translate(DMCSupportUnit.CooldownDays(s).ToString("0.#"));

        // ================================================================== choosing a type

        private void DrawTypes(Rect rect, ref float y, WorldComponent_DMC c, IEnumerable<ROCA_UnitTypeDef> types, ROCA_UnitTypeDef current)
        {
            bool main = selIndex == 1;
            if (Changing(selSize, selIndex) is QuestPart_ROCAReorganization r)
            {
                Line(rect, ref y, "ROCA_DMC_ReorganizeProgress".Translate(r.NewName, r.Processed, r.Total), Warn);
                if (Dialog_DMC.ActionButton(new Rect(rect.x, y + 2f, 200f, 30f), "ROCA_DMC_ReorganizeCancel".Translate(), true))
                {
                    Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("ROCA_DMC_ReorganizeCancelConfirm".Translate(), r.Cancel));
                }
                y += 40f;
            }
            candidate ??= current;
            foreach (ROCA_UnitTypeDef u in types)
            {
                Rect row = new Rect(rect.x, y, rect.width, TypeRowH);
                if (u == candidate)
                {
                    Widgets.DrawHighlightSelected(row);
                }
                Widgets.DrawHighlightIfMouseover(row);
                bool met = u.Requirements(c, main).All(q => q.met);
                GUI.color = u == current ? Good : met ? Color.white : Dim;
                Widgets.Label(new Rect(row.x + 6f, row.y + 2f, row.width - 12f, row.height), WorldComponent_DMC.TypeName(selSize, selIndex, u).CapitalizeFirst().Truncate(row.width - 12f));
                GUI.color = Color.white;
                if (main)
                {
                    TooltipHandler.TipRegion(row, u.description);
                }
                if (Widgets.ButtonInvisible(row))
                {
                    candidate = u;
                }
                y += TypeRowH;
            }
            y += 6f;
            if (candidate == null)
            {
                return;
            }
            ROCA_UnitTypeDef type = candidate;
            int level = Mathf.Max(c.level?.level ?? 1, ROCA_DMCSettingsDef.Settings.supplyMinCooperationLevel);
            if (type != current)
            {
                AcceptanceReport can = c.CanForm(selSize, selIndex, type);
                string label = (c.NeedsPaperwork(selSize, selIndex) ? "ROCA_DMC_Reorganize" : "ROCA_DMC_Form").Translate(WorldComponent_DMC.TypeName(selSize, selIndex, type));
                if (Dialog_DMC.ActionButton(new Rect(rect.x, y, rect.width, 32f), label, can.Accepted))
                {
                    Confirm(c, type);
                }
                y += 36f;
                Dialog_DMC.DrawRequirements(rect, ref y, type.Requirements(c, main));
                // Unmet requirements are listed above; anything else that stands in the way is not.
                if (!can.Accepted && !can.Reason.NullOrEmpty() && type.Requirements(c, main).All(q => q.met))
                {
                    Line(rect, ref y, can.Reason, Warn);
                }
                y += 4f;
            }
            if (main)
            {
                foreach (DMCIssueSlot s in WorldComponent_DMC.IssueSlots(type, level, false).Concat(WorldComponent_DMC.IssueSlots(type, level, true)))
                {
                    Line(rect, ref y, s.Label + ": " + Dialog_DMC.ItemList(s.items), Dim);
                }
            }
            else if (type != current)
            {
                // The present type's supports are listed above, with their state.
                foreach (ROCA_SupportDef s in type.FormationFor(selSize)?.supports ?? new List<ROCA_SupportDef>())
                {
                    Line(rect, ref y, s.LabelCap, Color.white, SupportTip(s));
                }
            }
        }

        private void Confirm(WorldComponent_DMC c, ROCA_UnitTypeDef type)
        {
            ROCA_EchelonDef size = selSize;
            int index = selIndex;
            string name = WorldComponent_DMC.TypeName(size, index, type);
            if (!c.NeedsPaperwork(size, index))
            {
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("ROCA_DMC_FormConfirm".Translate(size.NodeLabel(index), name), () => c.Form(size, index, type, map)));
                return;
            }
            string text = "ROCA_DMC_ReorganizeConfirm".Translate(c.UnitName(size, index), name, size.reorganizeDocuments);
            if (index == 1)
            {
                int level = c.level?.level ?? 1;
                HashSet<ThingDef> before = Issued(c.UnitType, level), after = Issued(type, level);
                text += "\n\n" + "ROCA_DMC_ReorganizeEquipment".Translate(Dialog_DMC.ItemList(after.Except(before)), Dialog_DMC.ItemList(before.Except(after)));
            }
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(text, () => c.Form(size, index, type, map)));
        }

        private static HashSet<ThingDef> Issued(ROCA_UnitTypeDef type, int level) =>
            WorldComponent_DMC.IssueSlots(type, level, false).Concat(WorldComponent_DMC.IssueSlots(type, level, true)).SelectMany(s => s.items).ToHashSet();

        // ================================================================== helpers

        private static void Heading(Rect rect, ref float y, string text, string tip = null)
        {
            Dialog_DMC.Line(rect, ref y, text, new Color(0.75f, 0.88f, 1f), tip);
            Widgets.DrawBoxSolid(new Rect(rect.x, y, rect.width, 1f), LineColor);
            y += 5f;
        }

        private static void Line(Rect rect, ref float y, string text, Color color, string tip = null) => Dialog_DMC.Line(rect, ref y, text, color, tip);
    }
}
