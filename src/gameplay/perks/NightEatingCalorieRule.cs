using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Perks;

/// <summary>Registration-scoped calorie override evaluated ahead of <see cref="Nutrition.IItemCalories"/> for the Night Eating perk. Higher priority runs first.</summary>
public class NightEatingCalorieRule : FunctionDefinition
{
    public int Priority { get; }
    public HandlerSlot<Func<IGameItem, int?>> ReadCalories { get; }

    public NightEatingCalorieRule(ResourceId id, Func<IGameItem, int?> readCalories, int priority = 0)
        : base(id)
    {
        if (id.Kind != "night_eating_calorie_rule")
            throw new ArgumentException("Expected a night_eating_calorie_rule resource ID.", nameof(id));
        Priority = priority;
        ReadCalories = DefineFunction(readCalories ?? throw new ArgumentNullException(nameof(readCalories)), nameof(ReadCalories));
    }
}
