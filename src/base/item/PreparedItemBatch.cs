using System;
using System.Collections.Generic;
using System.Threading;

namespace ProbablyOverhaul.Items;

/// <summary>Owns fully initialized, unpublished data roots until the host takes or discards the batch.</summary>
public sealed class PreparedItemBatch : IDisposable
{
    private IGameItem[] items;
    private readonly ItemRegistry registry;
    public int Count { get; }
    internal PreparedItemBatch(ItemRegistry registry, IGameItem[] items)
    { this.registry = registry; this.items = items; Count = items.Length; }
    internal IReadOnlyList<IGameItem> Take(ItemRegistry owner)
    {
        if (!ReferenceEquals(registry, owner)) throw new ArgumentException("Batch belongs to another item domain.", nameof(owner));
        var result = Interlocked.Exchange(ref items, null);
        if (result == null) throw new InvalidOperationException("Batch has already been completed or disposed.");
        return Array.AsReadOnly(result);
    }
    public void Dispose()
    {
        var discarded = Interlocked.Exchange(ref items, null);
        if (discarded == null) return;
        List<Exception> errors = null;
        foreach (var item in discarded)
            try { item.Destroy(); } catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
        if (errors != null) throw new AggregateException("Prepared batch cleanup failed.", errors);
    }
}
