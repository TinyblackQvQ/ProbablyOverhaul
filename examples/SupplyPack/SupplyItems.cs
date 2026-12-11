using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace SupplyPack;

public static class SupplyItems
{
    public static void Register(RegistrationPlan plan, string source)
    {
        plan.OnRegister(BuiltInFlows.Items, items =>
        {
            TextCatalog texts = items.Texts.ForSource(source);
            TextRef name = texts.Bind(SupplyIds.RationItem, "name", "Field Ration Pack");
            TextRef remaining = texts.Bind(new(source, "ui", "ration"), "remaining", "Servings left: {0} / {1}");

            var definition = new ItemDefinition(SupplyIds.RationItem, ShapeGrid.Rectangle(2, 1), builder =>
            {
                builder.Add<IRationCharge>(new FieldRationCharge(baseMaxCharges: 4, remaining));
            })
            {
                DefaultName = "Field Ration Pack",
                DefaultUnitValue = 45,
                NameSource = _ => name.Value
            };

            definition.AddCategory(items.Categories.Get(SupplyIds.SupplyCategory));
            items.Register(definition);
            items.SetSharedComponent(SupplyIds.RationItem, new ShopSpriteReference(SupplyIds.RationSprite));
        });
    }
}
