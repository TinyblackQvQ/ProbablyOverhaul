using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

/// <summary>Positive percentages discount the lot. Negative percentages charge a premium.</summary>
public interface IWholesaleOffer : IComponent { int DiscountPercent { get; } }
public class WholesaleOffer : IWholesaleOffer
{
    public int DiscountPercent { get; }
    public WholesaleOffer(int discountPercent) => DiscountPercent = discountPercent <= 100
        ? discountPercent : throw new ArgumentOutOfRangeException(nameof(discountPercent));
}

public class WholesaleQuote
{
    internal readonly TradeSession Session;
    internal readonly List<(IGameItem Item, long Ask, long Price)> Lines = new();
    public int DiscountPercent { get; }
    public long Price { get; internal set; }
    internal bool WeighedOnly { get; }
    public int Count => Lines.Count;
    internal WholesaleQuote(TradeSession session, int discount, bool weighedOnly)
    { Session = session; DiscountPercent = discount; WeighedOnly = weighedOnly; }
}

public sealed partial class ShopCounterTrade
{
    public WholesaleQuote QuoteWholesale() => QuoteGoods(false);
    public WholesaleQuote QuoteWeighedPurchase() => QuoteGoods(true);

    private WholesaleQuote QuoteGoods(bool weighedOnly)
    {
        shop.RequireServiceAccess();
        if (!CanDiscussTrade || !shop.Get<ShopTravel>().TradingCounterOpen) return null;
        int discount = 0;
        if (!weighedOnly)
        {
            if (!shop.CurrentVisit.TryGet<IWholesaleOffer>(out var terms)) return null;
            discount = terms.DiscountPercent;
        }
        if (discount > 100) return null;
        var quote = new WholesaleQuote(shop.ActiveTrade, discount, weighedOnly);
        decimal subtotal = 0;
        foreach (var entry in shop.CurrentVisit.Get<VisitTradeStock>().Entries)
        {
            if (!entry.Value.Basis.HasValue || weighedOnly && !shop.Counter.Contains(entry.Key)) continue;
            TryGetCustomerAsk(entry.Key, out var adjusted);
            subtotal += adjusted.Value;
            decimal total = subtotal - decimal.Truncate(subtotal * discount / 100);
            if (total > long.MaxValue) return null;
            // Apportion the rounding credit so receipts add up to the single discounted bill.
            quote.Lines.Add((entry.Key, adjusted.Value, (long)total - quote.Price));
            quote.Price = (long)total;
        }
        return quote.Count == 0 ? null : quote;
    }

    public bool TryBuyWholesale(WholesaleQuote quote) => quote != null && !quote.WeighedOnly && TryBuyQuotedGoods(quote);
    public bool TryBuyWeighed(WholesaleQuote quote) => quote != null && quote.WeighedOnly && TryBuyQuotedGoods(quote);

    private bool TryBuyQuotedGoods(WholesaleQuote quote)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        shop.RequireServiceAccess();
        if (quote == null || !ReferenceEquals(shop.ActiveTrade, quote.Session) || !StillOffered()) return false;
        var receipts = new TradeReceipt[quote.Count];
        for (int i = 0; i < receipts.Length; i++)
        {
            var line = quote.Lines[i];
            receipts[i] = new TradeReceipt(shop.Player, shop.CurrentVisit, line.Item, line.Price);
        }
        return FinishDeal(shop.CurrentVisit, TradeDirection.PlayerBuys, shop.ActiveTrade.TryBuyLot(receipts, () =>
        {
            if (!StillOffered()) return false;
            var stock = shop.CurrentVisit.Get<VisitTradeStock>();
            foreach (var line in quote.Lines) stock.Release(line.Item);
            // The first receipt observer can inspect every item in the committed lot.
            foreach (var line in quote.Lines) line.Item.TransferOwnership(shop.Player.OwnerId);
            return true;
        }));

        bool StillOffered()
        {
            if (!CanDiscussTrade || !shop.Get<ShopTravel>().TradingCounterOpen) return false;
            if (!quote.WeighedOnly && (!shop.CurrentVisit.TryGet<IWholesaleOffer>(out var terms) || terms.DiscountPercent != quote.DiscountPercent)) return false;
            int count = 0;
            foreach (var offer in shop.CurrentVisit.Get<VisitTradeStock>().Entries)
                if (offer.Value.Basis.HasValue && (!quote.WeighedOnly || shop.Counter.Contains(offer.Key))) count++;
            if (count != quote.Count) return false;
            foreach (var line in quote.Lines)
                if (!TryGetCustomerAsk(line.Item, out var price) || price != line.Ask || quote.WeighedOnly && !shop.Counter.Contains(line.Item)) return false;
            return true;
        }
    }
}
