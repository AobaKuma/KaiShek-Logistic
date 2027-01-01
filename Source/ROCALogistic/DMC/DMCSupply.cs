using System.Collections.Generic;
using System.Linq;
using Fortified;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>Supply crate size, picked by how many items a delivery holds.</summary>
    public class ROCA_SupplyCrateOption
    {
        public ThingDef crateDef;

        /// <summary>Largest number of stacks this crate is used for; 0 = no limit.</summary>
        public int maxStacks;
    }

    /// <summary>One line of a supply request.</summary>
    public class DMCSupplyLine : IExposable
    {
        public ThingDef def;
        public int count;

        public DMCSupplyLine()
        {
        }

        public DMCSupplyLine(ThingDef def, int count)
        {
            this.def = def;
            this.count = count;
        }

        public void ExposeData()
        {
            WorldComponent_DMC.LookOptionalDef(ref def, "def");
            Scribe_Values.Look(ref count, "count");
        }
    }

    /// <summary>
    /// Supply crate: a vanilla crate, set down as a building. In older saves it could be packed up: one wrecked in
    /// that state, before WorldComponent_DMCSupply sets it down again, spills its contents (vanilla would lose them).
    /// </summary>
    public class Building_ROCASupplyCrate : Building_Crate
    {
        public override void Notify_MinifiedThingAboutToBeDestroyed(DestroyMode mode)
        {
            base.Notify_MinifiedThingAboutToBeDestroyed(mode);
            if (mode != DestroyMode.Vanish && mode != DestroyMode.WillReplace && MapHeld != null)
            {
                innerContainer.TryDropAll(PositionHeld, MapHeld, ThingPlaceMode.Near);
            }
        }
    }

    /// <summary>Makes equipment the way the DMC hands it out: supply grade, full condition, in the unit's colours.</summary>
    public static class DMCIssue
    {
        private static ROCA_DMCSettingsDef S => ROCA_DMCSettingsDef.Settings;

        public static IEnumerable<Thing> Make(ThingDef def, int count, QualityCategory quality, FFF_FactionPaintDef paint)
        {
            // Requests saved before folded turrets became apparel name the turret itself.
            def = def.GetCompProperties<CompProperties_FoldIntoApparel>()?.apparel ?? def;
            // Likewise a gun that has since become a folded turret (T74): made directly, it would be an empty shell.
            if (typeof(MinifiedThing).IsAssignableFrom(def.thingClass))
            {
                def = DefDatabase<ThingDef>.AllDefs.FirstOrDefault(d => d.minifiedDef == def) ?? def;
            }
            while (count > 0)
            {
                Thing t = ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
                t.stackCount = Mathf.Min(count, def.stackLimit);
                count -= t.stackCount;
                t.TryGetComp<CompQuality>()?.SetQuality(quality, ArtGenerationContext.Outsider);
                t.HitPoints = t.MaxHitPoints;
                if (def.IsApparel)
                {
                    ModExtension_UniformPaint.Apply(paint, t);
                }
                t.TryGetComp<CompPaintableTurret>()?.PaintForIssue(paint);
                // Portable equipment is handed out folded, ready to carry.
                yield return def.Minifiable ? t.MakeMinified() : t;
            }
        }

        /// <summary>The player home a delivery goes to: the preferred map if it is one, else any other. Null = none.</summary>
        public static Map HomeMap(Map preferred) => preferred != null && preferred.IsPlayerHome ? preferred : Find.AnyPlayerHomeMap;

        /// <summary>
        /// Drops every newly enlisted soldier's first issue (S.enlistmentIssue), one pod each. Only the first
        /// enlistment counts, so discharging and enlisting again gives nothing. Returns how many got one.
        /// </summary>
        public static int IssueToRecruits(IEnumerable<Pawn> recruits)
        {
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            if (c == null || S.enlistmentIssue.NullOrEmpty())
            {
                return 0;
            }
            int issued = 0;
            foreach (IGrouping<Map, Pawn> group in recruits.Where(p => !c.HasDrawnFirstIssue(p)).ToList().GroupBy(p => HomeMap(p.MapHeld) ?? p.MapHeld))
            {
                if (group.Key == null)
                {
                    continue;
                }
                List<List<Thing>> pods = new List<List<Thing>>();
                foreach (Pawn p in group)
                {
                    pods.Add(S.enlistmentIssue.SelectMany(i => Make(i.thingDef, i.count, c.SupplyQuality, S.enlistmentPaint)).ToList());
                    c.Notify_DrewFirstIssue(p);
                    issued++;
                }
                DropPodUtility.DropThingGroupsNear(DropCellFinder.TradeDropSpot(group.Key), group.Key, pods, forbid: false);
            }
            return issued;
        }

        public static string EnlistmentIssueText() =>
            string.Join(", ", S.enlistmentIssue.Select(i => i.thingDef.LabelCap + " x" + i.count));
    }

    /// <summary>
    /// One kind of request, equipment or ammunition: its cooldown and the delivery on its way.
    /// The two run independently of each other.
    /// </summary>
    public class DMCSupplyOrder : IExposable
    {
        public readonly bool ammo;

        private int nextRequestTick = -1;
        private int arrivalTick = -1;
        private List<DMCSupplyLine> pending = new List<DMCSupplyLine>();
        private MapParent destination;

        /// <summary>Paint and grade are fixed when the request is approved.</summary>
        private QualityCategory pendingQuality = QualityCategory.Poor;

        private FFF_FactionPaintDef pendingPaint;

        public DMCSupplyOrder(bool ammo)
        {
            this.ammo = ammo;
        }

        private static ROCA_DMCSettingsDef S => ROCA_DMCSettingsDef.Settings;

        public float CooldownDays => ammo ? S.ammoCooldownDays : S.supplyCooldownDays;

        public bool InTransit => arrivalTick >= 0;

        public IReadOnlyList<DMCSupplyLine> Pending => pending;

        public float CooldownDaysLeft => nextRequestTick < 0
            ? 0f
            : Mathf.Max(0f, (nextRequestTick - Find.TickManager.TicksGame) / (float)GenDate.TicksPerDay);

        public void ClearCooldown() => nextRequestTick = -1;

        public AcceptanceReport CanRequest(Map preferred)
        {
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            if (c == null || !c.Active)
            {
                return false;
            }
            if ((c.level?.level ?? 0) < S.supplyMinCooperationLevel)
            {
                return "ROCA_DMC_SupplyNeedLevel".Translate(S.supplyMinCooperationLevel);
            }
            if (ROCARankUtil.ColonySoldierCount() == 0)
            {
                return "ROCA_DMC_SupplyNoSoldiers".Translate();
            }
            if (CooldownDaysLeft > 0f)
            {
                return "ROCA_DMC_SupplyCooldown".Translate(Mathf.CeilToInt(CooldownDaysLeft));
            }
            if (InTransit)
            {
                return "ROCA_DMC_SupplyInTransit".Translate();
            }
            if (DMCIssue.HomeMap(preferred) == null)
            {
                return "ROCA_DMC_SupplyNoHome".Translate();
            }
            return true;
        }

        /// <summary>Books a request. Amounts are cut to what the unit type, level and head count allow.</summary>
        public AcceptanceReport Submit(IReadOnlyDictionary<ThingDef, int> wanted, Map preferred)
        {
            AcceptanceReport can = CanRequest(preferred);
            if (!can.Accepted)
            {
                return can;
            }
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            int soldiers = ROCARankUtil.ColonySoldierCount();
            List<DMCSupplyLine> lines = new List<DMCSupplyLine>();
            foreach (DMCIssueSlot slot in c.IssueSlots(c.level.level, ammo))
            {
                int left = slot.Quota(soldiers);
                foreach (ThingDef def in slot.items)
                {
                    int n = wanted.TryGetValue(def, out int w) ? Mathf.Clamp(w, 0, left) : 0;
                    if (n > 0)
                    {
                        lines.Add(new DMCSupplyLine(def, n));
                        left -= n;
                    }
                }
            }
            if (lines.Count == 0)
            {
                return "ROCA_DMC_SupplyNothingChosen".Translate();
            }
            int now = Find.TickManager.TicksGame;
            pending = lines;
            pendingQuality = c.SupplyQuality;
            pendingPaint = c.UnitType.uniformPaint;
            destination = DMCIssue.HomeMap(preferred).Parent;
            nextRequestTick = now + Mathf.RoundToInt(CooldownDays * GenDate.TicksPerDay);
            arrivalTick = now + Mathf.RoundToInt(S.supplyDeliveryDays.RandomInRange * GenDate.TicksPerDay);
            c.AddLog(0f, (ammo ? "ROCA_DMC_Log_AmmoRequested" : "ROCA_DMC_Log_SupplyRequested").Translate(lines.Sum(l => l.count)));
            return true;
        }

        public void Tick(int now)
        {
            if (InTransit && now >= arrivalTick)
            {
                TryDeliver();
            }
        }

        /// <summary>Drops the crate now. False (and retried hourly) while the player has no home map.</summary>
        public bool TryDeliver()
        {
            if (!InTransit)
            {
                return false;
            }
            Map map = destination != null && !destination.Destroyed && destination.HasMap && destination.Map.IsPlayerHome
                ? destination.Map
                : Find.AnyPlayerHomeMap;
            if (map == null)
            {
                return false;
            }
            List<DMCSupplyLine> lines = pending.Where(l => l.def != null && l.count > 0).ToList();
            List<Thing> things = lines.SelectMany(l => DMCIssue.Make(l.def, l.count, pendingQuality, pendingPaint)).ToList();
            Clear();
            if (things.Count == 0)
            {
                return true; // everything in it came from a mod that is gone
            }

            ThingDef crateDef = WorldComponent_DMCSupply.CrateFor(things.Count, things.Any(WorldComponent_DMCSupply.IsHeavy) ? S.supplyCrates.Count - 1 : things.Any(t => t is MinifiedThing or Apparel_FoldedTurret) ? 1 : 0);
            Building_ROCASupplyCrate crate = (Building_ROCASupplyCrate)ThingMaker.MakeThing(crateDef);
            crate.SetFactionDirect(Faction.OfPlayer);
            foreach (Thing t in things)
            {
                crate.TryAcceptThing(t);
            }
            IntVec3 near = DropCellFinder.TradeDropSpot(map);
            if (!ROCACrates.TryFindLanding(crateDef, near, map, new List<CellRect>(), out IntVec3 spot, out Rot4 rot, usePallets: false))
            {
                spot = near;
                rot = Rot4.North;
            }
            crate.Rotation = rot;
            SkyfallerMaker.SpawnSkyfaller(ROCA_StorageDefOf.ROCA_StorageCrateIncoming, crate, spot, map);
            Find.LetterStack.ReceiveLetter((ammo ? "ROCA_DMC_AmmoArrivedLabel" : "ROCA_DMC_SupplyArrivedLabel").Translate(),
                "ROCA_DMC_SupplyArrivedText".Translate(crate.LabelNoCount, WorldComponent_DMCSupply.ListText(lines)), LetterDefOf.PositiveEvent, new TargetInfo(spot, map));
            return true;
        }

        /// <summary>The command is gone: whatever was on the way never arrives.</summary>
        public void Notify_Collapsed()
        {
            if (!InTransit)
            {
                return;
            }
            Find.LetterStack.ReceiveLetter("ROCA_DMC_SupplyLostLabel".Translate(), "ROCA_DMC_SupplyLostText".Translate(WorldComponent_DMCSupply.ListText(pending)), LetterDefOf.NegativeEvent);
            Clear();
        }

        private void Clear()
        {
            arrivalTick = -1;
            pending = new List<DMCSupplyLine>();
            destination = null;
        }

        public void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.Saving && destination != null && destination.Destroyed)
            {
                destination = null;
            }
            Scribe_Values.Look(ref nextRequestTick, "nextRequestTick", -1);
            Scribe_Values.Look(ref arrivalTick, "arrivalTick", -1);
            Scribe_Collections.Look(ref pending, "pending", LookMode.Deep);
            Scribe_References.Look(ref destination, "destination");
            Scribe_Values.Look(ref pendingQuality, "pendingQuality", QualityCategory.Poor);
            WorldComponent_DMC.LookOptionalDef(ref pendingPaint, "pendingPaint");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && pending == null)
            {
                pending = new List<DMCSupplyLine>();
            }
        }
    }

    /// <summary>
    /// Supply requisition (補給申請): now and then the colony asks the DMC for equipment of its unit type, and
    /// separately for ammunition, both limited by head count; it arrives S.supplyDeliveryDays later in a supply crate.
    /// See DESIGN_SupplyRequisition.md.
    /// </summary>
    public class WorldComponent_DMCSupply : WorldComponent
    {
        public readonly DMCSupplyOrder equipment = new DMCSupplyOrder(ammo: false);
        public DMCSupplyOrder ammunition = new DMCSupplyOrder(ammo: true);

        public WorldComponent_DMCSupply(World world) : base(world)
        {
        }

        public static WorldComponent_DMCSupply Get => Find.World?.GetComponent<WorldComponent_DMCSupply>();

        private static ROCA_DMCSettingsDef S => ROCA_DMCSettingsDef.Settings;

        private bool checkedForPacked;

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            int now = Find.TickManager.TicksGame;
            bool hour = now % GenDate.TicksPerHour == 0;
            if (hour || !checkedForPacked)
            {
                checkedForPacked = true;
                SetDownPacked();
            }
            if (hour)
            {
                equipment.Tick(now);
                ammunition.Tick(now);
            }
        }

        /// <summary>
        /// Crates packed in an older save can no longer be installed, so they are set down where they lie: right after
        /// loading, and every hour for those that were still in a caravan, a drop pod or someone's hands.
        /// </summary>
        private static void SetDownPacked()
        {
            foreach (Map map in Find.Maps)
            {
                foreach (Building_ROCASupplyCrate crate in map.listerThings.ThingsInGroup(ThingRequestGroup.MinifiedThing).OfType<MinifiedThing>().Select(m => m.InnerThing).OfType<Building_ROCASupplyCrate>().ToList())
                {
                    ROCACrates.UnpackLegacy(crate);
                }
            }
        }

        /// <summary>Walker frames and the like: only the largest crate holds them.</summary>
        internal static bool IsHeavy(Thing t) => t.GetStatValue(StatDefOf.Mass) >= S.supplyHeavyMass;

        /// <summary>
        /// The smallest crate for this many stacks, from size step minSize on: folded equipment never travels in
        /// the smallest one (1), heavy equipment always in the largest.
        /// </summary>
        public static ThingDef CrateFor(int stacks, int minSize = 0) =>
            (S.supplyCrates.Skip(Mathf.Min(minSize, S.supplyCrates.Count - 1)).FirstOrDefault(o => o.maxStacks <= 0 || stacks <= o.maxStacks) ?? S.supplyCrates.Last()).crateDef;

        public static string ListText(IEnumerable<DMCSupplyLine> lines) =>
            string.Join("\n", lines.Where(l => l.def != null).Select(l => "- " + l.def.LabelCap + " x" + l.count));

        public void Notify_Collapsed()
        {
            equipment.Notify_Collapsed();
            ammunition.Notify_Collapsed();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            equipment.ExposeData(); // in place: older saves know only this one
            Scribe_Deep.Look(ref ammunition, "ammunition", true);
            ammunition ??= new DMCSupplyOrder(ammo: true);
        }

        // ================================================================== dev

        [LudeonTK.DebugAction("ROCA DMC", "Supply: deliver now", allowedGameStates = LudeonTK.AllowedGameStates.PlayingOnMap)]
        private static void DebugDeliver()
        {
            Get?.equipment.TryDeliver();
            Get?.ammunition.TryDeliver();
        }

        [LudeonTK.DebugAction("ROCA DMC", "Supply: clear cooldown", allowedGameStates = LudeonTK.AllowedGameStates.Playing)]
        private static void DebugClearCooldown()
        {
            Get?.equipment.ClearCooldown();
            Get?.ammunition.ClearCooldown();
        }
    }

    /// <summary>The "Supply" tab of <see cref="Dialog_DMC"/>: pick amounts per slot, trade-window style, and send the request.</summary>
    public class DMCSupplyPanel
    {
        private const float RowH = 32f;
        private const float HeadH = 26f;
        private static readonly Color Dim = new Color(1f, 1f, 1f, 0.6f);

        private readonly Map map;
        private readonly Dictionary<ThingDef, int> chosen = new Dictionary<ThingDef, int>();
        private ROCA_UnitTypeDef chosenFor;
        private Vector2 scroll;
        private bool ammo;
        private bool soldiersForm;
        private readonly DMCReplacementsForm replacements;

        public DMCSupplyPanel(Map map)
        {
            this.map = map;
            replacements = new DMCReplacementsForm(map);
        }

        private int Chosen(ThingDef def) => chosen.TryGetValue(def, out int n) ? n : 0;

        public void Draw(Rect rect, WorldComponent_DMC c)
        {
            DMCSupplyOrder supply = ammo ? WorldComponent_DMCSupply.Get?.ammunition : WorldComponent_DMCSupply.Get?.equipment;
            if (supply == null || c.UnitType == null)
            {
                return;
            }
            if (chosenFor != c.UnitType)
            {
                chosen.Clear();
                chosenFor = c.UnitType;
            }
            ROCA_DMCSettingsDef s = ROCA_DMCSettingsDef.Settings;
            int soldiers = ROCARankUtil.ColonySoldierCount();
            AcceptanceReport can = supply.CanRequest(map);
            float y = rect.y;

            // Separate forms; what was picked on one waits while another is shown.
            Rect kind = new Rect(rect.x, y, 110f, 30f);
            if (Widgets.RadioButtonLabeled(kind, "ROCA_DMC_SupplyKindEquipment".Translate(), !ammo && !soldiersForm))
            {
                ammo = soldiersForm = false;
            }
            kind.x = kind.xMax + 30f;
            if (Widgets.RadioButtonLabeled(kind, "ROCA_DMC_SupplyKindAmmo".Translate(), ammo && !soldiersForm))
            {
                ammo = true;
                soldiersForm = false;
            }
            kind.x = kind.xMax + 30f;
            if (Widgets.RadioButtonLabeled(kind, "ROCA_DMC_SupplyKindSoldiers".Translate(), soldiersForm))
            {
                soldiersForm = true;
            }
            y += 36f;
            if (soldiersForm)
            {
                replacements.Draw(new Rect(rect.x, y, rect.width, rect.yMax - y), c);
                return;
            }

            string days = supply.CooldownDays.ToString("0"), soonest = s.supplyDeliveryDays.min.ToString("0"), latest = s.supplyDeliveryDays.max.ToString("0");
            string terms = "ROCA_DMC_SupplyTerms".Translate(days, soonest, latest);
            if (!ammo)
            {
                terms += "ROCA_DMC_SupplyTermsQuality".Translate(c.SupplyQuality.GetLabel());
            }
            Dialog_DMC.Line(rect, ref y, terms, Dim, "ROCA_DMC_SupplyTermsTip".Translate(c.UnitLabel, WorldComponent_DMC.LevelLabel(c.level), soldiers));
            if (supply.InTransit)
            {
                Dialog_DMC.Line(rect, ref y, "ROCA_DMC_SupplyOnTheWay".Translate(string.Join(", ", supply.Pending.Where(l => l.def != null).Select(l => l.def.LabelCap + " x" + l.count))),
                    new Color(0.55f, 0.85f, 0.55f));
            }
            y += 6f;

            Rect buttons = new Rect(rect.x, rect.yMax - 34f, rect.width, 34f);
            DrawSlots(new Rect(rect.x, y, rect.width, buttons.y - y - 8f), c, soldiers, can.Accepted);

            int total = c.IssueSlots(int.MaxValue, ammo).Sum(x => x.items.Sum(Chosen));
            if (Dialog_DMC.ActionButton(new Rect(buttons.x, buttons.y, 120f, buttons.height), "ROCA_DMC_SupplyClear".Translate(), total > 0))
            {
                chosen.RemoveAll(p => Shown(c, p.Key));
            }
            Rect submit = new Rect(buttons.xMax - 220f, buttons.y, 220f, buttons.height);
            if (Dialog_DMC.ActionButton(submit, "ROCA_DMC_SupplySubmit".Translate(total), can.Accepted && total > 0))
            {
                Confirm(supply, c);
            }
            if (!can.Accepted && !can.Reason.NullOrEmpty())
            {
                GUI.color = Dim;
                Text.Anchor = TextAnchor.MiddleRight;
                Widgets.Label(new Rect(buttons.x + 130f, buttons.y, submit.x - buttons.x - 140f, buttons.height), can.Reason);
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
            }
        }

        /// <summary>Whether an item belongs to the form on screen.</summary>
        private bool Shown(WorldComponent_DMC c, ThingDef def) => c.IssueSlots(int.MaxValue, ammo).Any(s => s.items.Contains(def));

        private void Confirm(DMCSupplyOrder supply, WorldComponent_DMC c)
        {
            string list = WorldComponent_DMCSupply.ListText(chosen.Where(p => p.Value > 0 && Shown(c, p.Key)).Select(p => new DMCSupplyLine(p.Key, p.Value)));
            ROCA_DMCSettingsDef s = ROCA_DMCSettingsDef.Settings;
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("ROCA_DMC_SupplyConfirm".Translate(list, supply.CooldownDays.ToString("0")), () =>
            {
                AcceptanceReport r = supply.Submit(chosen, map);
                if (r.Accepted)
                {
                    chosen.RemoveAll(p => Shown(c, p.Key));
                    Messages.Message("ROCA_DMC_SupplySent".Translate(s.supplyDeliveryDays.min.ToString("0"), s.supplyDeliveryDays.max.ToString("0")), MessageTypeDefOf.PositiveEvent, false);
                }
                else if (!r.Reason.NullOrEmpty())
                {
                    Messages.Message(r.Reason, MessageTypeDefOf.RejectInput, false);
                }
            }));
        }

        private void DrawSlots(Rect outRect, WorldComponent_DMC c, int soldiers, bool editable)
        {
            int level = c.level?.level ?? 1;
            // Below the level that opens requisitions, preview what it would offer.
            int shown = Mathf.Max(level, ROCA_DMCSettingsDef.Settings.supplyMinCooperationLevel);
            List<DMCIssueSlot> rows = c.IssueSlots(shown, ammo);
            if (rows.Count == 0)
            {
                GUI.color = Dim;
                Widgets.Label(outRect, "ROCA_DMC_AmmoNone".Translate());
                GUI.color = Color.white;
                return;
            }
            // The unit or its level may have changed since these were picked.
            chosen.RemoveAll(p => Shown(c, p.Key) && !rows.Any(r => r.items.Contains(p.Key)));
            Rect view = new Rect(0f, 0f, outRect.width - 16f, rows.Sum(r => HeadH + r.items.Count * RowH));
            Widgets.BeginScrollView(outRect, ref scroll, view);
            float y = 0f;
            foreach (DMCIssueSlot slot in rows)
            {
                List<ThingDef> items = slot.items;
                int quota = slot.Quota(soldiers);
                // Losses or a lowered head count may have cut the quota since these were picked.
                foreach (ThingDef def in Enumerable.Reverse(items))
                {
                    int over = items.Sum(Chosen) - quota;
                    if (over > 0 && Chosen(def) > 0)
                    {
                        chosen[def] = Mathf.Max(0, Chosen(def) - over);
                    }
                }
                int used = items.Sum(Chosen);

                Rect head = new Rect(0f, y, view.width, HeadH);
                Widgets.DrawLightHighlight(head);
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(head.x + 6f, head.y, 300f, head.height), slot.Label);
                Text.Anchor = TextAnchor.MiddleRight;
                GUI.color = used >= quota ? new Color(0.90f, 0.85f, 0.45f) : Dim;
                Widgets.Label(new Rect(head.xMax - 260f, head.y, 250f, head.height), used + " / " + quota);
                GUI.color = Color.white;
                y += HeadH;

                foreach (ThingDef def in items)
                {
                    DrawItem(new Rect(0f, y, view.width, RowH), def, quota - used, slot.slot.step, editable);
                    y += RowH;
                }
                Text.Anchor = TextAnchor.UpperLeft;
            }
            Widgets.EndScrollView();
        }

        private void DrawItem(Rect row, ThingDef def, int left, int slotStep, bool editable)
        {
            Widgets.DrawHighlightIfMouseover(row);
            Widgets.InfoCardButton(row.x + 4f, row.y + 4f, def);
            Widgets.ThingIcon(new Rect(row.x + 34f, row.y + 1f, 30f, 30f), def);
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(row.x + 72f, row.y, row.width * 0.45f, row.height), def.LabelCap);
            GUI.color = Dim;
            Widgets.Label(new Rect(row.x + row.width * 0.56f, row.y, 130f, row.height), "ROCA_DMC_SupplyInStock".Translate(InStock(def)));
            GUI.color = Color.white;

            int n = Chosen(def);
            int step = slotStep * GenUI.CurrentAdjustmentMultiplier();
            Rect minus = new Rect(row.xMax - 116f, row.y + 3f, 32f, row.height - 6f);
            Rect plus = new Rect(row.xMax - 38f, minus.y, 32f, minus.height);
            if (Dialog_DMC.ActionButton(minus, "-", editable && n > 0))
            {
                chosen[def] = Mathf.Max(0, n - step);
            }
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(new Rect(minus.xMax, row.y, plus.x - minus.xMax, row.height), n.ToString());
            if (Dialog_DMC.ActionButton(plus, "+", editable && left > 0))
            {
                chosen[def] = n + Mathf.Min(step, left);
            }
        }

        private int InStock(ThingDef def)
        {
            Map home = DMCIssue.HomeMap(map);
            if (home == null)
            {
                return 0;
            }
            int count = home.listerThings.ThingsOfDef(def).Sum(t => t.stackCount);
            if (def.Minifiable)
            {
                count += home.listerThings.ThingsInGroup(ThingRequestGroup.MinifiedThing).Count(t => t.GetInnerIfMinified()?.def == def);
                count += home.mapPawns.FreeColonistsSpawned.Sum(p => p.inventory.innerContainer.Count(t => t.GetInnerIfMinified()?.def == def));
            }
            return count;
        }
    }
}
