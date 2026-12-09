using System;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Unity.Visuals;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Gameplay;

internal static class WineContent
{
    internal static void Configure(RegistrationPlan plan, Func<ResourceId, string, string, string, I18n.TextRef> openingText, ISpriteLayerSource liquidSprites)
    {
        plan.OnRegister(BuiltInFlows.Categories, WineContent.RegisterCategories);
        plan.OnRegister(BuiltInFlows.Items, w => WineContent.Register(w, openingText, liquidSprites));
        plan.OnRegister(BuiltInFlows.WineRecipes, WineRecipes.RegisterRecipes);
    }

    internal static readonly ResourceId Bottle = ResourceId.Parse("ps::item/wine_bottle");

    internal static void RegisterCategories(CategoryWriter writer)
    {
        writer.RegisterCategory("household_good");
        writer.RegisterCategory("substance");
        writer.RegisterCategory("alcohol");
        writer.RegisterCategory("luxury_item");
    }

    internal static WineBottleDefinition CreateBottle(ItemWriter writer, ShapeGrid shape)
    {
        ItemCategoryDefinition Category(string id) => writer.Categories.Get(new ResourceId(writer.Source, "category", id));
        var household = Category("household_good");
        var substance = Category("substance");
        var alcohol = Category("alcohol");
        var luxury = Category("luxury_item");
        var bottle = WineRecipes.CreateBottle(Bottle, shape, writer, ApplyCategories);
        bottle.AddCategory(household);
        void ApplyCategories(IGameItem item, IWineBottle wine)
        {
            bool drinkable = wine.Stage == WineStage.Finished && wine.AlcoholStrength > 0;
            item.Categories.Set(household, wine.Stage == WineStage.Preparing);
            item.Categories.Set(substance, drinkable);
            item.Categories.Set(alcohol, drinkable);
            item.Categories.Set(luxury, drinkable && !wine.IsCounterfeit && wine.QualityTier >= 4);
        }
        return bottle;
    }

