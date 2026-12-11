using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Items;

/// <summary>A name and a registration-time index. No per-item state.</summary>
public sealed class ItemCategoryDefinition
{
    public ResourceId Id { get; }
    private Func<string> nameSource;
    private string tooltipColor = "#42A2AA";
    private bool showInTooltip = true;
    public Func<string> NameSource { get => nameSource; set => Registry.SetPresentation(ref nameSource, value); }
    public string DisplayName => NameSource?.Invoke() ?? Id.Id;
    public string TooltipColor { get => tooltipColor; set => Registry.SetPresentation(ref tooltipColor, value); }
    public bool ShowInTooltip { get => showInTooltip; set => Registry.SetPresentation(ref showInTooltip, value); }
    internal CategoryRegistry Registry { get; }
    internal int Index { get; }
    internal ItemCategoryDefinition(ResourceId id, CategoryRegistry registry, int index)
    { Id = id; Registry = registry; Index = index; }
}

public sealed class CategoryRegistry
{
    private readonly Dictionary<ResourceId, ItemCategoryDefinition> entries = new Dictionary<ResourceId, ItemCategoryDefinition>();
    private readonly List<ItemCategoryDefinition> byIndex = new();
    private bool closed;
    internal int PresentationRevision { get; private set; }
    internal void SetPresentation<T>(ref T field, T value)
    {
        RequireOpen();
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PresentationRevision++;
    }
    private readonly bool managed;
    public CategoryRegistry() { }
    internal CategoryRegistry(bool managed) { this.managed = managed; }
    public int Count => entries.Count;
    internal ItemCategoryDefinition At(int index) => byIndex[index];
    public ItemCategoryDefinition Register(ResourceId id)
    {
        if (managed) throw new InvalidOperationException("Use the flow's category writer.");
        return RegisterDefinition(id);
    }
    internal ItemCategoryDefinition RegisterDefinition(ResourceId id)
    {
        RequireOpen();
        if (id.Kind != "category" || string.IsNullOrEmpty(id.Id)) throw new ArgumentException("A category ID is required.", nameof(id));
        if (!entries.TryGetValue(id, out var category))
        {
            category = new ItemCategoryDefinition(id, this, byIndex.Count);
            entries.Add(id, category);
            byIndex.Add(category);
        }
        return category;
    }
    public ItemCategoryDefinition Get(ResourceId id) => entries[id];
    public bool TryGet(ResourceId id, out ItemCategoryDefinition category) => entries.TryGetValue(id, out category);
    internal void RequireOpen()
    { if (closed) throw new InvalidOperationException("Category registration is not open."); }
    internal void Close() => closed = true;
}

/// <summary>Effective instance membership. Until a write, lookups read shared definition defaults.</summary>
public sealed class ItemCategories
{
    internal struct Word { internal ulong Added, Removed; }
    private readonly IGameItem owner;
    private readonly CategoryRegistry registry;
    private Word[] changes;
    public ItemCategories(IGameItem owner, CategoryRegistry registry)
    {
        this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
        this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
    }
    public bool Contains(ResourceId id) => registry.TryGet(id, out var category) && Contains(category);
    private int membershipRevision;
    internal int Revision => unchecked(membershipRevision + registry.PresentationRevision);
    /// <summary>Enumerates current membership in registration order. Use a bound category for single membership checks.</summary>
    public IEnumerable<ItemCategoryDefinition> Enumerate()
    {
        for (int i = 0; i < registry.Count; i++)
        {
            var category = registry.At(i);
            if (Contains(category)) yield return category;
        }
    }
    public bool Contains(ItemCategoryDefinition category)
    {
        if (category == null || category.Registry != registry || owner.Lifecycle == ItemLifecycle.Destroyed) return false;
        int word = category.Index >> 6;
        ulong mask = 1UL << (category.Index & 63);
        if (changes != null && word < changes.Length)
        {
            if ((changes[word].Added & mask) != 0) return true;
            if ((changes[word].Removed & mask) != 0) return false;
        }
        return owner.Definition.HasCategory(category);
    }

    public bool Set(ItemCategoryDefinition category, bool present)
    {
        if (category == null || category.Registry != registry) throw new ArgumentException("Expected a category from this item's registry.", nameof(category));
        if (owner.Lifecycle == ItemLifecycle.Destroyed) throw new ObjectDisposedException(nameof(IGameItem));
        owner.Runtime?.RequireMainThread();
        if (Contains(category) == present) return false;
        int word = category.Index >> 6;
        if (changes == null || word >= changes.Length) Array.Resize(ref changes, word + 1);
        ulong mask = 1UL << (category.Index & 63);
        changes[word].Added &= ~mask;
        changes[word].Removed &= ~mask;
        if (present != owner.Definition.HasCategory(category))
        {
            if (present) changes[word].Added |= mask;
            else changes[word].Removed |= mask;
        }
        membershipRevision++;
        owner.Components.NotifyInformationChanged();
        return true;
    }

    internal JObject SaveChanges()
    {
        if (changes == null) return null;
        var saved = new JObject();
        for (int word = 0; word < changes.Length; word++)
        {
            var overrides = changes[word];
            ulong bits = overrides.Added | overrides.Removed;
            for (int bit = 0; bits != 0; bit++, bits >>= 1)
            {
                if ((bits & 1) == 0) continue;
                var category = registry.At(word * 64 + bit);
                saved.Add(category.Id.FullId, (overrides.Added & (1UL << bit)) != 0);
            }
        }
        return saved.HasValues ? saved : null;
    }

    internal Word[] ParseChanges(JToken data)
    {
        if (data == null || data.Type == JTokenType.Null) return null;
        if (!(data is JObject saved)) throw new ArgumentException("Expected category changes keyed by resource ID.");
        Word[] result = Array.Empty<Word>();
        foreach (var entry in saved.Properties())
        {
            if (entry.Value.Type != JTokenType.Boolean || !registry.TryGet(ResourceId.Parse(entry.Name), out var category))
                throw new ArgumentException("Invalid saved item category: " + entry.Name);
            int word = category.Index >> 6;
            if (word >= result.Length) Array.Resize(ref result, word + 1);
            ulong mask = 1UL << (category.Index & 63);
            if ((bool)entry.Value) result[word].Added |= mask;
            else result[word].Removed |= mask;
        }
        return result;
    }
    internal void RestoreChanges(Word[] value)
    {
        if (changes == null && value == null) return;
        changes = value;
        membershipRevision++;
        owner.Components.NotifyInformationChanged();
    }
    internal void Clear() => changes = null;
}
