using System;
using System.Collections.Generic;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Agriculture;

public interface IPlantInfusionGene : IPlantGene
{
    ResourceId Substance { get; }
    int Microlitres { get; }
}

public interface IPlantPotencyGene : IPlantGene
{
    double Multiplier { get; }
}

internal static class CoffeeContent
{
    private static ResourceId Ps(string kind, string id) => new(ResourceId.VanillaSource, kind, id);
    private sealed class Infusion : IPlantInfusionGene
    {
        public ResourceId Id { get; }
        public ResourceId Substance { get; }
        public int Microlitres { get; }
        public int Complexity { get; }
        internal Infusion(string name, int amount, int complexity)
        { Id = Ps("plant_gene", "production_" + name); Substance = Ps("chemical", name); Microlitres = amount; Complexity = complexity; }
    }
    private sealed class Potent : IPlantPotencyGene, IGroupedPlantGene
    {
        public ResourceId? ConflictGroup => PlantGeneGroups.Potency;
        public ResourceId Id => Ps("plant_gene", "potent");
        public int Complexity => 3;
        public double Multiplier => 1.25;
    }

    internal static void Configure(RegistrationPlan plan)
    {
        var caffeine = new Infusion("caffeine", 2000, 3);
        var mush = new Infusion("coffee_mush", 10000, 2);
        var potent = new Potent();
        plan.OnRegister(AgricultureFlows.PlantGenes, w => { w.Register(caffeine); w.Register(mush); w.Register(potent); });
        plan.OnRegister(BuiltInFlows.Items, (w, results) =>
        {
            var chemicals = w.Chemicals;
            var genes = results.Get(AgricultureFlows.PlantGenes);
            var innate = CropTraits.Bind(genes, ("production_caffeine", 1), ("production_coffee_mush", 1), ("potent", 1));
            var baseComposition = new GameLiquid(w.Chemicals);
            void Base(string name, float mlPer50g) => baseComposition.SetAmount(w.Chemicals.Get(Ps("chemical", name)),
                (int)((double)(mlPer50g * 1.6f) * 1000));
            Base("water", 2); Base("fat", 5); Base("coffee_mush", 16.15f);
            Base("caffeine", 2.75f); Base("physical_contaminant", 5); Base("protein", 5);
            var id = Ps("item", "coffee_bean");
            var crop = new HydroponicCrop(id, 21, 8, 100, harvest =>
            {
                int health = harvest.HealthPercent;
                double yield = health <= 15 ? .5 : health <= 30 ? .6 : health <= 50 ? .7 : health <= 70 ? .8 : 1;
                return new[] { new HydroponicHarvestOutput(id, Math.Max(1, (int)Math.Round(harvest.DefaultCount * yield))) };
            }, nutrientLevel: 250, nutrientRange: 75, mineralUsePerStep: 30, contaminantEffect: 1.01);
            var shape = ShapeGrid.Rectangle(1, 1);
            var art = new ShopSpriteReference("Items/items_hydroponic_plant", "coffee_bean");
            var contraband = w.Categories.Get(Ps("category", "contraband"));
            var bean = new ItemDefinition(id, b =>
            {
                b.Add<IItemShape>(new ItemShape(shape));
                b.Add<ShopSpriteReference>(art);
                var genome = innate.BindSeed(b, chemicals, crop);
                new HarvestIngredient(genome, () => baseComposition, contraband).Assemble(b);
            }) { DefaultUnitValue = 28, DefaultName = "Coffee Bean" };
            bean.AddCategory(w.Categories.Get(Ps("category", "household_good")));
            bean.AddCategory(w.Categories.Get(Ps("category", "seed")));
            w.Register(bean);
        });
    }
}
