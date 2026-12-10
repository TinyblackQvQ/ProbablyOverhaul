using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Trading;

public readonly struct TradeReceipt
{
    public IComponentHost Buyer { get; }
    public IComponentHost Seller { get; }
    public IGameItem Item { get; }
    public long Price { get; }
    public long QuotedPrice { get; }
    internal TradeReceipt(IComponentHost buyer, IComponentHost seller, IGameItem item, long price, long? quotedPrice = null)
    { Buyer = buyer; Seller = seller; Item = item; Price = price; QuotedPrice = quotedPrice ?? price; }
}

/// <summary>Undo a participant's local change if delivery fails. Notify observers after both parties and the venue commit.</summary>
public readonly struct TradeChange
{
    internal readonly Action Undo, Notify;
    public TradeChange(Action undo, Action notify = null) { Undo = undo; Notify = notify; }
}

public interface INotForResale : IItemComponent { }
internal sealed class NotForResale : INotForResale, ISharableComponent
{
    internal static readonly NotForResale Instance = new();
}

public interface ITradeAbility : IComponent
{
    long? Funds { get; }
    long? Bid(IComponentHost seller, IGameItem item, long? askingPrice);
    bool CanSell(TradeReceipt trade);
    // On failure an implementation leaves its own state intact. Successful writes return their undo operation.
    TradeChange Buy(TradeReceipt trade);
    TradeChange Sell(TradeReceipt trade);
    IEventSource<TradeReceipt> Purchased { get; }
    IEventSource<TradeReceipt> Sold { get; }
}

/// <summary>Optional on the active trading ability when negotiated prices may change its spending limit.</summary>
public interface INegotiableBudget : ITradeAbility
{
    bool TryAdjustBudget(int percentChange);
}

/// <summary>Optionally explains the same bid while computing it. Each line carries the localized source and its monetary or percentage contribution.</summary>
public interface IExplainedBid : ITradeAbility
{
    long? Bid(IComponentHost seller, IGameItem item, long? askingPrice, Action<TradePriceLine> explain);
}

public abstract class TradeAbility : ITradeAbility
{
    public abstract long? Funds { get; }
    public virtual long? Bid(IComponentHost seller, IGameItem item, long? askingPrice) => askingPrice;
    public virtual bool CanSell(TradeReceipt trade) => true;
    private EventBus.EventChannel<TradeReceipt> purchases, sales;
    public IEventSource<TradeReceipt> Purchased => purchases ??= new(exception => throw exception);
    public IEventSource<TradeReceipt> Sold => sales ??= new(exception => throw exception);
    protected abstract Action ApplyPurchase(TradeReceipt trade);
    protected abstract Action ApplySale(TradeReceipt trade);
    public TradeChange Buy(TradeReceipt trade) => new(ApplyPurchase(trade), purchases == null ? null : () => purchases.Publish(trade));
    public TradeChange Sell(TradeReceipt trade) => new(ApplySale(trade), sales == null ? null : () => sales.Publish(trade));
}

/// <summary>One interaction. The venue supplies physical delivery and can reject stale or inaccessible goods.</summary>
public sealed partial class TradeSession
{
    public IComponentHost First { get; private set; }
    public IComponentHost Second { get; private set; }
    public bool IsClosed { get; private set; }
    public event Action<IComponentHost, IGameItem> ItemChanged;
    public event Action<TradeReceipt> Completed;
    public event Action Closed;
    internal bool Busy { get; private set; }
    private Func<TradeReceipt, bool> Deliver { get; set; }
    private Func<IComponentHost, IGameItem, bool> PreparePurchase { get; set; }
    /// <param name="preparePurchase">Optional venue check at the point of purchase, before anyone is charged. Returning false interrupts this attempt.</param>
    public TradeSession(IComponentHost first, IComponentHost second, Func<TradeReceipt, bool> deliver, Func<IComponentHost, IGameItem, bool> preparePurchase = null)
    {
        First = first ?? throw new ArgumentNullException(nameof(first));
        Second = second ?? throw new ArgumentNullException(nameof(second));
        if (ReferenceEquals(first, second)) throw new ArgumentException("Expected distinct trading partners.");
        Deliver = deliver ?? throw new ArgumentNullException(nameof(deliver));
        PreparePurchase = preparePurchase;
    }
    public void UpdateItem(IComponentHost actor, IGameItem item)
    {
        if (IsClosed) return;
        if (!ReferenceEquals(actor, First) && !ReferenceEquals(actor, Second)) throw new ArgumentException("Expected a participant.", nameof(actor));
        ItemChanged?.Invoke(actor, item);
    }
    private void Finish(TradeReceipt trade) => Completed?.Invoke(trade);
    public void Close()
    {
        if (IsClosed) return;
        IsClosed = true;
        try { Closed?.Invoke(); }
        finally
        {
            Closed = null; ItemChanged = null; Completed = null;
            First = null; Second = null; Deliver = null; PreparePurchase = null;
        }
    }

