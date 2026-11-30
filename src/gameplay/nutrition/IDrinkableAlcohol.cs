using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Nutrition;

public interface IDrinkableAlcohol : IItemComponent
{
    bool TryDrink(out int strength);
}
