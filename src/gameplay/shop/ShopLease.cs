using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Shop;

/// <summary>The shop's weekly contract. The payer supplies the wallet at settlement.</summary>
public sealed class ShopLease
{
    internal static readonly Resources.ResourceId Buyout = new("ps", "ending", "buyout");
    internal static readonly Resources.ResourceId MortgagePaid = new("ps", "ending", "buyout_mortgage");
    internal static readonly Resources.ResourceId Repossessed = new("ps", "ending", "repo");
    internal ShopSession Shop { get; set; }
    public long WeeklyRent { get; private set; }
    public long Arrears { get; private set; }
    public long AmountDue => IsMortgaged ? MortgagePayment : checked(WeeklyRent + Arrears);
    public int WeeksRemaining { get; private set; }
    public long MortgagePayment { get; private set; }
    public bool IsMortgaged => WeeksRemaining > 0;
    public static long DownPayment(long price, decimal share) => Math.Max(500,checked((long)decimal.Round(price * share / 500m) * 500));
    public static long Installment(long principal, int rate, int weeks)
    {
        if (principal < 0 || rate < 0 || weeks <= 0) throw new ArgumentOutOfRangeException();
        decimal interestPerWeek = decimal.Floor((decimal)principal * rate / 100 / 52);
        return checked((long)(decimal.Ceiling((decimal)principal / weeks) + interestPerWeek));
    }
    public bool TakeMortgage(Player buyer,int day,long price,decimal share,int rate,int weeks)
    {
        long down = DownPayment(price,share);
        if (Purchased || IsMortgaged || down > price || buyer.Credits < down) return false;
        long payment=Installment(price-down,rate,weeks);
        int due=day > int.MaxValue-7 ? throw new ArgumentOutOfRangeException(nameof(day)) : day+7;
        buyer.AddCredits(-down);
        MortgagePayment=payment; WeeksRemaining=weeks; Arrears=0; DueDay=due;
        if (Shop != null && Shop.TryGet<IShopRunStatistics>(out var stats)) stats.RecordMortgage(day, price, down, payment, weeks);
        return true;
    }
    internal void DeferMortgage(int day) => DueDay = checked(day+7);
    public int DueDay { get; private set; }
    public bool Purchased { get; private set; }
    public float IncreaseMultiplier { get; }
    public ShopLease(long weeklyRent, int dueDay, float increaseMultiplier)
    {
        if (weeklyRent < 0 || dueDay < 1 || float.IsNaN(increaseMultiplier) || float.IsInfinity(increaseMultiplier) || increaseMultiplier < 1)
            throw new ArgumentOutOfRangeException(nameof(weeklyRent));
        WeeklyRent = weeklyRent; DueDay = dueDay; IncreaseMultiplier = increaseMultiplier;
    }
    public void AdjustWeeklyRent(long change)
    {
        long next = checked(WeeklyRent + change);
        if (next < 0) throw new ArgumentOutOfRangeException(nameof(change));
        WeeklyRent = next;
    }
    public bool Due(int day) => !Purchased && day >= DueDay;
    public bool TryPay(Player player, int day)
    {
        if (!Due(day) || player.Credits < AmountDue) return false;
        long amount = AmountDue;
        if (IsMortgaged)
        {
            int due=checked(day+7);
            player.AddCredits(-amount); DueDay=due;
            if (--WeeksRemaining == 0) Purchased=true;
            Record(BusinessStatEvent.MortgagePayment, day, amount, player.Credits);
            if (Purchased) Record(BusinessStatEvent.MortgagePaidOff, day);
            return true;
        }
        var next = NextPeriod(day);
        player.AddCredits(-amount);
        (WeeklyRent, DueDay) = next;
        Arrears = 0;
        Record(BusinessStatEvent.RentPaid, day, amount, player.Credits);
        return true;
    }
    public bool Defer(int day)
    {
        if (!Due(day) || IsMortgaged) return false;
        long debt = AmountDue;
        var next = NextPeriod(day);
        _ = checked(debt + next.Rent);
        (WeeklyRent, DueDay) = next;
        Arrears = debt;
        Record(BusinessStatEvent.RentMissed, day);
        return true;
    }
    private (long Rent, int Day) NextPeriod(int day)
    {
        long next = checked((long)(WeeklyRent * IncreaseMultiplier));
        if (IncreaseMultiplier > 1 && WeeklyRent > 0 && next <= WeeklyRent)
            next = checked(WeeklyRent + 1);
        return (next, checked(day + 7));
    }

    public long PayoffAmount => IsMortgaged ? checked(WeeksRemaining * MortgagePayment) : 0;
    public bool TryPayOff(Player player, int day)
    {
        if (!IsMortgaged || player == null) return false;
        long total = PayoffAmount;
        if (player.Credits < total) return false;
        int nextDue = checked(day + 7);
        player.AddCredits(-total);
        WeeksRemaining = 0;
        Purchased = true;
        DueDay = nextDue;
        return true;
    }
    internal bool Buy(Player buyer, int day, long price)
    {
        if (!Due(day) || buyer.Credits < price || price < 0) return false;
        buyer.AddCredits(-price);
        Purchased = true;
        Record(BusinessStatEvent.StorePurchase, day, price);
        return true;
    }
    private void Record(BusinessStatEvent operation, int day, long amount = 0, long balance = 0)
    {
        if (Shop != null && Shop.TryGet<IShopRunStatistics>(out var stats)) stats.Record(operation, day, amount, balance);
    }

    internal JObject Save() => new() { ["weekly"] = WeeklyRent, ["arrears"] = Arrears, ["dueDay"] = DueDay,
        ["mortgageWeeks"] = WeeksRemaining, ["mortgagePayment"] = MortgagePayment, ["increase"] = IncreaseMultiplier, ["purchased"] = Purchased };
    internal static ShopLease Restore(JObject data)
    {
        if (data?["weekly"]?.Type != JTokenType.Integer || data["arrears"]?.Type != JTokenType.Integer ||
            (long)data["arrears"] < 0 || data["dueDay"]?.Type != JTokenType.Integer || data["increase"] == null ||
            data["purchased"]?.Type != JTokenType.Boolean) throw new ArgumentException("Invalid lease.");
        var lease = new ShopLease((long)data["weekly"], (int)data["dueDay"], (float)data["increase"])
        { Arrears = (long)data["arrears"], Purchased = (bool)data["purchased"], WeeksRemaining=data.Value<int>("mortgageWeeks"),
            MortgagePayment=data.Value<long>("mortgagePayment") };
        if (lease.WeeksRemaining < 0 || lease.MortgagePayment < 0 || lease.IsMortgaged && lease.Purchased)
            throw new ArgumentException("Invalid mortgage.");
        _ = lease.AmountDue;
        return lease;
    }
}
