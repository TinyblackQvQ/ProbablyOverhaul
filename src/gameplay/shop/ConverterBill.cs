using ProbablyOverhaul.Resources;
using System;
using System.Collections.Generic;
using System.Globalization;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Shop;

/// <summary>The shop's electricity account, shared by all metered sources held by its player.</summary>
public interface IShopElectricityAccount : IComponent
{
    long BillingDay { get; }
    IModifiableProperty<decimal> RateMultiplier { get; }
    long NightUnits { get; }
    long DayUnits { get; }
    long OverdueCredits { get; }
    long AmountDue { get; }
    bool Suspended { get; }
    bool CanRecord(int units, decimal unitRate);
    int MaxRecordableUnits(decimal unitRate);
    bool TryRecord(int units, decimal unitRate);
    long PreviewEnergyOffset(long availableUnits, out long offsetUnits) { offsetUnits = 0; return AmountDue; }
    long ApplyEnergyOffset(long availableUnits) => 0;
    void Settle(bool paid);
}

/// <summary>Actual grid energy delivered since the previous closing payment. The applied rate is fixed at delivery.</summary>
internal sealed class ConverterBill : IReservableElectricityAccount, IHostStateComponent, IHostComponentLifetime
{
    private ShopSession shop;
    internal ConverterBill(ShopSession shop) => this.shop = shop;
    private ShopSession Host => shop ?? throw new ObjectDisposedException(nameof(ConverterBill));
    public long BillingDay => Host.Get<ShopNightServices>().NightServiceBillingDay;
    public IModifiableProperty<decimal> RateMultiplier { get; } = new ModifiableProperty<decimal>(1m, static (a, b) => a * b,
        static value => { if (value < 0m) throw new ArgumentOutOfRangeException(nameof(value)); });
    private static readonly ResourceId SnapshotId = new("ps", "component", "shop_electricity_account");
    ResourceId IHostStateComponent.StateId => SnapshotId;
    public void OnRemoved() => shop = null;
    public long NightUnits { get; private set; }
    public long DayUnits { get; private set; }
    public long OverdueCredits { get; private set; }
    public bool Suspended => OverdueCredits > 0;
    private readonly SortedDictionary<decimal, decimal> rateBuckets = new();
    private decimal accrued;
    private decimal reservedCost;
    private long reservedDayUnits, reservedNightUnits;
    private bool HasReservations => reservedDayUnits != 0 || reservedNightUnits != 0;
    public long AmountDue => OverdueCredits + (long)decimal.Ceiling(accrued);

    public bool CanRecord(int units, decimal rate) =>
        shop != null && !shop.Get<ShopNightServices>().GridBlackedOut && !Suspended && units >= 0 && rate >= 0 &&
        units <= MaxRecordableUnits(rate);

    public int MaxRecordableUnits(decimal rate)
    {
        if (shop == null || shop.Get<ShopNightServices>().GridBlackedOut || Suspended || rate < 0) return 0;
        long recorded = shop.Get<ShopNightServices>().IsOvernightProcessing ? NightUnits + reservedNightUnits : DayUnits + reservedDayUnits;
        long byCount = Math.Max(0, long.MaxValue - recorded);
        if (rate == 0) return (int)Math.Min(int.MaxValue, byCount);
        if (rate > long.MaxValue) return 0;
        int limit = (int)Math.Min(int.MaxValue, byCount);
        decimal budget = long.MaxValue - accrued - reservedCost;
        if (rate * limit <= budget) return limit;
        return (int)(budget / rate);
    }

    public Machines.PowerReservation ReserveUpTo(int maximum, decimal rate)
    {
        if (maximum < 0) throw new ArgumentOutOfRangeException(nameof(maximum));
        shop?.RequireSessionThread();
        int units = Math.Min(maximum, MaxRecordableUnits(rate));
        if (units <= 0) return null;
        bool night = shop.Get<ShopNightServices>().IsOvernightProcessing;
        decimal cost = rate * units;
        reservedCost += cost;
        if (night) reservedNightUnits += units; else reservedDayUnits += units;
        return new Machines.PowerReservation(units, commit =>
        {
            reservedCost -= cost;
            if (night) reservedNightUnits -= units; else reservedDayUnits -= units;
            if (!commit) return;
            accrued += cost;
            if (night) NightUnits += units; else DayUnits += units;
        }, () => shop?.Get<ShopNightServices>().InvalidateNightServiceQuotes());
    }

    public bool TryRecord(int units, decimal rate)
    {
        shop?.RequireSessionThread();
        if (!CanRecord(units, rate)) return false;
        if (units == 0) return true;
        accrued += units * rate;
        if (rate > 0m)
        {
            rateBuckets.TryGetValue(rate, out decimal existing);
            rateBuckets[rate] = existing + units;
        }
        if (shop.Get<ShopNightServices>().IsOvernightProcessing) NightUnits += units;
        else DayUnits += units;
        shop.Get<ShopNightServices>().InvalidateNightServiceQuotes();
        return true;
    }

