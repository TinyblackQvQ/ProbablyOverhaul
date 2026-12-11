using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Resources;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Items;

public interface IItemFactory
{
    ItemDataDocument Document { get; }
    /// <summary>Save or restore several inventory documents as one synchronous item reference scope.</summary>
    TResult WithSharedReferences<TResult>(Func<IItemFactory, TResult> operation);
    /// <summary>Write a link from a surrounding inventory document, before saving its target in this shared scope.</summary>
    JToken WriteReference(IGameItem target);
    /// <summary>Read an inventory document link in the same scope as its item roots.</summary>
    ItemReference ReadReference(JToken reference);
    IGameItem Create(string itemID);
    IGameItem Create(ResourceId itemID);
    IGameItem Create(ItemDefinition definition);
    /// <summary>Initialize a new detached instance before publishing it to lifecycle observers.</summary>
    IGameItem Create(ItemDefinition definition, Action<IGameItem> initialize);
    JObject Save(IGameItem item);
    JObject SaveMany(IEnumerable<IGameItem> items);
    string SaveToString(IGameItem item);
    IGameItem Restore(JObject data);
    IGameItem Restore(string data);
    IReadOnlyList<IGameItem> RestoreMany(JObject data);
    Task<PreparedItemBatch> PrepareCreateManyAsync(IReadOnlyList<ItemDefinition> definitions, int maximumConcurrency = 0, CancellationToken cancellationToken = default);
    Task<PreparedItemBatch> PrepareRestoreManyAsync(JObject data, int maximumConcurrency = 0, CancellationToken cancellationToken = default);
    IReadOnlyList<IGameItem> Complete(PreparedItemBatch batch);
    /// <summary>Mounted targets require the runtime main thread; unmounted targets may be privately applied on a worker. No concurrent access or rollback.</summary>
    void ApplyData(IGameItem item, JObject data);
    void ApplyData(IGameItem item, string data);
    void ApplyData(IGameItem item, IGameItem source);
}

