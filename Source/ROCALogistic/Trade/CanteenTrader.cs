using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace ROCALogistic
{
    [DefOf]
    public static class ROCA_Canteen_DefOf
    {
        public static TransportShipDef ROCA_Ship_CanteenTransport;
        public static JobDef ROCA_TradeWithCanteen;

        static ROCA_Canteen_DefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(ROCA_Canteen_DefOf));
    }

    public class CompProperties_ROCACanteen : CompProperties_Shuttle
    {
        public TraderKindDef traderKind;
        /// <summary>How long it stays open after landing.</summary>
        public int stayTicks = 30000;

        public CompProperties_ROCACanteen() => compClass = typeof(CompROCACanteen);

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef))
            {
                yield return error;
            }
            if (traderKind == null)
            {
                yield return "CompProperties_ROCACanteen without a traderKind";
            }
        }
    }

    /// <summary>
    /// The shuttle comp of the canteen transport: nobody boards it, people walk up to it and trade.
    /// The stock is lost with the aircraft.
    /// </summary>
    public class CompROCACanteen : CompShuttle, ITrader
    {
        /// <summary>Without a holder on purpose: the map would count goods in a holder as the colony's wealth.</summary>
        private ThingOwner<Thing> stock = new ThingOwner<Thing>();
        private int priceSeed = -1;
        private int leaveTick = -1;

        private CompProperties_ROCACanteen CanteenProps => (CompProperties_ROCACanteen)props;

        // ---------------------------------------------------------------- ITrader

        public TraderKindDef TraderKind => CanteenProps.traderKind;
        public IEnumerable<Thing> Goods => stock;
        public int RandomPriceFactorSeed => priceSeed;
        public string TraderName => parent.LabelCap;
        public float TradePriceImprovementOffsetForPlayer => 0f;
        public Faction Faction => null;
        public TradeCurrency TradeCurrency => TraderKind.tradeCurrency;
        public bool CanTradeNow => parent.Spawned && shipParent is { Waiting: true } && stock.Any;

        /// <summary>Silver and the kinds of goods it deals in, by the rules of vanilla's visiting traders.</summary>
        public IEnumerable<Thing> ColonyThingsWillingToBuy(Pawn playerNegotiator)
        {
            Map map = parent.Map;
            return map.listerThings.AllThings.Where(t => t.def.category == ThingCategory.Item
                && (t.def == ThingDefOf.Silver || TraderKind.WillTrade(t.def))
                && TradeUtility.PlayerSellableNow(t, this)
                && !t.Position.Fogged(map)
                && (map.areaManager.Home[t.Position] || t.IsInAnyStorage())
                && map.reachability.CanReach(playerNegotiator.Position, t, PathEndMode.Touch, TraverseMode.PassDoors, Danger.Some));
        }

        public void GiveSoldThingToTrader(Thing toGive, int countToGive, Pawn playerNegotiator)
        {
            Thing thing = toGive.SplitOff(countToGive);
            thing.PreTraded(TradeAction.PlayerSells, playerNegotiator, this);
            Thing same = TradeUtility.ThingFromStockToMergeWith(this, thing);
            if (same != null ? !same.TryAbsorbStack(thing, respectStackLimit: false) : !stock.TryAdd(thing, canMergeWithExistingStacks: false))
            {
                thing.Destroy();
            }
        }

        public void GiveSoldThingToPlayer(Thing toGive, int countToGive, Pawn playerNegotiator)
        {
            Thing thing = toGive.SplitOff(countToGive);
            thing.PreTraded(TradeAction.PlayerBuys, playerNegotiator, this);
            // Handed over the counter: beside the customer, not under the aircraft.
            if (!GenPlace.TryPlaceThing(thing, playerNegotiator.PositionHeld, parent.Map, ThingPlaceMode.Near))
            {
                Log.Error($"[ROCA] Could not place bought thing {thing} near {playerNegotiator.PositionHeld}");
                thing.Destroy();
            }
        }

        // ---------------------------------------------------------------- comp

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (respawningAfterLoad || priceSeed >= 0)
            {
                return;
            }
            priceSeed = Rand.RangeInclusive(1, 10000000);
            leaveTick = Find.TickManager.TicksGame + CanteenProps.stayTicks;
            stock.TryAddRangeOrTransfer(ThingSetMakerDefOf.TraderStock.root.Generate(new ThingSetMakerParams { traderDef = TraderKind, tile = parent.Map.Tile }),
                canMergeWithExistingStacks: false);
        }

        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            base.PostDestroy(mode, previousMap);
            stock.ClearAndDestroyContents();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Deep.Look(ref stock, "canteenStock");
            Scribe_Values.Look(ref priceSeed, "canteenPriceSeed", -1);
            Scribe_Values.Look(ref leaveTick, "canteenLeaveTick", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                stock ??= new ThingOwner<Thing>();
            }
        }

        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn selPawn)
        {
            if (!CanTradeNow)
            {
                yield break;
            }
            if (!selPawn.CanReach(parent, PathEndMode.Touch, Danger.Deadly))
            {
                yield return new FloatMenuOption("CannotTrade".Translate() + ": " + "NoPath".Translate().CapitalizeFirst(), null);
                yield break;
            }
            AcceptanceReport able = selPawn.CanTradeWith(null, TraderKind);
            if (!able.Accepted)
            {
                yield return new FloatMenuOption("CannotTrade".Translate() + ": " + able.Reason.CapitalizeFirst(), null);
                yield break;
            }
            yield return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption("TradeWith".Translate(parent.LabelShort), () =>
            {
                Job job = JobMaker.MakeJob(ROCA_Canteen_DefOf.ROCA_TradeWithCanteen, parent);
                job.playerForced = true;
                selPawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }, MenuOptionPriority.InitiateSocial, null, parent), selPawn, parent);
        }

        /// <summary>Nobody boards, so nothing for a group either.</summary>
        public override IEnumerable<FloatMenuOption> CompMultiSelectFloatMenuOptions(IEnumerable<Pawn> selPawns) => Enumerable.Empty<FloatMenuOption>();

        public override string CompInspectStringExtra()
        {
            int left = leaveTick - Find.TickManager.TicksGame;
            return CanTradeNow && left > 0 ? "ROCA_Canteen_Open".Translate(left.ToStringTicksToPeriod().Named("TIME")).ToString() : null;
        }
    }

    /// <summary>The hold is part of every transport ship, but nothing is ever loaded here; "Contents: nothing" would read as sold out.</summary>
    public class CompROCACanteenHold : CompTransporter
    {
        public override string CompInspectStringExtra() => null;
    }

    public class JobDriver_ROCATradeWithCanteen : JobDriver
    {
        private CompROCACanteen Canteen => TargetThingA?.TryGetComp<CompROCACanteen>();

        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => Canteen is not { CanTradeNow: true });
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.Do(() => Find.WindowStack.Add(new Dialog_Trade(pawn, Canteen)));
        }
    }

    /// <summary>A canteen transport lands near the colony, sells its goods and flies on.</summary>
    public class IncidentWorker_ROCACanteenArrival : IncidentWorker
    {
        private static TransportShipDef Ship => ROCA_Canteen_DefOf.ROCA_Ship_CanteenTransport;

        protected override bool CanFireNowSub(IncidentParms parms) => parms.target is Map map
            && !GenHostility.AnyHostileActiveThreatToPlayer(map)
            && map.listerThings.ThingsOfDef(Ship.shipThing).Count == 0
            && map.listerThings.ThingsOfDef(Ship.arrivingSkyfaller).Count == 0;

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = (Map)parms.target;
            int stay = Ship.shipThing.GetCompProperties<CompProperties_ROCACanteen>().stayTicks;
            if (!ROCATransports.TryVisit(map, Ship, stay, out TargetInfo spot))
            {
                return false;
            }
            SendStandardLetter(parms, spot, stay.ToStringTicksToPeriod().Named("TIME"));
            return true;
        }
    }
}
