using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Nutrition;

public interface IHydratingDrink : IItemComponent { int ThirstRelief { get; } }
internal sealed class HydratingDrink : IHydratingDrink, ISharableComponent
{
    public int ThirstRelief { get; }
    internal HydratingDrink(int value) => ThirstRelief = value;
}

internal sealed class GroceryNutrition : IItemCalories, IAnimalFood, ISharableComponent
{
    public int? Calories { get; }
    public bool Canned { get; }
    public bool Meat { get; }
    internal GroceryNutrition(int kcal, bool canned, bool meat)
    { Calories = kcal; Canned = canned; Meat = meat; }
}
