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
    public bool PlaceCommissionWorkpiece(IGameItem item)
    {
        if (CurrentVisit?.TryGet<ICounterCommission>(out _) != true || VisitTradeStock.Find(CurrentVisit)?.CommissionWorkpiece != null || !PlaceCustomerProperty(item)) return false;
        CurrentVisit.Get<VisitTradeStock>().SetTerms(item, default, commission: true);
        return true;
    }
    public bool TryReleaseCommissionWorkpiece(out IGameItem item)
    {
        RequireAccess();
        item = VisitTradeStock.Find(CurrentVisit)?.CommissionWorkpiece;
        if (item == null) return false;
        if (!FrontCounter.RemoveStock(item) && !Counter.RemoveStock(item)) { item = null; return false; }
        VisitTradeStock.Find(CurrentVisit)?.Release(item);
        return true;
    }
    public event Action<ShopVisit, TradeDirection> DealAccepted;

    private bool FinishDeal(ShopVisit visit, TradeDirection direction, bool accepted)
    {
        if (accepted)
        {
            if (CurrentVisit == visit && visit.TryGet<ITradeConversation>(out var conversation)) conversation.Accepted(this, direction);
            DealAccepted?.Invoke(visit, direction);
        }
        return accepted;
    }

    internal bool TrySellWeighed(IReadOnlyList<(IGameItem Item, long Price)> lines, bool lower)
    {
        RequireServiceAccess();
        var visit = CurrentVisit;
        bool accepted = false;
        for (int i = lines.Count - 1; i >= 0 && visit == CurrentVisit; i--)
        {
            var line = lines[i];
            long expected = lower && CustomerBudget.HasValue ? Math.Min(line.Price, CustomerBudget.Value) : line.Price;
            accepted |= GetOffer(line.Item, out var direction, out var buyer, out var ask) && direction == TradeDirection.PlayerSells &&
                ActiveTrade?.TryTrade(buyer, line.Item, ask, lower, expected) == true;
        }
        return FinishDeal(visit, TradeDirection.PlayerSells, accepted);
    }
    public TradeSession ActiveTrade { get; private set; }
    public event Action<TradeSession> TradeOpened;
    /// <summary>Raised when a counter interaction (such as a free reward choice or placing a barter item) should open the trade tablet if closed.</summary>
    public event Action TradeTabletRequested;
    public void RequestTradeTablet() => TradeTabletRequested?.Invoke();
    private bool committingTrade => settlingCounterBarter || ActiveTrade?.Busy == true;

    public bool PlaceCustomerProperty(IGameItem item) => PlaceCustomerProperty(item, false);

    public bool PlaceCustomerProperty(IGameItem item, bool nearCenter) =>
        PlaceCustomerProperty(item, nearCenter, notify: true);

    internal bool PlaceCustomerProperty(IGameItem item, bool nearCenter, bool notify)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireAccess();
        if (CurrentVisit == null || item?.Lifecycle != ItemLifecycle.Alive || item.IsMounted ||
            item.Components.InventoryHolder != null || item.Components.Possession != null || VisitTradeStock.Contains(CurrentVisit, item)) return false;
        bool prior = changing;
        try
        {
            if (!notify) changing = true;
            if (!Accepts(item, ShopArea.FrontCounter)) return false;
            var stock = CurrentVisit.Get<VisitTradeStock>();
            changing = true;
            if (!stock.TryReceive(item, default, () =>
            {
                if (!nearCenter || !PlaceDetached(FrontCounter, item, nearCenter: true))
                    FrontCounter.RestoreDetached(item);
            })) return false;
        }
        finally { changing = prior; }
        if (notify) ActiveTrade?.UpdateItem(CurrentVisit, item);
        return true;
    }
    public event Action<ShopVisit, TradeReceipt> SaleSettled;
    public event Action<TradeReceipt> ExchangeSettled;
    private IGameItem focusedGoods;

    internal bool ShowingCustomerOffer()
    {
        if (CurrentCustomer?.Trade?.BuysItems != true) return true;
        if (VisitTradeStock.Find(CurrentVisit)?.HasPricedGoods != true) return false;
        bool wholesale = CurrentVisit.TryGet<IWholesaleOffer>(out _);
        bool Accepted(IGameItem item) => !wholesale || CurrentVisit.Get<ITradeAbility>().Bid(Player, item, null).HasValue;
        if (focusedGoods != null && Counter.Contains(focusedGoods))
        {
            if (VisitTradeStock.Contains(CurrentVisit, focusedGoods)) return true;
            if (Accepted(focusedGoods)) return false;
        }
        bool offered = false;
        foreach (var placed in Counter.Placed)
        {
            if (VisitTradeStock.Contains(CurrentVisit, placed.Item)) offered = true;
            else if (Accepted(placed.Item)) return false;
        }
        return offered || wholesale;
    }

    private void BeginTrade(ShopVisit visit)
    {
        if (ActiveTrade != null || !visit.TryGet<ITradeAbility>(out _)) return;
        visit.TryGet<ICustomerSaleInspection>(out var inspection);
        bool Inspect(IGameItem item) => inspection != null && item?.Lifecycle == ItemLifecycle.Alive && Counter.Contains(item) && !VisitTradeStock.Contains(CurrentVisit, item) &&
            visit.Get<ITradeAbility>().Bid(Player,item,null).HasValue && inspection.Inspect(this,visit,item);
        var session = new TradeSession(Player, visit, DeliverTrade,
            inspection == null ? null : (buyer,item) => !ReferenceEquals(buyer,visit) || !Inspect(item));
        session.Completed += receipt =>
        {
            receipt.Item.TransferOwnership(ReferenceEquals(Player, receipt.Buyer) ? Player.OwnerId : visit.OwnerId);
            ExchangeSettled?.Invoke(receipt);
            if (ReferenceEquals(Player, receipt.Buyer) && receipt.Item.TryGet<IItemAcquisition>(out var acquired)) acquired.RecordPurchase(receipt.Price);
            bool playerSold = ReferenceEquals(Player, receipt.Seller);
            try
            {
                if (visit.TryGet<ITradeReputation>(out var reputation)) reputation.OnCompleted(Player, receipt);
                if (playerSold) SaleSettled?.Invoke(visit, receipt);
            }
            finally
            {
                if (playerSold && visit.TryGet<IServiceSaleMaterials>(out _))
                    ItemContents.VisitDescendants(receipt.Item, part =>
                    {
                        if (!Player.HeldItems.Contains(part)) return false;
                        ItemPossession.Transfer(part,null);
                        return true;
                    });
            }
            shopEvents.Publish(new ShopTradeCompleted(visit, receipt.Item,
                ReferenceEquals(Player, receipt.Buyer) ? TradeDirection.PlayerBuys : TradeDirection.PlayerSells, receipt.Price));
        };
        session.ItemChanged += (actor, item) =>
        {
            if (!ReferenceEquals(actor, Player)) return;
            focusedGoods = item;
            if (item != null && (Counter.Contains(item) || FrontCounter.Contains(item)))
            {
                Inspect(item);
                if (visit.TryGet<ICounterItemObserver>(out var observer))
                    observer.OnCounterItem(this, visit, item);
            }
        };
        ActiveTrade = session;
        TradeOpened?.Invoke(session);
    }

    private void CloseTrade()
    {
        var session = ActiveTrade;
        ActiveTrade = null;
        focusedGoods = null;
        session?.Close();
    }

    public IEventSource<ShopTradeCompleted> TradeCompleted => shopEvents.GetSource<ShopTradeCompleted>();
    public long? CustomerBudget => CurrentVisit?.TryGet<ITradeAbility>(out var ability) == true ? ability.Funds : null;
    public bool CanDiscussTrade => !settlingCounterBarter && VisitAllowsTrade;
    private bool VisitAllowsTrade => Ending == null && ActiveTrade is { IsClosed: false } && Catalog.VisitInteractive.Value(this) &&
        (!Conversation.IsActive || Conversation.Current.AllowsTrade);
    internal bool TryGetCustomerAsk(IGameItem item, out long? ask, Action<TradePriceLine> explain = null)
    {
        ask = null;
        if (VisitTradeStock.Find(CurrentVisit)?.Entries.TryGetValue(item, out var listed) != true) return false;
        ask = listed.Basis;
        if (ask.HasValue)
        {
            explain?.Invoke(new TradePriceLine(TradeQuoteText.Ask, ask.Value, false));
            decimal market = 0;
            if (listed.Market)
            {
                market = Catalog.SupplierMarketAdjustment.Value(new SupplierQuote(this, item, explain));
                var terms = CurrentCustomer?.Trade;
                int supplier = CurrentCustomer?.SupplierMarkupPercent.Value(this) ?? 0;
                TradeQuoteText.Percent(explain, terms?.SupplierMarkupLabel ?? (supplier > 0 ? TradeQuoteText.Supplier : TradeQuoteText.Discount), supplier);
                market += supplier;
            }
            market += listed.Adjustment;
            if (explain != null && listed.Adjustment != 0)
            {
                var label = listed.Reason is { } reason ? new Dialogue.DialogueText(reason, "name", null) : TradeQuoteText.Discount;
                TradeQuoteText.Percent(explain, label, listed.Adjustment);
            }
            int penalty = Catalog.SupplierPlayerAdjustment.Value(new SupplierQuote(this, item, explain));
            decimal factor = CurrentVisit.TryGet<IBargaining>(out var bargaining) ? bargaining.PriceFactor(TradeDirection.PlayerBuys, explain) : 1m;
            ask = (long)Math.Clamp(decimal.Round(ask.Value * Math.Max(0, (100m + penalty + market) / 100m) * factor),0,long.MaxValue);
        }
        return true;
    }

    // The refusal applies on admission. Previously offered stock keeps its agreed terms if standing changes.

    /// <summary>Transfer a player-supplied barter payment off the weighing counter and record it for next-day feedback and crime checks.</summary>
    public bool TryAcceptBarterPayment(IGameItem item, long appraisedValue)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireAccess();
        var visit = CurrentVisit;
        if (settlingCounterBarter || visit == null || item == null || item.Lifecycle != ItemLifecycle.Alive || VisitTradeStock.Contains(CurrentVisit, item) ||
            !Counter.Contains(item) || appraisedValue < 0) return false;
        var position = Counter.Position(item);
        changing = true;
        bool exported;
        try { exported = Counter.Export(item); }
        catch
        {
            if (item.Lifecycle == ItemLifecycle.Alive && !Counter.Contains(item))
                Counter.KeepPending(item, position.OriginIndex % Counter.Width, position.OriginIndex / Counter.Width);
            throw;
        }
        finally { changing = false; }
        if (!exported) return false;
        ItemPossession.Transfer(item, null);
        visit.Receive(item, appraisedValue, Day);
        item.TransferOwnership(visit.OwnerId);
        var receipt = new TradeReceipt(visit, Player, item, appraisedValue, appraisedValue);
        SaleSettled?.Invoke(visit, receipt);
        ActiveTrade?.UpdateItem(visit, item);
        return true;
    }

    /// <summary>Withdraw the displayed barter bundle for the current visit.</summary>
    public void ClearCustomerOffers()
    {
        RequireAccess();
        if (CurrentVisit?.TryGet<ICounterBarterGoods>(out _) == true) CounterBarterGoods.For(this, CurrentVisit).Withdraw();
    }

    internal bool IsBarterGood(IGameItem item) => VisitTradeStock.Contains(CurrentVisit, item) && !VisitTradeStock.IsPriced(CurrentVisit, item) &&
        !ReferenceEquals(VisitTradeStock.Find(CurrentVisit)?.CommissionWorkpiece, item) && (FrontCounter.Owns(item) || Counter.Owns(item));

    /// <summary>Withdraw one explicitly identified unpriced visitor item. With destroy false the caller receives
    /// the same live, detached item. Nested player property stays with the player in either case.</summary>
    public bool TryWithdrawCustomerProperty(IGameItem item, bool destroy = true)
    {
        RequireAccess();
        if (settlingCounterBarter || !IsBarterGood(item)) return false;
        using var transfer = ItemPossession.BeginTransfer();
        settlingCounterBarter = true;
        try { return WithdrawCustomerProperty(item, destroy); }
        finally { settlingCounterBarter = false; }
    }

    private bool WithdrawCustomerProperty(IGameItem item, bool destroy)
    {
        var grid = FrontCounter.Owns(item) ? FrontCounter : Counter;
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
        VisitTradeStock.Find(CurrentVisit)?.Release(item);
        try
        {
            if (CurrentVisit?.TryGet<ICounterBarterGoods>(out var goods) == true) goods.Relinquish(item);
        }
        finally { if (destroy) item.Destroy(); }
        return true;
    }

    internal bool ParkBarterGood(ShopGrid grid, IGameItem item)
    {
        changing = true;
        try { return grid.RemoveStock(item); }
        finally { changing = false; }
    }

    internal void RestoreParkedBarterGood(ShopGrid grid, IGameItem item, int origin)
    {
        changing = true;
        try { RestoreBarterItem(grid, item, origin); }
        finally { changing = false; }
    }

    internal void RemoveBarterGood(IGameItem item, bool destroy)
    {
        if (!VisitTradeStock.Contains(CurrentVisit, item) || VisitTradeStock.IsPriced(CurrentVisit, item) || ReferenceEquals(VisitTradeStock.Find(CurrentVisit)?.CommissionWorkpiece, item)) return;
        if (item.IsHeld() && !FrontCounter.Owns(item) && !Counter.Owns(item)) return;
        changing = true;
        try
        {
            if (!FrontCounter.RemoveStock(item)) Counter.RemoveStock(item);
        }
        finally
        {
            changing = false;
            // A layout listener may throw after the grid has already detached the instance.
            if (!FrontCounter.Owns(item) && !Counter.Owns(item))
            {
                VisitTradeStock.Find(CurrentVisit)?.Release(item);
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
        RequireAccess();
        price = 0;
        if (!GetOffer(item, out direction, out var buyer, out var ask) ||
            ActiveTrade is not { } session || !session.TryQuote(buyer, item, ask, acceptRemainingBudget, out var trade)) return false;
        price = trade.Price;
        return true;
    }

    /// <summary>Read-only quote and itemized pricing breakdown for one counter item without modifying trade state.</summary>
    public bool TryExplainCounterPrice(IGameItem item, out TradeDirection direction, out long? price, Action<TradePriceLine> explain = null)
    {
        RequireAccess();
        price = null;
        if (!GetOffer(item, out direction, out var buyer, out var ask, explain)) return false;
        if (ActiveTrade is { } session && session.TryQuote(buyer, item, ask, true, out var trade, explain))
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

    private static bool IsTradeArea(ShopArea area) => area == ShopArea.Counter || area == ShopArea.FrontCounter;

    private bool GetOffer(IGameItem item, out TradeDirection direction, out IComponentHost buyer, out long? ask, Action<TradePriceLine> explain = null)
    {
        direction = TradeDirection.PlayerSells;
        buyer = CurrentVisit;
        ask = null;
        if (item == null || !TradingCounterOpen || !CanDiscussTrade) return false;
        if (ReferenceEquals(item, VisitTradeStock.Find(CurrentVisit)?.CommissionWorkpiece)) return Counter.Contains(item) || FrontCounter.Contains(item);
        if (!Counter.Contains(item)) return false;
        if (!TryGetCustomerAsk(item, out ask,explain)) return true;
        direction = TradeDirection.PlayerBuys;
        buyer = Player;
        return ask.HasValue;
    }

    public bool TryTrade(IGameItem item, bool acceptRemainingBudget = false) =>
        CommitTrade(item, acceptRemainingBudget, null, null);

    public bool TryTradeAt(IGameItem item, TradeDirection direction, long price, bool acceptRemainingBudget = false) =>
        CommitTrade(item, acceptRemainingBudget, direction, price);

    private bool CommitTrade(IGameItem item, bool acceptRemainingBudget, TradeDirection? expectedDirection, long? expectedPrice)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireServiceAccess();
        if (!GetOffer(item, out var direction, out var buyer, out var ask) || expectedDirection.HasValue && expectedDirection != direction) return false;
        return FinishDeal(CurrentVisit, direction, ActiveTrade?.TryTrade(buyer, item, ask, acceptRemainingBudget, expectedPrice) == true);
    }

    private bool DeliverTrade(TradeReceipt trade)
    {
        RequireAccess();
        var item = trade.Item;
        if (!GetOffer(item, out var direction, out var buyer, out var ask) ||
            !ReferenceEquals(buyer, trade.Buyer)) return false;
        if (direction == TradeDirection.PlayerBuys) return ask == trade.Price && VisitTradeStock.Find(CurrentVisit)?.Release(item) == true;
        if (ReferenceEquals(item, VisitTradeStock.Find(CurrentVisit)?.CommissionWorkpiece)) return TryReleaseCommissionWorkpiece(out _);
        var position = Counter.Position(item);
        changing = true;
        try { return Counter.Export(item); }
        catch
        {
            if (item.Lifecycle == ItemLifecycle.Alive && !Counter.Contains(item))
                Counter.KeepPending(item, position.OriginIndex % Counter.Width, position.OriginIndex / Counter.Width);
            throw;
        }
        finally { changing = false; }
    }

    private void ReleaseVisitorGoods()
    {
        // The holder may own offer state beyond the items physically displayed on the counters.
        if (!changing && CurrentVisit?.TryGet<ICounterBarterGoods>(out _) == true)
            CounterBarterGoods.For(this, CurrentVisit).Withdraw();
        VisitTradeStock.Find(CurrentVisit)?.WithdrawAll();
        KeepVisitorPurchases();
    }

    internal void ReturnPlayerContents(IGameItem root)
    {
        List<IGameItem> retained = null;
        ItemContents.VisitDescendants(root, part =>
        {
            // A personal part can be off-index inside visitor stock. Untitled parts may
            // also be on loan from the player's active inventory during servicing.
            if (part.OwnerId is { } title ? !title.Equals(Player.OwnerId) : !Player.HeldItems.Contains(part)) return false;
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
                    { RestoreItem(removed); break; }
            }
            else if (holder is Gameplay.IItemSocket socket && ReferenceEquals(socket.Installed,part))
            {
                if (socket.TryRemove(out var removed)) RestoreItem(removed);
            }
            else if (holder is IItemSlotTransfer transfer)
            {
                int slot = part.HolderIndex();
                if (slot >= 0 && transfer.TryExportItem(slot, out var removed)) RestoreItem(removed);
            }
        }
    }
}
