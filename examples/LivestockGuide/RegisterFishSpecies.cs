using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace LivestockGuide;

public static class RegisterFishSpecies
{
    private static readonly ResourceId FishId = new("stockguide", "item", "silver_carp");
    private static readonly ResourceId RoeId = new("stockguide", "item", "silver_carp_roe");
    private static readonly ResourceId FryId = new("stockguide", "item", "silver_carp_fry");

    public static void Register(RegistrationPlan plan)
    {
        var species = new FishSpeciesDefinition(
            fish: FishId,
            roe: RoeId,
            fry: FryId,
            days: new[] { 0, 1, 3, 6, 9, 14 },
            weights: new[] { 0, 0, 60, 220, 480, 680 },
            water: new[] { 100, 100, 120, 380, 800, 1100 })
        {
            BreedChance = 15,
            FishShapes = new[]
            {
                ShapeGrid.SingleCell, ShapeGrid.Rectangle(2, 2), ShapeGrid.Rectangle(2, 1),
                ShapeGrid.Rectangle(2, 2), ShapeGrid.Rectangle(3, 2), ShapeGrid.Rectangle(3, 2)
            }
        };

        plan.OnRegister(AgricultureFlows.FishSpecies, list => list.Register(species));
        plan.OnRegister(BuiltInFlows.Items, items =>
        {
            var fishCat = items.Categories.Get(new ResourceId("ps", "category", "fish"));
            var groupCat = items.Categories.Get(new ResourceId("ps", "category", "fish_group"));
            items.Register(FishItems.Define(species, FishForm.Roe, groupCat));
            items.Register(FishItems.Define(species, FishForm.Fry, groupCat));
            items.Register(FishItems.Define(species, FishForm.Fish, fishCat));
        });
    }
}