    public long PreviewEnergyOffset(long availableUnits, out long offsetUnits)
    {
        offsetUnits = 0;
        if (availableUnits <= 0 || rateBuckets.Count == 0 || accrued <= 0m) return AmountDue;
        var rates = new decimal[rateBuckets.Count];
        rateBuckets.Keys.CopyTo(rates, 0);
        decimal remaining = availableUnits;
        decimal reduction = 0m;
        decimal usedTotal = 0m;
        for (int i = rates.Length - 1; i >= 0 && remaining > 0m; i--)
        {
            decimal rate = rates[i];
            if (rate <= 0m) continue;
            decimal bucket = rateBuckets[rate];
            if (bucket <= 0m) continue;
            decimal take = bucket < remaining ? bucket : remaining;
            remaining -= take;
            usedTotal += take;
            reduction += take * rate;
        }
        offsetUnits = usedTotal >= long.MaxValue ? long.MaxValue : (long)usedTotal;
        decimal net = accrued > reduction ? accrued - reduction : 0m;
        return OverdueCredits + (long)decimal.Ceiling(net);
    }

    public long ApplyEnergyOffset(long availableUnits)
    {
        Host.RequireSessionThread();
        if (availableUnits <= 0 || rateBuckets.Count == 0 || accrued <= 0m) return 0;
        var rates = new decimal[rateBuckets.Count];
        rateBuckets.Keys.CopyTo(rates, 0);
        decimal remaining = availableUnits;
        decimal reduction = 0m;
        decimal usedTotal = 0m;
        for (int i = rates.Length - 1; i >= 0 && remaining > 0m; i--)
        {
            decimal rate = rates[i];
            if (rate <= 0m) continue;
            decimal bucket = rateBuckets[rate];
            if (bucket <= 0m) continue;
            decimal take = bucket < remaining ? bucket : remaining;
            remaining -= take;
            usedTotal += take;
            reduction += take * rate;
            if (take >= bucket) rateBuckets.Remove(rate);
            else rateBuckets[rate] = bucket - take;
        }
        if (usedTotal <= 0m) return 0;
        accrued = accrued > reduction ? accrued - reduction : 0m;
        if (rateBuckets.Count == 0 && accrued < 0.000001m) accrued = 0m;
        shop.Get<ShopNightServices>().InvalidateNightServiceQuotes();
        return usedTotal >= long.MaxValue ? long.MaxValue : (long)usedTotal;
    }

    public void Settle(bool paid)
    {
        Host.RequireSessionThread();
        if (HasReservations) throw new InvalidOperationException("Cannot settle an electricity bill with outstanding power reservations.");
        OverdueCredits = paid ? 0 : AmountDue;
        NightUnits = DayUnits = 0;
        accrued = 0;
        rateBuckets.Clear();
        shop.Get<ShopNightServices>().InvalidateNightServiceQuotes();
    }
    public JObject SaveState(IItemFactory factory)
    {
        var buckets = new JArray();
        foreach (var pair in rateBuckets)
            if (pair.Key > 0m && pair.Value > 0m)
                buckets.Add(new JObject
                {
                    ["r"] = pair.Key.ToString(CultureInfo.InvariantCulture),
                    ["u"] = pair.Value.ToString(CultureInfo.InvariantCulture)
                });
        var state = new JObject
        {
            ["night"] = NightUnits, ["day"] = DayUnits,
            ["accrued"] = accrued.ToString(CultureInfo.InvariantCulture), ["overdue"] = OverdueCredits
        };
        if (buckets.Count > 0) state["buckets"] = buckets;
        return state;
    }
    public void RestoreState(JObject row, IItemFactory factory)
    {
        Host.RequireSessionThread();
        if (HasReservations) throw new InvalidOperationException("Cannot restore an electricity bill with outstanding power reservations.");
        if (row == null || row["night"]?.Type != JTokenType.Integer || row["day"]?.Type != JTokenType.Integer || row["overdue"]?.Type != JTokenType.Integer ||
            row["accrued"]?.Type != JTokenType.String ||
            !decimal.TryParse((string)row["accrued"], NumberStyles.Number, CultureInfo.InvariantCulture, out decimal cost))
            throw new ArgumentException("Invalid converter bill.");
        long night = (long)row["night"], day = (long)row["day"], overdue = (long)row["overdue"];
        if (night < 0 || day < 0 || overdue < 0 || cost < 0 || cost > long.MaxValue - overdue ||
            overdue > 0 && (day != 0 || night != 0 || cost != 0)) throw new ArgumentException("Invalid converter bill totals.");
        var loadedBuckets = new SortedDictionary<decimal, decimal>();
        if (row["buckets"] is JToken bucketsToken)
        {
            if (bucketsToken is not JArray buckets) throw new ArgumentException("Invalid converter bill buckets.");
            foreach (var entry in buckets)
            {
                if (entry is not JObject obj || obj["r"]?.Type != JTokenType.String || obj["u"]?.Type != JTokenType.String ||
                    !decimal.TryParse((string)obj["r"], NumberStyles.Number, CultureInfo.InvariantCulture, out decimal r) ||
                    !decimal.TryParse((string)obj["u"], NumberStyles.Number, CultureInfo.InvariantCulture, out decimal u) ||
                    r <= 0m || u <= 0m)
                    throw new ArgumentException("Invalid converter bill bucket entry.");
                loadedBuckets.TryGetValue(r, out decimal prev);
                loadedBuckets[r] = prev + u;
            }
        }
        NightUnits = night; DayUnits = day; accrued = cost; OverdueCredits = overdue;
        rateBuckets.Clear();
        foreach (var pair in loadedBuckets) rateBuckets[pair.Key] = pair.Value;
        shop.Get<ShopNightServices>().InvalidateNightServiceQuotes();
    }
}
