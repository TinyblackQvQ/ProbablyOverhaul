using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace AgricultureGuide;

public static class CustomWineSupplies
{
    public static void Register(ItemWriter items)
    {
        var honeyId = new ResourceId("agriguide", "item", "wild_honey");
        items.Register(new ItemDefinition(honeyId, ShapeGrid.SingleCell, b => b.Add<IWineIngredient>(new WineIngredient(condition: 2)))
        {
            DefaultName = "Wild Honey",
            DefaultUnitValue = 28
        });

        var yeastId = new ResourceId("agriguide", "item", "reserve_yeast");
        items.Register(new ItemDefinition(yeastId, ShapeGrid.Rectangle(1, 2)) { DefaultName = "Reserve Yeast", DefaultUnitValue = 35 });
        items.SetSharedComponent<IWineYeast>(yeastId, new WineYeast(power: 3, reusable: false));
    }
}
