using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

public static class FishItems
{
    public static ItemDefinition Define(FishSpeciesDefinition species, FishForm form, ItemCategoryDefinition category)
    {
        if (species == null || category == null) throw new System.ArgumentNullException(species == null ? nameof(species) : nameof(category));
        if (species.FishShapes?.Length != 6 || species.FishShapes[(int)form] == null ||
            (species.StagePower != null && species.StagePower.Length != 6))
            throw new System.ArgumentException("Fish shapes and optional power output use the six species stages.", nameof(species));
        var id = form == FishForm.Roe ? species.Roe.Value : form == FishForm.Fry ? species.Fry.Value : species.Fish;
        var definition = new ItemDefinition(id, b =>
        {
            var fish = species.CreateStock.Value(species, form);
            b.Add<IDynamicItemShape>(new AnimalShape(species.FishShapes, (int)form));
            b.Add<FishStock>(fish);
            b.Add<IItemInfoProvider>(fish);
            b.Add<IAquaticStock>(fish);
            b.Add<IAquaticGrowth>(fish);
            if (form != FishForm.Roe) b.Add<IAquaticYoung>(fish);
            b.Add<IAquaticPrey>(fish);
            if (species.Roe.HasValue) b.Add<IAquaticReproduction>(fish);
            if (form == FishForm.Fish)
            {
                if (species.CreateHarvest.Value(fish) is IHarvestableStock harvest)
                {
                    b.Add<IHarvestableStock>(harvest);
                    if (harvest is IEggLayer layer) b.Add<IEggLayer>(layer);
                }
                var identity = new AnimalIdentity();
                b.Add<AnimalIdentity>(identity);
                b.Add<IHarvestProtection>(identity);
                b.Add<IAnimalMark>(identity);
                b.Add<Unity.Visuals.IRenderAssets>(MarkingPen.AnimalLayers);
            }
            b.Add<IItemProcessor>(fish);
            if (form == FishForm.Roe) b.Add<IItemCalories>(new RoeCalories());
        });
        if (form == FishForm.Fish)
            definition.InitializeNew(item => item.Get<FishStock>().State.Female = species.FemaleOnly || AnimalChance.Roll(50));
        definition.AddCategory(category);
        return definition;
    }

    private sealed class RoeCalories : IItemCalories, ISharableComponent
    {
        public int? Calories => 60;
    }
}

internal static class FishSpeciesContent
{
    private static ResourceId Id(string name) => new(ResourceId.VanillaSource, "item", name);
    private static ShapeGrid Rect(int w, int h) => ShapeGrid.Rectangle(w, h);

    private static FishSpeciesDefinition Tilapia(string name, bool gutter = false, bool graft = false) =>
        new(Id(name), Id(name + "_roe"), Id(name + "_fry"), new[] { 0, 1, 3, gutter ? 6 : 5, gutter ? 10 : 8, gutter ? 16 : 13 },
            new[] { 0, 0, 50, 200, 450, 600 }, new[] { 100, 100, 100, 350, 750, 1000 },
            harvest: fish => new FishHarvest(fish, pelletProof: gutter, gramsPerGraft: graft ? 200 : 0))
        {
            BreedChance = 15,
            MeatGrowthBonus = .25f,
            OldAge = gutter ? 33 : 27,
            Efficiency = gutter ? .85f : graft ? .7f : .9f,
            Waste = graft ? 1 : .5f,
            WasteSensitivity = graft ? 2 : 1,
            Remediation = gutter ? .5f : 0,
            IgnoresWaste = gutter,
            FishShapes = new[] { Rect(1, 1), Rect(2, 2), Rect(2, 1), Rect(2, 2), Rect(3, 2), Rect(3, 2) }
        };

    private static FishSpeciesDefinition Eel(bool electric) =>
        new(Id(electric ? "electric_eel" : "eel"), null, null, new[] { 0, 0, 0, 5, 10, 18 },
            new[] { 0, 0, 150, 600, 1400, 2400 }, new[] { 0, 0, 200, 600, 1200, 2000 }, harvest: fish => new FishHarvest(fish, eelCuts: true))
        {
            OldAge = 36,
            Upkeep = electric ? 5.25f : 3,
            MaxHealth = 120,
            MaxHunger = electric ? 1200 : 800,
            Efficiency = electric ? .75f : .9f,
            Waste = 2,
            GroupCount = 0,
            BreedHungerRatio = 1,
            Diet = FishDiet.Carnivore,
            StagePower = electric ? new[] { 0, 0, 1, 2, 3, 3 } : null,
            FishShapes = new[] { null, null, Rect(3, 2), Rect(4, 2), Rect(5, 2), Rect(5, 2) }
        };

