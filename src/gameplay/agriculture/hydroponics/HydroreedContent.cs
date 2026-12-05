using System;
using System.Collections.Generic;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Agriculture;

public interface IPlantWaterGene : IPlantGene
{
    /// <summary>Bind the effect for one seed and rank. Called again when this seed's traits change.</summary>
    Action<LiquidReaction> Bind(ChemicalCatalog catalog, int rank);
}
public interface IPlantDurabilityGene : IPlantGene { double DurabilityMultiplier { get; } }
public interface IPlantResilienceGene : IPlantGene { double ContaminantSensitivity { get; } }
public interface IHydroreedFilterModule : IHydroponicModule { int FilterYield { get; } }

internal static class HydroreedContent
{
    private static ResourceId Ps(string kind, string name) => new(ResourceId.VanillaSource, kind, name);
    internal static readonly ResourceId DenseId = Ps("plant_gene", "dense");
    private sealed class Dense : IPlantDurabilityGene
    { public int Complexity => 3; public ResourceId Id => DenseId; public double DurabilityMultiplier => 1.25; }
    private sealed class Hardy : IPlantResilienceGene, IGroupedPlantGene
    {
        public ResourceId? ConflictGroup => PlantGeneGroups.Resilience;
        public int Complexity => 3;
        public ResourceId Id => Ps("plant_gene", "hardy");
        public double ContaminantSensitivity => .7;
    }
    private sealed class FilterModule : IHydroreedFilterModule, ISharableComponent
    { public int EfficiencyPercent => -15; public int FilterYield => 1; }
    private sealed class Purifying : IPlantWaterGene, IGroupedPlantGene
    {
        private readonly WaterTreatmentCatalog treatments;
        internal Purifying(WaterTreatmentCatalog treatments) => this.treatments = treatments;
        public ResourceId? ConflictGroup => PlantGeneGroups.WaterQuality;
        public int Complexity => 3;
        public ResourceId Id => Ps("plant_gene", "purifying");
        public Action<LiquidReaction> Bind(ChemicalCatalog catalog, int rank) => new Purification(catalog, treatments, rank).Treat;
    }
    private sealed class Polluting : IPlantWaterGene, IGroupedPlantGene
    {
        public ResourceId? ConflictGroup => PlantGeneGroups.WaterQuality;
        public int Complexity => -2;
        public ResourceId Id => Ps("plant_gene", "polluting");
        public Action<LiquidReaction> Bind(ChemicalCatalog catalog, int rank)
        {
            var water = catalog.Get(Ps("chemical", "water"));
            var waste = catalog.Get(Ps("chemical", "organic_waste"));
            var microbes = catalog.Get(Ps("chemical", "microbe"));
            var debris = catalog.Get(Ps("chemical", "physical_contaminant"));
            float share = .001f * MathF.Pow(rank, .75f);
            return sample =>
            {
                int clean = sample.GetAmount(water);
                float amount = MathF.Round(clean * share);
                int Portion(Chemical substance, float fraction, int remaining) =>
                    (int)Math.Min(Math.Min(remaining,int.MaxValue - sample.GetAmount(substance)), Math.Floor(amount * fraction));
                int organic = Portion(waste, .5f, clean);
                int microbe = Portion(microbes, .35f, clean - organic);
                int particles = Portion(debris, .15f, clean - organic - microbe);
                int moved = organic + microbe + particles;
                if (moved == 0) return;
                sample.TryConsume(water, moved);
                sample.AddAmount(waste, organic);
                sample.AddAmount(microbes, microbe);
                sample.AddAmount(debris, particles);
            };
        }
    }
    private sealed class Purification
    {
        private readonly Chemical water;
        private readonly List<(Chemical Substance, int Floor)> rules = new();
        private readonly float share;
        internal Purification(ChemicalCatalog catalog, WaterTreatmentCatalog treatments, int rank)
        {
            if (rank < 1) throw new ArgumentOutOfRangeException(nameof(rank));
            water = catalog.Get(Ps("chemical", "water"));
            var mineral = Ps("chemical", "mineral");
            share = Math.Min(.95f, .1f * (float)Math.Pow(rank, .75));
            if (treatments != null)
                foreach (var rule in treatments)
                    if (rule.IncludedInPurifier && !rule.ChemicalId.Equals(mineral) && catalog.TryGet(rule.ChemicalId, out var substance))
                        rules.Add((substance, rule.PurifierFloorBasisPoints / rank));
        }
        public void Treat(LiquidReaction sample)
        {
            int clean = sample.GetAmount(water);
            if (clean == 0) return;
            long removed = 0;
            foreach (var rule in rules)
            {
                int amount = sample.GetAmount(rule.Substance);
                int removable = amount - (int)((long)clean * rule.Floor / 10000);
                if (removable <= 0) continue;
                int take = (int)Math.Min(int.MaxValue - clean - removed,
                    Math.Min(removable, Math.Max(1000, (int)Math.Round(amount * share))));
                sample.TryConsume(rule.Substance, take); removed += take;
            }
            sample.AddAmount(water, removed);
        }
    }

