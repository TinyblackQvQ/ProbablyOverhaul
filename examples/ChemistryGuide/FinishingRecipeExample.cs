using System;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ChemistryGuide;

public static class FinishingRecipeExample
{
    public static void Register(DefinitionWriter<FinishingRecipe> recipes, string source)
    {
        var resin = recipes.Chemicals.Get(ChemIds.HerbalResin);
        var texts = recipes.Texts.ForSource(source);
        TextRef name = texts.Bind(ChemIds.HerbalCapsule, "name", "Herbal Capsule");
        TextRef high = texts.Bind(ChemIds.HerbalCapsule, "grade_high", "High Purity");
        TextRef std = texts.Bind(ChemIds.HerbalCapsule, "grade_std", "Standard");
        TextRef rough = texts.Bind(ChemIds.HerbalCapsule, "grade_rough", "Crude");

        recipes.Register(new FinishingRecipe(
            ChemIds.HerbalCapsuleRecipe,
            product: ChemIds.HerbalCapsule,
            name: name,
            microlitres: 2000,
            requiresDry: true,
            activeIngredient: resin,
            sprite: new ShopSpriteReference(ChemIds.HerbalCapsuleSprite),
            footprint: ShapeGrid.SingleCell,
            quote: (dose, baseValue) =>
            {
                double ratio = dose.Volume > 0 ? (double)dose.GetAmount(resin) / dose.Volume : 0;
                long price = Math.Max(1, (long)Math.Round(baseValue * (0.4 + ratio)));
                TextRef grade = ratio >= 0.9 ? high : ratio >= 0.6 ? std : rough;
                return new FinishingQuote(grade, price);
            }));
    }
}
