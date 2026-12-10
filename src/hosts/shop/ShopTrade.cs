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
    internal Func<ShopVisit, IGameItem, long?> Bid { get; }
    public bool BuysItems { get; set; }
    /// <summary>A final, itemized contractual payment. Ordinary bids use the customer's retail and market terms.</summary>
    internal Func<ShopVisit, IGameItem, long?> AgreedPayment { get; }
    internal Func<ShopSession, long?> StartingBudget { get; }
    public bool AllowsBargaining { get; set; } = true;
    /// <summary>Optional per-visit override controlling when bargaining becomes available (e.g., after an order is completed).</summary>
    public Func<ShopVisit, bool> AllowsBargainingFor { get; set; }
    public bool AllowsBargainingOn(ShopVisit visit) => AllowsBargainingFor != null ? AllowsBargainingFor(visit) : AllowsBargaining;
    internal Func<ShopSession, int> SupplierMarkupPercent { get; }
    /// <summary>Item-specific adjustment in percentage points in the ordinary market price calculation.</summary>
    internal Func<ShopVisit, IGameItem, int> BidAdjustmentPercent { get; }
    public Dialogue.DialogueText BidAdjustmentLabel { get; set; }
    public Dialogue.DialogueText SupplierMarkupLabel { get; set; }
    /// <summary>Accepted goods are valued at ordinary buying terms and transferred for zero credits.</summary>
    public bool AcceptsDonations { get; set; }
    public bool RecordsSaleEvidence { get; set; } = true;
    public bool EventVisitor { get; set; }
    public bool AlwaysRejectBadBargain { get; set; }
    public bool StaysAfterFailedBargain { get; set; }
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

/// <summary>One newly placed offer. A subscriber may purchase it at an agreed price during this callback.</summary>
public class ShopStockOffer
{
    private ShopSession shop;
    public IGameItem Item { get; }
    public ShopVisit Visit { get; }
    internal ShopStockOffer(ShopSession shop, IGameItem item) { this.shop = shop; Visit = shop.CurrentVisit; Item = item; }
    public bool TryPurchase(long agreedPrice) => shop?.PurchaseOfferedItem(Visit, Item, agreedPrice) == true;
    internal void Close() => shop = null;
}

