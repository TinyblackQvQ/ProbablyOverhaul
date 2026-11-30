using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Upgrades;

public delegate bool UpgradeHandler(Upgrade rule, IGameItem target, IGameItem[] materials);

/// <summary>Editable declaration. A published rule takes its own snapshot of the material filters.</summary>
public sealed class UpgradeDefinition
{
    public ResourceId Id { get; }
    public HashSet<ResourceId> UseItems { get; } = new();
    public HashSet<ResourceId> UseCategories { get; } = new();
    public bool IsDisabled { get; set; }
    public UpgradeHandler OnUpgrade { get; }
    /// <summary>Side-effect-free availability of this rule on the current target.</summary>
    public Func<IGameItem, bool> Available { get; }

    public UpgradeDefinition(ResourceId id, UpgradeHandler onUpgrade, Func<IGameItem, bool> available = null)
    {
        if (id.Kind != "upgrade" && id.Kind != "machine_upgrade")
            throw new ArgumentException("Expected an upgrade resource ID.", nameof(id));
        Id = id;
        OnUpgrade = onUpgrade ?? throw new ArgumentNullException(nameof(onUpgrade));
        Available = available;
    }
}

/// <summary>One operation shared by instances of the item that declared it.</summary>
public sealed class Upgrade
{
    private readonly HashSet<ResourceId> items;
    private readonly ItemCategoryDefinition[] categories;
    public ResourceId Id { get; }
    public bool IsDisabled { get; }
    public UpgradeHandler OnUpgrade { get; }
    public Func<IGameItem, bool> Available { get; }

    /// <summary>Enumerate the current filters when editing rules during registration.</summary>
    public IEnumerable<ResourceId> UseItems
    {
        get { foreach (var id in items) yield return id; }
    }
    public IEnumerable<ResourceId> UseCategories
    {
        get { foreach (var category in categories) yield return category.Id; }
    }

    public Upgrade(UpgradeDefinition definition, CategoryRegistry registry)
    {
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        if (registry == null) throw new ArgumentNullException(nameof(registry));
        Id = definition.Id;
        IsDisabled = definition.IsDisabled;
        OnUpgrade = definition.OnUpgrade;
        Available = definition.Available;
        items = new HashSet<ResourceId>(definition.UseItems);
        categories = new ItemCategoryDefinition[definition.UseCategories.Count];
        int index = 0;
        foreach (var id in definition.UseCategories) categories[index++] = registry.Get(id);
    }
    internal Upgrade(Upgrade previous, UpgradeHandler handler, bool disabled)
    {
        Id = previous.Id;
        IsDisabled = disabled;
        OnUpgrade = handler;
        Available = previous.Available;
        items = previous.items;
        categories = previous.categories;
    }
    public bool Matches(IGameItem material)
    {
        if (IsDisabled || material == null || material.Lifecycle != ItemLifecycle.Alive) return false;
        if (items.Contains(material.Definition.Id)) return true;
        if (categories.Length == 0) return false;
        foreach (var category in categories)
            if (material.Categories.Contains(category)) return true;
        return false;
    }
}
