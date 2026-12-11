using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Shop;

/// <summary>Player-lifetime lottery effects. Possession counts all coins, including those in the shop.</summary>
public sealed class LotteryLuck : IHostComponentLifetime
{
    public static readonly PlayerPropertyKey<int> Days = new("ps::player_property/liquid_luck_days");
    internal static readonly HeldItemEffect Coin = new();
    private readonly Player owner;
    private readonly IWritableBaseProperty<int> days, luck;
    private readonly IDisposable coins;
    private readonly object coinSource = new();
    private bool removed;

    internal LotteryLuck(Player player)
    {
        owner = player;
        days = player.Get<PlayerProperties>().GetProperty(Days);
        luck = player.Get<PlayerProperties>().GetProperty(ShopPlayerProperties.Luck);
        days.Changed += DaysChanged;
        try
        {
            DaysChanged(0, days.Value);
            coins = player.HeldItems.Observe(Coin, CoinChanged);
        }
        catch
        {
            days.Changed -= DaysChanged;
            coins?.Dispose();
            luck.RemoveModifier(coinSource);
            luck.RemoveModifier(this);
            throw;
        }
    }

    private void DaysChanged(int before, int after)
    {
        if (removed || (before > 0) == (after > 0)) return;
        if (after > 0) luck.SetModifier(this, 75);
        else luck.RemoveModifier(this);
    }

    private void CoinChanged(bool held)
    {
        if (removed) return;
        if (held) luck.SetModifier(coinSource, 5);
        else luck.RemoveModifier(coinSource);
    }

    internal bool AdvanceNight()
    {
        if (removed || days.BaseValue <= 0) return false;
        bool wasActive = days.Value > 0;
        days.SetBase(days.BaseValue - 1);
        return wasActive && days.Value <= 0;
    }

    public void OnRemoved()
    {
        if (removed) return;
        removed = true;
        days.Changed -= DaysChanged;
        coins.Dispose();
        if (owner.TryGet<PlayerProperties>(out _))
        {
            luck.RemoveModifier(this);
            luck.RemoveModifier(coinSource);
        }
    }
}
