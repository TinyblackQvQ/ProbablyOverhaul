using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

/// <summary>Optional accounting rules attached to the actual visit. Every new arrival counts as one customer.</summary>
public interface ICustomerBusinessStatistics : IComponent
{
    bool CountSales { get; }
    void OnArrival(IShopRunStatistics ledger, int day);
    void OnPurchase(IShopRunStatistics ledger, int day, TradeReceipt receipt);
}

/// <summary>Visitors normally record stock purchases and cash sales. Registration may direct them to another account.</summary>
public sealed class CustomerBusinessStatistics : ICustomerBusinessStatistics
{
    private readonly Action<IShopRunStatistics,int> arrival;
    private readonly Action<IShopRunStatistics,int,TradeReceipt> purchase;
    public bool CountSales { get; }

    public CustomerBusinessStatistics(bool countSales = true, Action<IShopRunStatistics,int> onArrival = null,
        Action<IShopRunStatistics,int,TradeReceipt> onPurchase = null)
    {
        CountSales = countSales;
        arrival = onArrival;
        purchase = onPurchase ?? ((ledger,day,receipt) => ledger.Record(BusinessStatEvent.StockPurchase, day, receipt.Price));
    }

    public void OnArrival(IShopRunStatistics ledger, int day) => arrival?.Invoke(ledger, day);
    public void OnPurchase(IShopRunStatistics ledger, int day, TradeReceipt receipt) => purchase(ledger, day, receipt);
}
