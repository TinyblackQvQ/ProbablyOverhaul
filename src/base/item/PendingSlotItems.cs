using System;
using System.Collections.Generic;

namespace ProbablyOverhaul.Items;

/// <summary>Owns restored children until their original position is available or the caller takes them.</summary>
internal sealed class PendingSlotItems<TPosition> : ItemComponent, IUnplacedItemContents
{
    private List<(TPosition Position, IGameItem Item)> entries;
    internal int Count => entries?.Count ?? 0;
    internal IEnumerable<(TPosition Position, IGameItem Item)> Entries =>
        entries ?? (IEnumerable<(TPosition, IGameItem)>)Array.Empty<(TPosition, IGameItem)>();
    public IEnumerable<IGameItem> UnplacedItems
    {
        get { if (entries != null) foreach (var entry in entries) yield return entry.Item; }
    }
    internal void Add(TPosition position, IGameItem item)
    {
        (entries ??= new()).Add((position, item));
        Track(item);
    }
    private void Track(IGameItem item)
    {
        using var transfer = ItemPossession.BeginTransfer();
        item.Components.AttachToInventory(this);
        item.Destroyed += OnChildDestroyed;
        ItemPossession.Transfer(item, Owner?.Components.Possession);
    }
    private void OnChildDestroyed(IGameItem item)
    {
        if (entries == null) return;
        for (int i = 0; i < entries.Count; i++)
            if (ReferenceEquals(entries[i].Item, item)) { entries.RemoveAt(i); return; }
    }
    internal bool TryTake(int index, out IGameItem item)
    {
        using var transfer = ItemPossession.BeginTransfer();
        item = null;
        if ((uint)index >= (uint)Count) return false;
        item = entries[index].Item;
        entries.RemoveAt(index);
        item.Destroyed -= OnChildDestroyed;
        item.Components.InventoryHolder = null;
        ItemPossession.Transfer(item, null);
        return true;
    }
    internal void Retry(Func<TPosition, IGameItem, bool> place)
    {
        using var transfer = ItemPossession.BeginTransfer();
        var batch = entries;
        if (batch == null) return;
        for (int i = 0; ReferenceEquals(batch, entries) && i < batch.Count;)
        {
            var entry = batch[i];
            batch.RemoveAt(i);
            entry.Item.Destroyed -= OnChildDestroyed;
            entry.Item.Components.InventoryHolder = null;
            try { place(entry.Position, entry.Item); }
            finally
            {
                if (ReferenceEquals(batch, entries) && entry.Item.Components.InventoryHolder == null && entry.Item.Lifecycle != ItemLifecycle.Destroyed)
                {
                    batch.Insert(i++, entry);
                    Track(entry.Item);
                }
            }
        }
    }
    internal void Restore<T>(IEnumerable<T> records, Func<T, (TPosition, IGameItem)> read, Action clearPlaced)
    {
        using var transfer = ItemPossession.BeginTransfer();
        var staged = new List<(TPosition Position, IGameItem Item)>();
        try
        {
            foreach (var record in records) staged.Add(read(record));
            clearPlaced();
            Clear();
        }
        catch (Exception failure)
        {
            try { Destroy(staged); } catch (Exception cleanup) { throw new AggregateException(failure, cleanup); }
            throw;
        }
        entries = staged.Count == 0 ? null : staged;
        foreach (var entry in staged) Track(entry.Item);
    }
    internal void Clear()
    {
        var released = entries;
        entries = null;
        if (released == null) return;
        foreach (var entry in released) entry.Item.Destroyed -= OnChildDestroyed;
        Destroy(released);
    }
    private static void Destroy(List<(TPosition, IGameItem Item)> released)
    {
        List<Exception> failures = null;
        foreach (var entry in released)
            try { entry.Item.Destroy(); } catch (Exception failure) { (failures ??= new()).Add(failure); }
        if (failures != null) throw new AggregateException(failures);
    }
}
