using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Nutrition;

/// <summary>One active dependence on one player. The treatment registry owns its subscriptions.</summary>
internal sealed class WithdrawalEffect : IDisposable, IAddictionNightReport
{
    private readonly Player player;
    private readonly ResourceId perk, report;
    private readonly IWritableBaseProperty<int> days, relief, penalty;
    private readonly TradePenaltyReason source = new(TradePriceReasons.Addiction);
    private bool applied, disposed;

    internal WithdrawalEffect(Player player, ResourceId perk, ResourceId report, PlayerPropertyKey<int> days, PlayerPropertyKey<int> relief)
    {
        this.player = player;
        this.perk = perk;
        this.report = report;
        this.days = player.Get<PlayerProperties>().GetProperty(days);
        this.relief = relief == null ? null : player.Get<PlayerProperties>().GetProperty(relief);
        penalty = player.Get<PlayerProperties>().GetProperty(ShopPlayerProperties.TradePenaltyPercent);
        this.days.Changed += ClockChanged;
        if (this.relief != null) this.relief.Changed += ClockChanged;
        player.DayAdvanced += Advance;
        try { Refresh(); }
        catch { Dispose(); throw; }
    }

    internal static int AddDays(int left, int right) => (int)Math.Clamp((long)left + right, int.MinValue, int.MaxValue);

    private void ClockChanged(int before, int after)
    {
        if (!disposed && (before >= 3) != (after >= 3)) Refresh();
    }

    private void Refresh()
    {
        bool active = days.Value >= 3 && (relief == null || relief.Value >= 3);
        if (active == applied) return;
        applied = active;
        if (active) penalty.SetModifier(source, 8);
        else penalty.RemoveModifier(source);
    }

    public void WriteNightReport(ShopSession shop)
    {
        if (disposed) return;
        string message;
        if (days.Value >= 19) message = "recovery";
        else if (days.Value >= 2 && (relief == null || relief.Value >= 3 || relief.Value == 2 && relief.BaseValue < 999))
            message = "withdrawal";
        else return;
        shop.Get<ShopNightServices>().AddNightReportLine(shop.Texts.Bind(report, message));
    }

    private void Advance(Player owner)
    {
        if (disposed) return;
        if (days.Value >= 19)
        {
            days.SetBase(0);
            relief?.SetBase(999);
            owner.Get<PlayerPerks>().TryRemove(perk);
            return;
        }
        if (relief != null && relief.BaseValue < 999) relief.SetBase(relief.BaseValue + 1);
        days.SetBase(AddDays(days.BaseValue, 1));
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        player.DayAdvanced -= Advance;
        days.Changed -= ClockChanged;
        if (relief != null) relief.Changed -= ClockChanged;
        if (applied && player.TryGet<PlayerProperties>(out _)) penalty.RemoveModifier(source);
        applied = false;
    }
}
