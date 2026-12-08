using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

internal static class BloomberryContent
{
    internal static readonly ResourceId SeedId = ResourceId.Parse("ps::item/bloomberry_seed");

    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(AgricultureFlows.PlantGenes, writer => {
            writer.Register(new PerennialGene());
            writer.Register(new EdibleGene(writer.Categories.Get(StockItem.Category("food"))));
        });
        plan.OnRegister(BuiltInFlows.Items, (writer, results) => Register(writer, results.Get(AgricultureFlows.PlantGenes)));
    }

    private static void Register(ItemWriter writer, IReadOnlyDictionary<ResourceId, IPlantGene> genes)
    {
        var chemicals = writer.Chemicals;
        var innate = CropTraits.Bind(genes, ("perennial", 1), ("edible", 1));
        var crop = new HydroponicCrop(WineRecipes.Berry, 18, 8, 100,
            harvest => new[]
            {
                new HydroponicHarvestOutput(SeedId, 1),
                new HydroponicHarvestOutput(WineRecipes.Berry, Math.Max(1, harvest.DefaultCount),
                    item => BloomberryFruit.GradeHarvest(item, harvest.HealthPercent))
            },
            nutrientLevel: 200, nutrientRange: 75, mineralUsePerStep: 50, contaminantEffect: 1.25, refruitRequired: 10, returnsSeeds: true);
        var seedShape = ShapeGrid.Rectangle(1, 1);
        var seed = new ItemDefinition(SeedId, b => {
            b.Add<IItemShape>(new ItemShape(seedShape));
            innate.BindSeed(b, chemicals, crop);
        });
        seed.DefaultName = "Bloomberry Seed";
        seed.DefaultUnitValue = 40;
        new Shop.ShopSpriteReference("Items/items_hydroponic_plant", "bloomberry_seed").Bind(seed);
        seed.AddCategory(writer.Categories.Get(ResourceId.Parse("ps::category/seed")));
        writer.Register(seed);
        var empty = new Chemistry.GameLiquid(chemicals);
        var contraband = writer.Categories.Get(StockItem.Category("contraband"));
        var food = writer.Categories.Get(StockItem.Category("food"));
        var fruitShape = ShapeGrid.Rectangle(2, 2);
        var berries = new ItemDefinition(WineRecipes.Berry, b => {
            b.Add<IItemShape>(new ItemShape(fruitShape));
            var fruit = new BloomberryFruit();
            b.Add<IBloomberryFruit>(fruit);
            b.Add<IWineIngredient>(fruit);
            b.Add<Shop.IInspectionLayers>(fruit);
            var genome = innate.BindProduce(b);
            new HarvestIngredient(genome, () => empty, contraband).Assemble(b);
            new HarvestNutrition(genome, food, () => 150).Assemble(b);
        });
        berries.DefaultName = "Bloomberry";
        berries.DefaultUnitValue = 14;
        new Shop.ShopSpriteReference("Items/items_winemaking", "wine_berry").Bind(berries);
        berries.AddCategory(writer.Categories.Get(StockItem.Category("food")));
        berries.InitializeNew(BloomberryFruit.InitializeStock);
        writer.Register(berries);
    }
}
