using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Items;

/// <summary>A non-owning link to an item. Persist it through the enclosing ItemDataDocument.</summary>
public sealed class ItemReference
{
    private volatile WeakReference<IGameItem> target;
    internal ItemReference() { }
    public IGameItem Target => target != null && target.TryGetTarget(out var item) && item.Lifecycle == ItemLifecycle.Alive ? item : null;
    internal bool IsBound => target != null;
    /// <summary>Establish the link when the relationship changes, before either item is saved.</summary>
    public static ItemReference To(IGameItem item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        if (item.Lifecycle == ItemLifecycle.Destroyed) throw new ObjectDisposedException(nameof(item));
        var link = new ItemReference();
        link.Bind(item);
        return link;
    }
    internal void Bind(IGameItem item)
    {
        target = new WeakReference<IGameItem>(item);
        item.Components.IsReferenceTarget = true;
    }
}

internal sealed class ItemSnapshotReferences
{
    private sealed class Written
    {
        internal string Id;
        internal JObject Snapshot;
        internal List<JValue> Pending;
    }
    private Dictionary<IGameItem, Written> written;
    private Dictionary<Guid, ItemReference> read;

    private Written Entry(IGameItem item)
    {
        written ??= new(ItemReferenceComparer.Instance);
        if (!written.TryGetValue(item, out var entry)) written.Add(item, entry = new Written());
        return entry;
    }
    internal JValue Write(ItemReference link) => Write(link?.Target);
    internal JValue Write(IGameItem item)
    {
        if (item == null) return JValue.CreateNull();
        if (item.Lifecycle == ItemLifecycle.Destroyed) throw new ObjectDisposedException(nameof(item));
        item.Components.IsReferenceTarget = true;
        var entry = Entry(item);
        if (entry.Snapshot != null) return new JValue(Identify(entry));
        var value = JValue.CreateNull();
        (entry.Pending ??= new()).Add(value);
        return value;
    }
    private static string Identify(Written entry)
    {
        // Opaque mod-state sections can outlive this snapshot. A stale link must never alias a newly saved item.
        if (entry.Id != null) return entry.Id;
        entry.Id = Guid.NewGuid().ToString("N");
        entry.Snapshot["referenceId"] = entry.Id;
        return entry.Id;
    }
    internal void Saved(IGameItem item, JObject snapshot)
    {
        if (!item.Components.IsReferenceTarget) return;
        var entry = Entry(item);
        if (entry.Snapshot != null) throw new InvalidOperationException("A referenced item has two owners in one snapshot.");
        entry.Snapshot = snapshot;
        if (entry.Pending == null) return;
        var id = Identify(entry);
        foreach (var value in entry.Pending) value.Value = id;
        entry.Pending = null;
    }

    private ItemReference Lookup(JToken id)
    {
        if (id.Type != JTokenType.String || !Guid.TryParseExact((string)id, "N", out var key))
            throw new ArgumentException("Invalid snapshot item reference.");
        read ??= new();
        if (!read.TryGetValue(key, out var link)) read.Add(key, link = new ItemReference());
        return link;
    }
    internal ItemReference Read(JToken id)
    {
        if (id == null || id.Type == JTokenType.Null) return null;
        lock (this) return Lookup(id);
    }
    internal void Restored(JToken id, IGameItem item)
    {
        if (id == null) return;
        // Parallel restore can encounter a consumer before its target, on a different worker.
        lock (this)
        {
            var link = Lookup(id);
            if (link.IsBound) throw new ArgumentException("Duplicate snapshot item reference.");
            link.Bind(item);
        }
    }
}
