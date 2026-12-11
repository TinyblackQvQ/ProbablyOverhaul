using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

internal sealed class ShopRunStatisticsRegistration : IHostComponentLifetime
{
    private readonly ShopSession shop;
    private readonly ShopTravel travel;
    private readonly RunOutcome outcome;
    private readonly ShopCounterTrade counter;
    private readonly IDisposable arrivals;
    internal static void Configure(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.Customers, writer =>
        writer.OnShopCreated(shop =>
        {
            shop.Set<IShopRunStatistics>(new ShopRunStatistics(shop));
            shop.Set(new ShopRunStatisticsRegistration(shop));
        }));

    private ShopRunStatisticsRegistration(ShopSession shop)
    {
        this.shop = shop;
        travel = shop.Get<ShopTravel>();
        outcome = shop.Get<RunOutcome>();
        counter = shop.Get<ShopCounterTrade>();
        arrivals = shop.CustomerArrived.Subscribe(arrival =>
        {
            if (!shop.TryGet<IShopRunStatistics>(out var stats)) return;
            stats.Record(BusinessStatEvent.Customer, shop.Day);
            if (arrival.Visit.TryGet<ICustomerBusinessStatistics>(out var terms)) terms.OnArrival(stats, shop.Day);
        });
        counter.ExchangeSettled += Trade;
        shop.DayClosing += EndDay;
        outcome.RunEnded += EndRun;
        travel.DestinationChanged += Travelled;
    }
    private void Travelled()
    {
        if (travel.CurrentDestination is { } destination && shop.TryGet<IShopRunStatistics>(out var stats)) stats.RecordVisit(destination.Id);
    }
    private void EndDay(ShopSession _) => Sample(true);
    private void EndRun() => Sample(false);
    private void Sample(bool dayEnded)
    {
        if (shop.TryGet<IShopRunStatistics>(out var stats)) stats.RecordDay(shop.Day, stats.EstimateNetWorth(shop), shop.Player.Get<IPlayerWallet>().Balance, dayEnded);
    }
    private void Trade(TradeReceipt receipt)
    {
        if (receipt.Price <= 0 || !shop.TryGet<IShopRunStatistics>(out var stats)) return;
        bool playerSold = ReferenceEquals(shop.Player, receipt.Seller);
        if (!playerSold && !ReferenceEquals(shop.Player, receipt.Buyer)) return;
        var visit = (playerSold ? receipt.Buyer : receipt.Seller) as ShopVisit;
        ICustomerBusinessStatistics terms = null;
        visit?.TryGet(out terms);
        if (playerSold)
        {
            if (terms?.CountSales == false) return;
            var name = visit?.DisplayName;
            if (name == null && visit != null && shop.Catalog.TryGetCustomer(visit.Customer, out var customer)) name = customer.LocalizedName;
            long cost = receipt.Item.TryGet<IItemAcquisition>(out var purchase) ? purchase.LastPurchasePrice ?? 0 : 0;
            stats.RecordSale(shop.Day, receipt.Item.DisplayName, name?.ResolveIn(shop.Texts, shop.Text), receipt.Price, cost);
        }
        else if (terms != null) terms.OnPurchase(stats, shop.Day, receipt);
        else stats.Record(BusinessStatEvent.StockPurchase, shop.Day, receipt.Price);
    }
    public void OnRemoved()
    {
        arrivals.Dispose();
        counter.ExchangeSettled -= Trade;
        shop.DayClosing -= EndDay;
        outcome.RunEnded -= EndRun;
        travel.DestinationChanged -= Travelled;
    }
}
