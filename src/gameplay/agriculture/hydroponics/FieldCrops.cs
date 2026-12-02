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

public interface ICropHarvestModule : IHydroponicModule
{
    ResourceId Crop { get; }
    void ModifyHarvest(CropHarvest harvest);
}

public class CropHarvest
{
    public int BaseCount { get; }
    public int Count { get; set; }
    public ResourceId Product { get; set; }
    public bool ReturnSeeds { get; set; } = true;
    public CropHarvest(int count, ResourceId product) { BaseCount = Count = count; Product = product; }
}

public sealed class DreamCapHarvest : CropHarvest
{
    public bool Neutralized { get; set; }
    public DreamCapHarvest(int count, ResourceId product) : base(count, product) { }
}

internal static partial class FieldCrops
{
    internal static ResourceId Item(string name) => new(ResourceId.VanillaSource, "item", name);
    private static ResourceId Category(string name) => new(ResourceId.VanillaSource, "category", name);

    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(AgricultureFlows.PlantGenes, CropTraits.Register);
        plan.OnRegister(BuiltInFlows.Categories, w =>
        {
            w.RegisterCategory("food"); w.RegisterCategory("chemical_supplies"); w.RegisterCategory("poison"); w.RegisterCategory("filter");
        });
        plan.OnRegister(BuiltInFlows.Items, (w, r) => Register(w, r.Get(AgricultureFlows.PlantGenes)));
    }
    private sealed class Module : ICropHarvestModule, IHydroponicPerformanceModule, ISharableComponent
    {
        public ResourceId Crop { get; }
        private readonly Action<CropHarvest> apply;
        public int PerformancePercent { get; }
        public int EfficiencyPercent { get; }
        internal Module(ResourceId crop, Action<CropHarvest> apply, int speed, int efficiency)
        { Crop = crop; this.apply = apply; PerformancePercent = speed; EfficiencyPercent = efficiency; }
        public void ModifyHarvest(CropHarvest harvest) => apply(harvest);
    }

    private sealed class Concealment : IGrowingPlantCategoryTreatment, IHydroponicModule, ISharableComponent
    {
        private readonly ItemCategoryDefinition category;
        private readonly ResourceId? crop;
        internal Concealment(ItemCategoryDefinition category, ResourceId? crop = null) { this.category = category; this.crop = crop; }
        public int EfficiencyPercent => 0;
        public ItemCategoryDefinition RemoveFrom(IGameItem seed) =>
            !crop.HasValue || seed.Definition.Id.Equals(crop.Value) ? category : null;
    }

    private static void Register(ItemWriter w, IReadOnlyDictionary<ResourceId, IPlantGene> genes)
    {
        var chemicals = w.Chemicals;
        var contraband = w.Categories.Get(Category("contraband"));
        var dreamId = Item("dream_cap_seed");
        var neutralizer = new Concealment(contraband, dreamId);
        var smugglersModule = new Concealment(contraband);
        var fruit = CropTraits.Bind(genes, ("complex_genome", 2), ("fast_grower", 2), ("nutritious", 1),
            ("bountiful", 2), ("hardy", 1), ("infertile", 10));
        var cotton = CropTraits.Bind(genes, ("bountiful", 3), ("thirsty", 2), ("frail", 2), ("slow_grower", 1));
        var mushroom = CropTraits.Bind(genes, ("production_dream_cap_mush", 1), ("weak", 1), ("fertile", 1));
        var weed = CropTraits.Bind(genes, ("simple_genome", 2), ("edible", 1), ("unappetizing", 1), ("hardy", 3),
            ("bountiful", 2), ("fast_grower", 2), ("thirsty", 3), ("nutrient_poor", 2));
        RegisterProduce(w, fruit, cotton, mushroom, weed);
        var seedShape = ShapeGrid.Rectangle(1, 1);
        void Seed(string id, string name, string sprite, int price, PlantGeneDefinition innate, string produce,
            int growth, int yield, int water, int nutrients, int range, int mineralUse, double contamination,
            Func<HydroponicHarvestContext, IReadOnlyList<HydroponicHarvestOutput>> harvest)
        {
            var crop = new HydroponicCrop(Item(produce), growth, yield, water, harvest,
                nutrientLevel: nutrients, nutrientRange: range, mineralUsePerStep: mineralUse, contaminantEffect: contamination, returnsSeeds: true);
            var art = new ShopSpriteReference("Items/items_hydroponic_plant", sprite);
            var def = new ItemDefinition(Item(id), b =>
            {
                innate.BindSeed(b, chemicals, crop);
                b.Add<IItemShape>(new ItemShape(seedShape)); b.Add<ShopSpriteReference>(art);
            }) { DefaultName = name, DefaultUnitValue = price };
            if (def.Id.Equals(dreamId)) Contraband.Mark(def, contraband, 1);
            def.AddCategory(w.Categories.Get(Category("seed"))); w.Register(def);
        }
        Seed("nutrifruit_seed", "Nutrifruit Seed", "nutrifruit_seed", 40, fruit, "nutrifruit", 23, 5, 100, 150, 100, 50, 1, HarvestFruit);
        Seed("kotton_seed", "Kotton Seed", "kotton_plant_seed", 20, cotton, "kotton_fiber", 32, 9, 176, 350, 150, 75, 1.26, HarvestCotton);
        Seed("dream_cap_seed", "Dream Cap Seed", "dream_cap_seed", 24, mushroom, "dream_cap", 28, 8, 100, 250, 75, 30, 1.01, HarvestMushrooms);
        Seed("fillerweed_seed", "Fillerweed Seed", "fillerweed_seed", 9, weed, "fillerweed", 11, 4, 287, 100, 100, 75, 0, HarvestWeed);

        void AddModule(string id, string name, string sprite, int height, int price, string seed,
            Action<CropHarvest> apply, int performance, int efficiency, IGrowingPlantCategoryTreatment treatment = null, int restricted = 0, IHarvestInfusionTreatment infusion = null, params object[] effectArguments)
        {
            var module = new Module(Item(seed), apply, performance, efficiency);
            var shape = ShapeGrid.Rectangle(1, height);
            var art = new ShopSpriteReference("Items/items_module", sprite);
            var def = new ItemDefinition(Item(id), b =>
            {
                b.Add<IHydroponicModule>(module); b.Add<ICropHarvestModule>(module);
                if (infusion != null) b.Add<IHarvestInfusionTreatment>(infusion);
                if (treatment != null) b.Add<IGrowingPlantCategoryTreatment>(treatment);
                b.Add<IItemShape>(new ItemShape(shape)); b.Add<ShopSpriteReference>(art);
            }) { DefaultName = name, DefaultUnitValue = price };
            def.WithModuleEffect(w, effectArguments);
            if (restricted > 0) Contraband.Mark(def, contraband, restricted);
            def.AddCategory(w.Categories.Get(Category("hydroponic_module"))); w.Register(def);
        }
        var fabric = Item("kotton_fabric");
        var nightmareProduct = Item("nightmare_cap");
        var smugglerArt = new ShopSpriteReference("Items/items_module", "farm_module6");
        var smugglerShape = ShapeGrid.Rectangle(1, 2);
        var smuggler = new ItemDefinition(Item("farm_module_smuggler"), b =>
        {
            b.Add<IHydroponicModule>(smugglersModule);
            b.Add<IGrowingPlantCategoryTreatment>(smugglersModule);
            b.Add<ShopSpriteReference>(smugglerArt);
            b.Add<IItemShape>(new ItemShape(smugglerShape));
        }) { DefaultName = "Smuggler Module", DefaultUnitValue = 100 };
        smuggler.WithModuleEffect(w);
        smuggler.AddCategory(w.Categories.Get(Category("hydroponic_module"))); w.Register(smuggler);
        AddModule("farm_module_nutrifruit", "Nutrifruit Yield Module", "farm_module_l2", 4, 150, "nutrifruit_seed", crop => crop.Count = checked(crop.Count + 1), -10, -10, effectArguments: new object[] { 1 });
        AddModule("farm_module_kotton_loom", "Kotton Loom", "farm_module_l1", 4, 200, "kotton_seed", crop => crop.Product = fabric, -50, -100);
        var dream = chemicals.Get(new ResourceId(w.Source, "chemical", "dream_cap_mush"));
        var nightmare = chemicals.Get(new ResourceId(w.Source, "chemical", "nightmare_cap_mush"));
        AddModule("farm_module_dream_cap", "Dream Cap Neutralizer", "farm_module_l4", 4, 150, "dream_cap_seed", crop => { crop.Count = checked(crop.Count + 2); if (crop is DreamCapHarvest caps) caps.Neutralized = true; }, 15, 15, neutralizer, infusion: new InfusionTreatment(dream, null), effectArguments: new object[] { 2 });
        AddModule("farm_module_nightmare_cap", "Nightmare Cap Module", "farm_module5", 2, 150, "dream_cap_seed", crop => crop.Product = nightmareProduct, -33, -50, restricted: 3, infusion: new InfusionTreatment(dream, nightmare));
        AddModule("farm_module_fillerweed_production", "Fillerweed Production Module", "farm_module_l5", 4, 115, "fillerweed_seed", crop => { crop.Count = Math.Max(crop.Count, checked(crop.BaseCount + 4)); crop.ReturnSeeds = false; }, 0, -25, effectArguments: new object[] { 4 });
    }

    private static CropHarvest Yield(HydroponicHarvestContext ctx, CropHarvest result = null)
    {
        result ??= new CropHarvest(ctx.DefaultCount, ctx.Crop.HarvestItem);
        foreach (var module in ctx.Modules)
            if (module is ICropHarvestModule effect && effect.Crop.Equals(ctx.SeedId)) effect.ModifyHarvest(result);
        result.Count = Math.Max(0, result.Count);
        return result;
    }

    private static void Seeds(List<HydroponicHarvestOutput> outputs, ResourceId seed, int count) =>
        outputs.Add(new HydroponicHarvestOutput(seed, count));

    private static void Split(List<HydroponicHarvestOutput> outputs, ResourceId product, int count, int health,
        bool reduce, bool huge, int quality, bool edible = false, bool singleForm = false)
    {
        if (reduce)
        {
            double factor = health <= 15 ? .5 : health <= 30 ? .65 : health <= 50 ? .8 : health <= 70 ? .9 : 1;
            count = (int)Math.Round(count * factor);
        }
        void Add(int size, int n)
        {
            if (n > 0) outputs.Add(new HydroponicHarvestOutput(product, n,
                singleForm ? null : item =>
                {
                    if (item.TryGet<ISizedProduce>(out var produce)) produce.SetSize((ProduceSize)size);
                    if (edible && item.TryGet<IMealCap>(out var cap)) cap.MakeEdible();
                }));
        }
        if (singleForm) { Add(0, count); return; }
        if (health <= 15) { Add(0, count); return; }
        if (health <= 50)
        {
            int small = (int)(count * (health <= 30 ? .7 : .3));
            Add(0, small); Add(1, count - small); return;
        }
        if (health <= 90)
        {
            int normal = (int)(count * (health <= 70 ? 1 : health <= 80 ? .8 : .3));
            Add(1, normal); Add(2, count - normal); return;
        }
        int large = !huge || health <= 95 ? count : health <= 99 && quality <= 50 ? count / 2 : 0;
        Add(2, large); Add(3, count - large);
    }
    private static IReadOnlyList<HydroponicHarvestOutput> HarvestFruit(HydroponicHarvestContext ctx)
    {
        var result = new List<HydroponicHarvestOutput>(); var crop = Yield(ctx);
        if (crop.ReturnSeeds) Seeds(result, ctx.SeedId, 3);
        Split(result, crop.Product, crop.Count, ctx.HealthPercent, false, true, ctx.QualityBonus,
            singleForm: !crop.Product.Equals(ctx.Crop.HarvestItem));
        return result;
    }
    private static IReadOnlyList<HydroponicHarvestOutput> HarvestCotton(HydroponicHarvestContext ctx)
    {
        var result = new List<HydroponicHarvestOutput>(); var crop = Yield(ctx);
        if (crop.ReturnSeeds) Seeds(result, ctx.SeedId, ctx.HealthPercent <= 50 ? 1 : ctx.HealthPercent > 80 || AnimalChance.Roll(50) ? 2 : 1);
        Split(result, crop.Product, crop.Count, ctx.HealthPercent, true, false, 0, singleForm: !crop.Product.Equals(ctx.Crop.HarvestItem));
        return result;
    }
    private static IReadOnlyList<HydroponicHarvestOutput> HarvestMushrooms(HydroponicHarvestContext ctx)
    {
        var result = new List<HydroponicHarvestOutput>();
        var crop = new DreamCapHarvest(ctx.DefaultCount, ctx.Crop.HarvestItem);
        Yield(ctx, crop);
        if (crop.ReturnSeeds) Seeds(result, ctx.SeedId, 1);
        if (crop.Neutralized) crop.Product = ctx.Crop.HarvestItem;
        Split(result, crop.Product, crop.Count, ctx.HealthPercent, true, false, 0, crop.Neutralized,
            singleForm: !crop.Product.Equals(ctx.Crop.HarvestItem));
        return result;
    }
    private static IReadOnlyList<HydroponicHarvestOutput> HarvestWeed(HydroponicHarvestContext ctx)
    {
        var crop = Yield(ctx);
        bool sized = ctx.Crop.HarvestItem.Equals(crop.Product);
        var result = new List<HydroponicHarvestOutput> {
            new(crop.Product, Math.Max(1, crop.Count - 1)),
            new(crop.Product, 1, sized ? item => { if (item.TryGet<ISizedProduce>(out var produce)) produce.SetSize(ProduceSize.Small); } : null)
        };
        if (crop.ReturnSeeds) Seeds(result, ctx.SeedId, AnimalChance.Roll(50) ? 2 : 1);
        return result;
    }
}
