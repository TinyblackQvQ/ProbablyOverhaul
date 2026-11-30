using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

internal sealed class ShopTabletQuote
{
    internal readonly List<(IGameItem Item, long? Price)> Rows = new();
    internal readonly List<(IGameItem Item, long Price)> Sales = new();
    internal readonly List<(string Key,decimal Amount)> Details = new();
    internal readonly ShopVisit Customer;
    internal readonly string Name;
    internal readonly bool Merchant;
    internal readonly long Funds;
    internal readonly long? Budget;
    internal readonly WholesaleQuote Lot, Weighed;
    internal decimal Total, DonationCredit;
    internal readonly bool Donation;
    internal bool RequiresBudgetConfirmation => !Merchant && Budget.HasValue && Total > Budget;
    private readonly ShopSession shop;

    internal ShopTabletQuote(ShopSession shop, bool merchant, IGameItem expanded = null)
    {
        this.shop = shop;
        Customer = shop.CurrentVisit; Name = shop.CurrentCustomer.LocalizedName?.Resolve(shop.Text) ?? shop.CurrentCustomer.Name;
        Merchant = merchant; Funds = shop.Player.Credits; Budget = shop.CustomerBudget;
        Customer.TryGet<IDonationOffer>(out var donation);
        Donation = !merchant && donation != null;
        Lot = merchant ? shop.QuoteWholesale() : null;
        Weighed = merchant ? shop.QuoteWeighedPurchase() : null;
        foreach (var placement in shop.Counter.Placed)
        {
            var item = placement.Item;
            if (shop.IsCustomerStock(item) != merchant) continue;
            bool selected = ReferenceEquals(expanded,item);
            if (selected)
            {
                var intrinsic = Trading.TradeValue.Estimate(item);
                Details.Add(("quote_basis",intrinsic.Basis));
                if (intrinsic.Value != intrinsic.Basis) Details.Add(("quote_intrinsic",intrinsic.Value-intrinsic.Basis));
            }
            var price = shop.CounterListPrice(item,selected ? (key,amount) => Details.Add((key,amount)) : null);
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

public sealed partial class UnityShopScene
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
    private void RememberQuote()
    {
        weighedVersion = shop.Counter.PlacementVersion; offerVersion = shop.FrontCounter.PlacementVersion;
        tabletTrading = shop.CanDiscussTrade; tabletVisitor = shop.CurrentVisit;
        tabletTradePenalty = ShopPlayerProperties.TradePenaltyFor(shop.Player);
        tabletSaleMultiplier = ShopPlayerProperties.SaleMultiplierFor(shop.Player);
        tabletCredits = shop.Player.Credits; tabletBudget = shop.CustomerBudget;
        tabletBargainBonus = shop.CurrentVisit?.BargainAnalysisBonus;
    }
    internal void RefreshTablet()
    {
        RememberQuote();
        if (Windows.TryGetOpen(ShopWindows.Trade, out var view) && view is IShopTradeWindow trade) trade.Refresh();
        if (Windows.TryGetOpen(ShopWindows.Bargaining, out var side) && side is IShopTradeWindow bargain) bargain.Refresh();
    }
}
