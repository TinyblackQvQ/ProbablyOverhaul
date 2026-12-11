using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Scavenging;

/// <summary>Site-specific bonuses for this shop, including forecasts before departure.</summary>
public sealed class ScavengingConditions : IHostComponentLifetime
{
    private readonly ShopSession shop;
    private readonly IOutingEventCalendar calendar;
    public IWritableBaseProperty<int> ExtraAttempts { get; } = new ModifiableProperty<int>(0, static (a, b) => checked(a + b));
    public IWritableBaseProperty<decimal> RiskMultiplier { get; } = new ModifiableProperty<decimal>(1m, static (a, b) => checked(a * b),
        static value => { if (value < 0) throw new ArgumentOutOfRangeException(nameof(value)); });
    private readonly IDisposable access;
    internal ScavengingConditions(ShopSession shop)
    {
        this.shop = shop;
        calendar = shop.GetOutingEvents();
        if (calendar == null) return;
        calendar.OutingConditionsChanged += Refresh;
        shop.SnapshotRestored += Refresh;
        try
        {
            access = shop.Events.Subscribe<NetworkAccessChanged>(_ => Refresh());
            Refresh();
        }
        catch
        {
            shop.SnapshotRestored -= Refresh;
            calendar.OutingConditionsChanged -= Refresh;
            access?.Dispose();
            throw;
        }
    }
    private void Refresh()
    {
        double attempts = 0, injury = 0, immunity = 0;
        foreach (var entry in calendar.ActiveOutings(shop, OutingEvents.Dump))
        {
            if (entry.Effects == null) continue;
            if (entry.Effects.TryGetValue(OutingEvents.Attempts, out double n)) attempts += n;
            if (entry.Effects.TryGetValue(OutingEvents.Injury, out n)) injury += n;
            if (entry.Effects.TryGetValue(OutingEvents.Immune, out n)) immunity += n;
        }
        int extra = (int)Math.Clamp(Math.Round(attempts), int.MinValue, int.MaxValue);
        double factor = immunity > 0 ? 0 : Math.Max(0, 1 + injury / 100);
        decimal risk = factor >= (double)decimal.MaxValue ? decimal.MaxValue : (decimal)factor;
        ExtraAttempts.SetModifier(this, extra);
        RiskMultiplier.SetModifier(this, risk);
    }
    public void OnRemoved()
    {
        if (calendar == null) return;
        shop.SnapshotRestored -= Refresh;
        calendar.OutingConditionsChanged -= Refresh;
        access.Dispose();
        ExtraAttempts.RemoveModifier(this);
        RiskMultiplier.RemoveModifier(this);
    }
}
