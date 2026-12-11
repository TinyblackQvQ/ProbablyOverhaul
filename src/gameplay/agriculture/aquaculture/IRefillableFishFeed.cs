using ProbablyOverhaul.Nutrition;

namespace ProbablyOverhaul.Agriculture;

/// <summary>A fish-feed portion whose remaining calories can be set when produced or topped up in a tray.</summary>
public interface IRefillableFishFeed : IPortionedFishFeed, IItemCalories
{
    void SetCalories(int kcal);
    int AddCalories(int amount, int? cap = null);
}
