using System.Collections.Generic;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

internal static class HusbandryContent
{
    private static readonly (ResourceId Id, float Value)[] RatGenes =
    {
        (Rat.Growth,1), (Rat.HungerRate,65), (Rat.Fertility,50), (Rat.Litter,3),
        (Rat.Immunity,30), (Rat.MaxHealth,100), (Rat.Longevity,1)
    };
    internal static ResourceId Item(string name) => new(ResourceId.VanillaSource, "item", name);
    internal static void Configure(RegistrationPlan plan)
    {
        FishSpeciesContent.Configure(plan);
        HarvestLedger.Register(plan);
        plan.OnRegister(BuiltInFlows.Items, writer =>
            writer.OnShopCreated(shop => shop.Set<IAnimalRoamingArea>(new ShopAnimalAreas(shop))));
        SkinningKnife.Register(plan);
        plan.OnRegister(BuiltInFlows.Categories, writer =>
        {
            foreach (var name in new[] { "container", "fish", "fish_group", "feed_dispenser", "auto_butcher", "allowed_in_cage", "toolbox_item" })
                writer.RegisterCategory(name).ShowInTooltip = false;
            writer.RegisterCategory("machine");
        });
        plan.OnRegister(AgricultureFlows.AnimalGenes, writer =>
        {
            foreach (var gene in RatGenes) writer.Register(new AnimalGene(gene.Id, gene.Value));
        });
        plan.OnRegister(BuiltInFlows.Items, (writer, results) =>
        {
            var registered = results.Get(AgricultureFlows.AnimalGenes);
            var genes = new List<IQuantitativeAnimalGene>();
            foreach (var gene in RatGenes)
                genes.Add(registered[gene.Id] as IQuantitativeAnimalGene ?? throw new System.InvalidOperationException("Rat requires quantitative gene " + gene.Id));
            var chemistry = writer.Chemistry;
            ItemCategoryDefinition Category(string name) => writer.Categories.Get(new ResourceId(writer.Source, "category", name));
            void Register(ItemDefinition def, string category)
            {
                def.AddCategory(Category(category));
                writer.Register(def);
            }
            var ras = RasRules.CreateRas(ShapeGrid.Rectangle(4, 3));
            ras.SetRemediationRules(results.Get(AgricultureFlows.RasRemediations));
            ras.BindTexts(writer.Texts.ForSource(writer.Source));
            FarmArtwork.Stock(ras, "Recirculating Aquaculture System", 300, "Items/items_aquaculture", "ras_empty");
            var rasSprites = new[] { new ShopSpriteReference("Items/items_aquaculture", "ras_empty"),
                new ShopSpriteReference("Items/items_aquaculture", "ras"), new ShopSpriteReference("Items/items_aquaculture", "ras_full") };
            ras.Extend(b => b.Add<IItemSpriteVariant>(new FarmArtwork(item => {
                var tank = item.Get<IRasMachine>();
                bool wet = tank.GetSlot(1).Item?.TryGet<ILiquidContainer>(out var liquid) == true && liquid.Contents.Volume > 0;
                return rasSprites[wet ? tank.HasStock ? 2 : 1 : 0];
            })));
            Register(ras, "container");
            writer.SetWindowBuilder(ras.Id, ItemInventoryWindow.FromItem);
            var cage = new RatCageDefinition(Item("animal_cage"), ShapeGrid.Rectangle(4, 3));
            CageConditionInfo.Register(cage,writer.Texts.ForSource(writer.Source));
            FarmArtwork.Stock(cage, "Animal Cage", 250, "Items/items_husbandry", "animal_cage");
            cage.AddCategory(Category("protected_property"));
            Register(cage, "container");
            writer.SetWindowBuilder(cage.Id, ItemInventoryWindow.FromItem);
            var capacity = new LiquidCapacity(12_000_000);
            StockItem.Define(writer, "ras_water_tank", "RAS Water Tank", 0, "Items/items_aquaculture", "ras_tank", 3, 3, b =>
            {
                new LiquidContainer(chemistry, maximumVolume: capacity.Microlitres).Register(b);
                LiquidPourTarget.Register(b);
                b.Add<ILiquidCapacity>(capacity);
            }, "container", "protected_property");
            FishSpeciesContent.Register(writer, Category("fish"), Category("fish_group"));
            var drugs = LivestockSerum.Register(writer);
            var concentration = writer.Texts.ForSource(writer.Source).Bind(Item("rat"), "concentration", "{0}: {1} µL (−{2} µL/day)");
            var ratTexts = RatTexts.Bind(writer.Texts.ForSource(writer.Source), Item("rat"));
            writer.Register(RatDefinition(genes, drugs, concentration, ratTexts));
            WasteItem("feces_small", "Small Droppings", "feces_small", 1);
            WasteItem("feces_medium", "Droppings", "feces", 2);
            WasteItem("feces_large", "Large Droppings", "feces_large", 4);
            void WasteItem(string id, string name, string sprite, int size)
            {
                ChemicalAmount Amount(string chemical, int ml) => new(writer.Chemicals.Get(
                    new ResourceId(writer.Source, "chemical", chemical)), ml * size * 1000);
                var composition = new BlendableIngredient(new GameLiquid(writer.Chemicals, components: new[] {
                    Amount("organic_waste", 10), Amount("debris", 1), Amount("microbe", 4) }));
                StockItem.Define(writer, id, name, 0, "Items/items_husbandry", sprite, size == 4 ? 2 : 1, 1, b =>
                {
                    b.Add<IAnimalWaste>(new Waste());
                    b.Add<IBlendableIngredient>(composition);
                    b.Add<IItemTargetTool>(new SolubleIngredient());
                });
            }
            HusbandrySupplies.Register(writer, Register);
            MouseTrap.Register(writer);
            MarkingPen.Register(writer);
            var robot = new VacuumRobotDefinition(writer);
            writer.Register(robot);
            writer.SetWindowBuilder(robot.Id, ItemInventoryWindow.FromItem);
        });
    }

