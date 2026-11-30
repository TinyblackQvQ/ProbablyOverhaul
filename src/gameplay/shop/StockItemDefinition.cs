using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>A plain stock item with one shared footprint and independent item instances.</summary>
public sealed class StockItemDefinition : ItemDefinition
{
    public string DisplayName => DefaultName;

    public StockItemDefinition(ResourceId id, string displayName, ShapeGrid shape)
        : base(id, shape)
    {
        if (!string.IsNullOrWhiteSpace(displayName)) DefaultName = displayName;
    }
}
