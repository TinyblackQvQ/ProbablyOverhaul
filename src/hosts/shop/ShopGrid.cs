using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Shop;

/// <summary>Optional item capability for fixtures which cannot be lifted out of their shop grid.</summary>
public interface IShopFixture : IItemComponent
{
    bool CanRelocate { get; }
}

/// <summary>A single holder of item instances and any saved placements awaiting space.</summary>
public partial class ShopGrid : IRearrangeableGrid, IItemExportPolicy, IItemShapePolicy, IEquipmentWorkPolicy, IItemOverflowDestination, IItemPossessionSource, IInventoryTemperatureRoot
{
    internal Gameplay.InventoryRegion InventoryRegion => new(slots, grid);
    bool IItemOverflowDestination.TryPlaceOverflow(IGameItem item) => Session?.Catalog.TryRouteOverflow.Value(this, item) == true;
    internal ShopSession Session { get; set; }
    /// <summary>Traveller visiting this ground grid. Ground contents have no owner until collected.</summary>
    public Players.Player OutingTraveller { get; private set; }
    internal void LeaveOuting()
    {
        OutingTraveller = null;
        GroundAdmission = null;
    }
    internal ShopArea Area { get; set; }
    internal Func<IGameItem,bool> GroundAdmission { get; set; }
    private ItemTemperatureScope temperatureScope;
    ProbablyOverhaul.Components.IComponentHost IInventoryTemperatureRoot.EnvironmentHost => null;
    ItemTemperatureScope IInventoryTemperatureRoot.TemperatureScope => temperatureScope;
    internal void SetTemperatureScope(ItemTemperatureScope scope)
    {
        if (temperatureScope == scope) return;
        temperatureScope = scope;
        slots.RefreshTemperatures();
    }
    private SlotGrid grid;
    private readonly SlotStorage slots;
    private readonly List<(int X, int Y, IGameItem Item, bool Anywhere, int Page)> pending = new();
    private int eligiblePending;
    private int lastRetryVersion;
    private bool retrying;
    public event Action Resized;
    public int Width => grid.Width;
    public int Height => grid.Height;
    public int PendingCount => pending.Count;
    internal int AwaitingSpaceCount => eligiblePending;
    internal event Action LayoutChanged { add => slots.LayoutChanged += value; remove => slots.LayoutChanged -= value; }
    internal int PlacementVersion => slots.Version;
    internal IEnumerable<IGameItem> WaitingForSpace { get { foreach (var entry in pending) if (entry.Anywhere && entry.Page == 0) yield return entry.Item; } }
    internal IEnumerable<SlotPlacement> Placed => slots.Contents;
    internal int PlacedCount => slots.ItemCount;
    internal bool HasPlacedItems => slots.ItemCount != 0;
    internal bool IsEmpty => slots.ItemCount == 0 && pending.Count == 0;

    private readonly ItemPossession personalOwner;
    ItemPossession IItemPossessionSource.GetPossession(IGameItem item) => OwnerOf(item);
    private ItemPossession OwnerOf(IGameItem item) => VisitTradeStock.Contains(Session?.CurrentVisit, item) ? null : personalOwner ?? Session?.Player.HeldItems;

    internal ShopGrid(int width, int height, ItemPossession personalOwner = null, Players.Player outingTraveller = null)
    {
        OutingTraveller = outingTraveller;
        this.personalOwner = personalOwner;
        grid = new SlotGrid(0, width, height);
        var cells = new ISlotBase[checked(width * height)];
        for (int i = 0; i < cells.Length; i++) cells[i] = new BasicSlot();
        slots = new SlotStorage(cells, this);
        slots.Start();
    }

    public void Expand(int width, int height)
    {
        if (width < Width || height < Height) throw new ArgumentOutOfRangeException(nameof(width));
        if (width == Width && height == Height) return;
        using var transfer = ItemPossession.BeginTransfer();
        var next = new SlotGrid(0,width,height);
        var map = new int[slots.Count];
        for (int i = 0; i < map.Length; i++) map[i] = next.Index(i % Width,i / Width);
        var cells = new ISlotBase[checked(width*height)];
        for (int i = 0; i < cells.Length; i++) cells[i] = new BasicSlot();
        if (!slots.Reconfigure(cells,map,_ => next)) throw new InvalidOperationException("Cannot expand occupied grid.");
        grid = next;
        packingPage = 0;
        Resized?.Invoke();
        RetryPending();
    }