    internal static void Register(ItemWriter writer, Func<ResourceId,string,string,string,TextRef> bind, ISpriteLayerSource sprites)
    {
        sprites ??= writer.Assets.HasHost ? writer.Assets : null;
        var restriction = writer.Categories.Get(StockItem.Category("contraband"));
        var household = writer.Categories.Get(StockItem.Category("household_good"));
        var texts = writer.Texts.ForSource(Bottle.Source);
        var bottle = CreateBottle(writer, ShapeGrid.Rectangle(1, 4));
        bottle.DefaultName = "Wine Bottle";
        var empty = texts.Bind(Bottle, "name", bottle.DefaultName);
        var bloom = texts.Bind(Bottle, "bloomberryName", "Bloomberry Wine");
        var gloom = texts.Bind(Bottle, "gloomberryName", "Gloomberry Wine");
        var emptyDescription = texts.Bind(Bottle, "description", "");
        var bloomDescription = texts.Bind(Bottle, "bloomberryDescription", "");
        var gloomDescription = texts.Bind(Bottle, "gloomberryDescription", "");
        string Select(IWineBottle wine, TextRef original, TextRef genuine, TextRef counterfeit) =>
            wine.Stage != WineStage.Finished ? original.Value : wine.IsCounterfeit ? counterfeit.Value : genuine.Value;
        bottle.NameSource = item => Select(item.Get<IWineBottle>(), empty, bloom, gloom);
        bottle.DescriptionSource = item => Select(item.Get<IWineBottle>(), emptyDescription, bloomDescription, gloomDescription);

        bottle.Extend(b => b.Add<IContraband>(new Contraband(restriction, 2)));
        var label = new ResourceId(writer.Source, "machine", "wine");
        TextRef Hint(string field, string key, string fallback) => bind?.Invoke(label, field, key, fallback) ?? texts.Bind(label, field, fallback);
        bottle.RemainingText = Hint("remaining", "mech_wine_fermenting_remaining", "Fermentation remaining: {0} days");
        bottle.AgeText = Hint("age", "mech_wine_age", "Aged {0} days");
        bottle.StartText = Hint("start_fermenting", "mech_wine_start_fermenting", "Start Fermenting");
        bottle.NoIngredientsText = Hint("no_ingredients", "mech_wine_no_ingredients", "Not Enough Ingredients To Start Fermentation");
        bottle.NoWaterText = Hint("no_water", "mech_wine_no_water", "Not Enough Water To Start Fermentation");
        bottle.SetQualityLabels(new[]
        {
            Hint("quality_undrinkable", "mech_condition_wine_undrinkable", "Undrinkable"),
            Hint("quality_bucket_brew", "mech_condition_wine_bucket_brew", "Bucket Brew"),
            Hint("quality_homebrew", "mech_condition_wine_homebrew", "Homebrew"),
            Hint("quality_production", "mech_condition_wine_production", "Production Wine"),
            Hint("quality_reserve", "mech_condition_wine_reserve", "Reserve"),
            Hint("quality_master_vintage", "mech_condition_wine_master_vintage", "Master Vintage")
        });
        WineArtwork.BindBottle(bottle, sprites);
        writer.Register(bottle);
        writer.Edit(bottle.UpdateStageCategories).RegAfter((ref FunctionCall<(IGameItem Item, IWineBottle Wine), ValueTuple> call) =>
        {
            var (item, wine) = call.Arguments;
            item.Categories.Set(restriction, wine.Stage == WineStage.Finished && wine.IsCounterfeit);
        });
        writer.SetContentWindowBuilder(Bottle, item =>
        {
            var wine = item.Get<IWineBottle>();
            var layout = item.Get<IItemInventoryPanel>();
            var commands = item.Get<IItemCommands>();
            return new ItemInventoryWindow(layout, commands, null, controls => controls.SectionRow(
                MachineSection.Inventory(layout, 0), MachineSection.Actions(commands)), sectionFrames: true)
            { KeepOpen = () => wine.Stage == WineStage.Preparing };
        },item => item.Get<IWineBottle>().Stage == WineStage.Preparing);

        var rack = new WineRackDefinition(StockItem.Item("wine_rack"), ShapeGrid.Rectangle(3, 3), PurifierRules.AcceptPurifierNote)
            { DefaultName = "AgeWell", DefaultUnitValue = 350 };
        rack.AddCategory(writer.Categories.Get(StockItem.Category("container")));
        rack.AddCategory(writer.Categories.Get(StockItem.Category("standard_machine")));
        WineArtwork.BindRack(rack, sprites);
        writer.Register(rack);
        writer.SetWindowBuilder(rack.Id, ItemInventoryWindow.FromItem);

        var packet = ShapeGrid.Rectangle(1, 2);
        Yeast("wine_yeast", "Wine Yeast", "yeast", packet, 10, new WineYeast(2));
        Yeast("wine_superyeast", "Super Yeast", "superyeast", packet, 20, new WineYeast(4));
        Yeast("wine_yeast_red", "Illegal Yeast", "illegal_yeast", packet, 8, new WineYeast(2, counterfeit: true));
        Yeast("wine_yeast_infinite", "Yeast Bioreactor", "yeast_gen", ShapeGrid.Rectangle(2, 2), 250, new WineYeast(2, reusable: true));
        void Yeast(string id, string name, string sprite, ShapeGrid shape, int price, WineYeast yeast)
        {
            var def = new ItemDefinition(StockItem.Item(id), shape, b => b.Add<IWineYeast>(yeast))
                { DefaultName = name, DefaultUnitValue = price };
            new ShopSpriteReference(WineArtwork.Atlas, sprite).Bind(def);
            def.AddCategory(household);
            if (yeast.Counterfeit) Contraband.Mark(def, restriction, 1);
            writer.Register(def);
        }
    }
}
