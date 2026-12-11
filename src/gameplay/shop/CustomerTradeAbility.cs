using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

internal sealed class CustomerTradeAbility : TradeAbility, INegotiableBudget, IExplainedBid, IDonationOffer
{
    private static readonly ResourceId WaterCategory = new("ps", "category", "water");
    private static readonly ResourceId LuxuryCategory = new("ps", "category", "luxury_item");
    private static readonly ResourceId FirearmCategory = new("ps", "category", "firearm");
    private static readonly ResourceId TouristFaction = new("ps", "faction", "tourist");
    private readonly ShopVisit visit;
    private readonly VisitTrading trading;
    private readonly int visitDay, markup;
    private readonly CustomerDefinition customer;
    private CustomerTrade terms => customer.Trade;
    private readonly IMarketPrices market;
    internal CustomerTradeAbility(ShopVisit visit, int visitDay, CustomerDefinition customer, int markup, IMarketPrices market = null)
    {
        this.visit = visit;
        trading = visit.Get<VisitTrading>();
        this.visitDay = visitDay;
        this.customer = customer;
        this.markup = markup;
        this.market = market;
    }

    internal static bool RefusesLuxuryItem(ShopVisit visit, IGameItem item)
    {
        if (visit == null || item == null || !WantsWater(visit)) return false;
        if (visit.TryGet<ICustomerFaction>(out var faction) &&
            (faction.Faction.Equals(FactionRanks.Upper) || faction.Faction.Equals(TouristFaction))) return false;
        return ContainsLuxury(item);
    }

    private static bool WantsWater(ShopVisit visit)
    {
        if (!visit.TryGet<ICustomerInterests>(out var interests)) return false;
        var wanted = interests.WantedCategories;
        for (int i = 0; i < wanted.Count; i++)
            if (wanted[i].Id.Equals(WaterCategory)) return true;
        return false;
    }

    private static bool ContainsLuxury(IGameItem item)
    {
        if (item.Categories.Contains(LuxuryCategory)) return true;
        if (item.Categories.Contains(FirearmCategory)) return false;
        if (item.Storage is not ILockableStorage { IsLocked: true } && item.Components.Contents is { } contents)
            foreach (var child in contents.ContainedItems)
                if (ContainsLuxury(child)) return true;
        return false;
    }

    public override long? Funds => trading.Budget;
    public bool TryAdjustBudget(int percentChange)
    {
        if (trading.Budget is not long funds) return false;
        decimal delta = decimal.Round((decimal)funds * percentChange / 100);
        trading.Budget = (long)Math.Clamp(funds + delta, 0, long.MaxValue);
        return true;
    }
    public override long? Bid(IComponentHost seller, IGameItem item, long? askingPrice) => Bid(seller,item,askingPrice,null);
    public long? Bid(IComponentHost seller, IGameItem item, long? askingPrice, Action<TradePriceLine> explain)
    {
        var value = Appraise(seller, item, explain);
        if (!terms.AcceptsDonations || !value.HasValue) return value;
        explain?.Invoke(new TradePriceLine(TradePriceReasons.Donation, -value.Value, false));
        return 0;
    }

    public long? CreditValue(IComponentHost donor, IGameItem item) => Appraise(donor, item, null);

    private long? Appraise(IComponentHost seller, IGameItem item, Action<TradePriceLine> explain)
    {
        if (item.TryGet<INotForResale>(out _)) return null;
        if (trading.RequireVariety && trading.HasBoughtKind(item.Definition.Id) ||
            trading.RefusesContraband && item.MaxLevelFor(seller as Players.Player) > 0 ||
            RefusesLuxuryItem(visit, item)) return null;
        if (customer.AgreedPayment.Value(visit, item) is long payment)
        {
            explain?.Invoke(new TradePriceLine(TradeQuoteText.Bid, payment, false));
            return payment;
        }
        if (!terms.BuysItems) return null;
        var bid = customer.Bid.Value(visit, item);
        if (!bid.HasValue || bid <= 0) return bid;
        explain?.Invoke(new TradePriceLine(TradeQuoteText.Bid, bid.Value, false));
        int retail = terms.AcceptsRetailMarkup ? markup : 0;
        TradeQuoteText.Percent(explain, TradePriceReasons.Retail, retail);
        int perfume = visit.TryGet<PerfumeInfluence>(out var influence) ? influence.Percent : 0;
        if (perfume != 0) TradeQuoteText.Percent(explain, TradePriceReasons.Perfume[influence.Strength], perfume);
        int tips = 0;
        if (seller is Players.Player player && visit.TryGet<ICustomerFaction>(out var faction) && faction.Faction.Equals(FactionRanks.Upper))
            tips = player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.UpperBidBonus);
        TradeQuoteText.Percent(explain, TradePriceReasons.Upper, tips);
        int variety = trading.RequireVariety ? 15 : 0;
        TradeQuoteText.Percent(explain, TradePriceReasons.Variety, variety);
        decimal percent = (decimal)retail + perfume + tips + variety;
        decimal marketRate = (market?.PricePercent(item, explain) ?? 0) + TradeRestrictions.MarketPercent(item, seller as Players.Player, false, explain);
        int adjustment = customer.BidAdjustmentPercent.Value(visit, item);
        TradeQuoteText.Percent(explain, terms.BidAdjustmentLabel ?? TradeQuoteText.Discount, adjustment);
        marketRate += adjustment;
        ITradePriceEffects priceEffects = null;
        seller?.TryGet(out priceEffects);
        int penalty = priceEffects?.PenaltyPercent ?? 0;
        if (explain != null) priceEffects?.ExplainPenalty(-1, explain);
        decimal negotiated = visit.TryGet<IBargaining>(out var bargaining) ? bargaining.PriceFactor(TradeDirection.PlayerSells, explain) : 1;
        decimal factor = priceEffects?.SaleMultiplier ?? 1m;
        TradeQuoteText.Percent(explain, TradeQuoteText.Multiplier, (factor - 1) * 100);
        decimal raw = bid.Value * Math.Max(0,100m + percent - penalty + marketRate)/100m * negotiated;
        if (raw <= 0 || factor == 0) return 0;
        if (factor >= 1 && raw >= long.MaxValue / factor) return long.MaxValue;
        var result = decimal.Round(raw * factor, MidpointRounding.ToEven);
        return (long)Math.Clamp(result, 0, long.MaxValue);
    }
    protected override Action ApplyPurchase(TradeReceipt trade)
    {
        var previous = trading.Budget;
        bool newKind = trading.RequireVariety && trading.RecordKind(trade.Item.Definition.Id);
        if (previous.HasValue) trading.Budget -= trade.Price;
        trading.Receive(trade.Item, trade.Price, visitDay);
        return () =>
        {
            trading.Purchases.Remove(trade.Item);
            trading.Budget = previous;
            if (newKind) trading.ForgetKind(trade.Item.Definition.Id);
        };
    }
    protected override Action ApplySale(TradeReceipt trade)
    {
        if (!trading.Budget.HasValue) return null;
        long previous = trading.Budget.Value;
        decimal gain = decimal.Truncate((decimal)trade.Price * terms.BudgetConversionPercent / 100m);
        trading.Budget = (long)Math.Min(long.MaxValue, previous + gain);
        return () => trading.Budget = previous;
    }
}