/// <summary>Stateless public facade; each root operation owns its context, shared only with nested private construction.</summary>
public sealed class ItemFactory : IItemFactory
{
    private readonly ItemRegistry registry;
    private sealed class Operation
    {
        internal bool Active = true;
        internal bool ApplyingSnapshot;
        internal JObject WritingSchemas, ReadingSchemas;
        internal ItemDataDocument WritingData, ReadingData;
        internal ItemSnapshotReferences References;
    }
    private readonly Operation operation;
    private JObject writingSchemas { get => operation.WritingSchemas; set => operation.WritingSchemas = value; }
    private JObject readingSchemas { get => operation.ReadingSchemas; set => operation.ReadingSchemas = value; }
    public ItemDataDocument Document => operation?.WritingData ?? operation?.ReadingData ??
        throw new InvalidOperationException("Document state is available only inside an active save/load operation.");
    public ItemFactory(ItemRegistry registry) { this.registry = registry ?? throw new ArgumentNullException(nameof(registry)); }
    private ItemFactory(ItemRegistry registry, Operation operation) { this.registry = registry; this.operation = operation; }
    public TResult WithSharedReferences<TResult>(Func<IItemFactory, TResult> action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));
        return RunRoot(action, static (scope, callback) => callback(scope));
    }
    private ItemSnapshotReferences SharedReferences => operation?.Active == true
        ? operation.References ??= new ItemSnapshotReferences() : throw new InvalidOperationException("An active item snapshot is required.");
    public JToken WriteReference(IGameItem target) => SharedReferences.Write(target ?? throw new ArgumentNullException(nameof(target)));
    public ItemReference ReadReference(JToken reference) => SharedReferences.Read(reference);
    private ItemDataDocument OpenDocument(JObject input = null) => new(input, SharedReferences);
    private TResult Run<TInput, TResult>(TInput input, Func<ItemFactory, TInput, TResult> action)
    {
        if (operation != null && operation.Active) return action(this, input);
        return RunRoot(input, action);
    }
    private TResult RunRoot<TInput, TResult>(TInput input, Func<ItemFactory, TInput, TResult> action)
    {
        var context = new Operation();
        var scoped = new ItemFactory(registry, context);
        try { return action(scoped, input); }
        finally { context.Active = false; context.ReadingSchemas = null; context.WritingSchemas = null; context.ReadingData = null; context.WritingData = null; context.References = null; }
    }
    public IGameItem Create(string itemID) => Create(ResourceId.Parse(itemID));
    public IGameItem Create(ResourceId itemID)
    {
        EnsurePublished();
        return CreateNew(registry.Get(itemID));
    }
    public IGameItem Create(ItemDefinition definition)
    {
        EnsurePublished();
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        return CreateNew(definition);
    }
    public IGameItem Create(ItemDefinition definition, Action<IGameItem> initialize)
    {
        EnsurePublished();
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        return Run(definition, (factory, input) => factory.Construct(input, null, initialize));
    }
    private IGameItem CreateNew(ItemDefinition definition) =>
        Run(definition, static (factory, input) => factory.Construct(input, null));
    public JObject Save(IGameItem item) => Run(item, static (factory, input) => factory.SaveCore(input));
    private JObject SaveCore(IGameItem item)
    {
        EnsureUsable(item);
        bool root = writingSchemas == null;
        if (root) { writingSchemas = new JObject(); operation.WritingData = OpenDocument(); }
        try
        {
            var components = new JObject();
            foreach (var state in StateComponents(item))
            {
                if (state.Value is IOptionalItemStateComponent { HasStoredState: false }) continue;
                if (state.Value.SchemaVersion < 1) throw new InvalidOperationException("Schema versions start at 1.");
                var previous = writingSchemas.Property(state.Key);
                if (previous != null && previous.Value.Value<int>() != state.Value.SchemaVersion)
                    throw new InvalidOperationException("One component ID must have one schema per document: " + state.Key);
                writingSchemas[state.Key] = state.Value.SchemaVersion;
                var saved = state.Value is IItemDocumentStateComponent contextual ? contextual.SaveData(this) : state.Value.SaveData();
                components.Add(state.Key, saved ?? throw new InvalidOperationException("Missing state: " + state.Key));
            }
            var result = new JObject();
            if (root) { result.Add("componentSchemas", writingSchemas); operation.WritingData.AddHeaders(result); }
            result.Add("itemID", item.Definition.Id.FullId); result.Add("components", components);
            if (item.OwnerId is { } ownerId) result.Add("ownerId", ownerId.FullId);
            if (item is IItemValueOverride { CustomUnitValue: long value }) result.Add("customUnitValue", value);
            if (item.CustomName != null) result.Add("customName", item.CustomName);
            if (item.CustomDescription != null) result.Add("customDescription", item.CustomDescription);
            var categoryChanges = item.Categories.SaveChanges();
            if (categoryChanges != null) result.Add("categoryChanges", categoryChanges);
            operation.WritingData.References.Saved(item, result);
            return result;
        }
        finally { if (root) { writingSchemas = null; operation.WritingData = null; } }
    }
    public string SaveToString(IGameItem item) => Save(item).ToString(Formatting.None);
    public JObject SaveMany(IEnumerable<IGameItem> items) => Run(items, static (factory, input) => factory.SaveManyCore(input));
    private JObject SaveManyCore(IEnumerable<IGameItem> items)
    {
        if (items == null) throw new ArgumentNullException(nameof(items));
        var previous = writingSchemas;
        var previousData = operation.WritingData;
        writingSchemas = new JObject();
        operation.WritingData = OpenDocument();
        try
        {
            var roots = new JArray();
            foreach (var item in items) roots.Add(Save(item));
            var result = new JObject { ["componentSchemas"] = writingSchemas };
            operation.WritingData.AddHeaders(result); result.Add("items", roots); return result;
        }
        finally { writingSchemas = previous; operation.WritingData = previousData; }
    }
    public IReadOnlyList<IGameItem> RestoreMany(JObject data) => Run(data, static (factory, input) => factory.RestoreManyCore(input));
    private IReadOnlyList<IGameItem> RestoreManyCore(JObject data)
    {
        EnsurePublished();
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (!(data["componentSchemas"] is JObject header) || !(data["items"] is JArray roots))
            throw new ArgumentException("Expected componentSchemas and items.", nameof(data));
        var previous = readingSchemas;
        var previousData = operation.ReadingData;
        readingSchemas = header;
        operation.ReadingData = OpenDocument(data);
        var restored = new List<IGameItem>();
        try
        {
            foreach (var root in roots)
            {
                if (!(root is JObject snapshot)) throw new ArgumentException("Item snapshots must be objects.", nameof(data));
                restored.Add(Restore(snapshot));
            }
            return restored.AsReadOnly();
        }
        catch (Exception readError)
        {
            var errors = new List<Exception> { readError };
            foreach (var item in restored)
                try { item.Destroy(); } catch (Exception error) { errors.Add(error); }
            if (errors.Count > 1) throw new AggregateException(errors);
            throw;
        }
        finally { readingSchemas = previous; operation.ReadingData = previousData; }
    }
    public IGameItem Restore(string data) => Restore(JObject.Parse(data));
    public IGameItem Restore(JObject data) => Run(data, static (factory, input) => factory.RestoreCore(input));
    private IGameItem RestoreCore(JObject data)
    {
        EnsurePublished();
        if (data == null) throw new ArgumentNullException(nameof(data));
        var previous = readingSchemas;
        var previousData = operation.ReadingData;
        if (data["componentSchemas"] is JObject header) { readingSchemas = header; operation.ReadingData = OpenDocument(data); }
        else if (readingSchemas == null) throw new ArgumentException("A root snapshot requires componentSchemas.", nameof(data));
        try { return Construct(registry.Get(ReadDefinitionId(data)), data); }
        finally { readingSchemas = previous; operation.ReadingData = previousData; }
    }
    private GameItem Construct(ItemDefinition definition, JObject restoredData, Action<IGameItem> initialize = null)
    {
        var item = definition.Assemble(registry.AllocateInstanceId(), this, registry.AssemblyFor(definition), registry.InfoBuilders, registry.CategoriesFor(definition), registry.Content);
        try
        {
            if (restoredData == null) definition.InitializeNewItem(item);
            else
            {
                ReadComponents(item, restoredData);
                operation.ReadingData.References.Restored(restoredData["referenceId"], item);
            }
            initialize?.Invoke(item);
            item.CompleteCreation();
            return item;
        }
        catch (Exception creationError)
        {
            try { item.Destroy(); }
            catch (Exception cleanupError) { throw new AggregateException(creationError, cleanupError); }
            throw;
        }
    }
    public void ApplyData(IGameItem item, string data) { EnsureApplicationAllowed(item); ApplyData(item, JObject.Parse(data)); }
    public void ApplyData(IGameItem item, IGameItem source) { EnsureApplicationAllowed(item); ApplyData(item, Save(source)); }
    /// <summary>Thread-constrained snapshot application, independent of private creation and runtime mounting.</summary>
    public void ApplyData(IGameItem item, JObject data) => Run((item, data), static (factory, input) => {
        factory.ApplyDataCore(input.item, input.data); return 0;
    });
    private void ApplyDataCore(IGameItem item, JObject data)
    {
        using var transfer = ItemPossession.BeginTransfer();
        EnsureApplicationAllowed(item);
        if (data == null) throw new ArgumentNullException(nameof(data));
        var previous = readingSchemas;
        var previousData = operation.ReadingData;
        if (data["componentSchemas"] is JObject header) { readingSchemas = header; operation.ReadingData = OpenDocument(data); }
        else if (readingSchemas == null) throw new ArgumentException("A root snapshot requires componentSchemas.", nameof(data));
        bool wasApplying = operation.ApplyingSnapshot;
        operation.ApplyingSnapshot = true;
        try
        {
            ReadComponents(item, data);
            operation.ReadingData.References.Restored(data["referenceId"], item);
        }
        finally
        {
            operation.ApplyingSnapshot = wasApplying;
            readingSchemas = previous;
            operation.ReadingData = previousData;
        }
    }
    private void ReadComponents(IGameItem item, JObject data)
    {
        if (!ReadDefinitionId(data).Equals(item.Definition.Id)) throw new ArgumentException("State belongs to another definition.", nameof(data));
        if (!(data["components"] is JObject sections)) throw new ArgumentException("Missing components object.", nameof(data));
        ResourceId? ownerId = ReadOptionalText(data, "ownerId") is string owner ? ResourceId.Parse(owner) : null;
        if (ownerId is { Kind: not "owner" }) throw new ArgumentException("Expected an owner ID.", nameof(data));
        var targets = StateComponents(item);
        if (operation.ApplyingSnapshot)
        {
            foreach (var pair in targets)
                if (pair.Value is not IOptionalItemStateComponent && sections.Property(pair.Key) == null)
                    throw new ArgumentException("Expected a complete snapshot.", nameof(data));
            foreach (var section in sections.Properties())
                if (!targets.ContainsKey(section.Name))
                    throw new ArgumentException("Saved component is unavailable on " + item.Definition.Id.FullId + ": " + section.Name, nameof(data));
        }
        var changes = item.Categories.ParseChanges(data["categoryChanges"]);
        var customName = ReadOptionalText(data, "customName");
        var customDescription = ReadOptionalText(data, "customDescription");
        if (item is IItemValueOverride editableValue)
        {
            if (data["customUnitValue"] is { Type: not JTokenType.Integer }) throw new ArgumentException("Expected an integer customUnitValue.");
            editableValue.CustomUnitValue = data.Value<long?>("customUnitValue");
        }
        item.CustomName = customName;
        item.CustomDescription = customDescription;
        if (operation.ApplyingSnapshot)
            foreach (var pair in targets)
                if (pair.Value is IOptionalItemStateComponent optional && sections.Property(pair.Key) == null) optional.ResetState();
        foreach (var section in sections.Properties())
        {
            // Restore discards sections owned by components no longer installed.
            if (!targets.TryGetValue(section.Name, out var target)) continue;
            if (!(section.Value is JObject componentData)) throw new ArgumentException("Component state must be an object.", nameof(data));
            var version = readingSchemas[section.Name];
            if (version?.Type != JTokenType.Integer || version.Value<int>() < 1) throw new ArgumentException("Missing component version: " + section.Name, nameof(data));
            if (target is IItemDocumentStateComponent contextual) contextual.ReadData(componentData, version.Value<int>(), this);
            else target.ReadData(componentData, version.Value<int>());
        }
        // Missing restored components retain constructor defaults, without InitializeNew or events.
        foreach (var target in targets.Values)
            if (target is IItemStateReadComplete completed) completed.AfterRead();
        item.Categories.RestoreChanges(changes);
        item.TransferOwnership(ownerId);
    }
    private static ResourceId ReadDefinitionId(JObject data)
    {
        if (data["itemID"]?.Type != JTokenType.String) throw new ArgumentException("Missing itemID.", nameof(data));
        return ResourceId.Parse((string)data["itemID"]);
    }
    private static string ReadOptionalText(JObject data, string key)
    {
        var token = data[key];
        if (token == null || token.Type == JTokenType.Null) return null;
        if (token.Type == JTokenType.String) return (string)token;
        throw new ArgumentException("Expected text for item field " + key + ".", nameof(data));
    }
    public async Task<PreparedItemBatch> PrepareCreateManyAsync(IReadOnlyList<ItemDefinition> definitions,
        int maximumConcurrency = 0, CancellationToken cancellationToken = default)
    {
        EnsurePublished();
        var workerFactory = new ItemFactory(registry);
        var roots = await BatchExecutor.RunAsync(definitions, workerFactory.Create, maximumConcurrency, cancellationToken,
            static item => item.Destroy()).ConfigureAwait(false);
        return new PreparedItemBatch(registry, roots);
    }
    public async Task<PreparedItemBatch> PrepareRestoreManyAsync(JObject data,
        int maximumConcurrency = 0, CancellationToken cancellationToken = default)
    {
        EnsurePublished();
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (!(data["componentSchemas"] is JObject header) || !(data["items"] is JArray source))
            throw new ArgumentException("Expected componentSchemas and items.", nameof(data));
        var snapshots = new JObject[source.Count];
        for (int i = 0; i < snapshots.Length; i++)
            snapshots[i] = source[i] as JObject ?? throw new ArgumentException("Item snapshots must be objects.", nameof(data));
        var workerFactory = new ItemFactory(registry);
        var sharedData = new ItemDataDocument(data);
        var roots = await BatchExecutor.RunAsync(snapshots, snapshot => workerFactory.Run((snapshot, header, sharedData), static (factory, input) => {
            factory.readingSchemas = input.header; factory.operation.ReadingData = input.sharedData;
            factory.operation.References = input.sharedData.References;
            return factory.RestoreCore(input.snapshot);
        }), maximumConcurrency, cancellationToken, static item => item.Destroy()).ConfigureAwait(false);
        return new PreparedItemBatch(registry, roots);
    }
    /// <summary>The runtime host calls this on its main thread before binding views or global events.</summary>
    public IReadOnlyList<IGameItem> Complete(PreparedItemBatch batch) =>
        (batch ?? throw new ArgumentNullException(nameof(batch))).Take(registry);
    private static Dictionary<string, IItemStateComponent> StateComponents(IGameItem item)
    {
        var states = new Dictionary<string, IItemStateComponent>(StringComparer.Ordinal);
        foreach (var component in item.Components.Instances)
        {
            if (!(component is IItemStateComponent state)) continue;
            if (string.IsNullOrWhiteSpace(state.StateKey)) throw new InvalidOperationException("Component state key must be nonempty.");
            states.Add(state.StateKey, state);
        }
        return states;
    }
    private void EnsurePublished() { if (!registry.Ready) throw new InvalidOperationException("Definitions have not been published."); }
    private static void EnsureUsable(IGameItem item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        if (item.Lifecycle == ItemLifecycle.Destroyed) throw new ObjectDisposedException(nameof(item));
        item.Runtime?.RequireMainThread();
    }
    private static void EnsureApplicationAllowed(IGameItem item)
    {
        EnsureUsable(item);
        if (item.MountState == ItemMountState.Mounting || item.MountState == ItemMountState.Unmounting)
            throw new InvalidOperationException("Apply data outside a runtime binding transition.");
    }
}
