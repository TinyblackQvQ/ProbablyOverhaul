using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Shop;

/// <summary>Coordinates overnight item processing for one shop.</summary>
public interface IShopNightCycle : IComponent
{
    void ProcessNight();
}
