using System;
using System.Collections.Generic;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

public partial class ShopSession
{
    /// <summary>Collect ownership afresh for each phase. A child born or moved during a phase never runs twice in that phase.</summary>
    public void ProcessNightItems()
    {
        Events.Publish(new StartingShopNight(this));
        RunNightEarly();
        IsProcessingNight = true;
        try { Temperatures.AdvanceSeconds(360); }
        finally { IsProcessingNight = false; }
        Events.Publish(new CompletedNightPhase(this, NightPhase.Early));
        RunNightNormal();
        Events.Publish(new CompletedNightPhase(this, NightPhase.Normal));
        RunNightLate();
        Events.Publish(new CompletedNightPhase(this, NightPhase.Late));
    }

    public void RunNightEarly() => RunPhase(NightPhase.Early);
    public void RunNightNormal() => RunPhase(NightPhase.Normal);
    public void RunNightLate() => RunPhase(NightPhase.Late);

    /// <summary>Allows host features such as persistent off-site stashes to include items in nightly item processing without adding them to shop grids or player ownership counters.</summary>
    public event Action<Action<IGameItem>> CollectingNightItems;

    /// <summary>Visits every alive item supplied by <see cref="CollectingNightItems"/> subscribers recursively, visiting each instance once.</summary>
    public void CollectSupplementalNightItems(Action<IGameItem> visit) => VisitSupplemental(CollectingNightItems, visit, false);

    /// <summary>Providers supply this player's stored roots that are outside the shop's normal ownership index.</summary>
    public event Action<Action<IGameItem>> CollectingStoredPlayerItems;

    /// <summary>Visits stored property and its contents once per instance, excluding customer stock and items titled to another player.</summary>
    public void CollectStoredPlayerItems(Action<IGameItem> visit) => VisitSupplemental(CollectingStoredPlayerItems, visit, true);

    private void VisitSupplemental(Action<Action<IGameItem>> handlers, Action<IGameItem> visit, bool ownedOnly)
    {
        if (visit == null) throw new ArgumentNullException(nameof(visit));
        if (handlers == null) return;
        var visited = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        void Walk(IGameItem item)
        {
            if (item == null || item.Lifecycle != ItemLifecycle.Alive || !visited.Add(item)) return;
            if (ownedOnly && (IsCustomerStock(item) ||
                item.Components.Possession is { } owner && !ReferenceEquals(owner, Player.HeldItems))) return;
            visit(item);
            var contents = item.Components.Contents;
            if (contents == null) return;
            foreach (var child in contents.PhysicalChildren) Walk(child);
        }
        handlers.Invoke(Walk);
    }

    public bool IsProcessingNight { get; private set; }
    private void RunPhase(NightPhase phase)
    {
        RequireAccess();
        if (IsProcessingNight) throw new InvalidOperationException("Night processing cannot be reentered.");
        IsProcessingNight = true;
        try
        {
            var items = OwnedItems();
            if (CollectingNightItems != null)
            {
                var seen = new HashSet<IGameItem>(items, ItemReferenceComparer.Instance);
                CollectSupplementalNightItems(item => { if (seen.Add(item)) items.Add(item); });
            }
            var rules = Catalog.Night;
            switch (phase)
            {
                case NightPhase.Early: rules.Early.Value(this, items); break;
                case NightPhase.Normal: rules.Normal.Value(this, items); break;
                case NightPhase.Late: rules.Late.Value(this, items); break;
            }
        }
        finally { IsProcessingNight = false; }
    }

    /// <summary>One snapshot for a player command. Visits accessible shop containers once, including nested contents.
    /// Use Player.HeldItems counts and notifications for per-frame ownership checks.</summary>
    public IReadOnlyList<IGameItem> AccessibleHeldItems()
    {
        RequireSessionThread();
        var items = new List<IGameItem>();
        if (Ending != null) return items.AsReadOnly();
        var visited = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        void Add(IGameItem item)
        {
            if (item == null || !Player.HeldItems.Contains(item) || !visited.Add(item) ||
                item.ImmediateHolder() is IItemExportPolicy policy && !policy.CanExportItem(item)) return;
            items.Add(item);
            if (item.Storage is ILockableStorage { IsLocked: true } || item.Components.Contents == null) return;
            foreach (var child in item.Components.Contents.ContainedItems) Add(child);
        }
        if (IsOutside) foreach (var slot in ReturnSlots) Add(Player.Carry[slot]);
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
                if (!IsCustomerStock(placement.Item)) Visit(placement.Item);
        return items;
    }
}
