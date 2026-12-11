using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System.Collections.Generic;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

public partial class ShopSession
{
    /// <summary>One snapshot for a player command. Visits accessible shop containers once, including nested contents.
    /// Use Player.HeldItems counts and notifications for per-frame ownership checks.</summary>
    public IReadOnlyList<IGameItem> AccessibleHeldItems()
    {
        RequireSessionThread();
        var items = new List<IGameItem>();
        if (Get<RunOutcome>().Ending != null) return items.AsReadOnly();
        var visited = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        void Add(IGameItem item)
        {
            if (item == null || !Player.HeldItems.Contains(item) || !visited.Add(item) ||
                item.ImmediateHolder() is IItemExportPolicy policy && !policy.CanExportItem(item)) return;
            items.Add(item);
            if (item.Storage is ILockableStorage { IsLocked: true } || item.Components.Contents == null) return;
            foreach (var child in item.Components.Contents.ContainedItems) Add(child);
        }
        if (Get<ShopTravel>().IsOutside) foreach (var slot in ShopTravel.ReturnSlots) Add(Player.Get<PlayerCarryInventory>()[slot]);
        for (int i = 0; i < grids.Length; i++)
        {
            var area = (ShopArea)i;
            if (!CanAccess(area)) continue;
            foreach (var placement in GetGrid(area).Placed) Add(placement.Item);
        }
        return items.AsReadOnly();
    }

    internal List<IGameItem> OwnedItems(bool accessibleOnly = false)
    {
        var items = new List<IGameItem>();
        var visited = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        void Visit(IGameItem item)
        {
            if (!visited.Add(item) || item.Lifecycle != ItemLifecycle.Alive) return;
            items.Add(item);
            if (accessibleOnly && item.Storage is ILockableStorage { IsLocked: true }) return;
            var holder = item.Components.Contents;
            if (holder != null)
            {
                var children = accessibleOnly ? holder.ContainedItems : holder.PhysicalChildren;
                foreach (var child in children)
                    if (!accessibleOnly || holder is not IItemExportPolicy policy || policy.CanExportItem(child)) Visit(child);
            }
        }
        foreach (var entry in grids)
            foreach (var placement in entry.Grid.Placed)
                if (!VisitTradeStock.Contains(CurrentVisit, placement.Item)) Visit(placement.Item);
        return items;
    }
}
