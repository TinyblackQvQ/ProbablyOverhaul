using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;

namespace ChemistryGuide;

public static class RawBeaker
{
    public static void Register(ItemWriter items)
    {
        var beaker = new ItemDefinition(ChemIds.RawBeaker, ShapeGrid.Rectangle(2, 2), builder =>
        {
            new LiquidContainer(items.Chemistry, maximumVolume: 1_000_000).Register(builder);
            LiquidPourTarget.Register(builder);
        })
        {
            DefaultName = "Raw Beaker",
            DefaultUnitValue = 20
        };
        items.Register(beaker);
        items.SetSharedComponent<ILiquidCapacity>(ChemIds.RawBeaker, new LiquidCapacity(1_000_000));
    }
}
