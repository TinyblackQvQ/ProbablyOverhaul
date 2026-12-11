using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed class ShopRunStatistics : IShopRunStatistics, IHostStateComponent, IHostComponentLifetime
{
    private readonly ShopSession owner;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private ShopRunStatisticsSnapshot values = new();
    private List<long> worth = new(), cash = new();
    private Dictionary<ResourceId,int> visits = new();
    public ResourceId StateId { get; } = new("ps", "component", "run_statistics");
    public ShopRunStatistics(ShopSession shop) => owner = shop ?? throw new ArgumentNullException(nameof(shop));

    void IHostComponentLifetime.OnRemoved() => clock.Stop();

    public ShopRunStatisticsSnapshot Snapshot()
    {
        var result = values.Copy();
        result.NetWorthByDay = worth.ToArray();
        result.CreditsByDay = cash.ToArray();
        result.VisitsByLocation = new Dictionary<ResourceId,int>(visits);
        if (owner.TryGet<ShopInvestigation>(out var security)) result.CrimeTotals = new Dictionary<ResourceId,long>(security.HistoricalTotals);
        result.PlayedSeconds += clock.Elapsed.TotalSeconds;
        return result;
    }

    public long EstimateNetWorth(ShopSession shop)
    {
        decimal total = shop.Player.Get<IPlayerWallet>().Balance;
        foreach (var area in countedAreas)
            foreach (var item in shop.GetGrid(area).PhysicalChildren)
                AddOwned(item);
        foreach (var fixture in shop.GetGrid(ShopArea.Facilities).PhysicalChildren)
            if (fixture.TryGet<IRetailFacility>(out _) && fixture.Components.Contents is { } contents)
                foreach (var item in contents.PhysicalChildren) AddOwned(item);

        void AddOwned(IGameItem item)
        {
            if (shop.Player.HeldItems.Contains(item) && !VisitTradeStock.Contains(shop.CurrentVisit, item))
                total += shop.CurrentStockValue(item);
        }
        return (long)Math.Clamp(total, 0, long.MaxValue);
    }

    private static readonly ShopArea[] countedAreas = { ShopArea.Storage, ShopArea.Counter, ShopArea.FrontCounter, ShopArea.DisplayCase, ShopArea.HiddenStash, ShopArea.Dossier, ShopArea.Trash };

    private static long Add(long a, long b) => (long)Math.Min(long.MaxValue, (decimal)a + b);

    public void RecordDay(int day, long netWorth, long credits, bool dayEnded)
    {
        if (day < 0) throw new ArgumentOutOfRangeException(nameof(day));
        if (values.SeriesStartDay < 0) values.SeriesStartDay = day;
        if (day < values.SeriesStartDay) return;
        int index = day - values.SeriesStartDay;
        while (worth.Count < index)
        {
            worth.Add(worth[worth.Count - 1]);
            cash.Add(cash[cash.Count - 1]);
        }
        if (worth.Count == index) { worth.Add(netWorth); cash.Add(credits); }
        else { worth[index] = netWorth; cash[index] = credits; }
        if (values.SalesToday > values.BestDaySales) { values.BestDaySales = values.SalesToday; values.BestDay = day; }
        if (dayEnded) values.SalesToday = 0;
    }

    public void RecordSale(int day, string item, string customer, long price, long purchaseCost)
    {
        if (price <= 0) return;
        values.ItemsSold = Add(values.ItemsSold, 1);
        values.TotalSales = Add(values.TotalSales, price);
        values.SalesToday = Add(values.SalesToday, price);
        if (purchaseCost > 0 && price - purchaseCost > values.BestFlipSold - values.BestFlipBought)
        {
            values.BestFlipDay = day; values.BestFlipItem = item; values.BestFlipBought = purchaseCost; values.BestFlipSold = price;
        }
        if (customer != null && price > values.BiggestSaleValue)
        {
            values.BiggestSaleDay = day; values.BiggestSaleItem = item; values.BiggestSaleClient = customer; values.BiggestSaleValue = price;
        }
    }

    public void RecordFind(int day, string item, long value)
    {
        if (value <= 0) return;
        values.ScavengedValue = Add(values.ScavengedValue, value);
        if (value <= values.BestFindValue) return;
        values.BestFindValue = value; values.BestFindItem = item; values.BestFindDay = day;
    }
    public void RecordVisit(ResourceId destination)
    {
        if (destination.Kind != "outside_destination") throw new ArgumentException("Expected an outside destination.", nameof(destination));
        visits[destination] = (int)Math.Min(int.MaxValue, 1L + visits.GetValueOrDefault(destination));
    }

    public void RecordMortgage(int day, long price, long down, long payment, int weeks)
    {
        values.MortgageTakenDay = day; values.StorePrice = price; values.MortgageDownPayment = down;
        values.MortgageWeeklyPayment = payment; values.MortgageWeeks = weeks; values.MortgageWeeksPaid = 0; values.MortgagePaid = down;
    }

    private void Closest(int day, long credits, bool mortgage)
    {
        if (credits < 0 || values.ClosestCallCredits >= 0 && credits >= values.ClosestCallCredits) return;
        values.ClosestCallCredits = credits; values.ClosestCallDay = day; values.ClosestCallMortgage = mortgage;
    }

    public void Record(BusinessStatEvent operation, int day, long amount = 0, long balance = 0, bool success = false)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        switch (operation)
        {
            case BusinessStatEvent.Customer: values.CustomersServed = Add(values.CustomersServed, 1); break;
            case BusinessStatEvent.GeorgioVisit: values.GeorgioVisits = Add(values.GeorgioVisits, 1); break;
            case BusinessStatEvent.StockPurchase: values.StockSpent = Add(values.StockSpent, amount); break;
            case BusinessStatEvent.JacksonPurchase: values.DrJacksonSpent = Add(values.DrJacksonSpent, amount); break;
            case BusinessStatEvent.JacksonEquipment: values.DrJacksonMachinesBought = Add(values.DrJacksonMachinesBought, 1); break;
            case BusinessStatEvent.GeorgioPurchase: values.GeorgioBoughtFrom = Add(values.GeorgioBoughtFrom, amount); break;
            case BusinessStatEvent.VendingSale: values.VendingIncome = Add(values.VendingIncome, amount); break;
            case BusinessStatEvent.FountainSale: values.FountainIncome = Add(values.FountainIncome, amount); break;
            case BusinessStatEvent.RentMissed: values.RentWeeksMissed = Add(values.RentWeeksMissed, 1); break;
            case BusinessStatEvent.Power: values.PowerSpent = Add(values.PowerSpent, amount); break;
            case BusinessStatEvent.Janitorial: values.JanitorialSpent = Add(values.JanitorialSpent, amount); break;
            case BusinessStatEvent.Insurance: values.InsuranceSpent = Add(values.InsuranceSpent, amount); break;
            case BusinessStatEvent.PermitBribe: values.PermitBribes = Add(values.PermitBribes, amount); break;
            case BusinessStatEvent.ScavengeAttempt: values.ScavengeAttempts = Add(values.ScavengeAttempts, 1); break;
            case BusinessStatEvent.MinorInjury: values.InjuriesMinor = Add(values.InjuriesMinor, 1); break;
            case BusinessStatEvent.MajorInjury: values.InjuriesMajor = Add(values.InjuriesMajor, 1); break;
            case BusinessStatEvent.InspectorBribe: values.InspectorBribes = Add(values.InspectorBribes, amount); break;
            case BusinessStatEvent.WrongfulReport: values.WrongfulReports = Add(values.WrongfulReports, 1); break;
            case BusinessStatEvent.AugShot: values.AugsShot = Add(values.AugsShot, 1); break;
            case BusinessStatEvent.RentPaid:
                values.RentPaid = Add(values.RentPaid, amount); values.RentWeeksPaid = Add(values.RentWeeksPaid, 1); Closest(day, balance, false); break;
            case BusinessStatEvent.MortgagePayment:
                values.MortgagePaid = Add(values.MortgagePaid, amount); values.MortgageWeeksPaid = Add(values.MortgageWeeksPaid, 1); Closest(day, balance, true); break;
            case BusinessStatEvent.MortgagePaidOff:
                values.StoreBoughtDay = day; values.StoreBoughtWithMortgage = true; break;
            case BusinessStatEvent.StorePurchase:
                values.StoreBoughtDay = day; values.StoreBoughtWithMortgage = false; values.StorePrice = amount; break;
            case BusinessStatEvent.PermitPurchase:
                values.PermitBoughtDay = day; values.PermitPrice = amount; break;
            case BusinessStatEvent.NetworkUpgrade:
                values.WildUpgradesBought = Add(values.WildUpgradesBought, 1); values.WildNetworkSpent = Add(values.WildNetworkSpent, amount); break;
            case BusinessStatEvent.GeorgioLoan:
                if (amount > 0) { values.GeorgioLent = Add(values.GeorgioLent, amount); values.GeorgioLentDay = day; } break;
            case BusinessStatEvent.GeorgioPayback:
                if (amount > 0) { values.GeorgioPaidBack = Add(values.GeorgioPaidBack, amount); values.GeorgioPaidBackDay = day; } break;
            case BusinessStatEvent.Inspection:
                values.Inspections = Add(values.Inspections, 1); if (success) values.InspectionsPassed = Add(values.InspectionsPassed, 1); values.GoodsSeized = Add(values.GoodsSeized, amount); break;
            case BusinessStatEvent.Burglary:
                values.Burglaries = Add(values.Burglaries, 1); values.BurglaryLosses = Add(values.BurglaryLosses, amount);
                if (amount > values.WorstBurglaryValue) { values.WorstBurglaryValue = amount; values.WorstBurglaryDay = day; } break;
            default: throw new ArgumentOutOfRangeException(nameof(operation));
        }
    }

    public JObject SaveState(IItemFactory factory)
    {
        var snapshot = Snapshot();
        var data = JObject.FromObject(snapshot);
        var locations = new JObject();
        foreach (var pair in visits) locations[pair.Key.FullId] = pair.Value;
        data["locations"] = locations;
        return data;
    }

    public void RestoreState(JObject data, IItemFactory factory)
    {
        var parsed = data?.ToObject<ShopRunStatisticsSnapshot>() ?? throw new ArgumentException("Invalid run statistics.");
        var nextWorth = parsed.NetWorthByDay?.ToList();
        var nextCash = parsed.CreditsByDay?.ToList();
        if (nextWorth == null || nextCash == null || nextWorth.Count != nextCash.Count ||
            (nextWorth.Count == 0) != (parsed.SeriesStartDay < 0) || !double.IsFinite(parsed.PlayedSeconds) || parsed.PlayedSeconds < 0)
            throw new ArgumentException("Invalid daily statistics series.");
        var nextVisits = new Dictionary<ResourceId,int>();
        if (data["locations"] != null)
        {
            if (data["locations"] is not JObject locations) throw new ArgumentException("Invalid visit counts.");
            foreach (var prop in locations.Properties())
            {
                var id = ResourceId.Parse(prop.Name);
                if (id.Kind != "outside_destination" || prop.Value.Type != JTokenType.Integer || prop.Value.Value<int>() < 0)
                    throw new ArgumentException("Invalid destination visit count.");
                nextVisits.Add(id, prop.Value.Value<int>());
            }
        }
        values = parsed; worth = nextWorth; cash = nextCash; visits = nextVisits;
        clock.Restart();
    }
}