    internal static ItemDefinition Define(string name, int width, int height, System.Action<ItemBuilder> assemble)
    {
        var grid = ShapeGrid.Rectangle(width, height);
        return new ItemDefinition(Item(name), b => { b.Add<IItemShape>(new ItemShape(grid)); assemble(b); });
    }
    private sealed class Waste : IAnimalWaste, ISharableComponent { }

    private static ItemDefinition RatDefinition(IReadOnlyList<IQuantitativeAnimalGene> genes, AnimalDrug[] drugs, I18n.TextRef concentration, RatTexts ratTexts)
    {
        var shapes = new[] { ShapeGrid.Rectangle(2,1),ShapeGrid.Rectangle(3,1),ShapeGrid.Rectangle(3,1),
            ShapeGrid.Rectangle(3,2),ShapeGrid.Rectangle(4,2) };
        var definition = new ItemDefinition(Item("rat"), b =>
        {
            var genome = new AnimalGenome(genes);
            var rat = new Rat(genome, b.Factory, info: ratTexts);
            b.Add<IAnimalIngester>(new AnimalIngester(genome, concentration, drugs));
            b.Add<IAnimalGeneHost>(genome);
            b.Add<ICreatureGeneHost>(genome);
            b.Add<Rat>(rat);
            b.Add<IItemInfoProvider>(rat);
            b.Add<ILivestockBreeder>(rat);
            b.Add<INewbornLivestock>(rat);
            b.Add<ILivestockCrowdingTarget>(rat);
            var harvest = new RatHarvest(rat);
            b.Add<IHarvestableStock>(harvest);
            b.Add<ILandHarvestTraits>(harvest);
            b.Add<Shop.ISalvageTarget>(rat);
            var identity = new AnimalIdentity();
            b.Add<AnimalIdentity>(identity);
            b.Add<IHarvestProtection>(identity);
            b.Add<IAnimalMark>(identity);
            b.Add<Unity.Visuals.IRenderAssets>(MarkingPen.AnimalLayers);
            b.Add<ILivestockAnimal>(rat);
            b.Add<IItemProcessor>(rat);
            b.Add<IDynamicItemShape>(new AnimalShape(shapes, 0));
        });
        FarmArtwork.Stock(definition, "Rat", 0, "Items/items_husbandry", "rat_s_m");
        var sprites = new ShopSpriteReference[5, 2, 2];
        var sizes = new[] { "s", "m", "l", "xl", "xxl" };
        for (int stage = 0; stage < sizes.Length; stage++)
            for (int sex = 0; sex < 2; sex++)
                for (int dead = 0; dead < 2; dead++)
                    sprites[stage, sex, dead] = new ShopSpriteReference("Items/items_husbandry",
                        "rat_" + sizes[stage] + (sex == 0 ? "_m" : "_f") + (dead == 0 ? "" : "_d"));
        definition.Extend(b => b.Add<IItemSpriteVariant>(new FarmArtwork(item => {
            var rat = item.Get<Rat>();
            int size = item.Shape is IAnimalGrowthShape body ? System.Math.Clamp(body.Stage, 0, 4) : 0;
            return sprites[size, rat.State.Female ? 1 : 0, rat.Dead ? 1 : 0];
        })));
        definition.InitializeNew(item => item.Get<Rat>().InitializeNew());
        return definition;
    }
}