    private static FishSpeciesDefinition Sturgeon() =>
        new(Id("sturgeon"), null, null, new[] { 0, 0, 0, 10, 18, 34 }, new[] { 0, 0, 500, 1500, 3500, 5000 }, new[] { 0, 0, 500, 1500, 3000, 4000 })
        {
            OldAge = 80,
            GroupCount = 0,
            MaxHunger = 800,
            MaxHealth = 150,
            Waste = 1,
            BreedHungerRatio = 1,
            Diet = FishDiet.Carnivore,
            FemaleOnly = true,
            EggGramsPerNight = 40,
            FishShapes = new[] { null, null, Rect(7, 2), Rect(7, 2), Rect(7, 2), Rect(7, 2) }
        };

    internal static void Configure(RegistrationPlan plan) => plan.OnRegister(AgricultureFlows.FishSpecies, writer =>
    {
        writer.Register(Tilapia("tilapia"));
        writer.Register(Tilapia("gutter_tilapia", gutter: true));
        writer.Register(Tilapia("graft_tilapia", graft: true));
        writer.Register(Eel(false));
        writer.Register(Eel(true));
        writer.Register(Sturgeon());
    });

    internal static void Register(ItemWriter writer, ItemCategoryDefinition fish, ItemCategoryDefinition group)
    {
        var definitions = writer.Results.Get(AgricultureFlows.FishSpecies);
        var fishTexts = FishTexts.Bind(writer.Texts.ForSource(writer.Source));
        void Species(FishSpeciesDefinition species, string name, string[] stages, int eggPrice = 0, string fertilized = null, bool medical = false)
        {
            species.Texts ??= fishTexts;
            species.DisplayNameText ??= writer.Texts.ForSource(writer.Source).Bind(species.Fish, "name", name);
            var sprites = System.Array.ConvertAll(stages, key => key == null ? null : new ShopSpriteReference("Items/items_aquaculture", key));
            var fertile = fertilized == null ? null : new ShopSpriteReference("Items/items_aquaculture", fertilized);
            Form(FishForm.Fish);
            if (species.Roe.HasValue) { Form(FishForm.Roe); Form(FishForm.Fry); }
            void Form(FishForm form)
            {
                var definition = FishItems.Define(species, form, form == FishForm.Fish ? fish : group);
                definition.DefaultName = name + (form == FishForm.Roe ? " Roe" : form == FishForm.Fry ? " Fry" : "");
                definition.DefaultUnitValue = form == FishForm.Roe ? eggPrice : 0;
                sprites[(int)form].Bind(definition);
                if (form == FishForm.Roe)
                {
                    definition.AddCategory(writer.Categories.Get(StockItem.Category("food")));
                    if (medical)
                    {
                        definition.AddCategory(writer.Categories.Get(StockItem.Category("medical")));
                    }
                }
                definition.Extend(b => b.Add<IItemSpriteVariant>(new FarmArtwork(item =>
                {
                    if (form == FishForm.Roe && item.Get<IAquaticReproduction>().Fertilized) return fertile;
                    int stage = item.Shape is IAnimalGrowthShape body ? body.Stage : (int)form;
                    return (uint)stage < sprites.Length && sprites[stage] != null ? sprites[stage] : sprites[(int)form];
                })));
                writer.Register(definition);
                if (form == FishForm.Roe && medical)
                    writer.SetSharedComponent<Medical.IDressingMaterial>(definition, new Medical.DressingMaterial(3,
                        item => !item.Get<IAquaticReproduction>().Fertilized));
            }
        }
        void TilapiaStock(string id, string name, string variant, int price, string roe, bool graft = false) =>
            Species(definitions[Id(id)], name, new[] { "roe" + roe, "fries", "tilapia_small" + variant,
                "tilapia" + variant, "tilapia_large" + variant, "tilapia_large" + variant }, price, "roe_fertilized" + roe, graft);
        TilapiaStock("tilapia", "Tilapia", "1", 30, "");
        TilapiaStock("gutter_tilapia", "Gutter Tilapia", "3", 15, "3");
        TilapiaStock("graft_tilapia", "Graft Tilapia", "2", 60, "2", graft: true);
        Species(definitions[Id("eel")], "Eel", new[] { null, null, "eel_small1", "eel1", "eel_large1", "eel_large1" });
        Species(definitions[Id("electric_eel")], "Electric Eel", new[] { null, null, "eel_small2", "eel2", "eel_large2", "eel_large2" });
        Species(definitions[Id("sturgeon")], "Sturgeon", new[] { null, null, "sturgeon", "sturgeon", "sturgeon", "sturgeon" });
    }
}
