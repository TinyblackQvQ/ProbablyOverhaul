using ProbablyOverhaul.Content;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;

namespace ManufacturingGuide;

public static class RegisterBottleRecipe
{
    public static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.BottlePrinterRecipes, recipes =>
        {
            recipes.Register(new BottlePrinterRecipeDefinition(
                id: new ResourceId("mfgguide", "bottle_recipe", "flask"),
                productId: new ResourceId("ps", "item", "bottled_water"),
                powerCost: 5,
                requiredUpgrades: 2,
                sortOrder: 15,
                tooltipField: "flask_hint",
                tooltipFallback: "Print lab flask (5 power)",
                buttonKey: "btn_flask",
                buttonFallback: "Flask"));
        });
    }
}
