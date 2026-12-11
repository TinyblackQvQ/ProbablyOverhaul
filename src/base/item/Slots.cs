using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Items;

public interface ISlotBase
{
    /// <summary>Only a real main slot holds an item. Occupancy markers are not duplicate items.</summary>
    IGameItem Item { get; }
    bool IsEmpty { get; }
}

public interface ISlotStorageOwner { }

/// <summary>Optional constraint on the destination of an item, checked by both placement previews and commits.</summary>
public interface IItemDestinationRule : IItemComponent
{
    bool Allows(ISlotStorageOwner destination);
}

public interface IItemSlotTransfer : IItemComponent
{
    ISlotBase GetSlot(int index);
    bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null);
    bool TryExportItem(int index, out IGameItem item, string side = null);
}

/// <summary>Optional preflight for a holder whose admission depends on the item or the destination cell.</summary>
public interface IItemSlotAdmission
{
    bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null);
}

/// <summary>Optional rollback path returning an item exported during a failed atomic move to its original slot, including extract-only sections.</summary>
public interface IItemSlotRestore
{
    bool TryRestoreItem(IGameItem item, SlotPlacement placement, SlotGrid region);
}

/// <summary>Side-effect-free access check for actions consuming or withdrawing a child.</summary>
public interface IItemExportPolicy
{
    bool CanExportItem(IGameItem item);
}

/// <summary>Side-effect-free check for whether a held item may resize or rotate in place.</summary>
public interface IItemShapePolicy
{
    bool CanChangeItemShape(IGameItem item);
}

/// <summary>Optional support for changing the footprint of an item in an independently managed grid.</summary>
public interface IItemFootprintStorage
{
    bool CanResize(IGameItem item, ShapeGrid shape, int rotation, IGameItem vacating);
    /// <summary>Update local occupancy and invoke commit once on success. A shrink offset is relative to the old footprint.</summary>
    bool TryResize(IGameItem item, ShapeGrid shape, int rotation, (int X, int Y)? shrinkOffset, Action commit);
}

/// <summary>Quick insertion and extraction for a holder with real slots.</summary>
public interface IItemStorageAccess : IItemSlotTransfer
{
    int FindInput(IGameItem item);
    int NextExport();
}

/// <summary>The storage instance owns its lock and enforces it on reads and writes, including retained handles.</summary>
public interface ILockableStorage : IItemStorageAccess
{
    bool IsLocked { get; }
    /// <summary>Open this storage when explicitly authorized by its content (e.g. preparing a story delivery).</summary>
    void Unlock();
}

/// <summary>A storage cell that accepts one equipped item independently of its footprint.</summary>
public interface ISocketStorage : IItemStorageAccess
{
    bool IsSocketSlot(int index);
}

/// <summary>Occupancy-independent check for whether a slot accepts an item category or trait.</summary>
public interface ISlotItemCompatibility
{
    bool AcceptsSlotItem(IGameItem item, int index);
}

/// <summary>A single rectangular storage region. Its geometry and placements can be inspected without a UI.</summary>
public interface IItemGridStorage : IItemStorageAccess
{
    SlotGrid Grid { get; }
    int Revision { get; }
    bool TryGetPlacement(IGameItem item, out SlotPlacement placement);
}

/// <summary>Direct children currently placed in an item. Unplaced save-recovery entries are dormant.</summary>
public interface IItemContents : IItemComponent
{
    /// <summary>Children visible to inventory and trading interactions.</summary>
    IEnumerable<IGameItem> ContainedItems { get; }
    /// <summary>All placed children for simulation, ownership and cycle detection, including sealed goods.</summary>
    IEnumerable<IGameItem> PhysicalChildren { get; }
}

public class BasicSlot : ISlotBase
{
    public IGameItem Item { get; internal set; }
    public bool IsEmpty => Item == null;
}

public class LockableSlot : BasicSlot
{
    public bool IsLocked { get; internal set; }
    public LockableSlot(bool isLocked = true) { IsLocked = isLocked; }
}

public class ModuleOccupy : ISlotBase
{
    public BasicSlot MainSlot { get; }
    public BasicSlot Slot { get; }
    public IGameItem Item => null;
    public bool IsEmpty => false;
    internal ModuleOccupy(BasicSlot slot, BasicSlot mainSlot) { Slot = slot; MainSlot = mainSlot; }
}

public readonly struct SlotGrid
{
    public int Start { get; }
    public int Width { get; }
    public int Height { get; }
    public SlotGrid(int start, int width, int height)
    {
        if (start < 0 || width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(start));
        _ = checked(start + width * height);
        Start = start; Width = width; Height = height;
    }
    public bool Contains(int x, int y) => (uint)x < (uint)Width && (uint)y < (uint)Height;
    internal bool Fits(int x, int y, int width, int height) =>
        x >= 0 && y >= 0 && width <= Width - x && height <= Height - y;
    public int Index(int x, int y)
    {
        if ((uint)x >= (uint)Width) throw new ArgumentOutOfRangeException(nameof(x));
        if ((uint)y >= (uint)Height) throw new ArgumentOutOfRangeException(nameof(y));
        return Start + y * Width + x;
    }
    public bool ContainsIndex(int index) => index >= Start && index - Start < Width * Height;
}

public readonly struct SlotPlacement
{
    public IGameItem Item { get; }
    public int MainIndex { get; }
    public int OriginIndex { get; }
    public bool IsGrid { get; }
    public SlotPlacement(IGameItem item, int mainIndex, int originIndex, bool isGrid)
    { Item = item; MainIndex = mainIndex; OriginIndex = originIndex; IsGrid = isGrid; }
}

/// <summary>Operations on the immediate holder maintained by inventory transfers.</summary>
public static class ItemPlacement
{
    internal static SlotStorage Slots(this IGameItem item) => item?.Components.InventoryHolder as SlotStorage;
    public static bool IsHeld(this IGameItem item) => item?.Components.InventoryHolder != null;
    public static ISlotStorageOwner ImmediateHolder(this IGameItem item) =>
        item?.Components.InventoryHolder is SlotStorage slots ? slots.Holder : item?.Components.InventoryHolder as ISlotStorageOwner;

