using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;

namespace ChemistryGuide;

public static class QuickRecipeFormula
{
    public static void Register(ChemicalRecipeWriter recipes)
    {
        var sap = recipes.Chemicals.Get(ChemIds.HerbalSap);
        var alcohol = recipes.Chemicals.Get(ChemIds.Alcohol);
        var resin = recipes.Chemicals.Get(ChemIds.HerbalResin);

        var formula = new ReactionFormula(
            inputs: new[] { new ChemicalAmount(sap, 1000), new ChemicalAmount(alcohol, 500) },
            outputs: new[] { new ChemicalAmount(resin, 600) },
            maximumBatchesPerRound: 5,
            energyMillijoulesPerBatch: -12_000);

        var minTemp = new ChemicalRecipeEntryTemperature(NumberRelation.MoreOrEqual, 60);
        recipes.Register(formula.ToRecipe(ChemIds.ResinSynthesis, order: 60, temperature: minTemp));
    }
}
