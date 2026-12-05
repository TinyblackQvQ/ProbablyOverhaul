using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Nutrition;

public interface IHydratingDrink : IItemComponent { int ThirstRelief { get; } }
public sealed class HydratingDrink : IHydratingDrink, ISharableComponent
{
    public int ThirstRelief { get; }
    public HydratingDrink(int value) => ThirstRelief = value;
}

public sealed class GroceryNutrition : IItemCalories, IAnimalFood, ISharableComponent
{
    public int? Calories { get; }
    public bool Canned { get; }
    public bool Meat { get; }
    public GroceryNutrition(int kcal, bool canned, bool meat)
    { Calories = kcal; Canned = canned; Meat = meat; }
}