    /// <summary>Current main slot in a physical inventory, or -1 while unplaced.</summary>
    public static int HolderIndex(this IGameItem item) => item?.Components.InventoryHolder switch
    {
        SlotStorage storage when storage.TryGetPlacement(item, out var place) => place.MainIndex,
        IIndependentItemStorage storage => storage.IndexOf(item),
        _ => -1
    };

    /// <summary>Follows only the direct holder chain. Use on a business event, never per frame.</summary>
    public static T FindHolder<T>(this IGameItem item) where T : class
    {
        for (var holder = item.ImmediateHolder(); holder != null; holder = (holder as IItemOwnedComponent)?.Owner.ImmediateHolder())
            if (holder is T match) return match;
        return null;
    }

    public static bool TryReplaceWith(this IGameItem current, IGameItem replacement)
    {
        if (current?.Components.InventoryHolder is not IIndependentItemStorage store)
            return current.Slots()?.ReplaceThroughHolder(current, replacement) == true;
        if (replacement == null || replacement.Lifecycle == ItemLifecycle.Destroyed || replacement.IsHeld() ||
            replacement.Runtime != null || store is IItemExportPolicy policy && !policy.CanExportItem(current)) return false;
        int slot = store.IndexOf(current);
        if (slot < 0 || SlotStorage.WouldContainItself(store, replacement)) return false;
        var place = new SlotPlacement(current, slot, slot, false);
        if (store is IItemGridStorage grid && !grid.TryGetPlacement(current, out place)) return false;
        return ReplaceThroughTransfer(store, current, replacement, place, place.IsGrid ? current.Shape.Rotation : null);
    }

    internal static bool ReplaceThroughTransfer(IItemSlotTransfer transfer, IGameItem current, IGameItem next,
        SlotPlacement place, int? rotation)
    {
        var originalHolder = current.Components.InventoryHolder;
        var receiver = transfer as IItemPutReceiver;
        if (receiver != null && !receiver.PreviewPut(new SlotPutRequest(next, place.OriginIndex, rotation,
            allowReplacement: false, previewFootprint: place.IsGrid ? next.Shape.Grid : null), current).Accepted) return false;
        bool Put(IGameItem item)
        {
            if (receiver != null) return receiver.TryPut(new SlotPutRequest(item, place.OriginIndex, rotation, allowReplacement: false)).Accepted;
            return (transfer is not IItemSlotAdmission admission || admission.CanPutItem(item, place.OriginIndex, rotation)) &&
                transfer.TryPutItem(item, place.OriginIndex, rotation);
        }
        using var possessionTransfer = ItemPossession.BeginTransfer();
        try
        {
            return ReferenceEquals(transfer.GetSlot(place.MainIndex)?.Item, current) &&
                transfer.TryExportItem(place.MainIndex, out _) && Put(next);
        }
        catch
        {
            if (ReferenceEquals(next.Components.InventoryHolder, originalHolder) && !transfer.TryExportItem(next.HolderIndex(), out _))
                throw new InvalidOperationException("Holder refused to withdraw the failed replacement.");
            throw;
        }
        finally
        {
            if (!ReferenceEquals(next.Components.InventoryHolder, originalHolder) && !current.IsHeld() &&
                current.Lifecycle != ItemLifecycle.Destroyed && !Put(current))
                throw new InvalidOperationException("Holder refused to restore the original item.");
        }
    }

    public static bool CanChangeShape(this IGameItem item, ShapeGrid shape, int rotation, IGameItem vacating = null)
    {
        var storage = item.Slots();
        if (shape == null) throw new ArgumentNullException(nameof(shape));
        if (item == null || item.Lifecycle == ItemLifecycle.Destroyed) return false;
        var holder = item.ImmediateHolder();
        if (holder is IItemShapePolicy policy && !policy.CanChangeItemShape(item)) return false;
        if (holder is IIndependentItemStorage && holder is IItemGridStorage)
            return holder is IItemFootprintStorage grid && grid.CanResize(item, shape, rotation, vacating);
        return storage?.GridOf(item) == null || storage.CanRefreshFootprint(item, shape, rotation, vacating);
    }

    /// <summary>When growing <paramref name="item"/> to <paramref name="shape"/> would fail in its current grid, populates <paramref name="blockedCells"/> with the out-of-bounds, unusable, or obstructing grid coordinates and returns true.</summary>
    public static bool TryCollectRefusedGrowth(this IGameItem item, ShapeGrid shape, int rotation, IList<(int X, int Y)> blockedCells, IGameItem vacating = null)
    {
        if (shape == null) throw new ArgumentNullException(nameof(shape));
        if (blockedCells == null) throw new ArgumentNullException(nameof(blockedCells));
        blockedCells.Clear();
        var storage = item?.Slots();
        if (storage?.GridOf(item) == null || item.Lifecycle == ItemLifecycle.Destroyed) return false;
        return storage.TryCollectRefusedFootprint(item, shape, rotation, blockedCells, vacating);
    }

    /// <summary>Release occupied cells. Offset locates the new origin in the old unrotated, unmirrored footprint.</summary>
    public static bool TryShrinkShape(this IGameItem item, ShapeGrid shape, Action commit, (int X, int Y) offset = default) =>
        Resize(item, shape, item?.Shape?.Rotation ?? 0, commit, offset);

    public static bool TryChangeShape(this IGameItem item, ShapeGrid shape, int rotation, Action commit) =>
        Resize(item, shape, rotation, commit, null);

