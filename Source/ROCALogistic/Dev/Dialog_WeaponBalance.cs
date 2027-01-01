using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using LudeonTK;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>Dev mode: every ranged weapon's firepower, cost and difficulty side by side, with a firing range to measure it. See <see cref="WeaponBalanceEntry"/>.</summary>
    public class Dialog_WeaponBalance : Window
    {
        private class Column
        {
            public string key;
            public float width;
            public Func<WeaponBalanceEntry, float> value;
            public Func<WeaponBalanceEntry, string> text, tip;
        }

        private const float RowHeight = 26f, NameWidth = 250f, FrameMs = 40f;
        private static readonly int[] SecondsOptions = { 30, 60, 90, 180 };

        private readonly List<WeaponBalanceEntry> all = WeaponBalanceEntry.All();
        private readonly HashSet<WeaponBalanceEntry> selected = new HashSet<WeaponBalanceEntry>();
        private readonly WeaponBalanceEntry reference;
        private readonly List<Column> columns;
        private ModContentPack mod;
        private string search = "";
        private Column sortBy;
        private bool descending = true;
        private Vector2 scroll;
        private int seconds = 60;
        private WeaponRange range;
        private IEnumerator<int> run;

        public override Vector2 InitialSize => new Vector2(Mathf.Min(UI.screenWidth - 20f, 1480f), Mathf.Min(UI.screenHeight - 60f, 860f));

        public bool Running => run != null;

        [DebugAction("ROCA", "Weapon balance table", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void Open() => Find.WindowStack.Add(new Dialog_WeaponBalance());

        public Dialog_WeaponBalance()
        {
            doCloseX = true;
            forcePause = true;
            draggable = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
            reference = all.First(e => e.def.defName == WeaponBalanceEntry.ReferenceDef);
            mod = LoadedModManager.GetMod<ROCALogisticMod>()?.Content;
            columns = new List<Column>
            {
                Col("Damage", 66f, e => e.damage, e => e.damage.ToString("0.#") + " / " + e.penetration.ToStringPercent(), null),
                Col("Cycle", 74f, e => e.cycle, e => e.burst + " / " + e.cycle.ToString("0.0") + "s", e => "ROCA_Balance_CycleTip".Translate(e.warmup.ToString("0.##"), e.cooldown.ToString("0.##"), e.burst)),
                Col("Range", 48f, e => e.range, e => e.range.ToString("0.#"), null),
                Col("Expected", 78f, e => e.Expected(WeaponBalanceEntry.Distances.Last()), e => string.Join(" / ", WeaponBalanceEntry.Distances.Select(d => e.Expected(d).ToString("0.0"))), null),
                Col("Measured", 78f, e => e.measured?[1] ?? -1f, e => e.measured == null ? "-" : e.measured[0].ToString("0.0") + " / " + e.measured[1].ToString("0.0"), null),
                Col("Group", 52f, e => e.measured?[2] ?? -1f, e => e.measured == null ? "-" : e.measured[2].ToString("0.0"), null),
                Col("Materials", 58f, e => e.materials, e => e.materials.ToString("0"), e => e.costText),
                Col("Work", 48f, e => e.workHours, e => e.craftable ? e.workHours.ToString("0.#") : "-", null),
                Col("Value", 52f, e => e.value, e => e.value.ToString("0"), null),
                Col("Skill", 40f, e => e.skill, e => e.craftable ? e.skill.ToString() : "-", null),
                Col("Research", 58f, e => e.research, e => e.craftable ? e.research.ToString("0") : "-", e => e.researchText),
                Col("Supply", 44f, e => e.supplyLevel, e => e.supplyLevel > 0 ? e.supplyLevel.ToString() : "-", e => e.supplyText),
                Col("Buy", 44f, e => e.buyable ? 1f : 0f, e => e.buyable ? "✓" : "-", null),
                Col("Body", 44f, e => e.bodySize, e => e.bodySize > 0f ? e.bodySize.ToString("0.##") : "-", null),
                Col("Difficulty", 56f, e => e.Difficulty, e => Score(e.Difficulty), e => "ROCA_Balance_DifficultyTip".Translate(Score(e.CraftScore), Score(e.SupplyScore), Score(e.BuyScore))),
                Col("Strength", 56f, e => e.Strength(reference), e => e.Strength(reference).ToString("0"), null),
                Col("Worth", 56f, e => e.Worth(reference), e => Score(e.Worth(reference)), null)
            };
            sortBy = columns.Last();
        }

        private static Column Col(string key, float width, Func<WeaponBalanceEntry, float> value, Func<WeaponBalanceEntry, string> text, Func<WeaponBalanceEntry, string> tip) =>
            new Column { key = "ROCA_Balance_" + key, width = width, value = value, text = text, tip = tip };

        private static string Score(float f) => f < 0f ? "-" : f.ToString("0");

        /// <summary>The reference on top, whatever the filter.</summary>
        private List<WeaponBalanceEntry> Rows()
        {
            IEnumerable<WeaponBalanceEntry> rows = all.Where(e => e != reference && (mod == null || e.def.modContentPack == mod) && (search.NullOrEmpty() || e.def.label.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0 || e.def.defName.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0));
            rows = descending ? rows.OrderByDescending(sortBy.value) : rows.OrderBy(sortBy.value);
            return rows.Prepend(reference).ToList();
        }

        public void SelectOnly(Func<WeaponBalanceEntry, bool> which)
        {
            selected.Clear();
            selected.AddRange(all.Where(which));
        }

        public IEnumerable<WeaponBalanceEntry> Entries => all;

        public string Export() => WeaponBalanceEntry.WriteCsv(Rows(), reference);

        /// <summary>Starts the firing range with what is ticked, and the reference to compare with.</summary>
        public void Measure(int forSeconds)
        {
            if (ModsConfig.IsActive("CETeam.CombatExtended"))
            {
                Messages.Message("ROCA_Balance_NoCE".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            range = new WeaponRange(Find.CurrentMap, selected.Prepend(reference).Distinct(), forSeconds);
            run = range.Run();
        }

        public override void WindowUpdate()
        {
            base.WindowUpdate();
            Stopwatch watch = Stopwatch.StartNew();
            while (run != null && watch.ElapsedMilliseconds < FrameMs)
            {
                if (!run.MoveNext()) { Stop(); }
            }
        }

        private void Stop()
        {
            run?.Dispose();
            run = null;
            if (range?.error != null) { Messages.Message(range.error, MessageTypeDefOf.RejectInput, false); }
        }

        public override void PreClose()
        {
            base.PreClose();
            Stop();
        }

        public override void DoWindowContents(Rect rect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x, rect.y, 500f, 34f), "ROCA_Balance_Title".Translate());
            Text.Font = GameFont.Small;
            DrawToolbar(new Rect(rect.x, rect.y + 38f, rect.width, 30f));
            List<WeaponBalanceEntry> rows = Rows();
            Rect table = new Rect(rect.x, rect.y + 76f, rect.width, rect.height - 76f - 46f);
            float width = NameWidth + columns.Sum(c => c.width);
            float stretch = Mathf.Max(0f, (table.width - 16f - width) / columns.Count);
            DrawHeader(new Rect(table.x, table.y, table.width - 16f, 40f), stretch);
            Rect body = new Rect(table.x, table.y + 42f, table.width, table.height - 42f);
            Rect view = new Rect(0f, 0f, body.width - 16f, rows.Count * RowHeight);
            Widgets.BeginScrollView(body, ref scroll, view);
            for (int i = 0; i < rows.Count; i++)
            {
                float y = i * RowHeight;
                if (y + RowHeight >= scroll.y && y <= scroll.y + body.height) { DrawRow(new Rect(0f, y, view.width, RowHeight), rows[i], i, stretch); }
            }
            Widgets.EndScrollView();
            GUI.color = Color.gray;
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(rect.x, rect.yMax - 40f, rect.width, 40f), "ROCA_Balance_Note".Translate(reference.def.LabelCap, (int)WeaponBalanceEntry.ShooterSkill));
            Text.Font = GameFont.Small;
            GUI.color = Color.white;
        }

        private void DrawToolbar(Rect r)
        {
            if (Running)
            {
                Widgets.FillableBar(new Rect(r.x, r.y, r.width - 130f, r.height), range.Progress);
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(r.x, r.y, r.width - 130f, r.height), "ROCA_Balance_Measuring".Translate(range.Current?.def.LabelCap ?? "", range.Progress.ToStringPercent()));
                Text.Anchor = TextAnchor.UpperLeft;
                if (Widgets.ButtonText(new Rect(r.xMax - 120f, r.y, 120f, r.height), "CancelButton".Translate())) { Stop(); }
                return;
            }
            float x = r.x;
            Rect Next(float w) { Rect b = new Rect(x, r.y, w, r.height); x += w + 8f; return b; }
            if (Widgets.ButtonText(Next(250f), mod?.Name ?? "ROCA_Balance_AllMods".Translate()))
            {
                List<FloatMenuOption> options = all.Select(e => e.def.modContentPack).Where(m => m != null).Distinct().Select(m => new FloatMenuOption(m.Name, () => mod = m)).ToList();
                options.Insert(0, new FloatMenuOption("ROCA_Balance_AllMods".Translate(), () => mod = null));
                Find.WindowStack.Add(new FloatMenu(options));
            }
            search = Widgets.TextField(Next(180f), search);
            if (Widgets.ButtonText(Next(110f), "ROCA_Balance_SelectAll".Translate())) { selected.AddRange(Rows()); }
            if (Widgets.ButtonText(Next(110f), "ROCA_Balance_SelectNone".Translate())) { selected.Clear(); }
            if (Widgets.ButtonText(Next(110f), "ROCA_Balance_Seconds".Translate(seconds)))
            {
                Find.WindowStack.Add(new FloatMenu(SecondsOptions.Select(s => new FloatMenuOption("ROCA_Balance_Seconds".Translate(s), () => seconds = s)).ToList()));
            }
            if (Dialog_DMC.ActionButton(Next(170f), "ROCA_Balance_Measure".Translate(selected.Count), selected.Count > 0))
            {
                int shots = selected.Append(reference).Distinct().Count() * (WeaponBalanceEntry.Distances.Length + 1);
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("ROCA_Balance_Confirm".Translate((shots * seconds * GenTicks.TicksPerRealSecond).ToStringTicksToPeriod()), () => Measure(seconds)));
            }
            if (Widgets.ButtonText(Next(130f), "ROCA_Balance_Export".Translate()))
            {
                Messages.Message("ROCA_Balance_Exported".Translate(Export()), MessageTypeDefOf.TaskCompletion, false);
            }
        }

        private void DrawHeader(Rect r, float stretch)
        {
            Text.Font = GameFont.Tiny;
            float x = r.x + NameWidth;
            foreach (Column c in columns)
            {
                Rect cell = new Rect(x, r.y, c.width + stretch, r.height);
                Widgets.DrawHighlightIfMouseover(cell);
                Text.Anchor = TextAnchor.LowerCenter;
                GUI.color = sortBy == c ? Color.yellow : Color.white;
                Widgets.Label(cell, c.key.Translate());
                if ((c.key + "Desc").CanTranslate())
                {
                    TooltipHandler.TipRegionByKey(cell, c.key + "Desc");
                }
                if (Widgets.ButtonInvisible(cell))
                {
                    descending = sortBy != c || !descending;
                    sortBy = c;
                }
                x += cell.width;
            }
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            Widgets.DrawLineHorizontal(r.x, r.yMax, r.width);
        }

        private void DrawRow(Rect r, WeaponBalanceEntry e, int index, float stretch)
        {
            if (e == reference) { Widgets.DrawHighlightSelected(r); }
            else if (index % 2 == 1) { Widgets.DrawLightHighlight(r); }
            Widgets.DrawHighlightIfMouseover(r);
            bool on = selected.Contains(e), was = on;
            Widgets.Checkbox(r.x + 2f, r.y + 3f, ref on, 20f);
            if (on != was) { if (on) { selected.Add(e); } else { selected.Remove(e); } }
            Widgets.DefIcon(new Rect(r.x + 28f, r.y + 1f, 24f, 24f), e.def);
            Text.WordWrap = false;
            Text.Anchor = TextAnchor.MiddleLeft;
            Rect name = new Rect(r.x + 58f, r.y, NameWidth - 62f, r.height);
            string label = e.turret ? "ROCA_Balance_Turret".Translate(e.def.LabelCap) : e.oneUse ? "ROCA_Balance_OneUse".Translate(e.def.LabelCap) : e.def.LabelCap;
            Widgets.Label(name, label.Truncate(name.width));
            TooltipHandler.TipRegion(name, label + "\n" + e.def.defName + "\n" + e.def.modContentPack?.Name);
            Text.Anchor = TextAnchor.MiddleCenter;
            float x = r.x + NameWidth;
            foreach (Column c in columns)
            {
                Rect cell = new Rect(x, r.y, c.width + stretch, r.height);
                if (c == columns.Last() && c.value(e) is var w && w >= 0f) { GUI.color = w > 150f ? ColorLibrary.RedReadable : w < 70f ? ColorLibrary.SkyBlue : Color.white; }
                Widgets.Label(cell, c.text(e));
                GUI.color = Color.white;
                if (c.tip?.Invoke(e) is { Length: > 0 } tip) { TooltipHandler.TipRegion(cell, tip); }
                x += cell.width;
            }
            Text.Anchor = TextAnchor.UpperLeft;
            Text.WordWrap = true;
        }
    }
}
