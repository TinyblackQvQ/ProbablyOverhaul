using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Shop;

public interface ICounterDismissal : IComponent
{
    bool Intercept(ShopSession shop, ShopVisit visitor);
}
