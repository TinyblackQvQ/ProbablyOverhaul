using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Content;

/// <summary>The editable item catalogue and its reverse category index for one registration batch.</summary>
internal sealed class ItemRegistration : IDisposable
{
    private sealed class Entry
    {
        internal readonly ItemDefinition Definition;
        internal bool Selected;
        internal Entry(ItemDefinition definition) { Definition = definition; }
    }
    private readonly ItemDefinitions items;
    private readonly CategoryRegistry categories;
    private readonly Dictionary<ResourceId, Entry> indexed = new();
    private List<Entry>[] members;
    private readonly List<ItemInfoRule> infoBuilders = new();

    internal ItemRegistration(ItemDefinitions items, CategoryRegistry categories)
    { this.items = items; this.categories = categories; }

    internal IItemRegistry Items => items;
    internal void Publish()
    {
        items.InfoBuilders = infoBuilders.ToArray();
        foreach (var definition in items.Definitions)
            if (!definition.IsFrozen) definition.Publish(categories);
    }

    internal void ReplaceInfoBuilder<T>(ItemInfoRule<T> replacement) where T : class, IItemComponent
    {
        for (int i = 0; i < infoBuilders.Count; i++)
            if (infoBuilders[i] is ItemInfoRule<T>) { infoBuilders.RemoveAt(i); break; }
        infoBuilders.Add(replacement);
    }

    internal void SetSharedComponent<T>(ItemDefinition definition, T component) where T : class, IItemComponent
    {
        var shared = items.AssemblyFor(definition);
        if (shared == null)
        {
            shared = new SharedItemComponents(definition, categories);
            items.SetShared(definition, shared);
        }
        shared.SetOverride(component);
    }
    internal bool RemoveSharedComponent<T>(ItemDefinition definition) where T : class, IItemComponent =>
        items.AssemblyFor(definition)?.RemoveOverride<T>() == true;

    internal void Open()
    {
        members = new List<Entry>[categories.Count];
        try
        {
            foreach (var definition in items.Definitions)
            {
                Validate(definition);
                items.SetShared(definition, SharedItemComponents.Declare(definition, categories));
                Attach(definition);
            }
        }
        catch { Dispose(); throw; }
    }
    private void Validate(ItemDefinition definition)
    {
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        foreach (var category in definition.Categories) RequireCategory(category);
    }
    private void RequireCategory(ItemCategoryDefinition category)
    {
        if (!ReferenceEquals(category.Registry, categories))
            throw new ArgumentException("Use this batch's categories.", nameof(category));
    }
    internal void Set(ItemDefinition definition)
    {
        Validate(definition);
        var components = SharedItemComponents.Declare(definition, categories);
        if (indexed.TryGetValue(definition.Id, out var previous)) Detach(previous);
        items.SetDefinition(definition);
        items.SetShared(definition, components);
        Attach(definition);
    }
    private void Attach(ItemDefinition definition)
    {
        var entry = new Entry(definition);
        indexed.Add(definition.Id, entry);
        foreach (var category in definition.Categories) AddMember(category, entry);
        definition.CategoryChanging += ChangeMembership;
    }
    private void AddMember(ItemCategoryDefinition category, Entry entry) =>
        (members[category.Index] ??= new List<Entry>()).Add(entry);
    private void ChangeMembership(ItemDefinition definition, ItemCategoryDefinition category, bool add)
    {
        RequireCategory(category);
        var entry = indexed[definition.Id];
        if (add) AddMember(category, entry);
        else members[category.Index].Remove(entry);
    }
    private void Detach(Entry entry)
    {
        var definition = entry.Definition;
        definition.CategoryChanging -= ChangeMembership;
        foreach (var category in definition.Categories) members[category.Index].Remove(entry);
        indexed.Remove(definition.Id);
    }
    internal bool Remove(ResourceId id)
    {
        if (!indexed.TryGetValue(id, out var entry)) return false;
        Detach(entry);
        return items.RemoveDefinition(id);
    }
    internal void SelectAll(Action<ItemDefinition> edit)
    {
        if (edit == null) throw new ArgumentNullException(nameof(edit));
        var selected = new List<ItemDefinition>(items.Definitions);
        foreach (var definition in selected)
            if (items.TryGet(definition.Id, out var current) && ReferenceEquals(current, definition)) edit(definition);
    }
    internal void SelectShared<T>(Action<ItemDefinition> edit) where T : class, IItemComponent
    {
        if (edit == null) throw new ArgumentNullException(nameof(edit));
        var selected = new List<ItemDefinition>();
        foreach (var definition in items.Definitions)
            if (items.AssemblyFor(definition)?.TryGet<T>(out _) == true) selected.Add(definition);
        foreach (var definition in selected) edit(definition);
    }
    internal void Select(Action<ItemDefinition> edit, ResourceId[] targets)
    {
        if (edit == null) throw new ArgumentNullException(nameof(edit));
        var selected = new List<Entry>();
        try
        {
            foreach (var id in targets)
            {
                var group = members[categories.Get(id).Index];
                if (group == null) continue;
                foreach (var entry in group)
                {
                    if (entry.Selected) continue;
                    selected.Add(entry);
                    entry.Selected = true;
                }
            }
        }
        finally { foreach (var entry in selected) entry.Selected = false; }
        foreach (var entry in selected) edit(entry.Definition);
    }
    public void Dispose()
    {
        foreach (var entry in indexed.Values) entry.Definition.CategoryChanging -= ChangeMembership;
        indexed.Clear();
        members = null;
    }
}
