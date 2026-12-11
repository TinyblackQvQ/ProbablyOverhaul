using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Content;

/// <summary>Register or replace definitions in a single named catalogue.</summary>
public sealed class DefinitionWriter<T> : ContentContext where T : class, IContentDefinition
{
    private readonly Action<T> store;
    private readonly Action<ContentContext, T> onRegistered;
    internal DefinitionWriter(ContentContext context, Action<T> store, Action<ContentContext, T> onRegistered)
        : base(context) { this.store = store; this.onRegistered = onRegistered; }

    /// <summary>Access the current definition in this flow during registration or post-registration.</summary>
    public bool TryGet(ResourceId id, out T definition)
    {
        RequireActive();
        return Registration.TryGetDefinition(id, out definition);
    }

    public T Get(ResourceId id) => TryGet(id, out var definition) ? definition :
        throw new KeyNotFoundException("Definition is not registered in this flow: " + id);

    public void Register(T definition)
    {
        RequireActive();
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        if (definition is FunctionDefinition editable) editable.RequireRegistration(Registration.CurrentFlow, Functions.Identity);
        store(definition);
        Registration.RegisterDefinition(definition);
        Record(definition.Id, definition.Id, "Definition");
        onRegistered?.Invoke(this, definition);
    }
}

/// <summary>The ordered and keyed views refer to the same published definitions for this batch.</summary>
public sealed class PublishedDefinitions<T> : ReadOnlyCollection<T> where T : class, IContentDefinition
{
    private readonly Dictionary<ResourceId, T> byId;
    internal PublishedDefinitions(Dictionary<ResourceId, T> definitions) : base(definitions.Values.ToArray()) => byId = definitions;
    public T this[ResourceId id] => byId[id];
    public bool TryGet(ResourceId id, out T value) => byId.TryGetValue(id, out value);
}

/// <summary>Declare a batch-local catalogue. Later writes to the same definition ID replace the earlier value.</summary>
public static class DefinitionFlows
{
    public static FlowOrdering DefineDefinitions<T>(this RegistrationPlan plan,
        ContentFlow<DefinitionWriter<T>, IReadOnlyDictionary<ResourceId, T>> key) where T : class, IContentDefinition =>
        plan.Define(key, static () => new Catalogue<T, IReadOnlyDictionary<ResourceId, T>>(
            static entries => new ReadOnlyDictionary<ResourceId, T>(entries)));

    public static FlowOrdering DefineDefinitions<T>(this RegistrationPlan plan,
        ContentFlow<DefinitionWriter<T>, IReadOnlyList<T>> key) where T : class, IContentDefinition =>
        plan.Define(key, static () => new Catalogue<T, IReadOnlyList<T>>(
            static entries => Array.AsReadOnly(entries.Values.ToArray())));

    public static FlowOrdering DefineDefinitions<T>(this RegistrationPlan plan,
        ContentFlow<DefinitionWriter<T>, PublishedDefinitions<T>> key, Action<T> validate = null,
        Action<IReadOnlyDictionary<ResourceId, T>> validateAll = null) where T : class, IContentDefinition =>
        plan.Define(key, () => new Catalogue<T, PublishedDefinitions<T>>(entries =>
        {
            validateAll?.Invoke(new ReadOnlyDictionary<ResourceId, T>(entries));
            return new PublishedDefinitions<T>(entries);
        }, validate));

    public static FlowOrdering DefineDefinitions<T, TResult>(this RegistrationPlan plan,
        ContentFlow<DefinitionWriter<T>, TResult> key, Func<IReadOnlyDictionary<ResourceId, T>, TResult> complete,
        Action<T> validate = null) where T : class, IContentDefinition =>
        plan.Define(key, () => new Catalogue<T, TResult>(
            entries => complete(new ReadOnlyDictionary<ResourceId, T>(entries)), validate));

    public static FlowOrdering DefineOrdered<T>(this RegistrationPlan plan,
        ContentFlow<DefinitionWriter<T>, IReadOnlyList<T>> key, Func<T, int> priority) where T : class, IContentDefinition =>
        plan.Define(key, () => new Catalogue<T, IReadOnlyList<T>>(entries =>
            Array.AsReadOnly(entries.Values.OrderByDescending(priority).ToArray())));

    private sealed class Catalogue<T, TResult> : IContentFlowHandler<DefinitionWriter<T>, TResult>
        where T : class, IContentDefinition
    {
        private readonly Dictionary<ResourceId, T> entries = new();
        private readonly Func<Dictionary<ResourceId, T>, TResult> complete;
        private readonly Action<T> validate;
        internal Catalogue(Func<Dictionary<ResourceId, T>, TResult> complete, Action<T> validate = null)
        { this.complete = complete; this.validate = validate; }
        public DefinitionWriter<T> OpenWriter(ContentContext context) => new(context, Store, null);
        private void Store(T definition)
        {
            validate?.Invoke(definition);
            entries[definition.Id] = definition;
        }
        public TResult Complete()
        {
            var result = complete(entries);
            foreach (var entry in entries.Values)
                if (entry is FunctionDefinition definition) definition.Freeze();
            return result;
        }
    }
}
