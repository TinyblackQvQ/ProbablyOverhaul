using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Trading;
using ProbablyOverhaul.Shop;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

internal sealed class ShopTabletQuote
{
    internal readonly List<(IGameItem Item, long? Price)> Rows = new();
    internal readonly List<(IGameItem Item, long Price)> Sales = new();
    internal readonly List<TradePriceLine> Details = new();
    internal readonly ShopVisit Customer;
    internal bool Merchant { get; }
    internal long Funds { get; }
    internal long? Budget { get; }
    internal readonly WholesaleQuote Lot, Weighed;
    internal decimal Total { get; set; }
    internal decimal DonationCredit { get; set; }
    internal bool Donation { get; }
    internal bool RequiresBudgetConfirmation => !Merchant && Budget.HasValue && Total > Budget;
    private readonly ShopSession shop;

    internal ShopTabletQuote(ShopSession shop, bool merchant, IGameItem expanded = null)
    {
        this.shop = shop;
        Customer = shop.CurrentVisit;
        Merchant = merchant; Funds = shop.Player.Get<IPlayerWallet>().Balance; Budget = shop.CustomerBudget;
        Customer.TryGet<IDonationOffer>(out var donation);
        Donation = !merchant && donation != null;
        Lot = merchant ? shop.QuoteWholesale() : null;
        Weighed = merchant ? shop.QuoteWeighedPurchase() : null;
        foreach (var placement in shop.Counter.Placed)
        {
            var item = placement.Item;
            if (VisitTradeStock.Contains(shop.CurrentVisit, item) != merchant) continue;
            bool selected = ReferenceEquals(expanded,item);
            if (selected) Details.Add(new TradePriceLine(TradeQuoteText.Basis, TradeValue.Estimate(item).Basis, false));
            var price = shop.CounterListPrice(item, selected ? Details.Add : null);
            if (selected) TradeValue.ExplainIntrinsic(item, Details.Add);
            Rows.Add((item,price));
            if (!price.HasValue) continue;
            if (Donation) DonationCredit += donation.CreditValue(shop.Player,item) ?? 0;
            Total += price.Value;
            if (!merchant) Sales.Add((item,price.Value));
        }
    }
    internal bool BuyLot() => shop.TryBuyWholesale(Lot);
    internal bool Exchange(bool lower)
    {
        if (shop.CurrentVisit != Customer) return false;
        return Merchant ? shop.TryBuyWeighed(Weighed) : shop.TrySellWeighed(Sales, lower);
    }
}

public partial class UnityShopScene
{
    private void PlayTradeSound(ShopVisit visit, TradeDirection direction)
    {
        Audio.Channel<Audio.EffectsChannel>().Play(ShopWindows.CashRegister);
    }
    private bool tabletTrading;
    private ShopVisit tabletVisitor;
    private long tabletCredits;
    private decimal tabletSaleMultiplier;
    private int tabletTradePenalty;
    private long? tabletBudget;
    private int? tabletBargainBonus;
    private bool TabletVisible => Windows.IsOpen(ShopWindows.Trade);
    private void OpenTrade()
    {
        if (shop.IsOutside && !shop.HasMerchantCounters) return;
        if (!Windows.IsRegistered(ShopWindows.Trade)) { statusPanel.ShowMessage(visuals.Ui("unavailable")); return; }
        if (Windows.Close(ShopWindows.Trade)) return;
        CloseServices(); CancelSelection(); RememberQuote(); Windows.Open(ShopWindows.Trade);
    }
    private void EnsureTradeOpen()
    {
        if (TabletVisible || shop.IsOutside && !shop.HasMerchantCounters || !Windows.IsRegistered(ShopWindows.Trade)) return;
        CloseServices(); CancelSelection(); RememberQuote(); Windows.Open(ShopWindows.Trade);
    }
    private void RememberQuote()
    {
        weighedVersion = shop.Counter.PlacementVersion; offerVersion = shop.FrontCounter.PlacementVersion;
        tabletTrading = shop.CanDiscussTrade; tabletVisitor = shop.CurrentVisit;
        shop.Player.TryGet<ITradePriceEffects>(out var terms);
        tabletTradePenalty = terms?.PenaltyPercent ?? 0;
        tabletSaleMultiplier = terms?.SaleMultiplier ?? 1m;
        tabletCredits = shop.Player.Get<IPlayerWallet>().Balance; tabletBudget = shop.CustomerBudget;
        tabletBargainBonus = shop.CurrentVisit?.GetBargainBonus();
    }
    private bool PriceEffectsChanged()
    {
        shop.Player.TryGet<ITradePriceEffects>(out var terms);
        return tabletTradePenalty != (terms?.PenaltyPercent ?? 0) || tabletSaleMultiplier != (terms?.SaleMultiplier ?? 1m);
    }

    internal void RefreshTablet()
    {
        RememberQuote();
        if (Windows.TryGetOpen(ShopWindows.Trade, out var view) && view is IShopTradeWindow trade) trade.Refresh();
        if (Windows.TryGetOpen(ShopWindows.Bargaining, out var side) && side is IShopTradeWindow bargain) bargain.Refresh();
    }
}
