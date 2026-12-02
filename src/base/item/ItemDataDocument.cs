using System;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Items;

/// <summary>Share one key per codec. Read receives null for an absent header and returns worker-safe read state.</summary>
public abstract class ItemDocumentSection<TState, TContext> where TState : class
{
    public string HeaderKey { get; }
    protected ItemDocumentSection(string headerKey)
    {
        if (string.IsNullOrWhiteSpace(headerKey)) throw new ArgumentException("Expected a document header key.", nameof(headerKey));
        if (headerKey is "componentSchemas" or "items" or "itemID" or "components" or "categoryChanges"
            or "customUnitValue" or "customName" or "customDescription" or "referenceId")
            throw new ArgumentException("Reserved item document field: " + headerKey, nameof(headerKey));
        HeaderKey = headerKey;
    }
    public abstract TState Create(TContext context);
    public abstract TState Read(TContext context, JToken header);
    public abstract JToken Write(TState state);
}

/// <summary>Document-local sections shared by all roots and their nested components.</summary>
public sealed class ItemDataDocument
{
    private abstract class Binding
    {
        internal readonly string Name;
        internal readonly Binding Next;
        protected Binding(string name, Binding next) { Name = name; Next = next; }
        internal abstract JToken Write();
    }

    private sealed class Binding<TState, TContext> : Binding where TState : class
    {
        internal readonly ItemDocumentSection<TState, TContext> Section;
        internal readonly TState State;
        internal Binding(ItemDocumentSection<TState, TContext> section, TState state, Binding next)
            : base(section.HeaderKey, next) { Section = section; State = state; }
        internal override JToken Write() => Section.Write(State);
    }

    private readonly JObject source;
    private readonly object gate = new();
    private volatile Binding first;
    internal ItemSnapshotReferences References { get; }
    public ItemDataDocument() : this(null, new ItemSnapshotReferences()) { }
    public ItemDataDocument(JObject source) : this(source ?? throw new ArgumentNullException(nameof(source)), new ItemSnapshotReferences()) { }
    internal ItemDataDocument(JObject source, ItemSnapshotReferences references)
    { this.source = source; References = references; }

    /// <summary>Embed the returned token directly in the component state. It becomes null if the target is outside this snapshot.</summary>
    public JToken WriteReference(ItemReference reference) => source == null ? References.Write(reference) :
        throw new InvalidOperationException("Cannot write an item link while reading.");
    /// <summary>The target is available after all roots in the snapshot have been restored.</summary>
    public ItemReference ReadReference(JToken id) => source != null ? References.Read(id) :
        throw new InvalidOperationException("Cannot read an item link while writing.");

    public TState Use<TState, TContext>(ItemDocumentSection<TState, TContext> section, TContext context) where TState : class
    {
        if (section == null) throw new ArgumentNullException(nameof(section));
        for (var entry = first; entry != null; entry = entry.Next)
            if (entry is Binding<TState, TContext> bound && ReferenceEquals(bound.Section, section)) return bound.State;

        lock (gate)
        {
            for (var entry = first; entry != null; entry = entry.Next)
            {
                if (entry is Binding<TState, TContext> bound && ReferenceEquals(bound.Section, section)) return bound.State;
                if (entry.Name == section.HeaderKey) throw new InvalidOperationException("Duplicate document header: " + entry.Name);
            }
            var state = source == null ? section.Create(context) : section.Read(context, source[section.HeaderKey]);
            if (state == null) throw new InvalidOperationException("Missing document state for " + section.HeaderKey);
            first = new Binding<TState, TContext>(section, state, first);
            return state;
        }
    }

    public void AddHeaders(JObject destination)
    {
        if (source != null) throw new InvalidOperationException("Cannot write headers from a read document.");
        if (destination == null) throw new ArgumentNullException(nameof(destination));
        for (var entry = first; entry != null; entry = entry.Next) destination.Add(entry.Name, entry.Write());
    }
}
