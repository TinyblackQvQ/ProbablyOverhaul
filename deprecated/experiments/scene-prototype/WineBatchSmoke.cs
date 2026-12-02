using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using UnityEngine;
using NativeItem = global::GameItem;

namespace ProbablyOverhaul.Integration;

internal static class WineBatchSmoke
{
    internal static readonly bool Requested = Environment.GetCommandLineArgs().Contains("-po-wine-batch");
    private const string ExternalId = "po_wine_batch_yeast";
    private static readonly ResourceId yeastId = new("ps", "item", ExternalId);
    private static readonly ResourceId fruitId = new("vintner", "item", "fruit");
    private static ModItemDirectory directory;
    private static int creations;

    internal static void RegisterFramework()
    {
        var service = ModHelper.Lookup<InstalledGameContent>(InstalledGameContent.ModId, InstalledGameContent.ServiceKey);
        service?.Register(new ExternalWineContent());
    }

    private sealed class ExternalWineContent : ContentMod
    {
        internal ExternalWineContent() : base("vintner", "ps") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Items, items =>
            {
                var shape = ShapeGrid.Rectangle(1, 1);
                items.Register(new ItemDefinition(fruitId, b => {
                    b.Add<IItemShape>(new ItemShape(shape));
                    b.Add<IWineIngredient>(new WineIngredient(2));
                }));
                items.Register(new ItemDefinition(yeastId, b => {
                    b.Add<IItemShape>(new ItemShape(shape));
                    b.Add<IWineYeast>(new WineYeast(5, counterfeit: true));
                }));
            });
        }
    }

    // This IMod contributes through the same public callback as a Mod without a framework dependency.
    internal static void RegisterNative(ModItemDirectory target)
    {
        directory = target;
        Require(target.Add(ExternalId, () => MakeExternal(3)), "register through OnModItemDirectoryInit");
    }

    private static NativeItem MakeExternal(int power)
    {
        creations++;
        var item = DirectoryMaster.Create<NativeItem>("wine_yeast");
        WineHelper.InitYeast(item, power);
        return item;
    }

    internal static void Check(ContentRegistration prototype)
    {
        var service = ModHelper.Lookup<InstalledGameContent>(InstalledGameContent.ModId, InstalledGameContent.ServiceKey);
        bool installed = service?.IsReady == true;
        if (Environment.GetCommandLineArgs().Contains("-po-check-installed")) Require(installed, "ordinary IMod published its service");
        var content = installed ? service.Framework : prototype;
        var items = content.Items;
        VanillaItemReference external = default;
        Require(directory != null && creations == 0 &&
            (installed ? service.GetNativeItemIds() : VanillaItemCatalog.GetNativeIdentifiers()).Contains(ExternalId) &&
            (installed ? service.TryGetNativeItem(ExternalId, out external) : VanillaItemCatalog.TryGetNative(ExternalId, out external)) &&
            external.NativeId == ExternalId && creations == 0, "discover an external registration without creating an item");
        if (installed)
            Require(service.TryGetItem(yeastId, out var overlap) && overlap.NativeId == ExternalId &&
                overlap.FrameworkDefinition == items.Get(yeastId), "both Mods' contributions are available under the same ID");
        Require(directory.Set(ExternalId, () => MakeExternal(7)), "replace the public native factory");
        var replacement = external.CreateNative();
        try { Require(creations == 1 && replacement.GetTagReadonly(WineHelper.WINE_YEAST_POWER_INT).GetInt() == 7, "follow a later Set"); }
        finally { replacement.Destroy(); }
        Require(directory.Remove(ExternalId) && !VanillaItemCatalog.TryGetNative(ExternalId, out _), "follow a later Remove");
        bool missing = false;
        try { external.CreateNative(); } catch (KeyNotFoundException) { missing = true; }
        Require(missing, "a saved reference follows removal");
        if (installed)
        {
            Require(service.TryGetItem(yeastId, out var remaining) && remaining.NativeId == null &&
                remaining.FrameworkDefinition == items.Get(yeastId), "removing a native entry preserves the framework definition");
            CheckExternalIngredients(content);
        }
        Require(VanillaItemCatalog.TryGetRegistrations(items, WineContent.Bottle, out var both) &&
            both.FrameworkDefinition is WineBottleDefinition && both.NativeId == "wine_bottle", "both registrations at a translated ID remain accessible");

        foreach (var name in new[] { "wine_yeast", "wine_superyeast", "wine_yeast_red", "wine_yeast_infinite", "wine_bottle" })
        {
            using var item = content.ItemFactory.Create("ps::item/" + name);
            var original = DirectoryMaster.Item(name);
            try
            {
                var shape = item.Components.Get<IItemShape>().Grid;
                var grid = original.shape;
                Require(shape.Width == grid.globalWidth && shape.Height == grid.globalHeight &&
                    item.UnitValue == original.unitValue, name + " dimensions and value");
                for (int y = 0; y < shape.Height; y++)
                    for (int x = 0; x < shape.Width; x++)
                        Require(shape.Contains(x, y) == (grid.Get(grid.minX + x, grid.minY + y) != 0), name + " occupied cells");
                if (item.Components.TryGet<IWineYeast>(out var yeast))
                    Require(yeast.Power == original.GetTagReadonly(WineHelper.WINE_YEAST_POWER_INT).GetInt() &&
                        yeast.Counterfeit == original.IsTag(WineHelper.WINE_YEAST_ILLEGAL_TAG) &&
                        yeast.Reusable == original.IsTag(WineHelper.WINE_YEAST_REUSABLE_TAG), name + " yeast properties");
            }
            finally { original.Destroy(); }
        }
        CompareFermentation(content, "wine_superyeast");
        CompareFermentation(content, "wine_yeast_red");
        Debug.Log($"[PO.Wine] PASS published wine bottle and four yeasts, ordinary/counterfeit native cycles, public Mod directory Add/Set/Remove. Installed service={installed}.");
    }

    private static void CheckExternalIngredients(ContentRegistration content)
    {
        var water = content.Chemicals.Get(ResourceId.Parse("ps::chemical/water"));
        foreach (var ingredientId in new[] { fruitId, yeastId })
        {
            using var bottle = content.ItemFactory.Create(WineContent.Bottle);
            using var ingredient = content.ItemFactory.Create(ingredientId);
            var wine = bottle.Components.Get<IWineBottle>();
            var sample = new GameLiquid(content.Chemicals, components: new[] { new ChemicalAmount(water, 750_000) });
            Require(bottle.Components.Get<ILiquidContainer>().SetContents(sample) && wine.TryPutIngredient(ingredient, 0, 0) &&
                wine.TryStartFermentation(new List<IGameItem>()) == WineStartResult.Started &&
                wine.RecipeId.Equals(ingredientId.Equals(fruitId) ? WineRecipes.OrdinaryRecipe : WineRecipes.CounterfeitRecipe),
                "an external component selects the built-in recipe under its own item ID");
        }
        Debug.Log("[PO.Wine] PASS dependent IMod.OnEnable contribution, overlapping registrations and recipes with external ingredients.");
    }

    private static void CompareFermentation(ContentRegistration content, string yeastId)
    {
        var factory = content.ItemFactory;
        using var bottle = factory.Create(WineContent.Bottle);
        using var berry = factory.Create(WineRecipes.Berry);
        using var yeast = factory.Create("ps::item/" + yeastId);
        var original = DirectoryMaster.Item("wine_bottle");
        try
        {
            var slot = (GameGridInventory)MachineHelper.GetBodyStorage(original, 0);
            var nativeBerry = DirectoryMaster.Item("wine_berry");
            WineHelper.SetBerryCondition(nativeBerry, 2);
            GraphUtils.TryAcceptAll(slot, nativeBerry);
            GraphUtils.TryAcceptAll(slot, DirectoryMaster.Item(yeastId));
            original.ModifyTag(Liquid.GetCurrentPartFromId("water"), t => t.Enable().SetInt(750_000));
            Require(slot.childItems.Count == 2 && WineHelper.TryStartFermentation(original), "start original fermentation");

            var wine = bottle.Components.Get<IWineBottle>();
            var water = content.Chemicals.Get(ResourceId.Parse("ps::chemical/water"));
            var sample = new GameLiquid(content.Chemicals, components: new[] { new ChemicalAmount(water, 750_000) });
            berry.Components.Get<IBloomberryFruit>().SetGrade(2, 0);
            Require(bottle.Components.Get<ILiquidContainer>().SetContents(sample) && wine.TryPutIngredient(berry, 0, 0) && wine.TryPutIngredient(yeast, 2, 0) &&
                wine.TryStartFermentation(new List<IGameItem>()) == WineStartResult.Started &&
                wine.Score == original.GetTagReadonly(WineHelper.WINE_SCORE_INT).GetInt() &&
                wine.FermentationPower == original.GetTagReadonly(WineHelper.WINE_YEAST_POWER_INT).GetInt(), "match starting score and yeast power");
            using var saved = factory.Restore(factory.SaveToString(bottle));
            wine = saved.Components.Get<IWineBottle>();
            for (int i = 0; i < 3; i++)
            {
                original.onCycleEndSlotItemFunc(original, original.parentInventory, original.GetIncompleteSlotInInventory());
                wine.AdvanceNight();
                Require((int)wine.Stage == original.GetTagReadonly(WineHelper.WINE_CONTAINER_STATE).GetInt() &&
                    wine.Score == original.GetTagReadonly(WineHelper.WINE_SCORE_INT).GetInt() &&
                    saved.UnitValue == original.unitValue && wine.AlcoholStrength == original.GetTagReadonly("ALCOHOL_VALUE").GetInt(),
                    "match the original cycle for " + yeastId);
            }
            int alcohol = wine.AlcoholStrength;
            Require(saved.Components.Get<IDrinkableAlcohol>().TryDrink(out var strength) && strength == alcohol &&
                wine.Stage == WineStage.Preparing && saved.UnitValue == 15 &&
                !saved.Components.Get<IDrinkableAlcohol>().TryDrink(out _), "drain the finished wine once and reuse the empty bottle");
        }
        finally { original.Destroy(); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
