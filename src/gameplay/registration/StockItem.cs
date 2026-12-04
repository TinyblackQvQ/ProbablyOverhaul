using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

internal static class StockItem
{
    internal static ResourceId Item(string id) => new("ps", "item", id);
    internal static ResourceId Document(string id) => new("ps", "document", id);
    internal static ResourceId Category(string id) => new("ps", "category", id);

    internal static ShopSpriteReference Art(string item, string variant = null) =>
        new(new ResourceId("ps", "sprite", variant == null ? "item/" + item : "item/" + item + "/" + variant));

    internal static ItemDefinition Define(ItemWriter writer, string id, string name, int value, string atlas, string sprite,
        int width, int height, Action<ItemBuilder> assemble = null, params string[] categories) =>
        Define(writer, id, name, value, new ShopSpriteReference(atlas, sprite), width, height, assemble, categories);

    internal static ItemDefinition Define(ItemWriter writer, string id, string name, int value, ShopSpriteReference art,
        int width, int height, Action<ItemBuilder> assemble = null, params string[] categories)
    {
        var shape = ShapeGrid.Rectangle(width, height);
        var definition = new ItemDefinition(Item(id), shape, b =>
        {
            b.Add<ShopSpriteReference>(art);
            assemble?.Invoke(b);
        });
        Configure(writer, definition, name, value, categories);
        return definition;
    }

    internal static GridContainerDefinition DefineGrid(ItemWriter writer, string id, string name, int value, ShopSpriteReference art,
        int width, int height, int columns, int rows, Predicate<IGameItem> accepts,
        Action<GridContainerDefinition, ItemBuilder> assemble, params string[] categories)
    {
        var definition = new GridContainerDefinition(Item(id), ShapeGrid.Rectangle(width, height), columns, rows,
            accepts == null ? null : item => accepts(item) || item.TryGet<Machines.IGridAccessory>(out _), (layout, builder) =>
            {
                builder.Add<ShopSpriteReference>(art);
                assemble(layout, builder);
            });
        Configure(writer, definition, name, value, categories);
        return definition;
    }

    private static void Configure(ItemWriter writer, ItemDefinition definition, string name, int value, string[] categories)
    {
        definition.DefaultName = name;
        definition.DefaultUnitValue = value;
        foreach (var category in categories) definition.AddCategory(writer.Categories.Get(Category(category)));
        writer.Register(definition);
    }

    internal static void BindText(ItemDefinition item, I18n.TextCatalog texts)
    {
        if (item.NameSource == null)
        {
            var name = texts.Bind(item.Id, "name", item.DefaultName ?? item.Id.Id);
            item.NameSource = _ => name.Value;
        }
        if (item.DescriptionSource == null)
        {
            var description = texts.Bind(item.Id, "description", item.DefaultDescription ?? "");
            item.DescriptionSource = _ => description.Value;
        }
        var flavor = new ItemFlavorText(texts.Bind(item.Id, "flavor", ""));
        item.Extend(b => b.Add<IItemFlavorText>(flavor));
    }

    internal static void Fill(IItemFactory factory, IItemStorageAccess holder, string id, int count, Action<IGameItem> prepare = null)
    {
        for (int i = 0; i < count; i++)
        {
            var item = factory.Create(Item(id));
            bool placed = false;
            try
            {
                prepare?.Invoke(item);
                int cell = holder.FindInput(item);
                placed = cell >= 0 && holder.TryPutItem(item, cell);
                if (!placed) throw new InvalidOperationException("Container cannot accept " + id);
            }
            finally { if (!placed) item.Destroy(); }
        }
    }
}