    public IGameItem GetItem(int x, int y)
    {
        if (!grid.Contains(x, y)) return null;
        var slot = slots.GetSlot(grid.Index(x, y));
        return slot is ModuleOccupy marker ? marker.MainSlot.Item : slot.Item;
    }

    internal bool Fits(ShapeGrid shape, int rotation, int x, int y)
    {
        int width = shape.GetWidth(rotation), height = shape.GetHeight(rotation);
        if (x < 0 || y < 0 || x > Width - width || y > Height - height) return false;
        for (int dy = 0; dy < height; dy++)
            for (int dx = 0; dx < width; dx++)
                if (shape.Contains(dx, dy, rotation) && GetItem(x + dx, y + dy) != null) return false;
        return true;
    }
    public SlotGrid Grid => grid;
    public int Revision => slots.Version;
    public IEnumerable<IGameItem> ContainedItems => slots.Items;
    public IEnumerable<IGameItem> PhysicalChildren => slots.Items;
    public bool TryGetPlacement(IGameItem item, out SlotPlacement placement) => slots.TryGetPlacement(item, out placement);
    public int FindInput(IGameItem item)
    {
        if (item == null || Session?.Accepts(item, Area) == false) return -1;
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++) if (CanPlace(item, x, y)) return grid.Index(x, y);
        return -1;
    }
    public int NextExport()
    {
        foreach (var p in Placed) if (((IItemExportPolicy)this).CanExportItem(p.Item)) return p.MainIndex;
        return -1;
    }
    public bool TryRearrange(IReadOnlyList<GridMove> moves)
    {
        if (moves == null) return false;
        if (Session != null)
            foreach (var move in moves)
                if (move.Item == null || !TryGetPlacement(move.Item, out var old) ||
                    !Session.AllowsGridArrangement(Area, move.Item, old.OriginIndex, move.Origin)) return false;
        return slots.TryRearrange(moves);
    }
    internal bool FindReturnPlacement(IGameItem item, out GridMove placement)
    {
        placement = default;
        if (GroundAdmission?.Invoke(item) == false || slots.ItemCount == Width * Height) return false;
        var shape = item.Shape;
        var current = shape.Grid;
        var unflipped = shape.Flip?.Flipped == true ? current.Mirrored() : current;
        bool rectangle = current.OccupiedCount == current.Width * current.Height;
        int rotations = rectangle ? (current.Width == current.Height ? 1 : 2) : 4;
        int variants = !rectangle && shape.Flip != null ? 2 : 1;
        for (int mirror = 0; mirror < variants; mirror++)
        {
            var footprint = mirror == 0 ? unflipped : unflipped.Mirrored();
            for (int turn = 0; turn < rotations; turn++)
            {
                int rotation = (4 - turn) & 3;
                int lastX = Width - footprint.GetWidth(rotation), lastY = Height - footprint.GetHeight(rotation);
                for (int y = 0; y <= lastY; y++)
                    for (int x = 0; x <= lastX; x++)
                        if (Fits(footprint, rotation, x, y))
                        {
                            placement = new GridMove(item, grid.Index(x,y), rotation, mirror != 0);
                            return true;
                        }
            }
        }
        return false;
    }

    internal bool PlaceReturnedItem(GridMove placement)
    {
        var item = placement.Item;
        var shape = item.Shape;
        int rotation = shape.Rotation;
        var flip = shape.Flip;
        bool flipped = flip?.Flipped == true;
        try
        {
            if (flip != null && flipped != placement.Flipped) flip.Flipped = placement.Flipped;
            return GroundAdmission?.Invoke(item) != false &&
                slots.TryPutGrid(item,grid,placement.Origin % Width,placement.Origin / Width,placement.Rotation);
        }
        finally
        {
            if (item.Lifecycle == ItemLifecycle.Alive && !item.IsHeld())
            {
                if (flip != null && flip.Flipped != flipped) flip.Flipped = flipped;
                if (shape.Rotation != rotation) shape.Rotation = rotation;
            }
        }
    }
    internal bool CanReturn(IGameItem incoming, int origin, IGameItem vacating) =>
        slots.CanPutGridAfterRemoval(incoming, grid, origin % Width, origin / Width, incoming.Shape.Rotation, vacating);

    internal static bool CanLift(IGameItem item) => item != null &&
        (!item.TryGet<IShopFixture>(out var fixture) || fixture.CanRelocate);
    internal bool CanPlace(IGameItem item, int x, int y) => item != null && GroundAdmission?.Invoke(item) != false && (!Contains(item) || CanLift(item)) && grid.Contains(x, y) &&
        slots.CanPutGrid(item, grid, x, y, item.Shape.Rotation);
    internal bool Place(IGameItem item, int x, int y) =>
        item != null && GroundAdmission?.Invoke(item) != false && PlaceAdmitted(item, x, y);
    private bool PlaceAdmitted(IGameItem item, int x, int y) => (!Contains(item) || CanLift(item)) && grid.Contains(x, y) &&
        slots.TryPutGrid(item, grid, x, y, item.Shape.Rotation);
    internal bool Export(int x, int y, out IGameItem item)
    {
        item = null;
        return grid.Contains(x,y) && CanLift(GetItem(x,y)) && slots.TryExport(grid.Index(x,y),out item);
    }
    bool IItemExportPolicy.CanExportItem(IGameItem item) => CanLift(item) && !VisitTradeStock.Contains(Session?.CurrentVisit, item);
    bool IEquipmentWorkPolicy.AllowsEquipmentWork(IGameItem heldItem, IGameItem equipment, IGameItem supply, IGameItem removing) =>
        !VisitTradeStock.Contains(Session?.CurrentVisit, heldItem) || ReferenceEquals(heldItem, equipment) && Session.Get<ShopItemActions>().TryCommissionWork(equipment, supply, out _) &&
        (removing == null || Session.Player.HeldItems.Contains(removing));
    bool IItemShapePolicy.CanChangeItemShape(IGameItem item) => CanLift(item);
    ISlotBase IItemSlotTransfer.GetSlot(int index) => slots.GetSlot(index);
    bool IItemSlotTransfer.TryPutItem(IGameItem item, int index, int? rotation, string side) =>
        item != null && GroundAdmission?.Invoke(item) != false && !item.IsHeld() && grid.ContainsIndex(index) && Session?.Accepts(item, Area) != false &&
        slots.TryPutGrid(item, grid, index % Width, index / Width, rotation ?? item.Shape.Rotation);
    bool IItemSlotTransfer.TryExportItem(int index, out IGameItem item, string side)
    {
        item = null;
        return grid.ContainsIndex(index) && ((IItemExportPolicy)this).CanExportItem(GetItem(index % Width, index / Width)) &&
            slots.TryExport(index, out item);
    }
    internal bool Export(IGameItem item) => CanLift(item) && slots.TryGetPlacement(item, out var placement) && slots.TryExport(placement.MainIndex, out _);
    internal bool Contains(IGameItem item) => slots.ContainsItem(item);
    internal SlotPlacement Position(IGameItem item) =>
        slots.TryGetPlacement(item, out var placement) ? placement : throw new InvalidOperationException("Item is not in this holder.");
    internal void KeepPending(IGameItem item, int x, int y) => AddPending(item, x, y, false);
    private void AddPending(IGameItem item, int x, int y, bool anywhere, int page = 0)
    {
        using var transfer = ItemPossession.BeginTransfer();
        pending.Add((x, y, item, anywhere, page));
        if (page == 0 || page == StockPage) eligiblePending++;
        item.Components.AttachToInventory(this);
        item.Destroyed += OnPendingDestroyed;
        ItemPossession.Transfer(item, OwnerOf(item));
    }
    private void OnPendingDestroyed(IGameItem item)
    {
        int index = pending.FindIndex(entry => ReferenceEquals(entry.Item, item));
        if (index >= 0) RemovePending(index);
    }
    private void RemovePending(int index)
    {
        using var transfer = ItemPossession.BeginTransfer();
        var entry = pending[index];
        var item = entry.Item;
        if (entry.Page == 0 || entry.Page == StockPage) eligiblePending--;
        if (entry.Page == packingPage) packingPage = 0;
        item.Destroyed -= OnPendingDestroyed;
        pending.RemoveAt(index);
        if (ReferenceEquals(item.Components.InventoryHolder, this))
        {
            item.Components.InventoryHolder = null;
            ItemPossession.Transfer(item, null);
        }
    }

    internal bool Owns(IGameItem item) => item != null &&
        (ReferenceEquals(item.Components.InventoryHolder, slots) || ReferenceEquals(item.Components.InventoryHolder, this));

    internal void RestoreDetached(IGameItem item)
    {
        try { PlaceInFirstSpace(item); }
        finally
        {
            if (item.Lifecycle == ItemLifecycle.Alive && !Owns(item)) KeepForNextSpace(item);
        }
    }

    internal void KeepForNextSpace(IGameItem item)
    {
        if (pending.Count == 0) lastRetryVersion = slots.Version;
        AddPending(item, 0, 0, true);
    }
    internal bool PlaceInFirstSpace(IGameItem item)
    {
        if (item == null || GroundAdmission?.Invoke(item) == false) return false;
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                if (PlaceAdmitted(item, x, y)) return true;
        return false;
    }
    internal void OnFixedUpdate(double elapsedSeconds)
    {
        slots.OnFixedUpdate(elapsedSeconds);
        if (eligiblePending != 0 && slots.Version != lastRetryVersion) RetryPending();
    }
    internal void Mount(ItemRuntimeContext runtime) => slots.Mount(runtime);
    internal void Unmount() => slots.Unmount();

    internal void RetryPending()
    {
        if (retrying || eligiblePending == 0) return;
        using var transfer = ItemPossession.BeginTransfer();
        retrying = true;
        try
        {
            for (int i = 0; i < pending.Count;)
            {
                var entry = pending[i];
                if (entry.Page != 0 && entry.Page != StockPage) { i++; continue; }
                entry.Item.Components.InventoryHolder = null;
                try
                {
                    if (entry.Anywhere) PlaceInFirstSpace(entry.Item);
                    else if (!Place(entry.Item, entry.X, entry.Y) && entry.Page != 0) PlaceInFirstSpace(entry.Item);
                }
                finally
                {
                    if (i < pending.Count && ReferenceEquals(pending[i].Item, entry.Item))
                    {
                        if (entry.Item.Components.InventoryHolder != null) RemovePending(i);
                        else { entry.Item.Components.InventoryHolder = this; i++; }
                    }
                }
            }
            lastRetryVersion = slots.Version;
        }
        finally { retrying = false; }
    }

    internal bool RemoveStock(IGameItem item)
    {
        if (Export(item)) return true;
        int index = pending.FindIndex(p => ReferenceEquals(p.Item, item));
        if (index < 0) return false;
        RemovePending(index);
        return true;
    }

    internal JObject Save(IItemFactory factory)
    {
        var positions = new JArray();
        var items = new List<IGameItem>(slots.ItemCount + pending.Count);
        foreach (var item in slots.Contents)
        {
            positions.Add(new JArray(item.OriginIndex % Width, item.OriginIndex / Width));
            items.Add(item.Item);
        }
        foreach (var item in pending)
        {
            positions.Add(item.Page != 0 ? new JArray(item.X, item.Y, item.Page) :
                item.Anywhere ? JValue.CreateNull() : new JArray(item.X, item.Y));
            items.Add(item.Item);
        }
        var data = new JObject { ["width"] = Width, ["height"] = Height, ["positions"] = positions, ["items"] = factory.SaveMany(items) };
        if (StockPageCount > 1)
        {
            data["stockPage"] = StockPage;
            data["stockPageCount"] = StockPageCount;
        }
        return data;
    }

    internal void Restore(IItemFactory factory, JObject data)
    {
        using var placement = PrepareRestore(factory, data);
        placement.Apply();
    }

    // A visit can reference an item on either counter. Decode roots in the common reference
    // scope before assigning custody and applying page-dependent physical placements.
    internal PreparedPlacement PrepareRestore(IItemFactory factory, JObject data)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        if (!IsEmpty) throw new InvalidOperationException("Restore into an empty holder.");
        if (!(data["positions"] is JArray positions) || !(data["items"] is JObject document) ||
            !(document["items"] is JArray entries) || entries.Count != positions.Count)
            throw new ArgumentException("Invalid shop placements.", nameof(data));
        if (data["width"] != null && data["height"] != null) Expand((int)data["width"], (int)data["height"]);
        StockPageCount = data.Value<int?>("stockPageCount") ?? 1;
        StockPage = data.Value<int?>("stockPage") ?? 1;
        if (StockPage < 1 || StockPage > StockPageCount || StockPageCount > 1 && (Session == null || Area is not (ShopArea.Counter or ShopArea.FrontCounter)))
            throw new ArgumentException("Invalid merchant stock page.");
        var cells = new (int X, int Y, int Page)?[positions.Count];
        for (int i = 0; i < cells.Length; i++)
        {
            if (positions[i].Type == JTokenType.Null) continue;
            if (!(positions[i] is JArray cell) || cell.Count is not (2 or 3) ||
                cell[0].Type != JTokenType.Integer || cell[1].Type != JTokenType.Integer)
                throw new ArgumentException("Invalid saved shop cell.", nameof(data));
            int page = 0;
            if (cell.Count == 3 && (cell[2].Type != JTokenType.Integer || (page = cell[2].Value<int>()) < 1 || page > StockPageCount))
                throw new ArgumentException("Invalid saved stock location.");
            cells[i] = (cell[0].Value<int>(), cell[1].Value<int>(), page);
        }
        if (data["offers"] != null) throw new ArgumentException("This snapshot uses the old counter offer format.");
        return new PreparedPlacement(this, cells, factory.RestoreMany(document));
    }

    internal sealed class PreparedPlacement : IDisposable
    {
        private readonly ShopGrid grid;
        private readonly (int X, int Y, int Page)?[] cells;
        private IReadOnlyList<IGameItem> items;

        internal PreparedPlacement(ShopGrid grid, (int X, int Y, int Page)?[] cells, IReadOnlyList<IGameItem> items)
        {
            this.grid = grid;
            this.cells = cells;
            this.items = items;
        }

        internal void Apply()
        {
            using var transfer = ItemPossession.BeginTransfer();
            grid.slots.Start();
            for (int i = 0; i < items.Count; i++)
            {
                if (cells[i] is { } cell)
                {
                    if (cell.Page != 0 && !VisitTradeStock.IsPriced(grid.Session?.CurrentVisit, items[i]))
                        throw new ArgumentException("A merchant page requires offered merchandise.");
                    grid.AddPending(items[i], cell.X, cell.Y, false, cell.Page);
                }
                else grid.KeepForNextSpace(items[i]);
            }
            grid.RetryPending();
            items = null;
        }

        public void Dispose()
        {
            if (items == null) return;
            foreach (var item in items) if (!grid.Owns(item)) item.Destroy();
            items = null;
        }
    }

    internal void TransferContentsTo(Action<IGameItem> accept)
    {
        using var handoff = ItemPossession.BeginTransfer();
        var items = new List<SlotPlacement>(slots.Contents);
        foreach (var place in items)
            if (slots.TryExport(place.MainIndex, out var item)) accept(item);
        while (pending.Count > 0)
        {
            int index = pending.Count - 1;
            var item = pending[index].Item;
            RemovePending(index);
            accept(item);
        }
    }

    internal void DestroyContents()
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        slots.DestroyContents();
        while (pending.Count > 0)
        {
            int index = pending.Count - 1;
            var item = pending[index].Item;
            RemovePending(index);
            item.Destroy();
        }
    }
}
