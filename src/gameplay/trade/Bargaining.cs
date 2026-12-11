using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Trading;

public readonly struct BargainCanOfferContext
{
    public CustomerBargaining Bargaining { get; }
    public BargainOffer Offer { get; }
    public bool AllowedByDefault { get; }

    public BargainCanOfferContext(CustomerBargaining bargaining, BargainOffer offer, bool allowedByDefault)
    {
        Bargaining = bargaining;
        Offer = offer;
        AllowedByDefault = allowedByDefault;
    }
}

public readonly struct BargainOddsContext
{
    public CustomerBargaining Bargaining { get; }
    public BargainOffer Offer { get; }
    public int Percent { get; }

    public BargainOddsContext(CustomerBargaining bargaining, BargainOffer offer, int percent)
    {
        Bargaining = bargaining;
        Offer = offer;
        Percent = percent;
    }
}

public readonly struct BargainPriceFactorContext
{
    public CustomerBargaining Bargaining { get; }
    public TradeDirection Direction { get; }
    public decimal DefaultFactor { get; }

    public BargainPriceFactorContext(CustomerBargaining bargaining, TradeDirection direction, decimal defaultFactor)
    {
        Bargaining = bargaining;
        Direction = direction;
        DefaultFactor = defaultFactor;
    }
}

public sealed class BargainingRulesDefinition : FunctionDefinition
{
    public static readonly ResourceId DefaultId = ResourceId.Parse("ps::bargaining_rules/default");

    public HandlerSlot<Func<BargainCanOfferContext, bool>> CanOfferHandler { get; }
    public HandlerSlot<Func<BargainOddsContext, (int Accept, int Leave)>> OddsHandler { get; }
    public HandlerSlot<Func<BargainPriceFactorContext, decimal>> PriceFactorHandler { get; }

    public BargainingRulesDefinition(ResourceId id) : base(id)
    {
        CanOfferHandler = DefineFunction<Func<BargainCanOfferContext, bool>>(
            static ctx => ctx.AllowedByDefault, "bargaining/can_offer");
        OddsHandler = DefineFunction<Func<BargainOddsContext, (int Accept, int Leave)>>(
            static ctx => ctx.Bargaining.ComputeDefaultOdds(ctx.Offer, ctx.Percent), "bargaining/odds");
        PriceFactorHandler = DefineFunction<Func<BargainPriceFactorContext, decimal>>(
            static ctx => ctx.DefaultFactor, "bargaining/price_factor");
    }
}

/// <summary>Per-visit negotiated terms. Serialized percentages and spent offers survive reloading a visit.</summary>
public class CustomerBargaining : IBargaining, IBargainForecast, IVisitPressure, IBargainDialogue
{
    private readonly ShopSession shop;
    private readonly ShopVisit visit;
    private readonly CustomerTrade terms;
    private readonly BargainingRulesDefinition rules;
    private JObject Data => (JObject)(visit.Data["bargain"] ??= new JObject());

    public ShopSession Shop => shop;
    public ShopVisit Visit => visit;
    public CustomerTrade Terms => terms;

    public CustomerBargaining(ShopSession shop, ShopVisit visit, CustomerTrade terms, BargainingRulesDefinition rules = null)
    {
        this.shop = shop;
        this.visit = visit;
        this.terms = terms;
        this.rules = rules;
    }

    private bool IsEventVisitor => terms.EventVisitor || visit.Attraction is { Kind: "market_event" };
    public bool Offered(BargainOffer offer) => Used(offer);
    public bool Threatened => Used(BargainOffer.Threaten);
    public bool Coerced => Threatened || Used(BargainOffer.Blackmail);
    private bool Used(BargainOffer offer) => (visit.Data["bargain"] as JObject)?[offer.ToString()] != null;
    private int Applied(BargainOffer offer) => (int?)visit.Data["bargain"]?[offer.ToString()] ?? 0;

