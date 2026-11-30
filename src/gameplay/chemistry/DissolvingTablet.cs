using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Chemistry;

internal static class DissolvingTablet
{
    internal static void Register(ItemWriter writer)
    {
        void Tablet(string id, string name, string chemical, string atlas, int price, params string[] categories)
        {
            var matter = writer.Chemicals.Get(new ResourceId(writer.Source, "chemical", chemical));
            var solid = new BlendableIngredient(new GameLiquid(writer.Chemicals,
                components: new[] { new ChemicalAmount(matter, 15000) }));
            var art = new ShopSpriteReference(atlas, id);
            var shape = ShapeGrid.Rectangle(1, 1);
            var def = new ItemDefinition(new ResourceId(writer.Source, "item", id), b =>
            {
                b.Add<IItemShape>(new ItemShape(shape));
                b.Add<ShopSpriteReference>(art);
                b.Add<IBlendableIngredient>(solid);
                b.Add<IItemTargetTool>(new SolubleIngredient());
            }) { DefaultName = name, DefaultUnitValue = price };
            foreach (var category in categories) def.AddCategory(writer.Categories.Get(new ResourceId(writer.Source, "category", category)));
            writer.Register(def);
        }
        Tablet("water_tablet", "Water Purification Tablet", "chlorine", "Items/items_amenities", 6, "household_good", "water_purification_supply", "water_purification_tablet");
        Tablet("nutrient_tablet", "Hydroponic Nutrient Tablet", "mineral", "Items/items_hydroponic_plant", 5, "farming_supplies");
    }
}
