using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>A detached snapshot. Changing it does not alter the running store.</summary>
public sealed class ShopRunStatisticsSnapshot
{
    public long TotalSales { get; set; }
    public long ItemsSold { get; set; }
    public long StockSpent { get; set; }
    public long SalesToday { get; set; }
    public long BestDaySales { get; set; }
    public long BestFlipBought { get; set; }
    public long BestFlipSold { get; set; }
    public long BiggestSaleValue { get; set; }
    public long VendingIncome { get; set; }
    public long FountainIncome { get; set; }
    public long RentPaid { get; set; }
    public long RentWeeksPaid { get; set; }
    public long RentWeeksMissed { get; set; }
    public long PowerSpent { get; set; }
    public long JanitorialSpent { get; set; }
    public long InsuranceSpent { get; set; }
    public long WildNetworkSpent { get; set; }
    public long WildUpgradesBought { get; set; }
    public long StorePrice { get; set; }
    public long MortgageDownPayment { get; set; }
    public long MortgageWeeklyPayment { get; set; }
    public long MortgageWeeks { get; set; }
    public long MortgageWeeksPaid { get; set; }
    public long MortgagePaid { get; set; }
    public long PermitPrice { get; set; }
    public long PermitBribes { get; set; }
    public long CustomersServed { get; set; }
    public long GeorgioVisits { get; set; }
    public long GeorgioBoughtFrom { get; set; }
    public long GeorgioLent { get; set; }
    public long GeorgioPaidBack { get; set; }
    public long ScavengeAttempts { get; set; }
    public long ScavengedValue { get; set; }
    public long InjuriesMinor { get; set; }
    public long InjuriesMajor { get; set; }
    public long BestFindValue { get; set; }
    public long DrJacksonSpent { get; set; }
    public long DrJacksonMachinesBought { get; set; }
    public long Inspections { get; set; }
    public long InspectionsPassed { get; set; }
    public long GoodsSeized { get; set; }
    public long InspectorBribes { get; set; }
    public long Burglaries { get; set; }
    public long BurglaryLosses { get; set; }
    public long WorstBurglaryValue { get; set; }
    public long WrongfulReports { get; set; }
    public long AugsShot { get; set; }
    public long ClosestCallCredits { get; set; } = -1;
    public int SeriesStartDay { get; set; } = -1;
    public int BestDay { get; set; } = -1;
    public int BestFlipDay { get; set; } = -1;
    public int BiggestSaleDay { get; set; } = -1;
    public int ClosestCallDay { get; set; } = -1;
    public int StoreBoughtDay { get; set; } = -1;
    public int MortgageTakenDay { get; set; } = -1;
    public int PermitBoughtDay { get; set; } = -1;
    public int GeorgioLentDay { get; set; } = -1;
    public int GeorgioPaidBackDay { get; set; } = -1;
    public int BestFindDay { get; set; } = -1;
    public int WorstBurglaryDay { get; set; } = -1;
    public bool ClosestCallMortgage { get; set; }
    public bool StoreBoughtWithMortgage { get; set; }
    public string BestFlipItem { get; set; } = string.Empty;
    public string BiggestSaleItem { get; set; } = string.Empty;
    public string BiggestSaleClient { get; set; } = string.Empty;
    public string BestFindItem { get; set; } = string.Empty;
    public double PlayedSeconds { get; set; }
    public IReadOnlyList<long> NetWorthByDay { get; set; } = Array.Empty<long>();
    public IReadOnlyList<long> CreditsByDay { get; set; } = Array.Empty<long>();
    [JsonIgnore] public IReadOnlyDictionary<ResourceId,int> VisitsByLocation { get; set; } = new Dictionary<ResourceId,int>();
    [JsonIgnore] public IReadOnlyDictionary<ResourceId,long> CrimeTotals { get; set; } = new Dictionary<ResourceId,long>();
    public int Visits(ResourceId destination) => VisitsByLocation.TryGetValue(destination, out var count) ? count : 0;

    internal ShopRunStatisticsSnapshot Copy() => (ShopRunStatisticsSnapshot)MemberwiseClone();
}
