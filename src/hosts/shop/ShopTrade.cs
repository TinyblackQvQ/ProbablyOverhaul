using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.NewGame;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Trading;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>One customer ask. Explain is optional and receives adjustments in calculation order.</summary>
public readonly struct SupplierQuote
{
    public ShopSession Shop { get; }
    public IGameItem Item { get; }
    public Action<TradePriceLine> Explain { get; }
    internal SupplierQuote(ShopSession shop, IGameItem item, Action<TradePriceLine> explain)
    { Shop = shop; Item = item; Explain = explain; }
}

/// <summary>Prices from the customer's perspective. A null bid declines the item. A null budget is unlimited.</summary>
public class CustomerTrade
{
    private bool published;
    internal void Freeze() => published = true;
    private void RequireEditable()
    {
        if (published) throw new InvalidOperationException("Edit trade terms during customer registration.");
    }

    private bool buysItems;
    private bool allowsBargaining = true;
    private Func<ShopVisit, bool> allowsBargainingFor;
    private Dialogue.DialogueText bidAdjustmentLabel;
    private Dialogue.DialogueText supplierMarkupLabel;
    private bool acceptsDonations;
    private bool recordsSaleEvidence = true;
    private bool eventVisitor;
    private bool alwaysRejectBadBargain;
    private bool staysAfterFailedBargain;

    internal Func<ShopVisit, IGameItem, long?> Bid { get; }
    public bool BuysItems { get => buysItems; set { RequireEditable(); buysItems = value; } }
    /// <summary>A final, itemized contractual payment. Ordinary bids use the customer's retail and market terms.</summary>
    internal Func<ShopVisit, IGameItem, long?> AgreedPayment { get; }
    internal Func<ShopSession, long?> StartingBudget { get; }
    public bool AllowsBargaining { get => allowsBargaining; set { RequireEditable(); allowsBargaining = value; } }
    /// <summary>Optional per-visit override controlling when bargaining becomes available (e.g., after an order is completed).</summary>
    public Func<ShopVisit, bool> AllowsBargainingFor { get => allowsBargainingFor; set { RequireEditable(); allowsBargainingFor = value; } }
    public bool AllowsBargainingOn(ShopVisit visit) => AllowsBargainingFor != null ? AllowsBargainingFor(visit) : AllowsBargaining;
    internal Func<ShopSession, int> SupplierMarkupPercent { get; }
    /// <summary>Item-specific adjustment in percentage points in the ordinary market price calculation.</summary>
    internal Func<ShopVisit, IGameItem, int> BidAdjustmentPercent { get; }
    public Dialogue.DialogueText BidAdjustmentLabel { get => bidAdjustmentLabel; set { RequireEditable(); bidAdjustmentLabel = value; } }
    public Dialogue.DialogueText SupplierMarkupLabel { get => supplierMarkupLabel; set { RequireEditable(); supplierMarkupLabel = value; } }
    /// <summary>Accepted goods are valued at ordinary buying terms and transferred for zero credits.</summary>
    public bool AcceptsDonations { get => acceptsDonations; set { RequireEditable(); acceptsDonations = value; } }
    public bool RecordsSaleEvidence { get => recordsSaleEvidence; set { RequireEditable(); recordsSaleEvidence = value; } }
    public bool EventVisitor { get => eventVisitor; set { RequireEditable(); eventVisitor = value; } }
    public bool AlwaysRejectBadBargain { get => alwaysRejectBadBargain; set { RequireEditable(); alwaysRejectBadBargain = value; } }
    public bool StaysAfterFailedBargain { get => staysAfterFailedBargain; set { RequireEditable(); staysAfterFailedBargain = value; } }
    /// <summary>Percentage chance rolled once for each buying visitor. Officers refuse by default.</summary>
    internal Func<ShopSession, int> RefuseContrabandChance { get; }
    public bool RequireVariety { get; }
    public bool AcceptsRetailMarkup { get; }
    public int BudgetConversionPercent { get; }
    public CustomerTrade(Func<ShopVisit, IGameItem, long?> bid = null, Func<ShopSession, long?> startingBudget = null,
        bool requireVariety = false, int budgetConversionPercent = 50, bool acceptsRetailMarkup = false,
        Func<ShopVisit, IGameItem, long?> agreedPayment = null, Func<ShopSession, int> supplierMarkupPercent = null,
        Func<ShopVisit, IGameItem, int> bidAdjustmentPercent = null, Func<ShopSession, int> refuseContrabandChance = null)
    {
        if (budgetConversionPercent < 0) throw new ArgumentOutOfRangeException(nameof(budgetConversionPercent));
        AcceptsRetailMarkup = acceptsRetailMarkup;
        AgreedPayment = agreedPayment;
        SupplierMarkupPercent = supplierMarkupPercent;
        BidAdjustmentPercent = bidAdjustmentPercent;
        RefuseContrabandChance = refuseContrabandChance;
        Bid = bid;
        BuysItems = bid != null;
        StartingBudget = startingBudget;
        RequireVariety = requireVariety;
        BudgetConversionPercent = budgetConversionPercent;
    }
}

