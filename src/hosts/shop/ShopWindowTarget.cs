using ProbablyOverhaul.Players;
using System;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;

namespace ProbablyOverhaul.Shop;

/// <summary>A shop command which uses the inventory from which the player invoked it.</summary>
public interface IShopItemCommands : IItemCommands
{
    bool Execute(int index, ShopItemCommandContext context);
}

/// <summary>The direct holder is supplied by the inventory interaction and valid for this invocation.</summary>
public readonly struct ShopItemCommandContext
{
    private readonly ShopWindowTarget target;
    public ShopSession Shop { get; }
    internal ShopItemCommandContext(ShopSession shop, ShopWindowTarget target)
    { Shop = shop; this.target = target; }

    /// <summary>Try the invoking item's direct holder. If it cannot take ownership, pass the still-detached
    /// item to ifUnplaced. A post-placement callback failure never transfers the same instance twice.</summary>
    public bool TryPutInHolder(IGameItem item, Action<IGameItem> ifUnplaced = null) =>
        target.TryPutInHolder(Shop, item, ifUnplaced);
}

/// <summary>The slot chain a player used to open a view. Recheck it before acting on a nested item.</summary>
public class ShopWindowTarget
{
    public ShopArea Area { get; }
    public IGameItem Item { get; }
    public IGameItem Root { get; }
    public OutingPocket? Pocket { get; }
    private readonly ShopGrid boundHome;
    internal bool IsBoundHome => boundHome != null;
    internal ShopGrid RootGrid(ShopSession shop) => boundHome ?? (Pocket == OutingPocket.Ground ? shop.Get<ShopTravel>().OutingGround : Pocket.HasValue ? null : shop.GetGrid(Area));
    internal bool HasOwnedPath(ShopSession shop)
    {
        for (var node = this; node != null; node = node.parent)
            if (!shop.Player.HeldItems.Contains(node.Item)) return false;
        return true;
    }
    private readonly ShopWindowTarget parent;
    private readonly IItemStorageAccess container;
    private readonly int slot;
    public ShopWindowTarget Parent => parent;
    public IItemStorageAccess Container => container;
    public int Slot => slot;

    public ShopWindowTarget(ShopArea area, IGameItem item) : this(area, item, null) { }
    internal static ShopWindowTarget BoundHome(ShopArea area, IGameItem root, ShopGrid home) => new(area,root,home);
    private ShopWindowTarget(ShopArea area, IGameItem item, ShopGrid boundHome)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        this.boundHome = boundHome;
        Area = area;
        Item = Root = item;
    }

    public ShopWindowTarget(OutingPocket pocket, IGameItem item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        Pocket = pocket; Item = Root = item;
    }

    public ShopWindowTarget(ShopWindowTarget parent, IItemStorageAccess container, int slot, IGameItem item)
    {
        this.parent = parent ?? throw new ArgumentNullException(nameof(parent));
        boundHome = parent.boundHome;
        this.container = container ?? throw new ArgumentNullException(nameof(container));
        this.slot = slot;
        Item = item ?? throw new ArgumentNullException(nameof(item));
        Pocket = parent.Pocket;
        Area = parent.Area;
        Root = parent.Root;
    }

    internal bool IsPresent(ShopSession shop)
    {
        if (Root?.Lifecycle != ItemLifecycle.Alive || Pocket.HasValue && !shop.Get<ShopTravel>().IsOutside) return false;
        if (Pocket.HasValue && Pocket != OutingPocket.Ground)
        {
            var slot = ShopTravel.Hand(Pocket.Value);
            if (!ReferenceEquals(shop.Player.Get<PlayerCarryInventory>()[slot],Root)) return false;
        }
        else if (RootGrid(shop)?.Contains(Root) != true) return false;
        for (var node = this; node != null; node = node.parent)
        {
            if (node.Item.Lifecycle != ItemLifecycle.Alive) return false;
            if (node.parent == null) continue;
            if (node.parent.Item.Lifecycle != ItemLifecycle.Alive || node.parent.Item.Storage is ILockableStorage { IsLocked: true } ||
                node.container is IItemMachine machine && (uint)node.slot >= (uint)machine.SlotCount ||
                !ReferenceEquals(node.container.GetSlot(node.slot)?.Item, node.Item)) return false;
        }
        return true;
    }

    internal bool CanTake()
    {
        for (var node = this; node.parent != null; node = node.parent)
            if (node.container is IItemExportPolicy policy && !policy.CanExportItem(node.Item)) return false;
        return true;
    }

    internal void WatchPath(Action changed, bool subscribe)
    {
        for (var node = this; node != null; node = node.parent)
        {
            if (subscribe) node.Item.Components.InformationChanged += changed;
            else node.Item.Components.InformationChanged -= changed;
        }
    }

    internal bool TryPutInHolder(ShopSession shop, IGameItem item, Action<IGameItem> ifUnplaced)
    {
        shop.RequireSessionThread();
        if (item == null) throw new ArgumentNullException(nameof(item));
        var grid = RootGrid(shop);
        int destination = -1;
        bool placed = false;
        try
        {
            if (!shop.Get<ShopItemActions>().CanInteractWith(this)) return false;
            if (container == null) return placed = Pocket.HasValue ? shop.Get<ShopTravel>().DropOnOutingGround(item) : shop.Accepts(item, Area) && grid.PlaceInFirstSpace(item);
            destination = container.FindInput(item);
            return placed = destination >= 0 && InventorySurface.PutWithoutReplacement(container, item, destination);
        }
        finally
        {
            if (!placed && ifUnplaced != null && item.Lifecycle == ItemLifecycle.Alive &&
                !item.IsHeld() && !ParentReceived(item, destination)) ifUnplaced(item);
        }
    }

    private bool ParentReceived(IGameItem item, int destination)
    {
        if (destination < 0) return false;
        if (container is IItemGridStorage grid) return grid.TryGetPlacement(item, out _);
        if (parent.Item.TryGet<IItemContents>(out var contents)) return System.Linq.Enumerable.Contains(contents.ContainedItems, item);
        return ReferenceEquals(container.GetSlot(destination)?.Item, item);
    }

    internal bool Locate(ShopSession shop, out InventorySurface surface, out SlotPlacement placement)
    {
        if (parent == null && Pocket.HasValue)
        {
            if (!shop.Get<ShopTravel>().TryOutingSurface(Pocket.Value, out surface)) { placement = default; return false; }
        }
        else if (parent == null) surface = new InventorySurface(shop, Area);
        else if (parent.Item.TryGet<IItemInventoryPanel>(out var layout) && layout.TryGetPlacement(Item, out placement))
        {
            for (int section = 0; section < layout.SectionCount; section++)
                if (layout.Region(section).ContainsIndex(placement.OriginIndex))
                {
                    surface = new InventorySurface(shop, parent, layout, container, section);
                    return true;
                }
            surface = default;
            return false;
        }
        else
        {
            int origin = container is IItemGridStorage grid && grid.TryGetPlacement(Item, out var at) ? at.OriginIndex : slot;
            surface = new InventorySurface(shop, parent, container, origin);
        }
        return surface.Locate(Item, out placement);
    }

    internal bool Includes(IGameItem item)
    {
        for (var node = this; node != null; node = node.parent)
            if (ReferenceEquals(node.Item, item)) return true;
        return false;
    }
}
