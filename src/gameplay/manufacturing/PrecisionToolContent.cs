using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Registers built-in 101-rev2 firearm disassembly recipes and the precision_tool / precision_tool_adv items.</summary>
public static class PrecisionToolContent
{
    public static readonly ResourceId PrecisionToolId = StockItem.Item("precision_tool");
    public static readonly ResourceId AdvancedPrecisionToolId = StockItem.Item("precision_tool_adv");
    public static int StandardBonusPercent { get; } = 20;
    public static int AdvancedBonusPercent { get; } = 50;
    public static int StandardUnitValue { get; } = 100;
    public static int AdvancedUnitValue { get; } = 300;

    public static void Configure(RegistrationPlan plan)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));
        plan.OnRegister(BuiltInFlows.FirearmDisassemblyRecipes, static writer =>
        {
            var plastic = StockItem.Item("printer_plastic");
            var gunPart = StockItem.Item("gun_part");
            var scrap = StockItem.Item("scrap_metal");

            void Recipe(string firearm, (ResourceId, int)[] yields, ResourceId? losslessMat = null, int losslessExtra = 0, int losslessRecipe = 0)
            {
                var firearmId = StockItem.Item(firearm);
                writer.Register(new FirearmDisassemblyRecipe(
                    FirearmDisassembly.RecipeIdFor(firearmId), firearmId, yields, losslessMat, losslessExtra, losslessRecipe));
            }

            Recipe("printed_gun", new[] { (plastic, 1) }, plastic, 1, 2);
            Recipe("handmade_pistol", new[] { (gunPart, 1), (scrap, 1) }, scrap, 1, 2);
            Recipe("heavy_handmade_pistol", new[] { (gunPart, 1), (scrap, 2) }, scrap, 1, 3);
            Recipe("heavy_handmade_pistol_s", new[] { (gunPart, 2), (scrap, 2) }, scrap, 1, 3);
            Recipe("glock_receiver", new[] { (gunPart, 4) });
            Recipe("revolver_short_tac", new[] { (gunPart, 5) });
            Recipe("revolver", new[] { (gunPart, 5) });
            Recipe("smg", new[] { (gunPart, 6) });
            Recipe("shotgun", new[] { (gunPart, 7) });
            Recipe("double_barrel_shotgun", new[] { (gunPart, 1), (scrap, 2) }, scrap, 1, 3);
            Recipe("decker_smg", new[] { (gunPart, 1), (scrap, 4) }, scrap, 1, 5);
            Recipe("stinger_smg", new[] { (gunPart, 1), (scrap, 3) }, scrap, 1, 4);
        });

        plan.OnRegister(BuiltInFlows.Items, static writer =>
        {
            var toolCat = writer.Categories.Get(StockItem.Category("tool"));
            var gunSupplyCat = writer.Categories.Get(StockItem.Category("gunsmith_supply"));
            var shape = ShapeGrid.Rectangle(3, 2);

            void DefineTool(ResourceId id, string name, int value, int bonus)
            {
                var art = new ShopSpriteReference("Items/items_reload", id.Id);
                var def = new ItemDefinition(id, b =>
                {
                    b.Add<IItemShape>(new ItemShape(shape));
                    b.Add<ShopSpriteReference>(art);
                    var tool = new PrecisionTool(bonus);
                    b.Add<PrecisionTool>(tool);
                    b.Add<IFirearmRefurbishBonus>(tool);
                    b.Add<IItemTargetTool>(tool);
                    b.Add<IItemDropSource>(tool);
                })
                {
                    DefaultName = name,
                    DefaultUnitValue = value,
                    DefaultDescription = $"While in your inventory, adds {bonus}% to the success chance of refurbishing firearms with Gun Parts. Can also be used on a firearm to disassemble it without losing any material."
                };
                def.AddCategory(toolCat);
                def.AddCategory(gunSupplyCat);
                writer.Register(def);
            }

            DefineTool(PrecisionToolId, "Precision Tools", StandardUnitValue, StandardBonusPercent);
            DefineTool(AdvancedPrecisionToolId, "Advanced Precision Tools", AdvancedUnitValue, AdvancedBonusPercent);
        });
    }
}