/// <summary>Value credited to the cause for an accepted donation, at this visitor's current buying terms.</summary>
public interface IDonationOffer : IComponent
{
    long? CreditValue(IComponentHost donor, IGameItem item);
}

/// <summary>Notified after the player moves an item onto or within either trading counter.</summary>
public interface ICounterItemObserver : IComponent
{
    void OnCounterItem(ShopSession shop, ShopVisit visit, IGameItem item);
}

public enum TradeDirection { PlayerBuys, PlayerSells }

/// <summary>Emitted after payment and transfer. The sold instance is readable throughout synchronous delivery.</summary>
public readonly struct ShopTradeCompleted
{
    public ShopVisit Visit { get; }
    public IGameItem Item { get; }
    public TradeDirection Direction { get; }
    public long Price { get; }
    internal ShopTradeCompleted(ShopVisit visit, IGameItem item, TradeDirection direction, long price)
    { Visit = visit; Item = item; Direction = direction; Price = price; }
}

public partial class ShopSession
{
    public TradeSession ActiveTrade { get; internal set; }
    internal static bool IsTradeArea(ShopArea area) => area == ShopArea.Counter || area == ShopArea.FrontCounter;
}

public sealed partial class ShopCounterTrade : Components.IComponent
{
    private readonly ShopSession shop;
    internal ShopCounterTrade(ShopSession shop) => this.shop = shop;

    public bool PlaceCommissionWorkpiece(IGameItem item)
    {
        if (shop.CurrentVisit?.TryGet<ICounterCommission>(out _) != true || VisitTradeStock.Find(shop.CurrentVisit)?.CommissionWorkpiece != null || !PlaceCustomerProperty(item)) return false;
        shop.CurrentVisit.Get<VisitTradeStock>().SetTerms(item, default, commission: true);
        return true;
    }
    public bool TryReleaseCommissionWorkpiece(out IGameItem item)
    {
        shop.RequireAccess();
        item = VisitTradeStock.Find(shop.CurrentVisit)?.CommissionWorkpiece;
        if (item == null) return false;
        if (!shop.FrontCounter.RemoveStock(item) && !shop.Counter.RemoveStock(item)) { item = null; return false; }
        VisitTradeStock.Find(shop.CurrentVisit)?.Release(item);
        return true;
    }
    public event Action<ShopVisit, TradeDirection> DealAccepted;

    private bool FinishDeal(ShopVisit visit, TradeDirection direction, bool accepted)
    {
        if (accepted)
        {
            if (shop.CurrentVisit == visit && visit.TryGet<ITradeConversation>(out var conversation)) conversation.Accepted(shop, direction);
            DealAccepted?.Invoke(visit, direction);
        }
        return accepted;
    }

