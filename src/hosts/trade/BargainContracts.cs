using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Trading;

public enum BargainOffer { Discount, Markup, BuyingMarkup, BuyingDiscount, Blackmail, Threaten }
public interface IBargainDialogue
{
    void Resume();
}

public interface IVisitPressure : IComponent
{
    bool Coerced { get; }
    bool Threatened { get; }
}
public interface IBargainForecast : IComponent
{
    bool Offered(BargainOffer offer);
    (int Accept, int Leave) Odds(BargainOffer offer, int percent);
    double PreviewReputation(TradeDirection direction, double initial, BargainOffer offer, int percent);
}
public interface IBargaining : IComponent
{
    bool CanOffer(BargainOffer offer);
    bool Propose(BargainOffer offer, int percent);
    decimal PriceFactor(TradeDirection direction, Action<TradePriceLine> explain = null);
    double ReputationFactor(TradeDirection direction, double initial);
}

public sealed partial class TradeSession
{
    public bool TryBargain(IComponentHost participant, BargainOffer offer, int percent)
    {
        if (IsClosed || Busy ||
            !(ReferenceEquals(First,participant) || ReferenceEquals(Second,participant)) ||
            !participant.TryGet<IBargaining>(out var ability)) return false;
        Busy = true;
        try { return ability.Propose(offer,percent); }
        finally { Busy = false; }
    }
}
