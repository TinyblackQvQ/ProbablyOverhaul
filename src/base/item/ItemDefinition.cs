using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Items;

/// <summary>Shared definition identity and construction recipes, never mutable instance state.</summary>
public class ItemDefinition : IContentDefinition
{
    private readonly List<Action<ItemBuilder>> assemblySteps = new List<Action<ItemBuilder>>();
    internal int AssemblyStepCount => assemblySteps.Count;
    private readonly List<Action<IGameItem>> newItemInitializers = new List<Action<IGameItem>>();
    private readonly List<HandlerSlot> handlers = new List<HandlerSlot>();
    internal IEnumerable<HandlerSlot> Handlers => handlers;
    private volatile bool frozen;
    internal bool IsFrozen => frozen;
    internal void Freeze() => frozen = true;
    protected internal void RequireEditable()
    {
        if (frozen) throw new InvalidOperationException("Item definition has been published: " + Id);
    }
    public ResourceId Id { get; }
    private long defaultUnitValue;
    private string defaultName;
    private string defaultDescription;
    private Func<IGameItem, string> nameSource;
    private Func<IGameItem, string> descriptionSource;
    /// <summary>Base value per unit, before any transaction-specific modifiers.</summary>
    public long DefaultUnitValue { get => defaultUnitValue; set { RequireEditable(); defaultUnitValue = value; } }
    public string DefaultName { get => defaultName; set { RequireEditable(); defaultName = value; } }
    public string DefaultDescription { get => defaultDescription; set { RequireEditable(); defaultDescription = value; } }
    /// <summary>Optional shared resolver for localized or state-dependent text. Null results use the literal default.</summary>
    public Func<IGameItem, string> NameSource { get => nameSource; set { RequireEditable(); nameSource = value; } }
    public Func<IGameItem, string> DescriptionSource { get => descriptionSource; set { RequireEditable(); descriptionSource = value; } }
    internal int CategoryRevision { get; private set; }
    private CategoryRegistry categoryRegistry;
    internal CategoryRegistry DefaultCategoryRegistry => categoryRegistry;
    private ulong[] categoryBits = Array.Empty<ulong>();
    private readonly List<ItemCategoryDefinition> categories = new List<ItemCategoryDefinition>();
    internal event Action<ItemDefinition, ItemCategoryDefinition, bool> CategoryChanging;
    public IReadOnlyList<ItemCategoryDefinition> Categories { get; }

    protected ItemDefinition(ResourceId id)
    {
        if (id.Kind != "item" || string.IsNullOrEmpty(id.Id)) throw new ArgumentException("An item resource ID is required.", nameof(id));
        Id = id;
        DefaultName = id.Id;
        Categories = categories.AsReadOnly();
    }

    /// <summary>Declare a typed function. Registration can replace its main delegate or append ordered callbacks.</summary>
    protected HandlerSlot<T> CreateHandler<T>(string key, T value) where T : Delegate
    {
        RequireEditable();
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A handler key is required.", nameof(key));
        if (value == null) throw new ArgumentNullException(nameof(value));
        foreach (var existing in handlers)
            if (StringComparer.Ordinal.Equals(existing.Key, key)) throw new ArgumentException("Duplicate handler key: " + key, nameof(key));
        var slot = new HandlerSlot<T>(this, key, value);
        handlers.Add(slot);
        return slot;
    }

    /// <summary>Declare a fixed footprint. Orientation belongs to each constructed item.</summary>
    public ItemDefinition(ResourceId id, ShapeGrid footprint, Action<ItemBuilder> assemble = null) : this(id)
    {
        if (footprint == null) throw new ArgumentNullException(nameof(footprint));
        assemblySteps.Add(b => b.Add<IItemShape>(new ItemShape(footprint)));
        if (assemble != null) assemblySteps.Add(assemble);
    }

    public ItemDefinition(ResourceId id, Action<ItemBuilder> assemble) : this(id)
    {
        if (assemble == null) throw new ArgumentNullException(nameof(assemble));
        assemblySteps.Add(assemble);
    }

    /// <summary>Edit membership during content setup. Category definition registration may already be closed.</summary>
    public void AddCategory(ItemCategoryDefinition category)
    {
        RequireEditable();
        if (category == null) throw new ArgumentNullException(nameof(category));
        if (categoryRegistry != null && !ReferenceEquals(categoryRegistry, category.Registry))
            throw new ArgumentException("Categories must belong to one registration domain.", nameof(category));
        if (HasCategory(category)) return;
        int word = category.Index >> 6;
        if (word >= categoryBits.Length) Array.Resize(ref categoryBits, word + 1);
        CategoryChanging?.Invoke(this, category, true);
        categoryRegistry = category.Registry;
        categoryBits[word] |= 1UL << (category.Index & 63);
        categories.Add(category);
        CategoryRevision++;
    }
    public bool RemoveCategory(ItemCategoryDefinition category)
    {
        RequireEditable();
        if (!HasCategory(category)) return false;
        CategoryChanging?.Invoke(this, category, false);
        categoryBits[category.Index >> 6] &= ~(1UL << (category.Index & 63));
        categories.Remove(category);
        CategoryRevision++;
        return true;
    }
    public bool HasCategory(ItemCategoryDefinition category) => category != null && ReferenceEquals(categoryRegistry, category.Registry) &&
        (category.Index >> 6) < categoryBits.Length && (categoryBits[category.Index >> 6] & (1UL << (category.Index & 63))) != 0;
    public bool HasCategory(ResourceId id) => categoryRegistry != null && categoryRegistry.TryGet(id, out var category) && HasCategory(category);
    protected internal virtual void Publish(CategoryRegistry registry) { }
    protected virtual void AssembleComponents(ItemBuilder builder) { }

    /// <summary>Extend construction for subsequent instances. Existing instances are unchanged.</summary>
    public void Extend(Action<ItemBuilder> assemble)
    {
        RequireEditable();
        if (assemble == null) throw new ArgumentNullException(nameof(assemble));
        assemblySteps.Add(assemble);
    }

    /// <summary>New private-data initialization, including random state. May run on a batch worker; no Unity/global bus access. Skipped during Restore.</summary>
    public void InitializeNew(Action<IGameItem> initialize)
    {
        RequireEditable();
        if (initialize == null) throw new ArgumentNullException(nameof(initialize));
        newItemInitializers.Add(initialize);
    }

    internal void InitializeNewItem(GameItem item)
    {
        foreach (var component in item.Components.Instances)
            if (component is IItemNewInstanceInitializer initializer) initializer.InitializeNew();
        int count = newItemInitializers.Count;
        for (int i = 0; i < count; i++) newItemInitializers[i](item);
    }

    internal GameItem Assemble(int instanceId, IItemFactory factory, SharedItemComponents shared, ItemInfoRule[] infoBuilders, CategoryRegistry registry, Content.FlowResults content)
    {
        var builder = new ItemBuilder(factory, content);
        try
        {
            shared?.Assemble(builder);
            AssembleComponents(builder);
            if (shared?.HasAssemblyEdits == true) shared.AssembleSteps(builder, assemblySteps);
            else
                for (int i = 0, count = assemblySteps.Count; i < count; i++) assemblySteps[i](builder);
            return builder.Build(this, instanceId, infoBuilders, registry);
        }
        catch (Exception assemblyError)
        {
            try { builder.Abort(); }
            catch (Exception cleanupError) { throw new AggregateException(assemblyError, cleanupError); }
            throw;
        }
    }
}