    public virtual bool CanOffer(BargainOffer offer)
    {
        bool allowed = false;
        if (!(shop.Player.Get<PlayerProperties>().TryGet(ShopPlayerProperties.AllowsNegotiation, out bool propAllowed) && !propAllowed) &&
            !shop.Get<ShopTravel>().IsOutside && shop.CurrentVisit == visit && shop.Get<ShopCounterTrade>().CanDiscussTrade &&
            shop.CurrentCustomer.BargainingEligibility.Value(visit, terms) &&
            shop.Player.Get<StoryFlags>().Get<bool>("tutorial.bargainingIntroduced"))
        {
            bool pressured = Coerced;
            bool officer = visit.TryGet<ICustomerIdentity>(out var identity) && identity.IsSecurityOfficer;
            allowed = offer switch
            {
                BargainOffer.Discount or BargainOffer.Markup => terms.BuysItems && !Used(BargainOffer.Discount) && !Used(BargainOffer.Markup) && (offer == BargainOffer.Markup || !pressured),
                BargainOffer.BuyingDiscount or BargainOffer.BuyingMarkup => (VisitTradeStock.Find(shop.CurrentVisit)?.HasPricedGoods == true) && !Used(BargainOffer.BuyingDiscount) && !Used(BargainOffer.BuyingMarkup) && (offer == BargainOffer.BuyingDiscount || !pressured),
                BargainOffer.Blackmail => (terms.BuysItems || (VisitTradeStock.Find(shop.CurrentVisit)?.HasPricedGoods == true)) && !officer && !Used(offer),
                BargainOffer.Threaten => (terms.BuysItems || (VisitTradeStock.Find(shop.CurrentVisit)?.HasPricedGoods == true)) && !officer && !Used(offer) && shop.Player.Get<StoryFlags>().Get<bool>(ShopStoryContent.AugIntroduced),
                _ => false
            };
        }
        return rules != null
            ? rules.CanOfferHandler.Value(new BargainCanOfferContext(this, offer, allowed))
            : allowed;
    }

    public virtual decimal PriceFactor(TradeDirection direction, Action<TradePriceLine> explain = null)
    {
        bool buying = direction == TradeDirection.PlayerBuys;
        int adjustment = buying ? Applied(BargainOffer.BuyingMarkup) - Applied(BargainOffer.BuyingDiscount) : Applied(BargainOffer.Markup) - Applied(BargainOffer.Discount);
        int sign = buying ? -1 : 1;
        int blackmail = sign * Applied(BargainOffer.Blackmail), threat = sign * Applied(BargainOffer.Threaten);
        var label = buying ? (adjustment < 0 ? TradePriceReasons.BuyingDiscount : TradePriceReasons.BuyingMarkup) :
            (adjustment < 0 ? TradePriceReasons.BargainDiscount : TradePriceReasons.BargainMarkup);
        TradeQuoteText.Percent(explain, label, adjustment);
        TradeQuoteText.Percent(explain, TradePriceReasons.Blackmail, blackmail);
        TradeQuoteText.Percent(explain, TradePriceReasons.Threat, threat);
        decimal factor = (1 + adjustment / 100m) * (1 + blackmail / 100m) * (1 + threat / 100m);
        return rules != null
            ? rules.PriceFactorHandler.Value(new BargainPriceFactorContext(this, direction, factor))
            : factor;
    }

    public double ReputationFactor(TradeDirection direction, double initial) => Reputation(direction,initial,null,0);
    public double PreviewReputation(TradeDirection direction, double initial, BargainOffer offer, int percent) =>
        Reputation(direction,initial,CanOffer(offer) ? offer : null,percent);
    private double Reputation(TradeDirection direction, double initial, BargainOffer? preview, int percent)
    {
        int Value(BargainOffer which) => which == preview ? percent : Applied(which);
        if (Value(BargainOffer.Threaten) > 0) return 0;
        int bad = Value(direction == TradeDirection.PlayerBuys ? BargainOffer.BuyingDiscount : BargainOffer.Markup);
        double penalty = bad switch { 0 => 0, <= 10 => .5, <= 25 => 1.5, <= 50 => 3, _ => 5 };
        if (Value(BargainOffer.Blackmail) > 0) penalty += 6;
        if (penalty > 0) return -penalty;
        int nice = Value(direction == TradeDirection.PlayerBuys ? BargainOffer.BuyingMarkup : BargainOffer.Discount);
        return initial <= 0 ? initial : initial + (nice switch { 0 => 0, <= 10 => .65, <= 25 => 1.2, <= 50 => 2, _ => 2.9 });
    }

