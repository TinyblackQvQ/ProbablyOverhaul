using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

/// <summary>Installed on a buyer. Called when the player offers an accepted item on the weighing counter and before payment.
/// Return true if inspection changed the offer and this sale must be reconsidered.</summary>
public interface ICustomerSaleInspection : IComponent
{
    bool Inspect(ShopSession shop, ShopVisit buyer, IGameItem offer);
    void Resume(ShopSession shop, ShopVisit buyer);
}
