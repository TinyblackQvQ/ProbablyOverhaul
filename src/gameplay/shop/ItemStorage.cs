using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Shop;

/// <summary>Optional admission policy for placement previews before an item leaves its holder.</summary>
public interface IStorageInputFilter
{
    bool AcceptsInput(IGameItem item);
}

/// <summary>A holder supporting quick transfers in the shop. Slot numbers identify actual occupied cells.</summary>
public class ItemGridContainer : ItemComponent, IRearrangeableGrid, IItemPutReceiver, IItemSlotAdmission, IStorageInputFilter, Trading.ITradeContents,
    ISlotStorageOwner, IItemExportPolicy, IItemShapePolicy, IItemDocumentStateComponent, IItemRuntimeLifecycle, IFixedUpdatable
{
    private readonly IItemFactory factory;
    private readonly SlotGrid grid;
    protected readonly SlotStorage slots;
    private readonly Predicate<IGameItem> accepts;
    private bool AccessBlocked => Owner?.Lifecycle is null or ItemLifecycle.Destroyed || this is ILockableStorage { IsLocked: true };
    internal int ItemCount => slots.ItemCount;
    internal void BindInventory(ItemBuilder b, IItemInventoryPanel panel = null)
    {
        b.Add<IItemStorageAccess>(this);
        b.Add<IItemGridStorage>(this);
        b.Add<IRearrangeableGrid>(this);
        b.Add<IItemPutReceiver>(this);
        b.Add<IItemInventoryPanel>(panel ?? new GridInventoryPanel(this));
        b.Add<IItemContents>(this);
        b.Add<Trading.ITradeContents>(this);
    }

    internal bool HasContents => slots.ItemCount != 0;
    public IEnumerable<IGameItem> ContainedItems => AccessBlocked ? Array.Empty<IGameItem>() : slots.Items;
    public IEnumerable<IGameItem> PhysicalChildren => slots.Items;
    public string StateKey => "ps::component/grid_container";
    public int SchemaVersion => 1;
    public SlotGrid Grid => grid;
    public bool TryRearrange(IReadOnlyList<GridMove> moves) => !AccessBlocked && slots.TryRearrange(moves);
    public int Revision => AccessBlocked ? 0 : slots.Version;
    public bool TryGetPlacement(IGameItem item, out SlotPlacement placement)
    {
        placement = default;
        return !AccessBlocked && slots.TryGetPlacement(item, out placement);
    }

    public ItemGridContainer(IItemFactory factory, int width, int height, Predicate<IGameItem> accepts)
    {
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        this.accepts = accepts ?? throw new ArgumentNullException(nameof(accepts));
        grid = new SlotGrid(0, width, height);
        var cells = new ISlotBase[checked(width * height)];
        for (int i = 0; i < cells.Length; i++) cells[i] = new BasicSlot();
        slots = new SlotStorage(cells, this, MarkDataChanged);
    }

    bool IItemExportPolicy.CanExportItem(IGameItem item) => !AccessBlocked && slots.ContainsItem(item);
    bool IItemShapePolicy.CanChangeItemShape(IGameItem item) => !AccessBlocked && slots.ContainsItem(item);

    public bool AcceptsInput(IGameItem item) => !AccessBlocked && FitsPolicy(item);

    private bool FitsPolicy(IGameItem item)
    {
        if (item?.Lifecycle != ItemLifecycle.Alive || (!accepts(item) && !item.TryGet<Machines.IGridAccessory>(out _))) return false;
        for (var ancestor = Owner; ancestor != null;)
        {
            if (ReferenceEquals(item, ancestor)) return false;
            ancestor = (ancestor.ImmediateHolder() as IItemOwnedComponent)?.Owner;
        }
        return item.Components.Contents == null || !SlotStorage.ContainsInTree(item, Owner);
    }

    protected virtual SlotGrid RegionAt(int index) => grid;

    public int FindInput(IGameItem item)
    {
        if (!AcceptsInput(item)) return -1;
        int rotation = item.Shape.Rotation;
        for (int i = 0; i < slots.Count; i++)
        {
            var region = RegionAt(i);
            int local = i - region.Start;
            if (slots.CanPutGrid(item, region, local % region.Width, local / region.Width, rotation)) return i;
        }
        return -1;
    }
    public SlotPutResult PreviewPut(SlotPutRequest request, IGameItem vacating = null)
        => Place(request, vacating, false);
    public SlotPutResult TryPut(SlotPutRequest request)
    {
        Owner?.Runtime?.RequireMainThread();
        return Place(request, null, true);
    }
    private SlotPutResult Place(SlotPutRequest request, IGameItem vacating, bool commit)
    {
        var item = request.Item;
        if (!AcceptsInput(item)) return SlotPutResult.Reject("item_not_accepted");
        int index = request.Index;
        if ((uint)index >= (uint)slots.Count) return SlotPutResult.InsufficientSpace();
        var region = RegionAt(index);
        int local = index - region.Start, x = local % region.Width, y = local / region.Width;
        int rotation = request.Rotation ?? item.Shape.Rotation;
        bool fits = commit ? slots.TryPutGrid(item, region, x, y, rotation) : slots.CanPutGridAfterRemoval(item, region, x, y, rotation, vacating, previewFootprint: request.PreviewFootprint);
        return fits ? SlotPutResult.Accept() : SlotPutResult.InsufficientSpace();
    }
    public bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null) =>
        item != null && PreviewPut(new SlotPutRequest(item, index, rotation)).Accepted;

    public bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null)
        => item != null && TryPut(new SlotPutRequest(item, index, rotation, allowReplacement: false)).Accepted;

    public int NextExport()
    {
        if (AccessBlocked) return -1;
        int first = int.MaxValue;
        foreach (var p in slots.Contents) first = Math.Min(first, p.MainIndex);
        return first == int.MaxValue ? -1 : first;
    }
    public ISlotBase GetSlot(int index) => AccessBlocked ? null : slots.GetSlot(index);
    public bool TryExportItem(int index, out IGameItem item, string side = null)
    {
        Owner?.Runtime?.RequireMainThread();
        item = null;
        return !AccessBlocked && slots.TryExport(index, out item);
    }
    // The factory's private initialization phase may pack a new crate before it is published.
    protected override void OnCreated()
    {
        slots.Start();
    }
    protected override void OnDestroyed() => slots.DestroyContents();
    public void OnMount(ItemRuntimeContext context) => slots.Mount(context);
    public void OnUnmount() => slots.Unmount();
    public void OnFixedUpdate(double elapsedSeconds) => slots.OnFixedUpdate(elapsedSeconds);
    public JObject SaveData() => SaveData(factory);
    public virtual JObject SaveData(IItemFactory operation)
    {
        var items = new JArray();
        foreach (var p in slots.Contents)
            items.Add(new JObject { ["cell"] = p.OriginIndex, ["item"] = operation.Save(p.Item) });
        return new JObject { ["items"] = items };
    }
    public void ReadData(JObject data, int version) => ReadData(data, version, factory);
    public virtual void ReadData(JObject data, int version, IItemFactory operation)
    {
        if (version != 1 || data?["items"] is not JArray items || slots.ItemCount != 0)
            throw new ArgumentException("Invalid container inventory.");
        try
        {
            foreach (var entry in items)
            {
                var item = operation.Restore((JObject)entry["item"]);
                try
                {
                    int cell = (int)entry["cell"];
                    if ((uint)cell >= (uint)slots.Count || !FitsPolicy(item))
                        throw new ArgumentException("Invalid container placement.");
                    var region = RegionAt(cell);
                    int local = cell - region.Start;
                    if (!slots.TryPutGrid(item, region, local % region.Width, local / region.Width, item.Shape.Rotation))
                        throw new ArgumentException("Invalid container placement.");
                }
                finally { if (!slots.ContainsItem(item)) item.Destroy(); }
            }
        }
        catch
        {
            slots.DestroyContents();
            if (Owner?.Lifecycle == ItemLifecycle.Alive) slots.Start();
            throw;
        }
    }
}