    public (int Accept, int Leave) ComputeDefaultOdds(BargainOffer offer, int percent)
    {
        if (offer is BargainOffer.Discount or BargainOffer.BuyingMarkup) return (100,0);
        bool aug = visit.TryGet<ICustomerIdentity>(out var identity) && identity.IsAug;
        if (offer == BargainOffer.Threaten) return aug ? (100,0) : (0,50);
        if (offer == BargainOffer.Blackmail && (!visit.TryGet<IWantedCustomer>(out var wanted) || !wanted.IsWanted)) return (0,50);
        if (offer != BargainOffer.Blackmail && aug) return (0,0);
        var standing = visit.TryGet<ICustomerFaction>(out var faction) ? faction.GetStanding(shop.Player) : null;
        int bonus = (int)(standing?.Amount ?? 0) / (offer == BargainOffer.Blackmail ? 4 : 6);
        if (bonus < 0) bonus *= 2;
        if (IsEventVisitor) bonus += 15;
        long threshold = (offer == BargainOffer.Blackmail ? 60 : 100 - 2L * percent) + bonus + (visit.GetBargainBonus() ?? 0);
        int accepts = terms.AlwaysRejectBadBargain ? 0 : (int)Math.Clamp(threshold,0,100);
        int leaves = offer == BargainOffer.Blackmail || terms.StaysAfterFailedBargain ? 0 :
            (int)Math.Clamp(100 - Math.Max(accepts,Math.Round(100 - 1.2 * percent + bonus)),0,100);
        return (accepts,leaves);
    }

    public virtual (int Accept, int Leave) Odds(BargainOffer offer, int percent) =>
        rules != null
            ? rules.OddsHandler.Value(new BargainOddsContext(this, offer, percent))
            : ComputeDefaultOdds(offer, percent);
    public bool Propose(BargainOffer offer, int percent)
    {
        bool pressure = offer is BargainOffer.Blackmail or BargainOffer.Threaten;
        if (!CanOffer(offer) || (pressure ? percent != 20 : percent is not (10 or 25 or 50 or 75))) return false;
        var standing = visit.TryGet<ICustomerFaction>(out var faction) ? faction.GetStanding(shop.Player) : null;
        var odds = Odds(offer,percent);
        bool nice = offer is BargainOffer.Discount or BargainOffer.BuyingMarkup;
        bool aug = visit.TryGet<ICustomerIdentity>(out var identity) && identity.IsAug;
        bool falseClaim = offer == BargainOffer.Blackmail && (!visit.TryGet<IWantedCustomer>(out var wanted) || !wanted.IsWanted) || offer == BargainOffer.Threaten && !aug;
        int roll = nice && odds.Accept == 100 ? 0 : GameplayRandom.Current.Next(100);
        bool accepted = roll < odds.Accept;
        bool leave = false;
        bool budgetAdjusted = false;
        string reply;
        Data[offer.ToString()] = accepted ? percent : 0;
        if (accepted)
        {
            reply = nice ? (percent >= 50 ? "accept_very_grateful" : "accept_grateful") :
                aug ? "accept_reluctant_aug" : IsEventVisitor ? "accept_reluctant_event" : percent >= 50 ? "accept_very_reluctant" : "accept_reluctant";
            if (offer is (BargainOffer.Discount or BargainOffer.Markup) &&
                visit.TryGet<ITradeAbility>(out var ability) && ability is INegotiableBudget budget)
            {
                int adjustment = offer == BargainOffer.Discount ? percent * 2 : percent switch { 10 => -10, 25 => -15, 50 => -20, _ => -25 };
                budgetAdjusted = budget.TryAdjustBudget(adjustment);
            }
        }
        else if (falseClaim)
        {
            leave = roll - odds.Accept < odds.Leave; standing?.Change(leave ? -10 : -7);
            reply = offer == BargainOffer.Threaten ? "false_threaten" : "innocent_blackmail";
        }
        else
        {
            leave = roll >= 100 - odds.Leave;
            if (leave || pressure) standing?.Change(leave ? -3 : -5);
            reply = leave ? "leave" : percent >= 50 ? "hard_reject" : "reject";
        }
        var lines = new JArray();
        void Line(string key) => lines.Add("dialog_bargain_" + key + "_" + GameplayRandom.Current.Next(1,4));
        Line(reply);
        if (budgetAdjusted)
            Line(offer == BargainOffer.Discount ? "budget_increase" : "budget_decrease");
        if (falseClaim && leave) Line("leave");
        if (leave || falseClaim || !accepted && pressure) Line("talk_bad");
        Data["lines"] = lines; Data["leave"] = leave;
        shop.Get<DialogueSession>().Close();
        Resume();
        return true;
    }
    public void Resume()
    {
        if (visit.Data["bargain"]?["lines"] is not JArray lines || lines.Count == 0) return;
        var speaker = shop.CurrentCustomerName;
        var model = new Conversation("line", _ => new DialogueLine(speaker,new DialogueText("Dialogue",(string)lines[0]),
            lines.Count > 1 ? "line" : null, () => lines.RemoveAt(0)) { AllowsTrade = (bool?)Data["leave"] != true });
        shop.Get<DialogueSession>().Open(model, () =>
        {
            if ((bool?)Data["leave"] == true && shop.CurrentVisit == visit) shop.TryDismissCustomer();
        });
    }
}
