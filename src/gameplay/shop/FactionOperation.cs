using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed class FactionActivity
{
    public int Unrest { get; private set; } = 25;
    public int Upper { get; private set; } = 50;
    public int Market { get; private set; }
    public int Security { get; private set; }
    public int Revolution { get; private set; }

    public void Change(int unrest = 0, int upper = 0, int market = 0, int security = 0, int revolution = 0)
    {
        int Apply(int value, int delta) => (int)Math.Clamp((long)value + delta, 0, 100);
        Unrest = Apply(Unrest, unrest); Upper = Apply(Upper, upper); Market = Apply(Market, market);
        Security = Apply(Security, security); Revolution = Apply(Revolution, revolution);
    }
    internal void Advance(int day) => Change(unrest: Unrest is >= 27 or <= 23 ? -2 : 0, upper: Upper <= 48 ? 2 : 1, security: day > 5 ? 4 : 0);
    internal void Read(JObject data)
    {
        Unrest = data.Value<int>(nameof(Unrest)); Upper = data.Value<int>(nameof(Upper));
        Market = data.Value<int>(nameof(Market)); Security = data.Value<int>(nameof(Security)); Revolution = data.Value<int>(nameof(Revolution));
    }
}

/// <summary>A scheduled faction market event. One upcoming or active operation occupies its faction's date.</summary>
public sealed class FactionOperation
{
    public ResourceId Faction { get; }
    public Func<FactionActivity, int, bool> Eligible { get; }
    public Action<FactionActivity> Apply { get; }
    public Func<Player, bool> CanDisclose { get; }
    public FactionOperation(ResourceId faction, Func<FactionActivity, int, bool> eligible, Action<FactionActivity> apply, Func<Player, bool> canDisclose)
    {
        Faction = faction; Eligible = eligible ?? throw new ArgumentNullException(nameof(eligible));
        Apply = apply ?? throw new ArgumentNullException(nameof(apply)); CanDisclose = canDisclose ?? throw new ArgumentNullException(nameof(canDisclose));
    }
}
