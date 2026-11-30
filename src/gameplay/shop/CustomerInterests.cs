using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

/// <summary>Buying criteria a customer chooses to disclose on the trade tablet.</summary>
public interface ICustomerInterests : IComponent
{
    IReadOnlyList<ItemCategoryDefinition> WantedCategories { get; }
    IReadOnlyList<ItemCategoryDefinition> ExcludedCategories { get; }
    IReadOnlyList<ItemDefinition> WantedItems { get; }
}

public sealed class CustomerInterests : ICustomerInterests
{
    public IReadOnlyList<ItemCategoryDefinition> WantedCategories { get; }
    public IReadOnlyList<ItemCategoryDefinition> ExcludedCategories { get; }
    public IReadOnlyList<ItemDefinition> WantedItems { get; }

    public CustomerInterests(IEnumerable<ItemCategoryDefinition> categories, IEnumerable<ItemCategoryDefinition> excluded = null,
        IEnumerable<ItemDefinition> items = null)
    {
        WantedCategories = Freeze(categories); ExcludedCategories = Freeze(excluded); WantedItems = Freeze(items);
    }
    private static IReadOnlyList<T> Freeze<T>(IEnumerable<T> source) =>
        source == null ? Array.Empty<T>() : new List<T>(source).AsReadOnly();

    public bool Accepts(IGameItem item)
    {
        foreach (var category in ExcludedCategories) if (item.Categories.Contains(category)) return false;
        foreach (var entry in WantedItems) if (item.Definition.Id.Equals(entry.Id)) return true;
        foreach (var category in WantedCategories) if (item.Categories.Contains(category)) return true;
        return false;
    }
}
