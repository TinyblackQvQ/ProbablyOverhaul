using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal sealed class VanillaBarterDelivery : ICounterBarterDelivery
{
    public bool MoveToInventory(ShopSession shop, IGameItem item) => EmporiumOption.MoveBoughtItemsToInventory;
}
