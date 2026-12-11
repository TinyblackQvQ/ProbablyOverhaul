using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;

namespace ChemistryGuide;

public static class QuickBottle
{
    public static LiquidBottleDefinition Register(ItemWriter items)
    {
        var options = new WaterBottleOptions(
            ChemIds.SampleFlask,
            ShapeGrid.Rectangle(1, 3),
            millilitres: 500,
            atlas: "Items/water_container3",
            sprite: "water_bottle")
        {
            Name = "Sample Flask",
            UnitValue = 18,
            FilterSocket = true
        };
        return LiquidContainerContent.DefineBottle(items, options);
    }
}
