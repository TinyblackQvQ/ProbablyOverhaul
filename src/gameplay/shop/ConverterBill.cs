using ProbablyOverhaul.Resources;
using System;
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
        if (shop.Get<ShopNightServices>().IsOvernightProcessing) NightUnits += units;
        else DayUnits += units;
        shop.Get<ShopNightServices>().InvalidateNightServiceQuotes();
        return true;
    }

    public void Settle(bool paid)
    {
        Host.RequireSessionThread();
        if (HasReservations) throw new InvalidOperationException("Cannot settle an electricity bill with outstanding power reservations.");
        OverdueCredits = paid ? 0 : AmountDue;
        NightUnits = DayUnits = 0;
        accrued = 0;
        shop.Get<ShopNightServices>().InvalidateNightServiceQuotes();
    }
    public JObject SaveState(IItemFactory factory) => new()
    {
        ["night"] = NightUnits, ["day"] = DayUnits,
        ["accrued"] = accrued.ToString(CultureInfo.InvariantCulture), ["overdue"] = OverdueCredits
    };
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
        NightUnits = night; DayUnits = day; accrued = cost; OverdueCredits = overdue;
        shop.Get<ShopNightServices>().InvalidateNightServiceQuotes();
    }
}
