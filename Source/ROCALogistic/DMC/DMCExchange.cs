using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>A soldier the DMC transfers to the player for good, for merit.</summary>
    public class ROCA_MeritOfferDef : Def
    {
        public int order = 0;
        public int meritCost = 50;
        public int minCooperationLevel = 1;

        /// <summary>Days before the same offer can be taken again; 0 = merit is the only limit.</summary>
        public float cooldownDays = 0f;
        public FloatRange deliveryDays = new FloatRange(1f, 3f);

        public PawnKindDef soldierKind;

        /// <summary>What the soldier reports with, in place of the gear of the pawn kind: that would be worth more than the merit.</summary>
        public List<ThingDefCountClass> soldierKit = new List<ThingDefCountClass>();
        public int soldierMinAge = 18;

        private static List<ROCA_MeritOfferDef> ordered;

        public static List<ROCA_MeritOfferDef> Ordered =>
            ordered ??= DefDatabase<ROCA_MeritOfferDef>.AllDefsListForReading.OrderBy(d => d.order).ToList();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors())
            {
                yield return e;
            }
            if (soldierKind == null)
            {
                yield return "needs soldierKind.";
            }
            if (meritCost <= 0)
            {
                yield return "meritCost must be above 0.";
            }
        }
    }

    /// <summary>An offer already paid for and on its way.</summary>
    public class DMCExchangeOrder : IExposable
    {
        public ROCA_MeritOfferDef offer;
        public int arrivalTick;
        public MapParent destination;

        public int DaysLeft => Mathf.Max(1, Mathf.CeilToInt((arrivalTick - Find.TickManager.TicksGame) / (float)GenDate.TicksPerDay));

        public void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.Saving && destination != null && destination.Destroyed)
            {
                destination = null;
            }
            WorldComponent_DMC.LookOptionalDef(ref offer, "offer");
            Scribe_Values.Look(ref arrivalTick, "arrivalTick");
            Scribe_References.Look(ref destination, "destination");
        }
    }

    /// <summary>Replacements for merit (兵員): takes the merit, and delivers the soldiers some days later.</summary>
    public class WorldComponent_DMCExchange : WorldComponent
    {
        private List<DMCExchangeOrder> orders = new List<DMCExchangeOrder>();

        /// <summary>Def name of an offer → the tick from which it can be taken again.</summary>
        private Dictionary<string, int> availableFrom = new Dictionary<string, int>();

        public WorldComponent_DMCExchange(World world) : base(world)
        {
        }

        public static WorldComponent_DMCExchange Get => Find.World?.GetComponent<WorldComponent_DMCExchange>();

        public IReadOnlyList<DMCExchangeOrder> Orders => orders;

        public float CooldownDaysLeft(ROCA_MeritOfferDef offer) => availableFrom.TryGetValue(offer.defName, out int tick)
            ? Mathf.Max(0f, (tick - Find.TickManager.TicksGame) / (float)GenDate.TicksPerDay)
            : 0f;

        public AcceptanceReport CanRedeem(ROCA_MeritOfferDef offer, Map preferred)
        {
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            if (c == null || !c.Active)
            {
                return false;
            }
            if ((c.level?.level ?? 0) < offer.minCooperationLevel)
            {
                return "ROCA_DMC_SupplyNeedLevel".Translate(offer.minCooperationLevel);
            }
            if (CooldownDaysLeft(offer) > 0f)
            {
                return "ROCA_DMC_ExchangeCooldown".Translate(Mathf.CeilToInt(CooldownDaysLeft(offer)));
            }
            if (c.SpendableMerit < offer.meritCost)
            {
                return "ROCA_DMC_ExchangeNeedMerit".Translate();
            }
            if (DMCIssue.HomeMap(preferred) == null)
            {
                return "ROCA_DMC_SupplyNoHome".Translate();
            }
            return true;
        }

        public AcceptanceReport Redeem(ROCA_MeritOfferDef offer, Map preferred)
        {
            AcceptanceReport can = CanRedeem(offer, preferred);
            if (!can.Accepted)
            {
                return can;
            }
            int now = Find.TickManager.TicksGame;
            WorldComponent_DMC.Get.SpendMerit(offer.meritCost, offer.LabelCap);
            if (offer.cooldownDays > 0f)
            {
                availableFrom[offer.defName] = now + Mathf.RoundToInt(offer.cooldownDays * GenDate.TicksPerDay);
            }
            orders.Add(new DMCExchangeOrder
            {
                offer = offer,
                arrivalTick = now + Mathf.RoundToInt(offer.deliveryDays.RandomInRange * GenDate.TicksPerDay),
                destination = DMCIssue.HomeMap(preferred).Parent,
            });
            return true;
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            int now = Find.TickManager.TicksGame;
            if (orders.Count > 0 && now % GenDate.TicksPerHour == 0)
            {
                DeliverDue(now);
            }
        }

        /// <summary>Delivers everything due by this tick. Without a home map it stays on order and is tried again.</summary>
        public void DeliverDue(int tick)
        {
            foreach (DMCExchangeOrder order in orders.Where(o => o.arrivalTick <= tick).ToList())
            {
                Map map = DMCIssue.HomeMap(order.destination != null && order.destination.HasMap ? order.destination.Map : null);
                if (map == null)
                {
                    return;
                }
                orders.Remove(order);
                DeliverSoldier(order.offer, map);
            }
        }

        private static void DeliverSoldier(ROCA_MeritOfferDef offer, Map map)
        {
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            FloatRange ages = new FloatRange(offer.soldierMinAge, Mathf.Max(offer.soldierMinAge + 1, ROCA_DMCSettingsDef.Settings.enlistAgeMax));
            Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(offer.soldierKind, c.Faction, PawnGenerationContext.NonPlayer, map.Tile,
                forceGenerateNewPawn: true, mustBeCapableOfViolence: true, biologicalAgeRange: ages, forceNoGear: true));
            // Even without gear, some come with the headwear of their ideoligion, which would keep the helmet off.
            p.apparel.DestroyAll();
            p.equipment.DestroyAllEquipment();
            foreach (Thing t in offer.soldierKit.SelectMany(k => DMCIssue.Make(k.thingDef, k.count, c.SupplyQuality, ROCA_DMCSettingsDef.Settings.enlistmentPaint)))
            {
                if (t is Apparel a && p.apparel.CanWearWithoutDroppingAnything(a.def) && ApparelUtility.HasPartsToWear(p, a.def))
                {
                    p.apparel.Wear(a, dropReplacedApparel: false);
                }
                else if (t.def.IsWeapon && t is ThingWithComps weapon && p.equipment.Primary == null)
                {
                    p.equipment.AddEquipment(weapon);
                }
                else
                {
                    p.inventory.innerContainer.TryAdd(t);
                }
            }
            p.SetFaction(Faction.OfPlayer);
            ROCARankUtil.Enlist(p);
            c.Notify_DrewFirstIssue(p); // came with the kit
            TargetInfo spot = ROCATransports.Deliver(map, new[] { p });
            Find.LetterStack.ReceiveLetter("ROCA_DMC_ExchangeSoldierLabel".Translate(p.LabelShortCap),
                "ROCA_DMC_ExchangeSoldierText".Translate(p.Named("PAWN"), ROCARankUtil.GetRank(p)?.label ?? ""), LetterDefOf.PositiveEvent, spot);
        }

        /// <summary>The command is gone: whatever was on the way never arrives.</summary>
        public void Notify_Collapsed()
        {
            if (orders.Count == 0)
            {
                return;
            }
            Find.LetterStack.ReceiveLetter("ROCA_DMC_ExchangeLostLabel".Translate(),
                "ROCA_DMC_ExchangeLostText".Translate(string.Join("\n", orders.Select(o => "- " + o.offer.LabelCap))), LetterDefOf.NegativeEvent);
            orders.Clear();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref orders, "orders", LookMode.Deep);
            Scribe_Collections.Look(ref availableFrom, "availableFrom", LookMode.Value, LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                orders ??= new List<DMCExchangeOrder>();
                orders.RemoveAll(o => o?.offer == null); // the offer no longer exists
                availableFrom ??= new Dictionary<string, int>();
            }
        }

        // ================================================================== dev

        [LudeonTK.DebugAction("ROCA DMC", "Exchange: deliver now", allowedGameStates = LudeonTK.AllowedGameStates.PlayingOnMap)]
        private static void DebugDeliver() => Get?.DeliverDue(int.MaxValue);

        [LudeonTK.DebugAction("ROCA DMC", "Exchange: clear cooldowns", allowedGameStates = LudeonTK.AllowedGameStates.Playing)]
        private static void DebugClearCooldowns() => Get?.availableFrom.Clear();
    }

    /// <summary>The soldiers form of <see cref="DMCSupplyPanel"/>: who can be had for merit, and who is on the way.</summary>
    public class DMCReplacementsForm
    {
        private const float RowH = 52f;
        private const float HeadH = 32f;
        private const float ButtonW = 120f;
        private static readonly Color Dim = new Color(1f, 1f, 1f, 0.6f);

        private readonly Map map;
        private Vector2 scroll;

        public DMCReplacementsForm(Map map)
        {
            this.map = map;
        }

        public void Draw(Rect rect, WorldComponent_DMC c)
        {
            WorldComponent_DMCExchange exchange = WorldComponent_DMCExchange.Get;
            if (exchange == null)
            {
                return;
            }
            float y = rect.y;
            Dialog_DMC.Line(rect, ref y, "ROCA_DMC_ExchangeMerit".Translate(c.SpendableMerit), Color.white, "ROCA_DMC_ExchangeMeritTip".Translate(c.merit));
            y += 6f;

            Rect outRect = new Rect(rect.x, y, rect.width, rect.yMax - y);
            float height = ROCA_MeritOfferDef.Ordered.Count * RowH;
            if (exchange.Orders.Count > 0)
            {
                height += HeadH + exchange.Orders.Count * 26f;
            }
            Rect view = new Rect(0f, 0f, outRect.width - 16f, height);
            Widgets.BeginScrollView(outRect, ref scroll, view);
            float vy = 0f;
            ROCA_MeritOfferDef.Ordered.ForEach(o => Row(view, ref vy, o, exchange));
            if (exchange.Orders.Count > 0)
            {
                Header(view, ref vy, "ROCA_DMC_ExchangeOnTheWay");
                foreach (DMCExchangeOrder order in exchange.Orders)
                {
                    Widgets.Label(new Rect(6f, vy + 2f, view.width - 6f, 24f), "ROCA_DMC_ExchangeOrderRow".Translate(order.offer.LabelCap, order.DaysLeft));
                    vy += 26f;
                }
            }
            Widgets.EndScrollView();
        }

        private static void Header(Rect view, ref float y, string key)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, view.width, HeadH), key.Translate());
            Text.Font = GameFont.Small;
            y += HeadH;
        }

        private void Row(Rect view, ref float y, ROCA_MeritOfferDef offer, WorldComponent_DMCExchange exchange)
        {
            Rect row = new Rect(0f, y, view.width, RowH - 2f);
            y += RowH;
            Widgets.DrawLightHighlight(row);
            Rect icon = new Rect(row.x + 6f, row.y + 5f, 40f, 40f);
            Texture2D symbol = ROCA_UnitTypeDef.Default?.SymbolFor(ROCA_EchelonDef.Lowest);
            if (symbol != null)
            {
                GUI.DrawTexture(icon, symbol, ScaleMode.ScaleToFit);
            }

            Rect button = new Rect(row.xMax - ButtonW - 6f, row.y + 8f, ButtonW, row.height - 16f);
            Rect text = new Rect(icon.xMax + 10f, row.y + 3f, row.width * 0.42f, row.height - 6f);
            Widgets.Label(text.TopHalf(), offer.LabelCap);
            GUI.color = Dim;
            string terms = "ROCA_DMC_ExchangeTerms".Translate(offer.deliveryDays.min.ToString("0"), offer.deliveryDays.max.ToString("0"));
            if (offer.cooldownDays > 0f)
            {
                terms += "ROCA_DMC_ExchangeTermsCooldown".Translate(offer.cooldownDays.ToString("0"));
            }
            Widgets.Label(text.BottomHalf(), terms);
            GUI.color = Color.white;
            string tip = offer.description;
            if (offer.soldierKit.Count > 0)
            {
                tip += "\n\n" + "ROCA_DMC_ExchangeKit".Translate(string.Join(", ", offer.soldierKit.Select(k => k.thingDef.LabelCap + " x" + k.count)));
            }
            Dialog_DMC.Tip(new Rect(row.x, row.y, text.xMax - row.x, row.height), tip);

            AcceptanceReport can = exchange.CanRedeem(offer, map);
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(text.xMax + 6f, row.y, 110f, row.height), "ROCA_DMC_ExchangeCost".Translate(offer.meritCost));
            if (!can.Accepted && !can.Reason.NullOrEmpty())
            {
                GUI.color = Dim;
                Text.Anchor = TextAnchor.MiddleRight;
                Widgets.Label(new Rect(text.xMax + 116f, row.y, button.x - text.xMax - 126f, row.height), can.Reason);
                GUI.color = Color.white;
            }
            Text.Anchor = TextAnchor.UpperLeft;
            if (Dialog_DMC.ActionButton(button, "ROCA_DMC_ExchangeRedeem".Translate(), can.Accepted))
            {
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("ROCA_DMC_ExchangeConfirm".Translate(offer.meritCost, offer.label), () =>
                {
                    AcceptanceReport r = exchange.Redeem(offer, map);
                    if (!r.Accepted && !r.Reason.NullOrEmpty())
                    {
                        Messages.Message(r.Reason, MessageTypeDefOf.RejectInput, false);
                    }
                }));
            }
        }
    }
}
