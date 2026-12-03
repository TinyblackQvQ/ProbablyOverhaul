using ProbablyOverhaul.Components;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

public interface ICustomerFaction : IComponent
{
    ResourceId Faction { get; }
    /// <summary>The standing affected by this visitor, or null for an affiliation without reputation.</summary>
    ReputationStanding GetStanding(Player player);
}

public interface ITradeReputation : IComponent
{
    void OnCompleted(Player player, TradeReceipt trade);
}

public interface ITradeStandingForecast : IComponent
{
    (double Multiplier,double PerThousand) Estimate(Player player, IBargaining terms, TradeDirection direction, BargainOffer? offer, int percent);
}