    private static bool Resize(IGameItem item, ShapeGrid shape, int rotation, Action commit, (int X, int Y)? offset)
    {
        if (commit == null || shape == null) throw new ArgumentNullException(commit == null ? nameof(commit) : nameof(shape));
        if (item == null || item.Lifecycle == ItemLifecycle.Destroyed) return false;
        item.Runtime?.RequireMainThread();
        var storage = item.Slots();
        var nativeGrid = storage?.GridOf(item);
        if (nativeGrid != null && offset.HasValue)
            return storage.TryShrinkFootprint(item, shape, commit, offset.Value);
        var holder = item.ImmediateHolder();
        if (holder is IItemShapePolicy policy && !policy.CanChangeItemShape(item)) return false;
        if (nativeGrid != null) return storage.TryChangeFootprint(item, shape, rotation, commit);
        if (holder is IIndependentItemStorage && holder is IItemGridStorage)
        {
            if (holder is not IItemFootprintStorage grid || !grid.TryResize(item, shape, rotation, offset, commit)) return false;
        }
        else commit();
        item.Components.NotifyInformationChanged();
        return true;
    }
}

/// <summary>One list, mechanical placement only. Its owning machine decides slot roles and lock policy.</summary>
public partial class SlotStorage : IFixedUpdatable
{
    private sealed class Placement
    {
        public IGameItem Item;
        public int Origin;
        public SlotGrid Grid;
        public ShapeGrid Footprint;
        public int Rotation;
        public Func<int, bool> Usable;
        public bool IsGrid => Grid.Width != 0;
        public bool Attached = true;
        public int[] Indices;
        public SlotPlacement View => new SlotPlacement(Item, Indices[0], Origin, IsGrid);
    }
    private List<ISlotBase> slots;
    private readonly Dictionary<IGameItem, Placement> placements = new Dictionary<IGameItem, Placement>(ItemReferenceComparer.Instance);
    private readonly Dictionary<IGameItem, Placement>.ValueCollection updateSource;
    private readonly Action<IGameItem> onItemDestroyed;
    private readonly Action childInformationChanged;
    private bool started;
    private Placement[] updateBuffer = Array.Empty<Placement>();
    private bool updating;
    private ItemRuntimeContext runtime;
    private bool unmounting;
    public int Count => slots.Count;
    internal SlotGrid? GridOf(IGameItem item) => placements.TryGetValue(item, out var p) && p.IsGrid ? p.Grid : null;
    public int ItemCount => placements.Count;

    /// <summary>Counts orthogonally touching unit-cell edges between <paramref name="item"/> and each distinct neighbouring item in the same <see cref="SlotGrid"/>.</summary>
    public int CollectTouchingSides(IGameItem item, IDictionary<IGameItem, int> counts)
    {
        if (counts == null) throw new ArgumentNullException(nameof(counts));
        counts.Clear();
        if (item == null || !placements.TryGetValue(item, out var placement) || !placement.IsGrid) return 0;
        var grid = placement.Grid;
        var indices = placement.Indices;
        for (int i = 0; i < indices.Length; i++)
        {
            int rel = indices[i] - grid.Start;
            int x = rel % grid.Width;
            int y = rel / grid.Width;
            CheckNeighbour(x - 1, y);
            CheckNeighbour(x + 1, y);
            CheckNeighbour(x, y - 1);
            CheckNeighbour(x, y + 1);
        }
        return counts.Count;

        void CheckNeighbour(int nx, int ny)
        {
            if (!grid.Contains(nx, ny)) return;
            int idx = grid.Index(nx, ny);
            if ((uint)idx >= (uint)slots.Count) return;
            var other = Occupant(slots[idx]);
            if (other == null || ReferenceEquals(other, item)) return;
            counts[other] = counts.TryGetValue(other, out int current) ? current + 1 : 1;
        }
    }
    internal bool ContainsItem(IGameItem item) => placements.ContainsKey(item);
    private ISlotStorageOwner holder;
    public ISlotStorageOwner Holder
    {
        get => holder;
        internal set
        {
            if (ReferenceEquals(holder, value)) return;
            using var transfer = ItemPossession.BeginTransfer();
            holder = value;
            RefreshTemperatures();
            foreach (var child in placements.Keys)
            {
                UpdatePossession(child);
                child.Components.NotifyHolderChanged();
            }
        }
    }
    // Resolve the session only on a physical handoff. Children receive the resolved root while
    // keeping their own immediate holder and slot (e.g. a bottle inside a bag).
    private ItemTemperatureScope FindTemperatureScope() => FindTemperatureScope(holder);

    private static ItemTemperatureScope FindTemperatureScope(ISlotStorageOwner parent)
    {
        while (parent is IItemOwnedComponent nested) parent = nested.Owner.ImmediateHolder();
        return (parent as IInventoryTemperatureRoot)?.TemperatureScope;
    }

    internal static void BindPlacement(IGameItem item, ISlotStorageOwner holder, int origin, ItemPossession detachedTitle = null)
    {
        var environment = (holder as IItemOwnedComponent)?.Owner ?? holder as IComponentHost ??
            (holder as IInventoryTemperatureRoot)?.EnvironmentHost;
        var title = holder == null ? detachedTitle : PossessionOf(holder, item);
        try { BindTemperatureTree(item, environment, origin, FindTemperatureScope(holder)); }
        finally { ItemPossession.Transfer(item, title); }
    }

    internal void RefreshTemperatures()
    {
        if (placements.Count == 0) return;
        var scope = FindTemperatureScope();
        foreach (var p in placements.Values) BindTemperatureTree(p.Item, EnvironmentHost, p.Origin, scope);
    }

    private IComponentHost EnvironmentHost =>
        (holder as IItemOwnedComponent)?.Owner ?? holder as IComponentHost ??
        (holder as IInventoryTemperatureRoot)?.EnvironmentHost;

    private void UpdateTemperature(IGameItem item, int origin, bool sameStorage)
    {
        if (sameStorage)
        {
            item.Components.HeatExchange?.Bind(EnvironmentHost, origin, FindTemperatureScope());
            return;
        }
        if (item.Components.HeatExchange != null || item.Components.Contents != null)
            BindTemperatureTree(item, EnvironmentHost, origin, FindTemperatureScope());
    }

