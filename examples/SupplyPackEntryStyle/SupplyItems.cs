using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace SupplyPackEntryStyle;

internal static class SupplyItems
{
    [ContentEntry(typeof(ItemEntries), "band_roll")]
    internal static ItemDefinition CreateBandageRoll(ResourceId id) => new(id, ShapeGrid.SingleCell)
    {
        DefaultName = "Bandage Roll",
        DefaultUnitValue = 12
    };
}
