using System;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;

namespace ChemistryGuide;

public static class QuickRecipeCallback
{
    public static void Register(ChemicalRecipeWriter recipes)
    {
        var sap = recipes.Chemicals.Get(ChemIds.HerbalSap);
        var resin = recipes.Chemicals.Get(ChemIds.HerbalResin);
        var minTemp = new ChemicalRecipeEntryTemperature(NumberRelation.MoreOrEqual, 75);

        recipes.Register(new ChemicalRecipe(
            ChemIds.SapConcentrate,
            order: 45,
            entryComponents: new[] { sap },
            calculateNext: reaction =>
            {
                int available = reaction.GetAmount(sap);
                int consumed = Math.Min(available, Math.Max(500, available / 10));
                reaction.TryConvert(sap, consumed, resin, (int)Math.Round(consumed * 0.4));
            },
            entryTemperature: minTemp));
    }
}
