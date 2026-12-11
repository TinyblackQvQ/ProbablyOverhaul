using ProbablyOverhaul.Players;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

/// <summary>A purchase opportunity valid during the synchronous offer notification.</summary>
public sealed class ShopStockOffer
{
    private ShopSession shop;
    public IGameItem Item { get; }
    public ShopVisit Visit { get; }
    internal ShopStockOffer(ShopSession shop, IGameItem item) { this.shop = shop; Visit = shop.CurrentVisit; Item = item; }
    internal void Close() => shop = null;

    public bool TryPurchase(long agreedPrice)
    {
        if (shop == null) return false;
        using var transfer = ItemPossession.BeginTransfer();
        shop.RequireAccess();
        var stock = VisitTradeStock.Find(Visit);
        if (agreedPrice < 0 || shop.Player.Get<IPlayerWallet>().Balance < agreedPrice || Visit != shop.CurrentVisit || shop.ActiveTrade is not { IsClosed: false } ||
            stock?.Entries.TryGetValue(Item, out var original) != true || !original.Basis.HasValue ||
            !shop.FrontCounter.RemoveStock(Item)) return false;
        stock.Release(Item);
        try
        {
            shop.Counter.RestoreDetached(Item);
            shop.Player.Get<IPlayerWallet>().Add(-agreedPrice);
        }
        catch
        {
            if (shop.Counter.Owns(Item)) shop.Counter.RemoveStock(Item);
            stock.TryReceive(Item, original, () => shop.FrontCounter.RestoreDetached(Item));
            throw;
        }
        Item.TransferOwnership(shop.Player.OwnerId);
        if (Item.TryGet<IItemAcquisition>(out var acquired)) acquired.RecordPurchase(agreedPrice);
        return true;
    }
}
