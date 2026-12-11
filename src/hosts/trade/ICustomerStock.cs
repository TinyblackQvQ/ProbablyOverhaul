using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Offers goods for one visit. A replacement uses the same VisitTradeStock and physical counters.</summary>
public interface ICustomerStock : IComponent
{
    public static ICustomerStock Find(ShopVisit visit) => visit?.TryGet<ICustomerStock>(out var stock) == true ? stock : null;

    bool TryOffer(IGameItem item, bool queueWhenFull = true);
    bool TryOffer(ResourceId id, Action<IGameItem> prepare = null, bool nearCenter = false);
    bool TryOffer(ResourceId id, long price, Action<IGameItem> prepare = null, bool nearCenter = false);
}
