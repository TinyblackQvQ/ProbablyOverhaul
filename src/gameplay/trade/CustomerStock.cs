using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Default offer behavior for a visit. Its counter goods live in VisitTradeStock.</summary>
public class CustomerStock : ICustomerStock
{
    private readonly ShopSession shop;
    private readonly ShopVisit visit;

    public CustomerStock(ShopSession shop, ShopVisit visit)
    {
        this.shop = shop ?? throw new ArgumentNullException(nameof(shop));
        this.visit = visit ?? throw new ArgumentNullException(nameof(visit));
    }

    private bool Active => ReferenceEquals(shop.CurrentVisit, visit) && shop.ActiveTrade is { IsClosed: false } &&
        visit.TryGet<ICustomerStock>(out var active) && ReferenceEquals(active, this);

    public virtual bool TryOffer(IGameItem item, bool queueWhenFull = true) =>
        Offer(item, null, false, queueWhenFull);

    public bool TryOffer(ResourceId id, Action<IGameItem> prepare = null, bool nearCenter = false) =>
        CreateOffer(id, null, prepare, nearCenter);

    public bool TryOffer(ResourceId id, long price, Action<IGameItem> prepare = null, bool nearCenter = false) =>
        CreateOffer(id, price, prepare, nearCenter);

    private bool CreateOffer(ResourceId id, long? price, Action<IGameItem> prepare, bool nearCenter)
    {
        shop.RequireAccess();
        if (price < 0 || !Active) return false;
        var item = shop.ItemFactory.Create(id);
        try
        {
            prepare?.Invoke(item);
            return Offer(item, price, nearCenter, true);
        }
        finally { if (!item.IsHeld() && item.Lifecycle == ItemLifecycle.Alive) item.Destroy(); }
    }

    protected virtual bool Offer(IGameItem item, long? fixedPrice, bool nearCenter, bool queueWhenFull) =>
        Active && CounterStockPlacement.TryOffer(shop, visit, item, fixedPrice, nearCenter, queueWhenFull);
}