    private static void BindTemperatureTree(IGameItem item, IComponentHost parent, int origin, ItemTemperatureScope scope)
    {
        item.Components.HeatExchange?.Bind(parent, origin, scope);
        if (item.Components.Contents?.PhysicalChildren is not { } contents) return;
        foreach (var child in contents)
        {
            if (child.Components.InventoryHolder is SlotStorage storage && ReferenceEquals(storage.EnvironmentHost, item) &&
                storage.TryGetPlacement(child, out var p))
                BindTemperatureTree(child, item, p.OriginIndex, scope);
            else if (child.Components.InventoryHolder is IIndependentItemStorage independent &&
                independent is IItemOwnedComponent nested && ReferenceEquals(nested.Owner, item))
                BindTemperatureTree(child, item, independent.IndexOf(child), scope);
        }
    }

    private static ItemPossession PossessionOf(ISlotStorageOwner holder, IGameItem item) => holder is IItemPossessionSource root
        ? root.GetPossession(item) : (holder as IItemOwnedComponent)?.Owner?.Components.Possession;
    private void UpdatePossession(IGameItem item) => ItemPossession.Transfer(item, PossessionOf(holder, item));
    /// <summary>Changes when the contents, layout or locks of this storage change.</summary>
    public int Version { get; private set; }
    internal void ContinueRevision(int previous) => Version = unchecked(previous + 1);
    /// <summary>Published after a successful insertion or reposition. Listeners may schedule work for after the transfer.</summary>
    public event Action<IGameItem, int> ItemPlaced;
    /// <summary>Signals a changed placement revision, including export and destruction. Read after the current transfer completes.</summary>
    public event Action LayoutChanged;
    public IEnumerable<IGameItem> Items => placements.Keys;
    public SlotStorage(IEnumerable<ISlotBase> slots) : this(slots, null) { }
    public SlotStorage(IEnumerable<ISlotBase> slots, ISlotStorageOwner holder, Action childInformationChanged = null)
    {
        this.childInformationChanged = childInformationChanged;
        this.holder = holder;
        this.slots = new List<ISlotBase>(slots ?? throw new ArgumentNullException(nameof(slots)));
        updateSource = placements.Values;
        onItemDestroyed = OnItemDestroyed;
    }
    public ISlotBase GetSlot(int index) => slots[index];
    /// <summary>Holder-driven runtime entry, independent of private Start subscriptions.</summary>
    public void Mount(ItemRuntimeContext context)
    {
        if (context == null) throw new ArgumentNullException(nameof(context));
        context.RequireMainThread();
        if (unmounting) throw new InvalidOperationException("Holder is unmounting.");
        if (runtime != null && !ReferenceEquals(runtime, context)) throw new InvalidOperationException("Holder belongs to another runtime.");
        runtime = context;
        var items = SnapshotItems();
        foreach (var item in items) if (placements.ContainsKey(item)) item.Mount(context);
    }
    public void Unmount()
    {
        if (runtime == null) return;
        runtime.RequireMainThread();
        if (unmounting) throw new InvalidOperationException("Holder unmount cannot be reentered.");
        unmounting = true;
        try
        {
            var items = SnapshotItems();
            foreach (var item in items)
                if (placements.ContainsKey(item) && item.Runtime != null)
                {
                    if (!ReferenceEquals(item.Runtime, runtime)) throw new InvalidOperationException("Contained item belongs to another runtime.");
                    item.Unmount();
                }
            runtime = null;
        }
        finally { unmounting = false; }
    }
    private IGameItem[] SnapshotItems()
    {
        if (placements.Count == 0) return Array.Empty<IGameItem>();
        var items = new IGameItem[placements.Count]; placements.Keys.CopyTo(items, 0); return items;
    }
    private void RequireMutationThread(IGameItem item = null)
    {
        runtime?.RequireMainThread(); item?.Runtime?.RequireMainThread();
        if (unmounting) throw new InvalidOperationException("Do not modify holder contents during unmount callbacks.");
    }
    private void RequireIncomingDetached(IGameItem item)
    {
        if (item.Runtime != null && !placements.ContainsKey(item))
            throw new InvalidOperationException("Export/unmount an item before attaching it to another holder.");
    }
    private void MountNewAttachment(IGameItem item)
    {
        if (runtime == null || item.Runtime != null) return;
        try { item.Mount(runtime); }
        catch
        {
            // A fully cleaned failure can undo the placement. Failed external cleanup stays owned for retry.
            if (item.Runtime == null) Remove(item);
            throw;
        }
    }
    /// <summary>One update per attachment present at entry. Moves/new attachments wait until the next call.</summary>
    public void OnFixedUpdate(double elapsedSeconds)
    {
        if (updating) throw new InvalidOperationException("A holder update cannot recursively update itself.");
        int count = placements.Count;
        var buffer = updateBuffer;
        updateSource.CopyTo(buffer, 0);
        updating = true;
        try
        {
            for (int i = 0; i < count; i++)
                if (buffer[i].Attached) buffer[i].Item.OnFixedUpdate(elapsedSeconds);
        }
        finally { Array.Clear(buffer, 0, count); updating = false; }
    }
    private void ReserveUpdateCapacity()
    {
        int required = placements.Count + 1;
        if (updateBuffer.Length < required)
            updateBuffer = new Placement[Math.Max(required, Math.Max(4, updateBuffer.Length * 2))];
    }
    public bool TryGetPlacement(IGameItem item, out SlotPlacement placement)
    {
        if (placements.TryGetValue(item, out var found)) { placement = found.View; return true; }
        placement = default; return false;
    }
    /// <summary>Explicit saving/inspection iterator. Normal cell queries use GetSlot.</summary>
    public IEnumerable<SlotPlacement> Contents
    {
        get { foreach (var placement in placements.Values) yield return placement.View; }
    }
    public void SetLocked(int index, bool locked)
    {
        RequireMutationThread();
        var slot = slots[index] is ModuleOccupy marker ? marker.Slot : slots[index];
        if (!(slot is LockableSlot lockable)) throw new ArgumentException("Not a lockable slot.", nameof(index));
        if (lockable.IsLocked == locked) return;
        lockable.IsLocked = locked;
        NotifyHolderChanged();
    }
    public bool CanPutSingle(IGameItem item, int index, Func<int, bool> usable = null) =>
        IsLive(item) && item.Components.DestinationRule?.Allows(holder) != false && Available(item, index, usable);