    // A single bill for several physical items. The venue transfers all titles together, after both participants accept.
    internal bool TryBuyLot(IReadOnlyList<TradeReceipt> receipts, Func<bool> deliver)
    {
        if (IsClosed || Busy || receipts.Count == 0) return false;
        var changes = new List<TradeChange>(receipts.Count * 2);
        bool delivered = false;
        Exception transactionError = null;
        Busy = true;
        try
        {
            foreach (var line in receipts)
            {
                if (PreparePurchase?.Invoke(line.Buyer,line.Item) == false ||
                    !Quote(line.Buyer, line.Item, line.Price, false, out var checkedLine, out var buyer, out var seller) ||
                    !ReferenceEquals(checkedLine.Seller, line.Seller)) return false;
                changes.Add(buyer.Buy(line));
                changes.Add(seller.Sell(line));
            }
            delivered = !IsClosed && deliver();
            if (!delivered) return false;
            List<Exception> errors = null;
            for (int i = 0; i < receipts.Count; i++)
            {
                try { Finish(receipts[i]); } catch (Exception e) { (errors ??= new()).Add(e); }
                try { changes[2 * i].Notify?.Invoke(); } catch (Exception e) { (errors ??= new()).Add(e); }
                try { changes[2 * i + 1].Notify?.Invoke(); } catch (Exception e) { (errors ??= new()).Add(e); }
            }
            if (errors != null) throw new AggregateException(errors);
            return true;
        }
        catch (Exception error) when (!delivered)
        {
            transactionError = error;
            throw;
        }
        finally
        {
            try
            {
                if (!delivered)
                {
                    List<Exception> errors = null;
                    for (int i = changes.Count - 1; i >= 0; i--)
                        try { changes[i].Undo?.Invoke(); }
                        catch (Exception error) { (errors ??= new()).Add(error); }
                    if (errors != null)
                    {
                        if (transactionError != null) errors.Insert(0, transactionError);
                        throw new AggregateException("Wholesale transaction rollback did not complete cleanly.", errors);
                    }
                }
            }
            finally { Busy = false; }
        }
    }

    public bool TryQuote(IComponentHost buyer, IGameItem item, long? ask,
        bool acceptRemainingFunds, out TradeReceipt trade) =>
        TryQuote(buyer,item,ask,acceptRemainingFunds,out trade,null);

    public bool TryQuote(IComponentHost buyer, IGameItem item, long? ask,
        bool acceptRemainingFunds, out TradeReceipt trade, Action<TradePriceLine> explain) =>
        Quote(buyer, item, ask, acceptRemainingFunds, out trade, out _, out _, explain);

    private bool Quote(IComponentHost buyer, IGameItem item, long? ask,
        bool acceptRemainingFunds, out TradeReceipt trade, out ITradeAbility purchasing, out ITradeAbility selling, Action<TradePriceLine> explain = null)
    {
        trade = default;
        purchasing = selling = null;
        if (IsClosed || item?.Lifecycle != ItemLifecycle.Alive) return false;
        var seller = ReferenceEquals(buyer, First) ? Second :
            ReferenceEquals(buyer, Second) ? First : null;
        if (seller == null || !buyer.TryGet(out purchasing) || !seller.TryGet(out selling)) return false;
        var bid = explain != null && purchasing is IExplainedBid detailed ? detailed.Bid(seller,item,ask,explain) : purchasing.Bid(seller,item,ask);
        if (ask < 0 || !bid.HasValue || bid < 0 || ask.HasValue && bid < ask) return false;
        long price = ask ?? bid.Value;
        if (purchasing.Funds is long available && price > available)
        {
            if (!acceptRemainingFunds || ask.HasValue || available < 0) return false;
            price = available;
        }
        trade = new TradeReceipt(buyer, seller, item, price, ask ?? bid.Value);
        return selling.CanSell(trade) && !IsClosed;
    }

    public bool TryTrade(IComponentHost buyer, IGameItem item, long? ask,
        bool acceptRemainingFunds = false, long? expectedPrice = null)
    {
        if (Busy || IsClosed) return false;
        Busy = true;
        try
        {
            if (PreparePurchase?.Invoke(buyer,item) == false ||
                !Quote(buyer, item, ask, acceptRemainingFunds, out var trade, out var buying, out var selling) ||
                expectedPrice.HasValue && expectedPrice != trade.Price) return false;
            var purchase = buying.Buy(trade);
            TradeChange sale = default;
            bool delivered = false;
            try
            {
                sale = selling.Sell(trade);
                delivered = !IsClosed && Deliver(trade);
            }
            finally
            {
                if (!delivered)
                    try { sale.Undo?.Invoke(); } finally { purchase.Undo?.Invoke(); }
            }
            if (!delivered) return false;
            try { Finish(trade); }
            finally
            {
                try { purchase.Notify?.Invoke(); } finally { sale.Notify?.Invoke(); }
            }
            return true;
        }
        finally { Busy = false; }
    }
}
