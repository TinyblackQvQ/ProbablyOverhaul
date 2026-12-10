using System;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Perks;

/// <summary>Consumable use component adding calorie reserve toward <see cref="INightEatingState"/> while active.</summary>
public class NightEatingCurbUse : PlayerConsumable
{
    public int Calories { get; }

    public NightEatingCurbUse(int calories)
    {
        if (calories <= 0) throw new ArgumentOutOfRangeException(nameof(calories));
        Calories = calories;
    }

    public override bool CanUse(Player player) =>
        Owner != null && Owner.Lifecycle == ItemLifecycle.Alive && player != null && base.CanUse(player);

    protected override bool Available(Player player) =>
        player.Properties.GetOrDefault(NightEatingState.ActiveProperty) &&
        player.TryGet<INightEatingState>(out _);

    protected override bool Consume(Player player)
    {
        player.Get<INightEatingState>().AddCalories(Calories);
        Owner.Destroy();
        return true;
    }
}