    public bool TryPutSingle(IGameItem item, int index, Func<int, bool> usable = null)
    {
        using var transfer = ItemPossession.BeginTransfer();
        RequireMutationThread(item);
        int before = Version;
        if (!IsLive(item) || item.Components.ChangingInventory || HeldElsewhere(item) || !CanPutSingle(item, index, usable) ||
            Version != before || !CanReceive(item)) return false;
        RequireIncomingDetached(item);
        ReserveUpdateCapacity();
        bool sameStorage = Remove(item, moving: true);
        var slot = (BasicSlot)slots[index];
        slot.Item = item;
        placements.Add(item, new Placement { Item = item, Origin = index, Indices = new[] { index } });
        if (started) Observe(item);
        item.Components.InventoryHolder = this;
        UpdateTemperature(item, index, sameStorage);
        UpdatePossession(item);
        item.Components.NotifyInformationChanged();
        NotifyHolderChanged();
        MountNewAttachment(item);
        if (ItemPlaced != null && placements.TryGetValue(item,out var committed)) ItemPlaced(item, committed.Origin);
        return true;
    }

    public bool CanPutGrid(IGameItem item, SlotGrid grid, int x, int y, int rotation, Func<int, bool> usable = null) =>
        CanPutGridAfterRemoval(item, grid, x, y, rotation, null, usable);

    internal bool CanPutGridAfterRemoval(IGameItem item, SlotGrid grid, int x, int y, int rotation, IGameItem vacating, Func<int, bool> usable = null, ShapeGrid previewFootprint = null)
    {
        if (!IsLive(item) || item.Components.DestinationRule?.Allows(holder) == false || !IsLive(item)) return false;
        var footprint = previewFootprint ?? item.Shape.Grid;
        int width = footprint.GetWidth(rotation), height = footprint.GetHeight(rotation);
        if (!grid.Fits(x, y, width, height) ||
            grid.Start > slots.Count || grid.Width * grid.Height > slots.Count - grid.Start) return false;
        int row = grid.Index(x, y);
        for (int dy = 0; dy < height; dy++, row += grid.Width)
            for (int dx = 0; dx < width; dx++)
                if (footprint.Contains(dx, dy, rotation) && !Available(item, row + dx, usable, vacating)) return false;
        return true;
    }

    public bool TryPutGrid(IGameItem item, SlotGrid grid, int x, int y, int rotation, Func<int, bool> usable = null)
    {
        using var transfer = ItemPossession.BeginTransfer();
        RequireMutationThread(item);
        int before = Version;
        if (!IsLive(item) || item.Components.ChangingInventory || HeldElsewhere(item) || !CanPutGrid(item, grid, x, y, rotation, usable) ||
            Version != before || !CanReceive(item)) return false;
        RequireIncomingDetached(item);
        ReserveUpdateCapacity();
        var shape = item.Shape;
        var footprint = shape.Grid;
        int origin = grid.Index(x, y);
        var indices = GridIndices(footprint, rotation, grid, origin);
        item.Components.ChangingInventory = true;
        try { shape.Rotation = rotation; }
        finally { item.Components.ChangingInventory = false; }
        if (Version != before || !CanReceive(item)) return false;
        bool sameStorage = Remove(item, moving: true);
        OccupyCells(item, indices);
        placements.Add(item, new Placement { Item = item, Origin = origin, Grid = grid,
            Footprint = footprint, Rotation = rotation, Usable = usable, Indices = indices });
        if (started) Observe(item);
        item.Components.InventoryHolder = this;
        UpdateTemperature(item, origin, sameStorage);
        UpdatePossession(item);
        item.Components.NotifyInformationChanged();
        NotifyHolderChanged();
        MountNewAttachment(item);
        if (ItemPlaced != null && placements.TryGetValue(item,out var committed)) ItemPlaced(item, committed.Origin);
        return true;
    }

    private static int[] GridIndices(ShapeGrid footprint, int rotation, SlotGrid grid, int origin)
    {
        int width = footprint.GetWidth(rotation), height = footprint.GetHeight(rotation);
        var indices = new int[footprint.OccupiedCount];
        int count = 0, row = origin;
        for (int dy = 0; dy < height; dy++, row += grid.Width)
            for (int dx = 0; dx < width; dx++)
                if (footprint.Contains(dx, dy, rotation)) indices[count++] = row + dx;
        return indices;
    }

    private void OccupyCells(IGameItem item, int[] indices)
    {
        var main = (BasicSlot)slots[indices[0]];
        main.Item = item;
        for (int i = 1; i < indices.Length; i++) slots[indices[i]] = new ModuleOccupy((BasicSlot)slots[indices[i]], main);
    }

    /// <summary>Check a projected shape at the current origin before changing the item's components.</summary>
    public bool CanRefreshFootprint(IGameItem item, ShapeGrid footprint, int rotation, IGameItem vacating = null)
    {
        if (footprint == null) throw new ArgumentNullException(nameof(footprint));
        return IsLive(item) && placements.TryGetValue(item, out var placement) && placement.IsGrid &&
            FitsPlacement(placement, footprint, rotation, vacating);
    }

