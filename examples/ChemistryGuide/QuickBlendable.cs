using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;

namespace ChemistryGuide;

public static class QuickBlendable
{
    public static void Register(ItemWriter items)
    {
        var sap = items.Chemicals.Get(ChemIds.HerbalSap);
        var composition = new GameLiquid(items.Chemicals, temperature: 20, new[] { new ChemicalAmount(sap, 12_000) });
        var herb = new ItemDefinition(ChemIds.DriedHerb, ShapeGrid.SingleCell)
        {
            DefaultName = "Dried Herb",
            DefaultUnitValue = 12
        };
        items.Register(herb);
        items.SetSharedComponent<IBlendableIngredient>(ChemIds.DriedHerb, new BlendableIngredient(composition));
    }
}
