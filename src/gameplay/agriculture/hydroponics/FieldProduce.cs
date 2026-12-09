using System;
using System.Collections.Generic;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Agriculture;

internal static partial class FieldCrops
{
    private static void RegisterProduce(ItemWriter w, PlantGeneDefinition fruit, PlantGeneDefinition cotton, PlantGeneDefinition mushroom, PlantGeneDefinition weed)
    {
        var catalog = w.Chemicals;
        Chemical Substance(string name) => catalog.Get(new Resources.ResourceId(w.Source, "chemical", name));
        var empty = new GameLiquid(catalog);
        var food = w.Categories.Get(Category("food"));
        var contraband = w.Categories.Get(Category("contraband"));
        var supplies = w.Categories.Get(Category("chemical_supplies"));
        var texts = w.Texts.ForSource(w.Source);
        I18n.TextRef Name(string id, string field, string fallback) => texts.Bind(Item(id),field,fallback);

        ItemDefinition Produce(PlantGeneDefinition traits, string id, int standard, ProduceForm[] forms, string[] categories, bool foodValue = false,
            Action<IGameItem, int> applyCategories = null, int restricted = 0)
        {
            var def = new ItemDefinition(Item(id), b =>
            {
                var produce = new CropProduce(forms, standard, applyCategories);
                b.Add<CropProduce>(produce);
                if (forms.Length > 1) b.Add<ISizedProduce>(produce);
                if (applyCategories != null) b.Add<IMealCap>(new MealCap(produce));
                b.Add<IDynamicItemShape>(produce);
                b.Add<IItemUnitValue>(produce);
                b.Add<IItemSpriteVariant>(produce);
                var genome = traits.BindProduce(b);
                new HarvestNutrition(genome, food, () => foodValue ? produce.Current.Calories : null).Assemble(b);
                new HarvestIngredient(genome, () => produce.Current.Composition ?? empty, contraband,
                    () => produce.Current.Infusion != null && produce.Current.ConvertTo == null ? 0 : restricted,
                    () => produce.Current.Infusion, () => produce.Current.ConvertTo).Assemble(b);
            }) { DefaultName = forms[standard].Name.Value, DefaultUnitValue = forms[standard].Price,
                NameSource = item => item.Get<CropProduce>().Name };
            if (restricted > 0) def.AddCategory(contraband);
            foreach (string cat in categories) def.AddCategory(w.Categories.Get(Category(cat)));
            w.Register(def);
            return def;
        }
        GameLiquid Composition(float scale, params (string Id, float Ml)[] formula)
        {
            var result = new GameLiquid(catalog);
            foreach (var part in formula)
                result.SetAmount(Substance(part.Id), (int)((double)(part.Ml * scale) * 1000));
            return result;
        }
        ProduceForm Fruit(string sprite, string field, string name, int size, int price, int grams, int calories) =>
            new(sprite, size, size, Name("nutrifruit",field,name), price, calories,
                Composition(grams / 100f, ("water", 78.55f), ("starch", 17.33f), ("protein", 2), ("sugar", .67f),
                    ("mineral", .67f), ("organic_waste", .33f), ("microbe", .33f), ("physical_contaminant", .12f)));
        Produce(fruit, "nutrifruit", 1, new[] {
            Fruit("nutrifruit_s", "small_name", "Small Nutrifruit", 1, 8, 150, 144), Fruit("nutrifruit", "name", "Nutrifruit", 2, 12, 250, 240),
            Fruit("nutrifruit_l", "large_name", "Large Nutrifruit", 2, 18, 400, 384), Fruit("nutrifruit_xl", "huge_name", "Huge Nutrifruit", 3, 32, 800, 768)
        }, new[] { "food" }, foodValue: true);
        Produce(cotton, "kotton_fiber", 1, new[] {
            new ProduceForm("kotton_plant_s", 1, 1, Name("kotton_fiber","small_name","Small Kotton Fiber"), 36, null, null),
            new ProduceForm("kotton_plant", 1, 2, Name("kotton_fiber","name","Kotton Fiber"), 46, null, null),
            new ProduceForm("kotton_plant_l", 2, 2, Name("kotton_fiber","large_name","Large Kotton Fiber"), 60, null, null)
        }, new[] { "material" });
        Produce(weed, "fillerweed", 1, new[] {
            new ProduceForm("fillerweed_s", 1, 1, Name("fillerweed","small_name","Small Fillerweed"), 7, 155, null),
            new ProduceForm("fillerweed", 1, 2, Name("fillerweed","name","Fillerweed"), 11, 259, null)
        }, new[] { "food" }, foodValue: true);

        var nightmareMush = Substance("nightmare_cap_mush");
        var dreamMush = Substance("dream_cap_mush");
        ProduceForm Mushroom(string sprite, int width, int height, float grams, int price, bool meal = false, bool nightmare = false)
        {
            float scale = grams / 32.5f;
            var sample = Composition(scale, ("water", nightmare ? 8 : 4), ("protein", 2), ("mineral", .5f),
                ("microbe", nightmare ? 5 : 2), ("physical_contaminant", 2));
            var active = nightmare ? nightmareMush : dreamMush;
            if (meal) sample.SetAmount(Substance("plant_matter"), (int)((double)(22f * scale) * 1000));
            else
            {
                sample.SetAmount(active, (int)((double)((nightmare ? 18f : 27.333f) * scale) * 1000));
            }
            string name = nightmare ? "Nightmare Cap" : meal ? "Meal Cap" : "Dream Cap";
            string size = grams < 32.5f ? "Small " : grams > 32.5f ? "Large " : "";
            string field = (meal ? "edible_" : "") + (grams < 32.5f ? "small_name" : grams > 32.5f ? "large_name" : "name");
            return new ProduceForm(sprite, width, height, Name(nightmare ? "nightmare_cap" : "dream_cap",field,size + name),
                price, nightmare ? null : (int)(grams * (meal ? 6 : 3)), sample, dreamMush, meal ? null : active);
        }
        var meal = Mushroom("meal_cap", 1, 2, 32.5f, 19, true);
        var mealIngredient = new BlendableIngredient(meal.Composition);
        var mealFood = new GroceryNutrition(meal.Calories.Value, false, false);
        StockItem.Define(w, "meal_cap", "Meal Cap", meal.Price, meal.Art, 1, 2, b =>
        {
            b.Add<IBlendableIngredient>(mealIngredient);
            b.Add<IItemCalories>(mealFood);
            b.Add<IAnimalFood>(mealFood);
        }, "food");
        var dreamCap = Produce(mushroom, "dream_cap", 1, new[] {
            Mushroom("dream_cap_s", 1, 1, 20.5f, 17), Mushroom("dream_cap", 1, 2, 32.5f, 23), Mushroom("dream_cap_l", 2, 2, 75, 31),
            Mushroom("meal_cap_s", 1, 1, 20.5f, 13, true), Mushroom("meal_cap", 1, 2, 32.5f, 19, true),
            Mushroom("meal_cap_l", 2, 2, 75, 27, true)
        }, new[] { "chemical_supplies" }, foodValue: true, applyCategories: (item, form) =>
        {
            item.Categories.Set(food, form >= 3);
            item.Categories.Set(supplies, form < 3);
        }, restricted: 2);
        var dreamDescription = texts.Bind(dreamCap.Id, "description");
        var edibleDescription = texts.Bind(dreamCap.Id, "edible_description");
        dreamCap.DescriptionSource = item => (item.Get<CropProduce>().IsEdibleCap ? edibleDescription : dreamDescription).Value;
        Produce(mushroom, "nightmare_cap", 0, new[] { Mushroom("nightmare_cap", 1, 2, 32.5f, 26, nightmare: true) },
            new[] { "chemical_supplies", "poison" }, restricted: 3);

        var fabric = WaterFilterContent.Cartridge(w, "kotton_fabric", 1, 1000, false, minimumParticleSize: 150, width: 3, wearPricing: FilterWearPricing.HalfAtZero);
        var art = new ShopSpriteReference("Items/items_armor", "kotton_fabric");
        fabric.Extend(b =>
        {
            b.Add<ShopSpriteReference>(art);
            var genome = cotton.BindProduce(b);
            new HarvestIngredient(genome, () => empty, contraband).Assemble(b);
            new HarvestNutrition(genome, food, () => null).Assemble(b);
        });
        fabric.DefaultName = "Kotton Fabric"; fabric.DefaultUnitValue = 65;
        fabric.AddCategory(w.Categories.Get(Category("material")));
        fabric.AddCategory(w.Categories.Get(Category("filter")));
        w.Register(fabric);
    }
}