    /// <summary>Collects the coordinates blocking <paramref name="item"/> from expanding to <paramref name="footprint"/> at its current anchor.</summary>
    public bool TryCollectRefusedFootprint(IGameItem item, ShapeGrid footprint, int rotation, IList<(int X, int Y)> blockedCells, IGameItem vacating = null)
    {
        if (footprint == null) throw new ArgumentNullException(nameof(footprint));
        if (blockedCells == null) throw new ArgumentNullException(nameof(blockedCells));
        blockedCells.Clear();
        if (!IsLive(item) || !placements.TryGetValue(item, out var placement) || !placement.IsGrid) return false;
        if (FitsPlacement(placement, footprint, rotation, vacating)) return false;
        var grid = placement.Grid;
        int offset = placement.Origin - grid.Start;
        int ox = offset % grid.Width, oy = offset / grid.Width;
        int width = footprint.GetWidth(rotation), height = footprint.GetHeight(rotation);
        for (int dy = 0; dy < height; dy++)
            for (int dx = 0; dx < width; dx++)
            {
                if (!footprint.Contains(dx, dy, rotation)) continue;
                int cx = ox + dx, cy = oy + dy;
                if (!grid.Contains(cx, cy))
                {
                    blockedCells.Add((cx, cy));
                    continue;
                }
                int idx = grid.Index(cx, cy);
                if (!Available(item, idx, placement.Usable, vacating))
                    blockedCells.Add((cx, cy));
            }
        return blockedCells.Count > 0;
    }

    /// <summary>Commit a projected shape at its current anchor or the closest legal anchor in the same grid.
    /// The callback only assigns the previewed shape and rotation. Storage publishes the change after both agree.</summary>
    public bool TryChangeFootprint(IGameItem item, ShapeGrid footprint, int rotation, Action commit, bool allowRelocation = false)
    {
        using var transfer = ItemPossession.BeginTransfer();
        RequireMutationThread(item);
        if (footprint == null || commit == null) throw new ArgumentNullException(footprint == null ? nameof(footprint) : nameof(commit));
        if (!IsLive(item) || !placements.TryGetValue(item, out var p) || !p.IsGrid) return false;
        int origin = p.Origin;
        if (!FitsPlacement(p, footprint, rotation))
        {
            if (!allowRelocation) return false;
            var grid = p.Grid;
            int offset = origin - grid.Start, ox = offset % grid.Width, oy = offset / grid.Width;
            int distance = int.MaxValue;
            int lastX = grid.Width - footprint.GetWidth(rotation), lastY = grid.Height - footprint.GetHeight(rotation);
            for (int y = 0; y <= lastY; y++)
                for (int x = 0; x <= lastX; x++)
                {
                    int d = Math.Abs(x - ox) + Math.Abs(y - oy);
                    if (d >= distance || !CanPutGridAfterRemoval(item, grid, x, y, rotation, null, p.Usable, footprint)) continue;
                    distance = d;
                    origin = grid.Index(x, y);
                }
            if (distance == int.MaxValue) return false;
        }
        var indices = GridIndices(footprint, rotation, p.Grid, origin);
        commit();
        UpdateFootprint(p, footprint, rotation, origin, indices);
        return true;
    }

    private bool FitsPlacement(Placement placement, ShapeGrid footprint, int rotation, IGameItem vacating = null)
    {
        var grid = placement.Grid;
        int offset = placement.Origin - grid.Start;
        return CanPutGridAfterRemoval(placement.Item, grid, offset % grid.Width, offset / grid.Width,
            rotation, vacating, placement.Usable, footprint);
    }

    /// <summary>Commit the item's current shape at the same origin, retaining its attachment.
    /// Rejection leaves every cell unchanged. The coordinating operation owns any changes made to the item itself.</summary>
    public bool TryRefreshFootprint(IGameItem item)
    {
        using var transfer = ItemPossession.BeginTransfer();
        RequireMutationThread(item);
        if (!IsLive(item) || !placements.TryGetValue(item, out var placement) || !placement.IsGrid) return false;
        var shape = item.Shape;
        var footprint = shape.Grid;
        int rotation = shape.Rotation;
        if (!FitsPlacement(placement, footprint, rotation)) return false;
        if (ReferenceEquals(placement.Footprint, footprint) && placement.Rotation == rotation) return true;
        UpdateFootprint(placement, footprint, rotation, placement.Origin);
        return true;
    }

    // After an installed part disappears the enclosing holder can be locked. Release only cells
    // already owned by the item, keeping its unrotated body in the same world-grid cells.
    public bool TryShrinkFootprint(IGameItem item, ShapeGrid footprint, Action commit, (int X, int Y) offset = default)
    {
        using var transfer = ItemPossession.BeginTransfer();
        RequireMutationThread(item);
        if (footprint == null || commit == null) throw new ArgumentNullException(footprint == null ? nameof(footprint) : nameof(commit));
        if (!IsLive(item) || !placements.TryGetValue(item, out var placement) || !placement.IsGrid) return false;
        var shape = item.Shape;
        int dx = placement.Footprint.Width - footprint.Width, dy = placement.Footprint.Height - footprint.Height;
        if (offset.X < 0 || offset.X > dx || offset.Y < 0 || offset.Y > dy || placement.Rotation != shape.Rotation) return false;
        if (ReferenceEquals(footprint, placement.Footprint)) { commit(); return true; }
        int x = shape.Flip?.Flipped == true ? dx - offset.X : offset.X;
        int y = offset.Y;
        var (shiftX, shiftY) = placement.Rotation switch {
            0 => (x, y),
            1 => (dy - y, x),
            2 => (dx - x, dy - y),
            _ => (y, dx - x)
        };
        int origin = placement.Origin + shiftY * placement.Grid.Width + shiftX;
        var indices = GridIndices(footprint, placement.Rotation, placement.Grid, origin);
        foreach (int index in indices)
            if (!ReferenceEquals(Occupant(slots[index]), item)) return false;
        commit();
        UpdateFootprint(placement, footprint, placement.Rotation, origin, indices);
        return true;
    }

