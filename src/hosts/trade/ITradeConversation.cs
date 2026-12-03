using ProbablyOverhaul.Components;
using ProbablyOverhaul.Dialogue;

namespace ProbablyOverhaul.Shop;

public interface ITradeConversation : IComponent
{
    void Accepted(ShopSession shop, TradeDirection direction);
    void Resume(ShopSession shop);
}
