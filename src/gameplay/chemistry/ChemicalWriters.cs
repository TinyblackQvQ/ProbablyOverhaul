using System;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Chemistry;
using Matter = ProbablyOverhaul.Chemistry.Chemical;

namespace ProbablyOverhaul.Content;

public sealed class ChemicalWriter : ContentContext
{
    internal ChemicalWriter(ContentContext context) : base(context) { }

    public Matter RegisterChemical(string id, double? boilingPoint = null, double? freezingPoint = null, double? decompositionTemperature = null,
        double density = 1, double specificHeatCapacity = 1) =>
        RegisterChemical(new ResourceId(Source, "chemical", id), boilingPoint, freezingPoint, decompositionTemperature, density, specificHeatCapacity);
    public Matter RegisterChemical(ResourceId id, double? boilingPoint = null, double? freezingPoint = null, double? decompositionTemperature = null,
        double density = 1, double specificHeatCapacity = 1)
    {
        RequireActive();
        var chemical = Chemicals.RegisterDefinition(id, boilingPoint, freezingPoint, decompositionTemperature, density, specificHeatCapacity);
        Record(id, id, "Definition");
        return chemical;
    }
}

public sealed class ChemicalRecipeWriter : ContentContext
{
    internal ChemicalRecipeWriter(ContentContext context) : base(context) { }

    public void Register(ChemicalRecipe recipe)
    {
        RequireActive();
        Chemistry.RegisterRecipe(recipe);
        Record(recipe.Id, recipe.Id, "Handler");
    }
    public bool RemoveChemicalRecipe(ResourceId id)
    {
        RequireActive();
        if (!Chemistry.RemoveRecipe(id)) return false;
        Record(id, id, "Handler");
        return true;
    }
    public ChemicalRecipe RegisterChemicalRecipe(string id, int order, Matter[] entryComponents,
        Action<LiquidReaction> calculateNext, ChemicalRecipeEntryTemperature? entryTemperature = null)
    {
        var recipe = new ChemicalRecipe(new ResourceId(Source, "chemical_recipe", id), order, entryComponents, calculateNext, entryTemperature);
        Register(recipe);
        return recipe;
    }
    public ChemicalRecipe RegisterChemicalRecipe(string id, int order, ReactionFormula formula,
        ChemicalRecipeEntryTemperature? entryTemperature = null)
    {
        if (formula == null) throw new ArgumentNullException(nameof(formula));
        var recipe = formula.ToRecipe(new ResourceId(Source, "chemical_recipe", id), order, entryTemperature);
        Register(recipe); return recipe;
    }
}
