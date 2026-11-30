using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Nutrition;

/// <summary>The item's current calorie value. Null means this instance has no calorie value in its current state.</summary>
public interface IItemCalories : IItemComponent
{
    int? Calories { get; }
}
