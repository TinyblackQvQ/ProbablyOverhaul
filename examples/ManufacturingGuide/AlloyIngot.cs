using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;

namespace ManufacturingGuide;

public static class AlloyIngot
{
    public static void Register(ItemWriter items)
    {
        var id = new ResourceId("mfgguide", "item", "alloy_ingot");
        items.Register(new ItemDefinition(id, ShapeGrid.Rectangle(3, 2), b =>
        {
            b.Add<IMetalMaterial>(new MetalMaterial { Purity = MetalPurity.High });
        })
        {
            DefaultName = "Alloy Ingot",
            DefaultUnitValue = 80
        });
    }
}
