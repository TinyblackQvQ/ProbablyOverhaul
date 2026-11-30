using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using Matter = ProbablyOverhaul.Chemistry.Chemical;

namespace ProbablyOverhaul.Chemistry;

/// <summary>Heat reactions for microbes and organic waste.</summary>
public static class LiquidHeatRecipes
{
    public static void Register(ChemicalScheduler scheduler, Matter microbe, Matter organicWaste, Matter physicalContaminant)
    {
        if (scheduler == null) throw new ArgumentNullException(nameof(scheduler));
        Register(scheduler.Catalog, scheduler.Register, microbe, organicWaste, physicalContaminant);
    }
    public static void Register(ChemicalRecipeWriter context, Matter microbe, Matter organicWaste, Matter physicalContaminant)
    {
        if (context == null) throw new ArgumentNullException(nameof(context));
        Register(context.Chemicals, context.Register, microbe, organicWaste, physicalContaminant);
    }
    private static void Register(ChemicalCatalog catalog, Action<ChemicalRecipe> register,
        Matter microbe, Matter organicWaste, Matter physicalContaminant)
    {
        // Validate all pre-bound inputs/outputs once, not by resource name during a reaction.
        if (!catalog.Contains(microbe) || !catalog.Contains(organicWaste) || !catalog.Contains(physicalContaminant))
            throw new ArgumentException("Heat recipe chemicals must belong to the scheduler catalog.");
        register(new ChemicalRecipe(ResourceId.Parse("ps::chemical_recipe/microbe_heat"), 0,
            new[] { microbe }, liquid => {
                int amount = liquid.GetAmount(microbe);
                liquid.SetAmount(microbe, liquid.Temperature >= 100 ? 0 : (int)(amount * 0.8));
            }, new ChemicalRecipeEntryTemperature(NumberRelation.MoreOrEqual, 70)));
        register(new ChemicalRecipe(ResourceId.Parse("ps::chemical_recipe/organic_waste_heat"), 20,
            new[] { organicWaste }, liquid => {
                int amount = liquid.GetAmount(organicWaste);
                int consumed = liquid.Temperature >= 100 ? amount : Math.Min(amount, (int)Math.Ceiling(amount * 0.15));
                int produced = (int)Math.Round(consumed * 0.33);
                liquid.TryConvert(organicWaste, consumed, physicalContaminant, produced);
            }, new ChemicalRecipeEntryTemperature(NumberRelation.MoreOrEqual, 80)));
    }
}
