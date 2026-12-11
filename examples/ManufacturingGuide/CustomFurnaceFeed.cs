using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;

namespace ManufacturingGuide;

public static class CustomFurnaceFeed
{
    public static void Register(ItemWriter items)
    {
        var oreId = new ResourceId("mfgguide", "item", "rich_ore");
        items.Register(new ItemDefinition(oreId, ShapeGrid.SingleCell) { DefaultName = "Rich Ore", DefaultUnitValue = 30 });
        items.SetSharedComponent<IFurnaceFeed>(oreId, new FurnaceFeed(FurnaceFeedKind.Ore));

        var modId = new ResourceId("mfgguide", "item", "eco_blast_module");
        items.Register(new ItemDefinition(modId, ShapeGrid.Rectangle(1, 4)) { DefaultName = "Eco Blast Module", DefaultUnitValue = 320 });
        items.SetSharedComponent<IFurnaceModule>(modId, new FurnaceModule(blast: true, recyclesJunk: false, efficiencyPercent: -50));
    }
}
