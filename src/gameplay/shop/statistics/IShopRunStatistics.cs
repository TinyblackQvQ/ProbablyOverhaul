using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public enum BusinessStatEvent
{
    Customer, GeorgioVisit, StockPurchase, JacksonPurchase, JacksonEquipment, GeorgioPurchase,
    VendingSale, FountainSale, RentPaid, RentMissed, MortgagePayment, MortgagePaidOff, StorePurchase,
    Power, Janitorial, Insurance, NetworkUpgrade, PermitPurchase, PermitBribe, GeorgioLoan, GeorgioPayback,
    ScavengeAttempt, MinorInjury, MajorInjury, Inspection, InspectorBribe, Burglary, WrongfulReport, AugShot
}

/// <summary>One shop's operating history. Content providers record completed business at its source.</summary>
public interface IShopRunStatistics : Components.IComponent
{
    ShopRunStatisticsSnapshot Snapshot();
    long EstimateNetWorth(ShopSession shop);
    void Record(BusinessStatEvent operation, int day, long amount = 0, long balance = 0, bool success = false);
    void RecordSale(int day, string item, string customer, long price, long purchaseCost);
    void RecordFind(int day, string item, long value);
    void RecordMortgage(int day, long price, long down, long payment, int weeks);
    void RecordVisit(ResourceId destination);
    void RecordDay(int day, long netWorth, long credits, bool dayEnded);
}

public static class ShopRunStatisticsAccess
{
    internal static long CurrentStockValue(this ShopSession shop, Items.IGameItem item)
    {
        long value = Trading.TradeValue.Of(item);
        return shop.GetMarketPrices()?.Value(item, value) ?? value;
    }

    public static void RecordBusiness(this ShopSession shop, BusinessStatEvent operation, long amount = 0, long balance = 0, bool success = false)
    {
        if (shop.TryGet<IShopRunStatistics>(out var statistics)) statistics.Record(operation, shop.Day, amount, balance, success);
    }
}