    internal bool TrySellWeighed(IReadOnlyList<(IGameItem Item, long Price)> lines, bool lower)
    {
        shop.RequireServiceAccess();
        var visit = shop.CurrentVisit;
        bool accepted = false;
        for (int i = lines.Count - 1; i >= 0 && visit == shop.CurrentVisit; i--)
        {
            var line = lines[i];
            long expected = lower && CustomerBudget.HasValue ? Math.Min(line.Price, CustomerBudget.Value) : line.Price;
            accepted |= GetOffer(line.Item, out var direction, out var buyer, out var ask) && direction == TradeDirection.PlayerSells &&
                shop.ActiveTrade?.TryTrade(buyer, line.Item, ask, lower, expected) == true;
        }
        return FinishDeal(visit, TradeDirection.PlayerSells, accepted);
    }
    public event Action<TradeSession> TradeOpened;
    /// <summary>Raised when a counter interaction (such as a free reward choice or placing a barter item) should open the trade tablet if closed.</summary>
    public event Action TradeTabletRequested;
    public void RequestTradeTablet() => TradeTabletRequested?.Invoke();
    internal bool CommittingTrade => settlingCounterBarter || shop.ActiveTrade?.Busy == true;

    public bool PlaceCustomerProperty(IGameItem item) => PlaceCustomerProperty(item, false);

    public bool PlaceCustomerProperty(IGameItem item, bool nearCenter) =>
        PlaceCustomerProperty(item, nearCenter, notify: true);

