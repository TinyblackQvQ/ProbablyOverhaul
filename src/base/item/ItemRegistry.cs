using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Items;

/// <summary>Definition registry. No global live-item list or periodic traversal.</summary>
public interface IItemRegistry
{
    bool TryGetShared<T>(ResourceId target, out T component) where T : class, IItemComponent;
    ItemDefinition Get(ResourceId id);
    T Get<T>(ResourceId id) where T : ItemDefinition;
    bool TryGet(ResourceId id, out ItemDefinition definition);
}

internal sealed class ItemDefinitions : IItemRegistry, IEnumerable<ItemDefinition>
{
    private readonly Dictionary<ResourceId, ItemDefinition> definitions;
    // A declaration belongs to this batch and the exact definition, including for Create(definition).
    private ConditionalWeakTable<ItemDefinition, SharedItemComponents> assembly;
    internal ItemInfoRule[] InfoBuilders { get; set; } = Array.Empty<ItemInfoRule>();
    internal ItemDefinitions() { definitions = new Dictionary<ResourceId, ItemDefinition>(); }
    private ItemDefinitions(ItemDefinitions source) { definitions = new Dictionary<ResourceId, ItemDefinition>(source.definitions); }
    internal ItemDefinitions Copy() => new ItemDefinitions(this);
    public int Count => definitions.Count;
    internal IEnumerable<ItemDefinition> Definitions => definitions.Values;
    public IEnumerator<ItemDefinition> GetEnumerator() => definitions.Values.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    internal void SetShared(ItemDefinition definition, SharedItemComponents components)
    {
        if (components == null) { assembly?.Remove(definition); return; }
        assembly ??= new ConditionalWeakTable<ItemDefinition, SharedItemComponents>();
        assembly.Remove(definition);
        assembly.Add(definition, components);
    }
    internal SharedItemComponents AssemblyFor(ItemDefinition definition) =>
        assembly != null && assembly.TryGetValue(definition, out var components) ? components : null;
    public bool TryGetShared<T>(ResourceId target, out T component) where T : class, IItemComponent
    {
        component = null;
        return definitions.TryGetValue(target, out var definition) && AssemblyFor(definition)?.TryGet(out component) == true;
    }
    internal void SetDefinition(ItemDefinition definition)
    {
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        if (assembly != null && definitions.TryGetValue(definition.Id, out var old) && !ReferenceEquals(old, definition))
            assembly.Remove(old);
        definitions[definition.Id] = definition;
    }

    public bool TryGet(ResourceId id, out ItemDefinition definition) => definitions.TryGetValue(id, out definition);
    public ItemDefinition Get(ResourceId id) => definitions[id];
    public T Get<T>(ResourceId id) where T : ItemDefinition => (T)Get(id);
    internal bool RemoveDefinition(ResourceId id)
    {
        if (!definitions.TryGetValue(id, out var old)) return false;
        assembly?.Remove(old);
        return definitions.Remove(id);
    }
    internal void Clear() { definitions.Clear(); assembly = null; }
}

public class ItemRegistry : IItemRegistry, IEnumerable<ItemDefinition>
{
    private ItemDefinitions definitions = new ItemDefinitions();
    private CategoryRegistry catalogueCategories;
    private readonly CategoryRegistry unboundCategories = new CategoryRegistry();
    internal CategoryRegistry CategoriesFor(ItemDefinition definition) => catalogueCategories ?? definition.DefaultCategoryRegistry ?? unboundCategories;
    public ItemRegistry() { }
    public ItemRegistry(CategoryRegistry categories) { catalogueCategories = categories ?? throw new ArgumentNullException(nameof(categories)); }
    private int nextInstanceId;
    private bool managed;
    private volatile bool ready = true;
    internal bool Ready => ready;
    public int Count => definitions.Count;
    public IEnumerable<ItemDefinition> AllDefinitions => definitions.Definitions;
    public IEnumerator<ItemDefinition> GetEnumerator() => definitions.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public bool TryGet(ResourceId id, out ItemDefinition definition) => definitions.TryGet(id, out definition);
    public ItemDefinition Get(ResourceId id) => definitions.Get(id);
    public T Get<T>(ResourceId id) where T : ItemDefinition => definitions.Get<T>(id);
    public bool TryGetShared<T>(ResourceId target, out T component) where T : class, IItemComponent =>
        definitions.TryGetShared(target, out component);
    public void Register(ItemDefinition definition)
    {
        RequireStandalone();
        if (definition is IDeclaresSharedComponents)
            definitions.SetShared(definition, SharedItemComponents.Declare(definition, CategoriesFor(definition)));
        definitions.SetDefinition(definition);
    }
    public bool Remove(ResourceId id) { RequireStandalone(); return definitions.RemoveDefinition(id); }
    public void Clear() { RequireStandalone(); definitions.Clear(); }

    internal ItemDefinitions BeginManagedRegistration(CategoryRegistry categories)
    {
        RequireStandalone();
        var draft = definitions.Copy();
        catalogueCategories = categories;
        managed = true;
        ready = false;
        return draft;
    }
    internal ProbablyOverhaul.Content.FlowResults Content { get; private set; }
    internal void Publish(ItemDefinitions completed, ProbablyOverhaul.Content.FlowResults content)
    {
        foreach (var definition in completed.Definitions) definition.Freeze();
        definitions = completed;
        Content = content;
        ready = true;
    }
    internal ItemInfoRule[] InfoBuilders => definitions.InfoBuilders;
    internal SharedItemComponents AssemblyFor(ItemDefinition definition)
    {
        var shared = definitions.AssemblyFor(definition);
        if (shared == null && definition is IDeclaresSharedComponents)
            throw new InvalidOperationException($"Register the definition of {definition.Id} before creating its declared components.");
        return shared;
    }
    private void RequireStandalone()
    {
        if (managed) throw new InvalidOperationException("Edit this item registry through its content registration.");
    }

    // Shared by factories using this registry. Clear removes definitions, not identities of live items.
    internal int AllocateInstanceId()
    {
        while (true)
        {
            int previous = Volatile.Read(ref nextInstanceId);
            int next = checked(previous + 1);
            if (Interlocked.CompareExchange(ref nextInstanceId, next, previous) == previous) return next;
        }
    }
}

public static class SharedComponentLookup
{
    public static T GetShared<T>(this IItemRegistry items, ResourceId target) where T : class, IItemComponent =>
        items.TryGetShared<T>(target, out var component) ? component :
        throw new KeyNotFoundException($"Item {target} has no declared {typeof(T).Name}.");
}
