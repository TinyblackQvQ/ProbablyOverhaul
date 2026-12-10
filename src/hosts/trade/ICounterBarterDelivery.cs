using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

/// <summary>Shop policy for moving newly purchased front-counter barter items to the player's inventory.</summary>
public interface ICounterBarterDelivery : IComponent
{
    /// <summary>Prefer shop storage at home or the ground on an outing. A full destination leaves the item at the counter.</summary>
    bool MoveToInventory(ShopSession shop, IGameItem item);
}
