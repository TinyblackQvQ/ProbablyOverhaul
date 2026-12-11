using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

/// <summary>Places a priced offer on the active counter and publishes the purchase opportunity.
/// The active visit supplies the stock ledger, including when a mod supplies its own implementation.</summary>
public static class CounterStockPlacement
{
    public static bool TryOffer(ShopSession shop, ShopVisit visit, IGameItem item, long? fixedPrice = null,
        bool nearCenter = false, bool queueWhenFull = true)
    {
        if (shop == null) throw new ArgumentNullException(nameof(shop));
        shop.RequireAccess();
        var trade = shop.ActiveTrade;
        var stock = VisitTradeStock.Find(visit);
        bool Active() => stock != null && trade is { IsClosed: false } && ReferenceEquals(trade.Second, visit) &&
            ReferenceEquals(shop.ActiveTrade, trade) && ReferenceEquals(shop.CurrentVisit, visit) &&
            ReferenceEquals(VisitTradeStock.Find(visit), stock);
        if (!Active() || item?.Lifecycle != ItemLifecycle.Alive || item.IsMounted || item.IsHeld() ||
            item.Components.Possession != null || stock.Entries.ContainsKey(item)) return false;
        using var handoff = ItemPossession.BeginTransfer();
        if (!shop.Catalog.AllowsNewOffer.Value(shop, item)) return false;
        long price = fixedPrice ?? TradeValue.Of(item);
        if (price < 0 || !Active() || item.IsHeld() || item.Lifecycle != ItemLifecycle.Alive) return false;
        var counter = shop.FrontCounter;
        void Place()
        {
            if (!ShopSession.PlaceDetached(counter, item, nearCenter))
            {
                var shape = item.Shape;
                if (!queueWhenFull || shape.Grid.GetWidth(shape.Rotation) > counter.Width ||
                    shape.Grid.GetHeight(shape.Rotation) > counter.Height) return;
                counter.ShelveOffer(item);
            }
        }
        if (!stock.TryReceive(item, new CustomerStockTerms(price, fixedPrice == null), Place)) return false;
        if (!Active()) return true;
        trade.UpdateItem(visit, item);
        if (Active() && stock.Entries.ContainsKey(item))
        {
            var offer = new ShopStockOffer(shop, item);
            try { shop.Events.Publish(offer); }
            finally { offer.Close(); }
        }
        return true;
    }
}
