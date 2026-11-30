using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

internal sealed class CustomerTradeAbility : TradeAbility, INegotiableBudget, IExplainedBid, IDonationOffer
{
    private readonly ShopVisit visit;
    private readonly int visitDay, markup;
    private readonly CustomerTrade terms;
    private readonly WorldMarketCalendar market;
    internal CustomerTradeAbility(ShopVisit visit, int visitDay, CustomerTrade terms, int markup, WorldMarketCalendar market = null)
    { this.visit = visit; this.visitDay = visitDay; this.terms = terms; this.markup = markup; this.market = market; }

    public override long? Funds => visit.Budget;
    public bool TryAdjustBudget(int percentChange)
    {
        if (visit.Budget is not long funds) return false;
        decimal delta = decimal.Round((decimal)funds * percentChange / 100);
        visit.Budget = (long)Math.Clamp(funds + delta, 0, long.MaxValue);
        return true;
    }
    public override long? Bid(IComponentHost seller, IGameItem item, long? askingPrice) => Bid(seller,item,askingPrice,null);
    public long? Bid(IComponentHost seller, IGameItem item, long? askingPrice, Action<string,decimal> explain)
    {
        var value = Appraise(seller, item, explain);
        if (!terms.AcceptsDonations || !value.HasValue) return value;
        explain?.Invoke("quote_donation", -value.Value);
        return 0;
    }

    public long? CreditValue(IComponentHost donor, IGameItem item) => Appraise(donor, item, null);

    private long? Appraise(IComponentHost seller, IGameItem item, Action<string,decimal> explain)
    {
        if (visit.RequireVariety && visit.BoughtKinds?.Contains(item.Definition.Id) == true ||
            visit.RefusesContraband && item.LevelFor(seller as Players.Player) > 0) return null;
        if (terms.AgreedPayment?.Invoke(visit, item) is long payment)
        {
            explain?.Invoke("quote_offer",payment);
            return payment;
        }
        var bid = terms.Bid?.Invoke(visit, item);
        if (!bid.HasValue || bid <= 0) return bid;
        decimal percent = (terms.AcceptsRetailMarkup ? (decimal)markup : 0) + visit.PerfumePricePercent;
        if (seller is Players.Player player && visit.TryGet<ICustomerFaction>(out var faction))
        {
            if (faction.Faction.Equals(FactionRanks.Upper)) percent += player.Properties.GetOrDefault(ShopReputationProperties.UpperBidBonus);
        }
        decimal negotiated = visit.TryGet<IBargaining>(out var bargaining) ? bargaining.PriceFactor(TradeDirection.PlayerSells) : 1;
        decimal factor = ShopPlayerProperties.SaleMultiplierFor(seller);
        int penalty = ShopPlayerProperties.TradePenaltyFor(seller);
        decimal marketRate = (market?.PricePercent(item) ?? 0) + TradeRestrictions.MarketPercent(item, seller as Players.Player, false) +
            (terms.BidAdjustmentPercent?.Invoke(visit,item) ?? 0);
        explain?.Invoke("quote_offer",bid.Value);
        if (percent != 0) explain?.Invoke("quote_retail_pct",percent);
        if (penalty != 0) explain?.Invoke("quote_player_pct",-penalty);
        if (marketRate != 0) explain?.Invoke("quote_market_pct",marketRate);
        if (negotiated != 1) explain?.Invoke("quote_bargain_pct",(negotiated-1)*100);
        if (factor != 1) explain?.Invoke("quote_factor_pct",(factor-1)*100);
        decimal raw = bid.Value * Math.Max(0,100m + percent - penalty + marketRate)/100m * negotiated;
        if (raw <= 0 || factor == 0) return 0;
        if (factor >= 1 && raw >= long.MaxValue / factor) return long.MaxValue;
        var result = decimal.Round(raw * factor, MidpointRounding.ToEven);
        return (long)Math.Clamp(result, 0, long.MaxValue);
    }
    protected override Action ApplyPurchase(TradeReceipt trade)
    {
        var previous = visit.Budget;
        bool newKind = visit.RequireVariety && (visit.BoughtKinds ??= new HashSet<ResourceId>()).Add(trade.Item.Definition.Id);
        if (previous.HasValue) visit.Budget -= trade.Price;
        visit.Receive(trade.Item, trade.Price, visitDay);
        return () =>
        {
            visit.Purchases.Remove(trade.Item);
            visit.Budget = previous;
            if (newKind) visit.BoughtKinds.Remove(trade.Item.Definition.Id);
        };
    }
    protected override Action ApplySale(TradeReceipt trade)
    {
        if (!visit.Budget.HasValue) return null;
        long previous = visit.Budget.Value;
        decimal gain = decimal.Truncate((decimal)trade.Price * terms.BudgetConversionPercent / 100m);
        visit.Budget = (long)Math.Min(long.MaxValue, previous + gain);
        return () => visit.Budget = previous;
    }
}
