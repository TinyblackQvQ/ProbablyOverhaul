using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace AgricultureGuide;

public static class RegisterHydroponicCrop
{
    private static readonly ResourceId CropId = new("agriguide", "hydroponic_crop", "mint");
    private static readonly ResourceId SeedId = new("agriguide", "item", "mint_seed");
    private static readonly ResourceId LeafId = new("agriguide", "item", "mint_leaf");

    public static void Register(RegistrationPlan plan)
    {
        var crop = new HydroponicCrop(LeafId, growthRequired: 16, harvestCount: 6, waterMillilitresPerNight: 80, returnsSeeds: true);
        plan.OnRegister(AgricultureFlows.HydroponicCrops, crops => crops.Register(new HydroponicCropDefinition(CropId, crop)));

        plan.OnRegister(BuiltInFlows.Items, items =>
        {
            var genes = new PlantGeneDefinition(items.Results.Get(AgricultureFlows.PlantGenes));
            items.Register(new ItemDefinition(LeafId, ShapeGrid.SingleCell, b => genes.BindProduce(b)) { DefaultName = "Mint Leaf", DefaultUnitValue = 14 });
            items.Register(new ItemDefinition(SeedId, ShapeGrid.SingleCell, b => genes.BindSeed(b, items.Chemicals, crop)) { DefaultName = "Mint Seed", DefaultUnitValue = 20 });
        });
    }
}
