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

    public void Register(T definition)
    {
        RequireActive();
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        store(definition);
        Record(definition.Id, definition.Id, "Definition");
        onRegistered?.Invoke(this, definition);
    }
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

    private sealed class Catalogue<T, TResult> : IContentFlowHandler<DefinitionWriter<T>, TResult>
        where T : class, IContentDefinition
    {
        private readonly Dictionary<ResourceId, T> entries = new();
        private readonly Func<Dictionary<ResourceId, T>, TResult> complete;
        internal Catalogue(Func<Dictionary<ResourceId, T>, TResult> complete) => this.complete = complete;
        public DefinitionWriter<T> OpenWriter(ContentContext context) => new(context, Store, null);
        private void Store(T definition) => entries[definition.Id] = definition;
        public TResult Complete() => complete(entries);
    }
}