    internal static void Configure(RegistrationPlan plan)
    {
        var hardy = new Hardy();
        plan.OnRegister(AgricultureFlows.PlantGenes, (w, results) =>
        {
            var purifying = new Purifying(results.Get(BuiltInFlows.WaterTreatments));
            w.Register(purifying); w.Register(new Polluting()); w.Register(hardy); w.Register(new Dense());
        });
        plan.OnRegister(BuiltInFlows.Items, (w, results) =>
        {
            var chemicals = w.Chemicals;
            var genes = results.Get(AgricultureFlows.PlantGenes);
            var innate = CropTraits.Bind(genes, ("purifying", 4), ("dense", 1), ("hardy", 1));
            var filterId = Ps("item", "hydroreed_filter");
            var dense = genes[DenseId] as IPlantDurabilityGene;
            int durability = Math.Max(1, checked((int)Math.Round(200 * (dense?.DurabilityMultiplier ?? 1))));
            var cartridge = WaterFilterContent.Cartridge(w, filterId.Id, 2, durability, false, cropCapacity: true);
            var filterArt = new ShopSpriteReference("Items/items_hydroponic_plant", "hydroreed_filter");
            var empty = new GameLiquid(chemicals);
            var contraband = w.Categories.Get(StockItem.Category("contraband"));
            var food = w.Categories.Get(StockItem.Category("food"));
            cartridge.Extend(b =>
            {
                b.Add<ShopSpriteReference>(filterArt);
                var genome = innate.BindProduce(b);
                new HarvestIngredient(genome, () => empty, contraband).Assemble(b);
                new HarvestNutrition(genome, food, () => null).Assemble(b);
            });
            cartridge.DefaultName = "Hydroreed Filter"; cartridge.DefaultUnitValue = 20;
            w.Register(cartridge);
            var seedId = Ps("item", "hydroreed_seed");
            var crop = new HydroponicCrop(filterId, 18, 0, 20, harvest =>
            {
                var outputs = new List<HydroponicHarvestOutput>();
                int filters = 0;
                foreach (var module in harvest.Modules)
                    if (module is IHydroreedFilterModule m) filters = checked(filters + m.FilterYield);
                if (filters > 0)
                {
                    double multiplier = 1;
                    foreach (var (gene, rank) in harvest.Traits.Traits)
                        if (gene is IPlantDurabilityGene fibre)
                            multiplier *= Math.Max(.0001, 1 + (fibre.DurabilityMultiplier - 1) * Math.Pow(rank, .75));
                    int maximum = Math.Max(1, checked((int)Math.Round(200 * multiplier)));
                    outputs.Add(new HydroponicHarvestOutput(filterId, filters, item =>
                    {
                        if (item.TryGet<IHarvestFilterCapacity>(out var filter)) filter.SetCapacity(maximum);
                    }));
                }
                outputs.Add(new HydroponicHarvestOutput(seedId, AnimalChance.Roll(50) ? 2 : 1));
                return outputs;
            }, nutrientLevel: 100, nutrientRange: 100, mineralUsePerStep: 25, contaminantEffect: 0, returnsSeeds: true, producesDurableGoods: true);
            var seedArt = new ShopSpriteReference("Items/items_hydroponic_plant", "hydroreed_seed");
            var shape = ShapeGrid.Rectangle(1, 1);
            var seed = new ItemDefinition(seedId, b =>
            {
                b.Add<IItemShape>(new ItemShape(shape)); b.Add<ShopSpriteReference>(seedArt);
                innate.BindSeed(b, chemicals, crop);
            }) { DefaultName = "Hydroreed Seed", DefaultUnitValue = 20 };
            seed.AddCategory(w.Categories.Get(Ps("category", "seed")));
            w.Register(seed);
            var moduleArt = new ShopSpriteReference("Items/items_module", "farm_module_l6");
            var moduleShape = ShapeGrid.Rectangle(1, 4);
            var module = new FilterModule();
            var filterModule = new ItemDefinition(Ps("item", "farm_module_hydroreed_filter"), b =>
            {
                b.Add<IItemShape>(new ItemShape(moduleShape)); b.Add<ShopSpriteReference>(moduleArt);
                b.Add<IHydroponicModule>(module);
            }) { DefaultName = "Hydroreed Filter Module", DefaultUnitValue = 105 };
            filterModule.AddCategory(w.Categories.Get(Ps("category", "hydroponic_module")));
            filterModule.WithModuleEffect(w, module.FilterYield);
            w.Register(filterModule);
        });
    }
}
