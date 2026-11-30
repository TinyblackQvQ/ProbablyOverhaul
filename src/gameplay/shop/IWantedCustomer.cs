using System;
using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Shop;

/// <summary>Current wanted status and payout offered for this visitor.</summary>
public interface IWantedCustomer : IComponent
{
    bool IsWanted { get; }
    int Bounty { get; }
}

/// <summary>Mutable warrant on one visit. Changes travel with the visitor when saved.</summary>
public sealed class WantedCustomer : IWantedCustomer
{
    private readonly ShopVisit visit;
    private readonly int initialReward;
    public bool IsWanted
    {
        get => (bool?)visit.Data["wanted.active"] ?? true;
        set => visit.Data["wanted.active"] = value;
    }
    public int Bounty
    {
        get => (int?)visit.Data["wanted.reward"] ?? initialReward;
        set => visit.Data["wanted.reward"] = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }
    public WantedCustomer(ShopVisit visit, int bounty)
    {
        this.visit = visit ?? throw new ArgumentNullException(nameof(visit));
        initialReward = bounty >= 0 ? bounty : throw new ArgumentOutOfRangeException(nameof(bounty));
    }
}