    internal bool PlaceCustomerProperty(IGameItem item, bool nearCenter, bool notify)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        shop.RequireAccess();
        if (shop.CurrentVisit == null || item?.Lifecycle != ItemLifecycle.Alive || item.IsMounted ||
            item.Components.InventoryHolder != null || item.Components.Possession != null || VisitTradeStock.Contains(shop.CurrentVisit, item)) return false;
        bool prior = shop.ChangingInventory;
        try
        {
            if (!notify) shop.ChangingInventory = true;
            if (!shop.Accepts(item, ShopArea.FrontCounter)) return false;
            var stock = shop.CurrentVisit.Get<VisitTradeStock>();
            shop.ChangingInventory = true;
            if (!stock.TryReceive(item, default, () =>
            {
                if (!nearCenter || !ShopSession.PlaceDetached(shop.FrontCounter, item, nearCenter: true))
                    shop.FrontCounter.RestoreDetached(item);
            })) return false;
        }
        finally { shop.ChangingInventory = prior; }
        if (notify) shop.ActiveTrade?.UpdateItem(shop.CurrentVisit, item);
        return true;
    }
    public event Action<ShopVisit, TradeReceipt> SaleSettled;
    public event Action<TradeReceipt> ExchangeSettled;
    private IGameItem focusedGoods;

    internal bool ShowingCustomerOffer()
    {
        if (shop.CurrentCustomer?.Trade?.BuysItems != true) return true;
        if (VisitTradeStock.Find(shop.CurrentVisit)?.HasPricedGoods != true) return false;
        bool wholesale = shop.CurrentVisit.TryGet<IWholesaleOffer>(out _);
        bool Accepted(IGameItem item) => !wholesale || shop.CurrentVisit.Get<ITradeAbility>().Bid(shop.Player, item, null).HasValue;
        if (focusedGoods != null && shop.Counter.Contains(focusedGoods))
        {
            if (VisitTradeStock.Contains(shop.CurrentVisit, focusedGoods)) return true;
            if (Accepted(focusedGoods)) return false;
        }
        bool offered = false;
        foreach (var placed in shop.Counter.Placed)
        {
            if (VisitTradeStock.Contains(shop.CurrentVisit, placed.Item)) offered = true;
            else if (Accepted(placed.Item)) return false;
        }
        return offered || wholesale;
    }

    internal void BeginTrade(ShopVisit visit)
    {
        if (shop.ActiveTrade != null || !visit.TryGet<ITradeAbility>(out _)) return;
        visit.TryGet<ICustomerSaleInspection>(out var inspection);
        bool Inspect(IGameItem item) => inspection != null && item?.Lifecycle == ItemLifecycle.Alive && shop.Counter.Contains(item) && !VisitTradeStock.Contains(shop.CurrentVisit, item) &&
            visit.Get<ITradeAbility>().Bid(shop.Player,item,null).HasValue && inspection.Inspect(shop,visit,item);
        var session = new TradeSession(shop.Player, visit, DeliverTrade,
            inspection == null ? null : (buyer,item) => !ReferenceEquals(buyer,visit) || !Inspect(item));
        session.Completed += receipt =>
        {
            receipt.Item.TransferOwnership(ReferenceEquals(shop.Player, receipt.Buyer) ? shop.Player.OwnerId : visit.OwnerId);
            ExchangeSettled?.Invoke(receipt);
            if (ReferenceEquals(shop.Player, receipt.Buyer) && receipt.Item.TryGet<IItemAcquisition>(out var acquired)) acquired.RecordPurchase(receipt.Price);
            bool playerSold = ReferenceEquals(shop.Player, receipt.Seller);
            try
            {
                if (visit.TryGet<ITradeReputation>(out var reputation)) reputation.OnCompleted(shop.Player, receipt);
                if (playerSold) SaleSettled?.Invoke(visit, receipt);
            }
            finally
            {
                if (playerSold && visit.TryGet<IServiceSaleMaterials>(out _))
                    ItemContents.VisitDescendants(receipt.Item, part =>
                    {
                        if (!shop.Player.HeldItems.Contains(part)) return false;
                        ItemPossession.Transfer(part,null);
                        return true;
                    });
            }
            shop.shopEvents.Publish(new ShopTradeCompleted(visit, receipt.Item,
                ReferenceEquals(shop.Player, receipt.Buyer) ? TradeDirection.PlayerBuys : TradeDirection.PlayerSells, receipt.Price));
        };
        session.ItemChanged += (actor, item) =>
        {
            if (!ReferenceEquals(actor, shop.Player)) return;
            focusedGoods = item;
            if (item != null && (shop.Counter.Contains(item) || shop.FrontCounter.Contains(item)))
            {
                Inspect(item);
                if (visit.TryGet<ICounterItemObserver>(out var observer))
                    observer.OnCounterItem(shop, visit, item);
            }
        };
        shop.ActiveTrade = session;
        TradeOpened?.Invoke(session);
    }

    internal void CloseTrade()
    {
        var session = shop.ActiveTrade;
        shop.ActiveTrade = null;
        focusedGoods = null;
        session?.Close();
    }

    public IEventSource<ShopTradeCompleted> TradeCompleted => shop.shopEvents.GetSource<ShopTradeCompleted>();
    public long? CustomerBudget => shop.CurrentVisit?.TryGet<ITradeAbility>(out var ability) == true ? ability.Funds : null;
    public bool CanDiscussTrade => !settlingCounterBarter && VisitAllowsTrade;
    private bool VisitAllowsTrade => shop.Get<RunOutcome>().Ending == null && shop.ActiveTrade is { IsClosed: false } && shop.Catalog.VisitInteractive.Value(shop) &&
        (!shop.Get<DialogueSession>().IsActive || shop.Get<DialogueSession>().Current.AllowsTrade);
    internal bool TryGetCustomerAsk(IGameItem item, out long? ask, Action<TradePriceLine> explain = null)
    {
        ask = null;
        if (VisitTradeStock.Find(shop.CurrentVisit)?.Entries.TryGetValue(item, out var listed) != true) return false;
        ask = listed.Basis;
        if (ask.HasValue)
        {
            explain?.Invoke(new TradePriceLine(TradeQuoteText.Ask, ask.Value, false));
            decimal market = 0;
            if (listed.Market)
            {
                market = shop.Catalog.SupplierMarketAdjustment.Value(new SupplierQuote(shop, item, explain));
                var terms = shop.CurrentCustomer?.Trade;
                int supplier = shop.CurrentCustomer?.SupplierMarkupPercent.Value(shop) ?? 0;
                TradeQuoteText.Percent(explain, terms?.SupplierMarkupLabel ?? (supplier > 0 ? TradeQuoteText.Supplier : TradeQuoteText.Discount), supplier);
                market += supplier;
            }
            market += listed.Adjustment;
            if (explain != null && listed.Adjustment != 0)
            {
                var label = listed.Reason is { } reason ? new Dialogue.DialogueText(reason, "name", null) : TradeQuoteText.Discount;
                TradeQuoteText.Percent(explain, label, listed.Adjustment);
            }
            int penalty = shop.Catalog.SupplierPlayerAdjustment.Value(new SupplierQuote(shop, item, explain));
            decimal factor = shop.CurrentVisit.TryGet<IBargaining>(out var bargaining) ? bargaining.PriceFactor(TradeDirection.PlayerBuys, explain) : 1m;
            ask = (long)Math.Clamp(decimal.Round(ask.Value * Math.Max(0, (100m + penalty + market) / 100m) * factor),0,long.MaxValue);
        }
        return true;
    }

    // The refusal applies on admission. Previously offered stock keeps its agreed terms if standing changes.

    /// <summary>Transfer a player-supplied barter payment off the weighing counter and record it for next-day feedback and crime checks.</summary>
    public bool TryAcceptBarterPayment(IGameItem item, long appraisedValue)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        shop.RequireAccess();
        var visit = shop.CurrentVisit;
        if (settlingCounterBarter || visit == null || item == null || item.Lifecycle != ItemLifecycle.Alive || VisitTradeStock.Contains(shop.CurrentVisit, item) ||
            !shop.Counter.Contains(item) || appraisedValue < 0) return false;
        var position = shop.Counter.Position(item);
        shop.ChangingInventory = true;
        bool exported;
        try { exported = shop.Counter.Export(item); }
        catch
        {
            if (item.Lifecycle == ItemLifecycle.Alive && !shop.Counter.Contains(item))
                shop.Counter.KeepPending(item, position.OriginIndex % shop.Counter.Width, position.OriginIndex / shop.Counter.Width);
            throw;
        }
        finally { shop.ChangingInventory = false; }
        if (!exported) return false;
        ItemPossession.Transfer(item, null);
        visit.Get<VisitTrading>().Receive(item, appraisedValue, shop.Day);
        item.TransferOwnership(visit.OwnerId);
        var receipt = new TradeReceipt(visit, shop.Player, item, appraisedValue, appraisedValue);
        SaleSettled?.Invoke(visit, receipt);
        shop.ActiveTrade?.UpdateItem(visit, item);
        return true;
    }

    /// <summary>Withdraw the displayed barter bundle for the current visit.</summary>
    public void ClearCustomerOffers()
    {
        shop.RequireAccess();
        if (shop.CurrentVisit?.TryGet<ICounterBarterGoods>(out _) == true) CounterBarterGoods.For(shop, shop.CurrentVisit).Withdraw();
    }

    internal bool IsBarterGood(IGameItem item) => VisitTradeStock.Contains(shop.CurrentVisit, item) && !VisitTradeStock.IsPriced(shop.CurrentVisit, item) &&
        !ReferenceEquals(VisitTradeStock.Find(shop.CurrentVisit)?.CommissionWorkpiece, item) && (shop.FrontCounter.Owns(item) || shop.Counter.Owns(item));

    /// <summary>Withdraw one explicitly identified unpriced visitor item. With destroy false the caller receives
    /// the same live, detached item. Nested player property stays with the player in either case.</summary>
    public bool TryWithdrawCustomerProperty(IGameItem item, bool destroy = true)
    {
        shop.RequireAccess();
        if (settlingCounterBarter || !IsBarterGood(item)) return false;
        using var transfer = ItemPossession.BeginTransfer();
        settlingCounterBarter = true;
        try { return WithdrawCustomerProperty(item, destroy); }
        finally { settlingCounterBarter = false; }
    }

    private bool WithdrawCustomerProperty(IGameItem item, bool destroy)
    {
        var grid = shop.FrontCounter.Owns(item) ? shop.FrontCounter : shop.Counter;
        bool placed = grid.TryGetPlacement(item, out var position);
        try
        {
            if (!ParkBarterGood(grid, item)) return false;
            ReturnPlayerContents(item);
        }
        catch (Exception error)
        {
            if (!item.IsHeld() && item.Lifecycle == ItemLifecycle.Alive)
            {
                try
                {
                    if (placed) RestoreParkedBarterGood(grid, item, position.OriginIndex);
                    else grid.KeepForNextSpace(item);
                }
                catch (Exception rollback) { throw new AggregateException(error, rollback); }
            }
            throw;
        }
        VisitTradeStock.Find(shop.CurrentVisit)?.Release(item);
        try
        {
            if (shop.CurrentVisit?.TryGet<ICounterBarterGoods>(out var goods) == true) goods.Relinquish(item);
        }
        finally { if (destroy) item.Destroy(); }
        return true;
    }

    internal bool ParkBarterGood(ShopGrid grid, IGameItem item)
    {
        shop.ChangingInventory = true;
        try { return grid.RemoveStock(item); }
        finally { shop.ChangingInventory = false; }
    }

    internal void RestoreParkedBarterGood(ShopGrid grid, IGameItem item, int origin)
    {
        shop.ChangingInventory = true;
        try { RestoreBarterItem(grid, item, origin); }
        finally { shop.ChangingInventory = false; }
    }

    internal void RemoveBarterGood(IGameItem item, bool destroy)
    {
        if (!VisitTradeStock.Contains(shop.CurrentVisit, item) || VisitTradeStock.IsPriced(shop.CurrentVisit, item) || ReferenceEquals(VisitTradeStock.Find(shop.CurrentVisit)?.CommissionWorkpiece, item)) return;
        if (item.IsHeld() && !shop.FrontCounter.Owns(item) && !shop.Counter.Owns(item)) return;
        shop.ChangingInventory = true;
        try
        {
            if (!shop.FrontCounter.RemoveStock(item)) shop.Counter.RemoveStock(item);
        }
        finally
        {
            shop.ChangingInventory = false;
            // A layout listener may throw after the grid has already detached the instance.
            if (!shop.FrontCounter.Owns(item) && !shop.Counter.Owns(item))
            {
                VisitTradeStock.Find(shop.CurrentVisit)?.Release(item);
                if (destroy)
                {
                    ReturnPlayerContents(item);
                    item.Destroy();
                }
            }
        }
    }

    /// <summary>Quote one physical item on the weighing counter; re-evaluate at commit. Under-budget sales require an explicit lower offer.</summary>
    public bool TryQuoteTrade(IGameItem item, out TradeDirection direction, out long price, bool acceptRemainingBudget = false)
    {
        shop.RequireAccess();
        price = 0;
        if (!GetOffer(item, out direction, out var buyer, out var ask) ||
            shop.ActiveTrade is not { } session || !session.TryQuote(buyer, item, ask, acceptRemainingBudget, out var trade)) return false;
        price = trade.Price;
        return true;
    }

    /// <summary>Read-only quote and itemized pricing breakdown for one counter item without modifying trade state.</summary>
    public bool TryExplainCounterPrice(IGameItem item, out TradeDirection direction, out long? price, Action<TradePriceLine> explain = null)
    {
        shop.RequireAccess();
        price = null;
        if (!GetOffer(item, out direction, out var buyer, out var ask, explain)) return false;
        if (shop.ActiveTrade is { } session && session.TryQuote(buyer, item, ask, true, out var trade, explain))
        {
            price = trade.QuotedPrice;
            return true;
        }
        if (direction == TradeDirection.PlayerBuys)
        {
            price = ask;
            return true;
        }
        return false;
    }

    internal long? CounterListPrice(IGameItem item, Action<TradePriceLine> explain) =>
        TryExplainCounterPrice(item, out _, out var price, explain) ? price : null;


    private bool GetOffer(IGameItem item, out TradeDirection direction, out IComponentHost buyer, out long? ask, Action<TradePriceLine> explain = null)
    {
        direction = TradeDirection.PlayerSells;
        buyer = shop.CurrentVisit;
        ask = null;
        if (item == null || !shop.Get<ShopTravel>().TradingCounterOpen || !CanDiscussTrade) return false;
        if (ReferenceEquals(item, VisitTradeStock.Find(shop.CurrentVisit)?.CommissionWorkpiece)) return shop.Counter.Contains(item) || shop.FrontCounter.Contains(item);
        if (!shop.Counter.Contains(item)) return false;
        if (!TryGetCustomerAsk(item, out ask,explain)) return true;
        direction = TradeDirection.PlayerBuys;
        buyer = shop.Player;
        return ask.HasValue;
    }

    public bool TryTrade(IGameItem item, bool acceptRemainingBudget = false) =>
        CommitTrade(item, acceptRemainingBudget, null, null);

    public bool TryTradeAt(IGameItem item, TradeDirection direction, long price, bool acceptRemainingBudget = false) =>
        CommitTrade(item, acceptRemainingBudget, direction, price);

    private bool CommitTrade(IGameItem item, bool acceptRemainingBudget, TradeDirection? expectedDirection, long? expectedPrice)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        shop.RequireServiceAccess();
        if (!GetOffer(item, out var direction, out var buyer, out var ask) || expectedDirection.HasValue && expectedDirection != direction) return false;
        return FinishDeal(shop.CurrentVisit, direction, shop.ActiveTrade?.TryTrade(buyer, item, ask, acceptRemainingBudget, expectedPrice) == true);
    }

    private bool DeliverTrade(TradeReceipt trade)
    {
        shop.RequireAccess();
        var item = trade.Item;
        if (!GetOffer(item, out var direction, out var buyer, out var ask) ||
            !ReferenceEquals(buyer, trade.Buyer)) return false;
        if (direction == TradeDirection.PlayerBuys) return ask == trade.Price && VisitTradeStock.Find(shop.CurrentVisit)?.Release(item) == true;
        if (ReferenceEquals(item, VisitTradeStock.Find(shop.CurrentVisit)?.CommissionWorkpiece)) return TryReleaseCommissionWorkpiece(out _);
        var position = shop.Counter.Position(item);
        shop.ChangingInventory = true;
        try { return shop.Counter.Export(item); }
        catch
        {
            if (item.Lifecycle == ItemLifecycle.Alive && !shop.Counter.Contains(item))
                shop.Counter.KeepPending(item, position.OriginIndex % shop.Counter.Width, position.OriginIndex / shop.Counter.Width);
            throw;
        }
        finally { shop.ChangingInventory = false; }
    }

    internal void ReleaseVisitorGoods()
    {
        // The holder may own offer state beyond the items physically displayed on the counters.
        if (!shop.ChangingInventory && shop.CurrentVisit?.TryGet<ICounterBarterGoods>(out _) == true)
            CounterBarterGoods.For(shop, shop.CurrentVisit).Withdraw();
        VisitTradeStock.Find(shop.CurrentVisit)?.WithdrawAll();
        shop.Get<ShopSalesHistory>().KeepVisitorPurchases();
    }

    internal void ReturnPlayerContents(IGameItem root)
    {
        List<IGameItem> retained = null;
        ItemContents.VisitDescendants(root, part =>
        {
            // A personal part can be off-index inside visitor stock. Untitled parts may
            // also be on loan from the player's active inventory during servicing.
            if (part.OwnerId is { } title ? !title.Equals(shop.Player.OwnerId) : !shop.Player.HeldItems.Contains(part)) return false;
            if (part.ImmediateHolder() is Gameplay.IItemSockets or Gameplay.IItemSocket or IItemSlotTransfer)
                (retained ??= new()).Add(part);
            return true;
        });
        if (retained == null) return;
        // Custody is ending. Keep the owner's exact instances before disposing of the visitor's container.
        foreach (var part in retained)
        {
            var holder = part.ImmediateHolder();
            if (holder is Gameplay.IItemSockets sockets)
            {
                foreach (var socket in sockets.Sockets)
                    if (ReferenceEquals(socket.Installed, part) && socket.TryRemove(out var removed))
                    { shop.RestoreItem(removed); break; }
            }
            else if (holder is Gameplay.IItemSocket socket && ReferenceEquals(socket.Installed,part))
            {
                if (socket.TryRemove(out var removed)) shop.RestoreItem(removed);
            }
            else if (holder is IItemSlotTransfer transfer)
            {
                int slot = part.HolderIndex();
                if (slot >= 0 && transfer.TryExportItem(slot, out var removed)) shop.RestoreItem(removed);
            }
        }
    }
}
