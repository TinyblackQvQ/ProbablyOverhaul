using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace SupplyPackEntryStyle;

[ContentEntry(typeof(ItemEntries), "field_ration")]
public sealed class FieldRationItem : ItemDefinition
{
    public FieldRationItem(ResourceId id) : base(id, ShapeGrid.Rectangle(2, 1))
    {
        DefaultName = "Field Ration Pack";
        DefaultUnitValue = 45;
    }
}