public partial class ShopSession
{
    // Only the current visitor's outstanding offers need records. Moving an item between counters keeps its title.
    private readonly struct StockPrice
    {
        internal long? Basis { get; }
        internal bool Market { get; }
        internal bool HasValue => Basis.HasValue;
        internal bool Paged { get; }
        internal int Adjustment { get; }
        internal readonly ResourceId? Reason;
        internal StockPrice(long? basis, bool market, int adjustment, ResourceId? reason, bool paged = false)
        { Basis = basis; Market = market; Adjustment = adjustment; Reason = reason; Paged = paged; }
    }
    public IEnumerable<IGameItem> CustomerStock => consigned.Keys;
    private readonly Dictionary<IGameItem, StockPrice> consigned = new(ItemReferenceComparer.Instance);
    private int pricedGoods;
    /// <summary>The customer-owned workpiece on the current commission, including while it awaits space on the counter.</summary>
    public IGameItem CommissionWorkpiece { get; private set; }
    public bool PlaceCommissionWorkpiece(IGameItem item)
    {
        if (CurrentVisit?.TryGet<ICounterCommission>(out _) != true || CommissionWorkpiece != null || !PlaceCustomerProperty(item)) return false;
        CommissionWorkpiece = item;
        return true;
    }
    public bool TryReleaseCommissionWorkpiece(out IGameItem item)
    {
        RequireAccess();
        item = CommissionWorkpiece;
        if (item == null) return false;
        if (!FrontCounter.RemoveStock(item) && !Counter.RemoveStock(item)) { item = null; return false; }
        RemoveStockTitle(item);
        return true;
    }
    /// <summary>Returns whether <paramref name="item"/> is currently consigned as priced merchant stock.</summary>
    public bool IsPricedCustomerStock(IGameItem item) => IsPricedStock(item);
    internal bool IsPagedStock(IGameItem item) => consigned.TryGetValue(item, out var entry) && (entry.HasValue || entry.Paged);
    /// <summary>Places an unpriced customer-property reward item onto the front counter with stock-page shelving. Returns false if no page can accommodate it.</summary>
    public bool TryPlacePagedCustomerProperty(IGameItem item)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireAccess();
        if (CurrentVisit == null || item?.Lifecycle != ItemLifecycle.Alive || item.IsMounted ||
            item.Components.InventoryHolder != null || item.Components.Possession != null || IsCustomerStock(item) ||
            !Accepts(item, ShopArea.FrontCounter)) return false;
        SetStock(item, null, paged: true);
        bool prior = changing;
        changing = true;
        bool placed = false;
        try
        {
            placed = FrontCounter.PlaceInFirstSpace(item) || FrontCounter.TryShelveOffer(item);
        }
        finally
        {
            changing = prior;
            if (!placed || !FrontCounter.Owns(item)) RemoveStockTitle(item);
        }
        if (!placed || !FrontCounter.Owns(item)) return false;
        ActiveTrade?.UpdateItem(CurrentVisit, item);
        return true;
    }
    /// <summary>Transfers an unpriced customer-property reward item to player ownership and storage.</summary>
    public bool TryClaimCustomerProperty(IGameItem item, long recordedPrice)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireAccess();
        if (CurrentVisit == null || item?.Lifecycle != ItemLifecycle.Alive || ReferenceEquals(item, CommissionWorkpiece) ||
            !IsCustomerStock(item) || IsPricedStock(item)) return false;
        bool prior = changing;
        changing = true;
        try
        {
            if (!FrontCounter.RemoveStock(item) && !Counter.RemoveStock(item)) return false;
            RemoveStockTitle(item);
            if (item.TryGet<IItemAcquisition>(out var acquired)) acquired.RecordPurchase(Math.Max(0, recordedPrice));
            RestoreItem(item, ShopArea.Storage);
        }
        finally
        {
            changing = prior;
        }
        ActiveTrade?.UpdateItem(CurrentVisit, item);
        return true;
    }
    public bool HasCustomerGoods => pricedGoods != 0;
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
    private bool committingTrade => ActiveTrade?.Busy == true;

    public bool PlaceCustomerProperty(IGameItem item) => PlaceCustomerProperty(item, false);

    public bool PlaceCustomerProperty(IGameItem item, bool nearCenter)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireAccess();
        if (CurrentVisit == null || item?.Lifecycle != ItemLifecycle.Alive || item.IsMounted ||
            item.Components.InventoryHolder != null || item.Components.Possession != null || IsCustomerStock(item) ||
            !Accepts(item, ShopArea.FrontCounter)) return false;
        SetStock(item, null);
        bool prior = changing;
        changing = true;
        try
        {
            if (!nearCenter || !PlaceDetached(FrontCounter, item, nearCenter: true))
                FrontCounter.RestoreDetached(item);
        }
        finally
        {
            changing = prior;
            if (!FrontCounter.Owns(item)) RemoveStockTitle(item);
        }
        if (!FrontCounter.Owns(item)) return false;
        ActiveTrade?.UpdateItem(CurrentVisit, item);
        return true;
    }
    public event Action<ShopVisit, TradeReceipt> SaleSettled;
    public event Action<TradeReceipt> ExchangeSettled;
    private IGameItem focusedGoods;

    internal bool ShowingCustomerOffer()
    {
        if (CurrentCustomer?.Trade?.BuysItems != true) return true;
        if (!HasCustomerGoods) return false;
        bool wholesale = CurrentVisit.TryGet<IWholesaleOffer>(out _);
        bool Accepted(IGameItem item) => !wholesale || CurrentVisit.Get<ITradeAbility>().Bid(Player, item, null).HasValue;
        if (focusedGoods != null && Counter.Contains(focusedGoods))
        {
            if (IsCustomerStock(focusedGoods)) return true;
            if (Accepted(focusedGoods)) return false;
        }
        bool offered = false;
        foreach (var placed in Counter.Placed)
        {
            if (IsCustomerStock(placed.Item)) offered = true;
            else if (Accepted(placed.Item)) return false;
        }
        return offered || wholesale;
    }

    private void BeginTrade(ShopVisit visit)
    {
        if (ActiveTrade != null || !visit.TryGet<ITradeAbility>(out _)) return;
        visit.TryGet<ICustomerSaleInspection>(out var inspection);
        bool Inspect(IGameItem item) => inspection != null && item?.Lifecycle == ItemLifecycle.Alive && Counter.Contains(item) && !IsCustomerStock(item) &&
            visit.Get<ITradeAbility>().Bid(Player,item,null).HasValue && inspection.Inspect(this,visit,item);
        var session = new TradeSession(Player, visit, DeliverTrade,
            inspection == null ? null : (buyer,item) => !ReferenceEquals(buyer,visit) || !Inspect(item));
        session.Completed += receipt =>
        {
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
                    VisitNestedProperty(receipt.Item, part =>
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
    public bool CanDiscussTrade => Ending == null && ActiveTrade is { IsClosed: false } && Catalog.VisitInteractive.Value(this) &&
        (!Conversation.IsActive || Conversation.Current.AllowsTrade);
    internal bool TryGetCustomerAsk(IGameItem item, out long? ask, Action<TradePriceLine> explain = null)
    {
        ask = null;
        if (!consigned.TryGetValue(item, out var listed)) return false;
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
    public bool IsCustomerStock(IGameItem item) => item != null && consigned.ContainsKey(item);

    // The refusal applies on admission. Previously offered stock keeps its agreed terms if standing changes.
    private bool AllowsNewOffer(IGameItem item) => Catalog.AllowsNewOffer.Value(this, item);

    private void SetStock(IGameItem item, long? price, bool market = false, int adjustment = 0, ResourceId? reason = null, bool paged = false)
    {
        bool newCustody = !consigned.TryGetValue(item,out var previous);
        if (newCustody) item.Destroyed += StockDestroyed;
        if (previous.HasValue != price.HasValue) pricedGoods += price.HasValue ? 1 : -1;
        consigned[item] = new StockPrice(price, market, adjustment, reason, paged);
        if (newCustody) ItemPossession.Transfer(item, null);
    }

    private bool RemoveStockTitle(IGameItem item)
    {
        if (!consigned.Remove(item,out var previous)) return false;
        if (previous.HasValue) pricedGoods--;
        if (ReferenceEquals(CommissionWorkpiece, item)) CommissionWorkpiece = null;
        item.Destroyed -= StockDestroyed;
        if (item.Lifecycle == ItemLifecycle.Alive && (Counter.Owns(item) || FrontCounter.Owns(item)))
        {
            FrontCounter.ReleaseShelvedOffer(item);
            ItemPossession.Transfer(item, Player.HeldItems);
        }
        if (consigned.Count == 0) FrontCounter.ResetStockPages();
        return true;
    }

    private void StockDestroyed(IGameItem item) => RemoveStockTitle(item);

    private void ClearStockTitles()
    {
        foreach (var item in consigned.Keys) item.Destroyed -= StockDestroyed;
        consigned.Clear();
        pricedGoods = 0;
        CommissionWorkpiece = null;
    }

    /// <summary>Transfer a player-supplied barter payment off the weighing counter and record it for next-day feedback and crime checks.</summary>
    public bool TryAcceptBarterPayment(IGameItem item, long appraisedValue)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireAccess();
        var visit = CurrentVisit;
        if (visit == null || item == null || item.Lifecycle != ItemLifecycle.Alive || IsCustomerStock(item) ||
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
        var receipt = new TradeReceipt(visit, Player, item, appraisedValue, appraisedValue);
        SaleSettled?.Invoke(visit, receipt);
        ActiveTrade?.UpdateItem(visit, item);
        return true;
    }

    /// <summary>Remove and destroy unpriced non-commission customer offers on both trading counters, returning any nested player items first.</summary>
    public void ClearCustomerOffers()
    {
        RequireAccess();
        foreach (var item in consigned.Keys.ToArray())
        {
            if (ReferenceEquals(item, CommissionWorkpiece) || IsPricedStock(item)) continue;
            if (!FrontCounter.RemoveStock(item)) Counter.RemoveStock(item);
            RemoveStockTitle(item);
            ReturnPlayerContents(item);
            item.Destroy();
        }
        ActiveTrade?.UpdateItem(CurrentVisit, null);
    }

    /// <summary>Commit a counter barter by taking distinct player-owned payments from the weighing counter and releasing unpriced customer offers to the player.</summary>
    public bool TryAcceptCounterBarter(IReadOnlyList<IGameItem> payments = null, bool moveToCounter = true)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireServiceAccess();
        var visit = CurrentVisit;
        if (visit == null || !TradingCounterOpen || !CanDiscussTrade) return false;
        if (payments != null && payments.Count > 0)
        {
            var staged = new List<(IGameItem Item, SlotPlacement Origin, long Value)>(payments.Count);
            var seen = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
            for (int i = 0; i < payments.Count; i++)
            {
                var payment = payments[i];
                if (payment == null || payment.Lifecycle != ItemLifecycle.Alive || IsCustomerStock(payment) ||
                    !Counter.Contains(payment) || !ShopGrid.CanLift(payment) || !seen.Add(payment))
                    return false;
                long value = TradeValue.Of(payment);
                if (value < 0) return false;
                staged.Add((payment, Counter.Position(payment), value));
            }
            var exported = new List<(IGameItem Item, SlotPlacement Origin, long Value)>(staged.Count);
            int attempted = 0;
            void RollbackExported()
            {
                for (int r = Math.Min(attempted, staged.Count - 1); r >= 0; r--)
                {
                    var back = staged[r];
                    if (back.Item.Lifecycle == ItemLifecycle.Alive && !Counter.Contains(back.Item) &&
                        !Counter.Place(back.Item, back.Origin.OriginIndex % Counter.Width, back.Origin.OriginIndex / Counter.Width))
                        Counter.KeepPending(back.Item, back.Origin.OriginIndex % Counter.Width, back.Origin.OriginIndex / Counter.Width);
                }
            }
            bool prior = changing;
            changing = true;
            try
            {
                for (int i = 0; i < staged.Count; i++)
                {
                    attempted = i;
                    if (!Counter.Export(staged[i].Item))
                    {
                        RollbackExported();
                        return false;
                    }
                    exported.Add(staged[i]);
                }
            }
            catch
            {
                RollbackExported();
                throw;
            }
            finally { changing = prior; }

            for (int i = 0; i < exported.Count; i++)
            {
                var taken = exported[i];
                ItemPossession.Transfer(taken.Item, null);
                visit.Receive(taken.Item, taken.Value, Day);
                SaleSettled?.Invoke(visit, new TradeReceipt(visit, Player, taken.Item, taken.Value, taken.Value));
                ActiveTrade?.UpdateItem(visit, taken.Item);
            }
            if (CurrentVisit != visit) return false;
        }
        var offered = new List<IGameItem>();
        foreach (var item in consigned.Keys)
            if (item.Lifecycle == ItemLifecycle.Alive && !ReferenceEquals(item, CommissionWorkpiece) && !IsPricedStock(item))
                offered.Add(item);
        for (int i = 0; i < offered.Count; i++)
        {
            var reward = offered[i];
            RemoveStockTitle(reward);
            if (moveToCounter && FrontCounter.Contains(reward))
            {
                var origin = FrontCounter.Position(reward);
                changing = true;
                try
                {
                    if (FrontCounter.Export(reward) && !Counter.PlaceInFirstSpace(reward))
                        if (!FrontCounter.Place(reward, origin.OriginIndex % FrontCounter.Width, origin.OriginIndex / FrontCounter.Width))
                            FrontCounter.RestoreDetached(reward);
                }
                finally { changing = false; }
            }
            ActiveTrade?.UpdateItem(visit, reward);
        }
        return FinishDeal(visit, TradeDirection.PlayerBuys, true);
    }

    /// <summary>Place an item from either counter into the visitor's custody without offering it for sale.</summary>
    public bool TryTakeCustody(IGameItem item)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireAccess();
        if (CurrentVisit == null || item == null || !FrontCounter.Contains(item) && !Counter.Contains(item)) return false;
        SetStock(item, null);
        ActiveTrade?.UpdateItem(CurrentVisit, item);
        return true;
    }

    /// <summary>Return the actual item to the player without a sale or a trade receipt.</summary>
    public bool TryReleaseCustody(IGameItem item)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireAccess();
        if (item == null || !RemoveStockTitle(item)) return false;
        ActiveTrade?.UpdateItem(CurrentVisit, item);
        return true;
    }

    /// <summary>Transfer title to this visitor at an agreed price. A free offer still requires acceptance.</summary>
    public bool TryConsign(IGameItem item, long price, bool applyMarket = false, int adjustmentPercent = 0, ResourceId? adjustmentReason = null)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireAccess();
        if (item == null || price < 0 || ActiveTrade == null || ReferenceEquals(item,CommissionWorkpiece) ||
            !FrontCounter.Contains(item) && !Counter.Contains(item) || !IsPricedStock(item) && !AllowsNewOffer(item)) return false;
        SetStock(item, price, applyMarket, adjustmentPercent, adjustmentReason);
        ActiveTrade.UpdateItem(CurrentVisit, item);
        return true;
    }

    /// <summary>Offer a detached instance. A rejected placement leaves ownership with the caller.</summary>
    public bool OfferCounterItem(IGameItem item, bool queueWhenFull = true)
    {
        RequireAccess();
        if ((ActiveTrade == null && !IsStockingAhead) || item?.Lifecycle != ItemLifecycle.Alive || item.IsMounted ||
            item.Components.InventoryHolder != null || item.Components.Possession != null || IsCustomerStock(item)) return false;
        return OfferDetached(item, null, false, queueWhenFull);
    }

    private bool OfferDetached(IGameItem item, long? fixedPrice, bool nearCenter, bool queueWhenFull)
    {
        using var handoff = ItemPossession.BeginTransfer();
        if (!AllowsNewOffer(item)) return false;
        long price = fixedPrice ?? TradeValue.Of(item);
        if (price < 0) return false;
        SetStock(item, price, fixedPrice == null);
        try
        {
            if (!PlaceDetached(FrontCounter, item, nearCenter))
            {
                var shape = item.Shape;
                if (!queueWhenFull || shape.Grid.GetWidth(shape.Rotation) > FrontCounter.Width ||
                    shape.Grid.GetHeight(shape.Rotation) > FrontCounter.Height) return false;
                FrontCounter.ShelveOffer(item);
            }
            ActiveTrade?.UpdateItem(CurrentVisit, item);
            if (stockOffered != null && CurrentVisit != null && ActiveTrade != null)
            {
                var offer = new ShopStockOffer(this, item);
                try { stockOffered.Publish(offer); }
                finally { offer.Close(); }
            }
            return true;
        }
        finally { if (!FrontCounter.Owns(item)) RemoveStockTitle(item); }
    }

    private IEventChannel<ShopStockOffer> stockOffered;
    public IEventSource<ShopStockOffer> StockOffered
    {
        get
        {
            stockOffered ??= shopEvents.GetEvent<ShopStockOffer>();
            return shopEvents.GetSource<ShopStockOffer>();
        }
    }
    internal bool PurchaseOfferedItem(ShopVisit visit, IGameItem item, long price)
    {
        using var transfer = ItemPossession.BeginTransfer();
        RequireAccess();
        if (price < 0 || Player.Credits < price || visit == null || visit != CurrentVisit || ActiveTrade == null || !IsPricedStock(item) || !FrontCounter.RemoveStock(item)) return false;
        var original = consigned[item];
        RemoveStockTitle(item);
        try
        {
            Counter.RestoreDetached(item);
            Player.AddCredits(-price);
        }
        catch
        {
            if (Counter.Owns(item)) Counter.RemoveStock(item);
            SetStock(item, original.Basis, original.Market, original.Adjustment, original.Reason);
            FrontCounter.RestoreDetached(item);
            throw;
        }
        if (item.TryGet<IItemAcquisition>(out var acquired)) acquired.RecordPurchase(price);
        return true;
    }

    public bool OfferCounterItem(ResourceId id, long price, Action<IGameItem> prepare = null, bool nearCenter = false) =>
        CreateOffer(id, price, prepare, nearCenter);
    public bool OfferCounterItem(ResourceId id) => OfferCounterItem(id, null);
    public bool OfferCounterItem(ResourceId id, Action<IGameItem> prepare, bool nearCenter = false) =>
        CreateOffer(id, null, prepare, nearCenter);

    private bool CreateOffer(ResourceId id, long? price, Action<IGameItem> prepare, bool nearCenter)
    {
        RequireAccess();
        if (price < 0 || (ActiveTrade == null && !IsStockingAhead)) return false;
        var item = factory.Create(id);
        try { prepare?.Invoke(item); return OfferDetached(item, price, nearCenter, true); }
        finally { if (!item.IsHeld() && item.Lifecycle == ItemLifecycle.Alive) item.Destroy(); }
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
        if (ReferenceEquals(item, CommissionWorkpiece)) return Counter.Contains(item) || FrontCounter.Contains(item);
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
        if (direction == TradeDirection.PlayerBuys) return ask == trade.Price && RemoveStockTitle(item);
        if (ReferenceEquals(item, CommissionWorkpiece)) return TryReleaseCommissionWorkpiece(out _);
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
        WithdrawStock();
        KeepVisitorPurchases();
    }

    internal void WithdrawStock()
    {
        foreach (var item in consigned.Keys.ToArray())
        {
            if (!FrontCounter.RemoveStock(item)) Counter.RemoveStock(item);
            RemoveStockTitle(item);
            ReturnPlayerContents(item);
            item.Destroy();
        }
        FrontCounter.ResetStockPages();
    }

    private void ReturnPlayerContents(IGameItem root)
    {
        List<IGameItem> retained = null;
        VisitNestedProperty(root, part =>
        {
            if (!Player.HeldItems.Contains(part)) return false;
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
            else if (holder is IItemSlotTransfer transfer && part.Slots()?.TryGetPlacement(part, out var at) == true &&
                transfer.TryExportItem(at.MainIndex, out var removed)) RestoreItem(removed);
        }
    }

    // Used at snapshot and custody boundaries. Returning true consumes an entire ownership subtree.
    private static void VisitNestedProperty(IGameItem root, Func<IGameItem,bool> consume)
    {
        if (root.Components.Contents is { } contents)
            foreach (var child in contents.PhysicalChildren)
                if (!consume(child)) VisitNestedProperty(child,consume);
        if (root.TryGet<IUnplacedItemContents>(out var reserve))
            foreach (var child in reserve.UnplacedItems)
                if (!consume(child)) VisitNestedProperty(child,consume);
    }

    private JArray WriteStock(IReadOnlyList<IGameItem> items, IItemFactory snapshot)
    {
        if (consigned.Count == 0) return null;
        var offers = new JArray();
        for (int i = 0; i < items.Count; i++)
            if (consigned.TryGetValue(items[i], out var price))
            {
                var row = new JArray(i, price.HasValue ? new JValue(price.Basis.Value) : JValue.CreateNull(),
                    ReferenceEquals(items[i], CommissionWorkpiece), price.Market, price.Adjustment);
                JArray retained = null;
                VisitNestedProperty(items[i], child =>
                {
                    if (!Player.HeldItems.Contains(child)) return false;
                    (retained ??= new()).Add(snapshot.WriteReference(child));
                    return true;
                });
                if (retained != null) row.Add(retained);
                if (price.Reason is { } reason) row.Add(reason.FullId);
                offers.Add(row);
            }
        return offers.Count == 0 ? null : offers;
    }

    private void ReadStock(IReadOnlyList<IGameItem> items, JArray offers, IItemFactory snapshot)
    {
        foreach (var entry in offers)
        {
            if (entry is not JArray row || row.Count < 5 || row.Count > 7 || row.Count == 6 && row[5] is not JArray && row[5].Type != JTokenType.String ||
                row.Count == 7 && (row[5] is not JArray || row[6].Type != JTokenType.String) ||
                row[4].Type != JTokenType.Integer || row[2].Type != JTokenType.Boolean || row[3].Type != JTokenType.Boolean || row[0].Type != JTokenType.Integer ||
                row[1].Type != JTokenType.Integer && row[1].Type != JTokenType.Null)
                throw new ArgumentException("Invalid shop stock record.");
            int index = (int)row[0];
            long? price = (long?)row[1];
            if ((uint)index >= (uint)items.Count || price < 0) throw new ArgumentException("Invalid stock index or price.");
            if (IsCustomerStock(items[index])) throw new ArgumentException("Duplicate shop stock record.");
            if ((bool)row[2])
            {
                if (row[2].Type != JTokenType.Boolean || !(bool)row[2] || price.HasValue || CommissionWorkpiece != null)
                    throw new ArgumentException("Invalid commission workpiece.");
                CommissionWorkpiece = items[index];
            }
            int adjustment = (int)row[4];
            if (!price.HasValue && ((bool)row[3] || adjustment != 0)) throw new ArgumentException("An unpriced item cannot have a market quote.");
            ResourceId? reason = row.Last.Type == JTokenType.String ? ResourceId.Parse((string)row.Last) : null;
            SetStock(items[index], price, (bool)row[3], adjustment, reason);
            if (row.Count >= 6 && row[5] is JArray)
            {
                var retained = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
                foreach (var token in (JArray)row[5])
                    if (snapshot.ReadReference(token)?.Target is not { } part || !retained.Add(part))
                        throw new ArgumentException("Invalid retained property reference.");
                VisitNestedProperty(items[index],child =>
                {
                    if (!retained.Remove(child)) return false;
                    ItemPossession.Transfer(child,Player.HeldItems);
                    return true;
                });
                if (retained.Count != 0) throw new ArgumentException("Retained property must belong to this stock record.");
            }
        }
    }
}
