using System;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;

namespace ProbablyOverhaul.Shop;

/// <summary>Shared item-container nesting rules matching upstream ContainerHelper and ShipSystemDirectory.</summary>
public static class ContainerNesting
{
    public static Predicate<IGameItem> ForStorageBay(CategoryRegistry categories, Predicate<IGameItem> filter = null)
    {
        if (categories == null) throw new ArgumentNullException(nameof(categories));
        Resolve(categories, out var backpack, out var storage, out var container, out var machine, out var nestable, out var package);
        return item =>
        {
            if (item == null || Has(item, backpack)) return false;
            bool allowedByNesting = Has(item, nestable) || Has(item, package) ||
                (!Has(item, storage) && !Has(item, container) && !Has(item, machine) && !item.TryGet<IItemMachine>(out _));
            return allowedByNesting && (filter == null || filter(item));
        };
    }

    public static Predicate<IGameItem> ForBackpack(CategoryRegistry categories)
    {
        if (categories == null) throw new ArgumentNullException(nameof(categories));
        Resolve(categories, out var backpack, out var storage, out var container, out var machine, out var nestable, out _);
        return item => item != null && !Has(item, backpack) &&
            (Has(item, nestable) || (!Has(item, storage) && !Has(item, container) && !Has(item, machine) && !item.TryGet<IItemMachine>(out _)));
    }

    /// <summary>Admission shared by machine_bay, machine_bay_ext, and hypertech_bay: machines and sub-containers fit, backpacks and other storage bays do not.</summary>
    public static Predicate<IGameItem> ForMachineBay(CategoryRegistry categories)
    {
        if (categories == null) throw new ArgumentNullException(nameof(categories));
        Resolve(categories, out var backpack, out var storage, out _, out _, out var nestable, out var package);
        return item => item != null && !Has(item, backpack) &&
            (!Has(item, storage) || Has(item, nestable) || Has(item, package));
    }

    /// <summary>Admission matching upstream ContainerHelper.InitSmugglerBay: rejects backpacks, storage bays, and animal cages.</summary>
    public static Predicate<IGameItem> ForSmugglerBay(CategoryRegistry categories)
    {
        if (categories == null) throw new ArgumentNullException(nameof(categories));
        Resolve(categories, out var backpack, out var storage, out _, out _, out _, out _);
        return item => item != null && !Has(item, backpack) && !Has(item, storage) && !item.TryGet<IRatCage>(out _);
    }

    private static void Resolve(CategoryRegistry categories, out ItemCategoryDefinition backpack,
        out ItemCategoryDefinition storage, out ItemCategoryDefinition container, out ItemCategoryDefinition machine,
        out ItemCategoryDefinition nestable, out ItemCategoryDefinition package)
    {
        categories.TryGet(StockItem.Category("backpack"), out backpack);
        categories.TryGet(StockItem.Category("storage"), out storage);
        categories.TryGet(StockItem.Category("container"), out container);
        categories.TryGet(StockItem.Category("machine"), out machine);
        categories.TryGet(StockItem.Category("nestable_device"), out nestable);
        categories.TryGet(StockItem.Category("storable_package"), out package);
    }

    private static bool Has(IGameItem item, ItemCategoryDefinition category) =>
        category != null && item.Categories.Contains(category);
}