    private void UpdateFootprint(Placement placement, ShapeGrid footprint, int rotation, int origin, int[] indices = null)
    {
        indices ??= GridIndices(footprint, rotation, placement.Grid, origin);
        var item = placement.Item;
        ClearCells(placement.Indices);
        OccupyCells(item, indices);
        placement.Indices = indices;
        placement.Footprint = footprint;
        placement.Rotation = rotation;
        bool relocated = origin != placement.Origin;
        placement.Origin = origin;
        if (relocated) UpdateTemperature(item, origin, sameStorage: true);
        Version = unchecked(Version + 1);
        var holder = (Holder as IItemOwnedComponent)?.Owner?.Components;
        int previous = holder?.InformationVersion ?? 0;
        try { item.Components.NotifyInformationChanged(); }
        finally
        {
            if (holder != null && holder.InformationVersion == previous) holder.NotifyInformationChanged();
            LayoutChanged?.Invoke();
        }
    }

    /// <summary>Replace at the same origin and rotation using the installed cell policy.
    /// The holder checks the slot's item admission rule before calling.</summary>
    public bool TryReplaceGridItem(IGameItem current, IGameItem next)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireMutationThread(next);
        if (current == null || !placements.TryGetValue(current, out var p) || !p.IsGrid ||
            !CanReceive(next) || next.Runtime != null || placements.ContainsKey(next)) return false;
        var grid = p.Grid;
        int offset = p.Origin - grid.Start, x = offset % grid.Width, y = offset / grid.Width;
        if (!CanPutGridAfterRemoval(next, grid, x, y, p.Rotation, current, p.Usable)) return false;
        try
        {
            return TryExport(p.Indices[0], out _) && TryPutGrid(next, grid, x, y, p.Rotation, p.Usable);
        }
        catch
        {
            if (TryGetPlacement(next, out var failed)) TryExport(failed.MainIndex, out _);
            throw;
        }
        finally
        {
            if (!ContainsItem(next) && !ContainsItem(current) && !TryPutGrid(current, grid, x, y, p.Rotation, p.Usable))
                throw new InvalidOperationException("Could not restore the original grid item.");
        }
    }

    /// <summary>Replace at the existing origin through the holder's normal export and admission policies.</summary>
    internal bool ReplaceThroughHolder(IGameItem current, IGameItem next)
    {
        RequireMutationThread(next);
        if (Holder is not IItemSlotTransfer transfer || current == null || !placements.TryGetValue(current, out var p) ||
            !CanReceive(next) || next.Runtime != null || ContainsItem(next) ||
            Holder is IItemExportPolicy policy && !policy.CanExportItem(current)) return false;
        if (p.IsGrid)
        {
            var grid = p.Grid;
            int offset = p.Origin - grid.Start;
            if (!CanPutGridAfterRemoval(next, grid, offset % grid.Width, offset / grid.Width, p.Rotation, current, p.Usable)) return false;
        }
        return ItemPlacement.ReplaceThroughTransfer(transfer, current, next, p.View, p.IsGrid ? p.Rotation : null);
    }

    public bool TryExport(int index, out IGameItem item)
    {
        RequireMutationThread();
        item = (uint)index < (uint)slots.Count ? Occupant(slots[index]) : null;
        if (item != null) item.Unmount();
        return item != null && Remove(item);
    }

    /// <summary>Remap occupied footprints as a whole. Supply the destination region when its start or dimensions change.</summary>
    public bool Reconfigure(IReadOnlyList<ISlotBase> newSlots, int[] oldToNew, Func<int, SlotGrid?> gridAt = null)
    {
        RequireMutationThread();
        using var transfer = ItemPossession.BeginTransfer();
        if (newSlots == null || oldToNew == null || oldToNew.Length != slots.Count) throw new ArgumentException("Invalid slot mapping.");
        var next = new List<ISlotBase>(newSlots.Count);
        for (int i = 0; i < newSlots.Count; i++) next.Add(newSlots[i]);
        var used = new bool[next.Count];
        for (int i = 0; i < slots.Count; i++)
        {
            int target = oldToNew[i];
            if (target < 0) { if (slots[i] != null && !slots[i].IsEmpty) return false; continue; }
            if (target >= next.Count || used[target]) return false;
            if (slots[i]?.IsEmpty == false && next[target] is not BasicSlot && !ReferenceEquals(next[target], slots[i])) return false;
            if (next[target] != null && !next[target].IsEmpty && !ReferenceEquals(next[target], slots[i])) return false;
            used[target] = true;
        }
        for (int i = 0; i < next.Count; i++)
            if (!used[i] && next[i] != null && !next[i].IsEmpty) return false;
        var gridMoves = new List<(Placement Placement, SlotGrid Grid)>();
        foreach (var placement in placements.Values)
        {
            int origin = oldToNew[placement.Origin];
            if (origin < 0) return false;
            if (!placement.IsGrid) continue;
            var region = gridAt == null ? placement.Grid : gridAt(origin);
            if (!region.HasValue || !CanRemapFootprint(placement, region.Value, oldToNew, next.Count)) return false;
            gridMoves.Add((placement, region.Value));
        }
        // Plain cells are interchangeable templates for a moved item. Explicit special cells carry
        // their own policy, including underneath a marker. Retain an existing marker when both ends match.
        foreach (var placement in placements.Values)
        {
            var indices = placement.Indices;
            int mainTarget = oldToNew[indices[0]];
            var oldMain = (BasicSlot)slots[indices[0]];
            var main = DestinationCell(oldMain, next[mainTarget]);
            for (int i = 1; i < indices.Length; i++)
            {
                var marker = (ModuleOccupy)slots[indices[i]];
                int target = oldToNew[indices[i]];
                var cell = DestinationCell(marker.Slot, next[target]);
                next[target] = ReferenceEquals(cell, marker.Slot) && ReferenceEquals(main, marker.MainSlot)
                    ? marker : new ModuleOccupy(cell, main);
                indices[i] = target;
            }
            oldMain.Item = null;
            main.Item = placement.Item;
            next[mainTarget] = main;
            indices[0] = mainTarget;
            placement.Origin = oldToNew[placement.Origin];
        }
        slots = next;
        RefreshTemperatures();
        foreach (var move in gridMoves)
        {
            move.Placement.Grid = move.Grid;
            if (gridAt != null) move.Placement.Item.Components.NotifyInformationChanged();
        }
        NotifyHolderChanged();
        return true;
    }

    private static BasicSlot DestinationCell(BasicSlot original, ISlotBase destination)
    {
        var cell = destination is ModuleOccupy marker ? marker.Slot : (BasicSlot)destination;
        return original.GetType() == typeof(BasicSlot) && cell.GetType() == typeof(BasicSlot) ? original : cell;
    }

    private static bool CanRemapFootprint(Placement placement, SlotGrid target, int[] map, int count)
    {
        int origin = map[placement.Origin];
        if (!target.ContainsIndex(origin) || target.Width * target.Height > count - target.Start) return false;
        int offset = origin - target.Start;
        int x = offset % target.Width, y = offset / target.Width;
        if (!target.Fits(x, y, placement.Footprint.GetWidth(placement.Rotation), placement.Footprint.GetHeight(placement.Rotation))) return false;
        var source = placement.Grid;
        int oldOffset = placement.Origin - source.Start;
        int oldX = oldOffset % source.Width, oldY = oldOffset / source.Width;
        foreach (int index in placement.Indices)
        {
            int cell = index - source.Start;
            int dx = cell % source.Width - oldX, dy = cell / source.Width - oldY;
            if (map[index] != target.Index(x + dx, y + dy)) return false;
        }
        return true;
    }

    public void Start()
    {
        if (started) return;
        started = true;
        List<IGameItem> alreadyDestroyed = null;
        foreach (var item in placements.Keys)
            if (item.Lifecycle == ItemLifecycle.Destroyed) (alreadyDestroyed ??= new List<IGameItem>()).Add(item);
            else Observe(item);
        if (alreadyDestroyed != null) foreach (var item in alreadyDestroyed) Remove(item);
    }
    public void DestroyContents()
    {
        RequireMutationThread();
        List<Exception> errors = null;
        var contents = new IGameItem[placements.Count];
        placements.Keys.CopyTo(contents, 0);
        foreach (var item in contents)
        {
            item.Unmount();
            Remove(item);
            try { item.Destroy(); }
            catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
        }
        started = false;
        updateBuffer = Array.Empty<Placement>();
        if (errors != null) throw new AggregateException("Contained item cleanup failed.", errors);
    }
    private bool HeldElsewhere(IGameItem item) => item.Components.InventoryHolder != null && !ReferenceEquals(item.Components.InventoryHolder, this);

    private bool Remove(IGameItem item, bool moving = false)
    {
        using var transfer = ItemPossession.BeginTransfer();
        if (!placements.TryGetValue(item, out var placement)) return false;
        placement.Attached = false;
        ClearCells(placement.Indices);
        placements.Remove(item);
        if (started)
        {
            item.Destroyed -= onItemDestroyed;
            if (childInformationChanged != null) item.Components.InformationChanged -= childInformationChanged;
        }
        if (moving)
        {
            // The new position is published by the caller in this transfer. Keep custody through the move.
            item.Components.NotifyHolderChanged();
            return true;
        }
        item.Components.InventoryHolder = null;
        BindTemperatureTree(item, null, -1, null);
        ItemPossession.Transfer(item, null);
        item.Components.NotifyInformationChanged();
        NotifyHolderChanged();
        return true;
    }
    private void ClearCells(int[] indices)
    {
        foreach (int index in indices)
        {
            if (slots[index] is ModuleOccupy marker) slots[index] = marker.Slot;
            else ((BasicSlot)slots[index]).Item = null;
        }
    }

    private void Observe(IGameItem item)
    {
        item.Destroyed += onItemDestroyed;
        if (childInformationChanged != null) item.Components.InformationChanged += childInformationChanged;
    }

    internal void NotifyHolderChanged()
    {
        Version = unchecked(Version + 1);
        if (Holder is IItemOwnedComponent holder) holder.Owner?.Components.NotifyInformationChanged();
        LayoutChanged?.Invoke();
    }
    private void OnItemDestroyed(IGameItem item) => Remove(item);
    private bool Available(IGameItem item, int index, Func<int, bool> usable, IGameItem vacating = null)
    {
        if ((uint)index >= (uint)slots.Count || !(slots[index] is BasicSlot || slots[index] is ModuleOccupy) ||
            usable != null && !usable(index)) return false;
        var occupant = Occupant(slots[index]);
        return occupant == null || ReferenceEquals(occupant, item) || ReferenceEquals(occupant, vacating);
    }
    private static IGameItem Occupant(ISlotBase slot) => slot is ModuleOccupy marker ? marker.MainSlot.Item : slot?.Item;
    internal static bool ContainsInTree(IGameItem item, IGameItem target)
    {
        if (ReferenceEquals(item, target)) return true;
        if (item.Components.Contents?.PhysicalChildren is { } contents)
            foreach (var child in contents)
                if (ContainsInTree(child, target)) return true;
        return false;
    }
    private static bool IsLive(IGameItem item) => item != null && item.Lifecycle != ItemLifecycle.Destroyed;
    private bool CanReceive(IGameItem item)
    {
        if (!IsLive(item) || item.Components.ChangingInventory) return false;
        if (item.Components.InventoryHolder != null) return ReferenceEquals(item.Components.InventoryHolder, this);
        return !WouldContainItself(holder, item);
    }

    internal static bool WouldContainItself(ISlotStorageOwner holder, IGameItem item)
    {
        // Visit only the prospective parent's physical ancestry, on handoff.
        for (var parent = holder as IItemOwnedComponent; parent?.Owner is { } ancestor;
             parent = ancestor.ImmediateHolder() as IItemOwnedComponent)
            if (ReferenceEquals(item, ancestor)) return true;
        return false;
    }
}

public class ItemReferenceComparer : IEqualityComparer<IGameItem>
{
    public static readonly ItemReferenceComparer Instance = new ItemReferenceComparer();
    public bool Equals(IGameItem x, IGameItem y) => ReferenceEquals(x, y);
    public int GetHashCode(IGameItem obj) => RuntimeHelpers.GetHashCode(obj);
}
