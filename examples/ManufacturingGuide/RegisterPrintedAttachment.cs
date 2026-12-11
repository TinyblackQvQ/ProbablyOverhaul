using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;

namespace ManufacturingGuide;

public static class RegisterPrintedAttachment
{
    public static void Register(ItemWriter items)
    {
        var id = new ResourceId("mfgguide", "item", "compact_suppressor");
        items.Register(new ItemDefinition(id, ShapeGrid.Rectangle(2, 1))
        {
            DefaultName = "Compact Suppressor",
            DefaultUnitValue = 95
        });
        items.SetSharedComponent<IEquipmentAttachment>(id, new EquipmentAttachment(
            EquipmentSocketTypes.Barrel,
            percent: new[] { 0, 5, -5, 10, -5, 10 }));
        items.SetSharedComponent<IEquipmentFootprint>(id, EquipmentFootprints.Barrel);
        items.SetSharedComponent(id, new EquipmentSuppressor(SuppressionLevel.Regular));
    }
}
