using System;
using System.Collections.Generic;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Items;

/// <summary>An inventory with its own layout. Use IItemSlotTransfer for all public deposits and withdrawals.
/// Implementations edit their own cells in TryInsert and RemoveStored. Title and the item's physical holder
/// are maintained by the inherited transfer operations.</summary>
public interface IIndependentItemStorage : IItemStorageAccess, ISlotStorageOwner, IItemContents, IItemRuntimeLifecycle
{
    /// <summary>Runtime to join on admission. Standalone inventories may supply their own.</summary>
    ItemRuntimeContext StorageRuntime => (this as IItemOwnedComponent)?.Owner?.Runtime;
    void IItemRuntimeLifecycle.OnMount(ItemRuntimeContext context) => IndependentStorageTransfer.SetRuntime(this, context);
    void IItemRuntimeLifecycle.OnUnmount() => IndependentStorageTransfer.SetRuntime(this, null);

    /// <summary>Index of this exact instance, or -1. Also works for a destroyed item awaiting removal.</summary>
    int IndexOf(IGameItem item);
    /// <summary>Write to the local layout if it accepts this placement. Do not transfer title or publish a second placement.</summary>
    bool TryInsert(IGameItem item, int index, int? rotation, string side);
    /// <summary>Read the removable item at this position, or null when the slot is empty, invalid or locked.</summary>
    IGameItem PeekExport(int index, string side);
    /// <summary>Remove this exact instance from local storage, including on rollback or destruction. Ignore an absent instance.</summary>
    void RemoveStored(IGameItem item);

    bool IItemSlotTransfer.TryPutItem(IGameItem item, int index, int? rotation, string side) =>
        IndependentStorageTransfer.Put(this, item, index, rotation, side);
    bool IItemSlotTransfer.TryExportItem(int index, out IGameItem item, string side) =>
        IndependentStorageTransfer.Take(this, index, out item, side);
}

internal static class IndependentStorageTransfer
{
    // A child callback may change another cell. Visit only children that still belong to this inventory.
    internal static void SetRuntime(IIndependentItemStorage store, ItemRuntimeContext runtime)
    {
        foreach (var child in new List<IGameItem>(store.PhysicalChildren))
        {
            if (!ReferenceEquals(child.Components.InventoryHolder, store)) continue;
            if (runtime == null) child.Unmount();
            else child.Mount(runtime);
        }
    }

    internal static bool Put(IIndependentItemStorage store, IGameItem item, int index, int? rotation, string side)
    {
        if (item == null || index < 0) return false;
        RequireThread(store, item);
        using var transfer = ItemPossession.BeginTransfer();
        var state = item.Components;
        if (item.Lifecycle == ItemLifecycle.Destroyed || state.ChangingInventory || item.IsHeld()) return false;
        state.ChangingInventory = true;
        try
        {
            if (state.DestinationRule?.Allows(store) == false || item.IsHeld() || !CanAccept(store) ||
                item.Lifecycle == ItemLifecycle.Destroyed || SlotStorage.WouldContainItself(store, item)) return false;

            if (item.Runtime != null)
                throw new InvalidOperationException("Export/unmount an item before attaching it to another holder.");
            var previousTitle = state.Possession;
            state.InventoryHolder = store;
            item.Destroyed += store.RemoveStored;
            bool inserted;
            try
            {
                inserted = store.TryInsert(item, index, rotation, side) && item.Lifecycle != ItemLifecycle.Destroyed && CanAccept(store);
                if (inserted)
                {
                    int origin = store.IndexOf(item);
                    if (origin < 0) throw new InvalidOperationException("The storage accepted an item it cannot locate.");
                    SlotStorage.BindPlacement(item, store, origin);
                    if (store.StorageRuntime is { } runtime) item.Mount(runtime);
                }
            }
            catch (Exception error)
            {
                if (ReferenceEquals(state.InventoryHolder, store))
                {
                    if (item.Runtime == null)
                    {
                        try { Rollback(store, item, previousTitle); }
                        catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
                    }
                    else state.AttachToInventory(store);
                }
                throw;
            }
            if (!inserted)
            {
                Rollback(store, item, previousTitle);
                return false;
            }
            state.AttachToInventory(store);
            state.NotifyInformationChanged();
            return true;
        }
        finally { state.ChangingInventory = false; }
    }

    internal static bool Take(IIndependentItemStorage store, int index, out IGameItem item, string side)
    {
        item = null;
        if (index < 0) return false;
        RequireThread(store, null);
        using var transfer = ItemPossession.BeginTransfer();
        var held = store.PeekExport(index, side);
        if (held == null || !ReferenceEquals(held.Components.InventoryHolder, store) ||
            held.Components.ChangingInventory || held.Lifecycle == ItemLifecycle.Destroyed) return false;
        RequireThread(store, held);
        var state = held.Components;
        state.ChangingInventory = true;
        try
        {
            var previousRuntime = held.Runtime;
            held.Unmount();
            try { Remove(store, held); }
            catch (Exception error)
            {
                if (previousRuntime != null && ReferenceEquals(state.InventoryHolder, store))
                {
                    try { held.Mount(previousRuntime); }
                    catch (Exception restore) { throw new AggregateException(error, restore); }
                }
                throw;
            }
            item = held;
            return true;
        }
        finally { state.ChangingInventory = false; }
    }

    private static bool CanAccept(IIndependentItemStorage store) =>
        store is not IItemOwnedComponent parent || parent.Owner != null && parent.Owner.Lifecycle != ItemLifecycle.Destroyed &&
            parent.Owner.MountState is not (ItemMountState.Unmounting or ItemMountState.Faulted);

    private static void RequireThread(IIndependentItemStorage store, IGameItem item)
    {
        store.StorageRuntime?.RequireMainThread();
        item?.Runtime?.RequireMainThread();
    }

    private static void Rollback(IIndependentItemStorage store, IGameItem item, ItemPossession previousTitle)
    {
        try { Remove(store, item, previousTitle); }
        catch
        {
            // If local cleanup failed before clearing the cell, its actual location determines title.
            int retained = store.IndexOf(item);
            if (retained >= 0 && ReferenceEquals(item.Components.InventoryHolder, store))
            {
                item.Components.AttachToInventory(store);
                SlotStorage.BindPlacement(item, store, retained);
                if (store.StorageRuntime is { } runtime) item.Mount(runtime);
            }
            throw;
        }
    }

    private static void Remove(IIndependentItemStorage store, IGameItem item, ItemPossession titleAfterRemoval = null)
    {
        try { if (store.IndexOf(item) >= 0) store.RemoveStored(item); }
        finally
        {
            // A failing backend may have thrown before or after removing the item. Keep both views in agreement.
            if (store.IndexOf(item) < 0)
            {
                item.Destroyed -= store.RemoveStored;
                if (ReferenceEquals(item.Components.InventoryHolder, store))
                {
                    item.Components.InventoryHolder = null;
                    SlotStorage.BindPlacement(item, null, -1, titleAfterRemoval);
                    item.Components.NotifyInformationChanged();
                }
            }
        }
        if (ReferenceEquals(item.Components.InventoryHolder, store))
            throw new InvalidOperationException("The storage still contains the withdrawn item.");
    }
}
