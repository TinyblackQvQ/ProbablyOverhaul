using System;
using System.Collections.Generic;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

public sealed partial class ShopSession
{
    internal IReadOnlyList<AnimalEnclosure> RoamingAreas { get; private set; }
    internal IReadOnlyList<AnimalEnclosure> OverflowAreas { get; private set; }
    internal void BindAnimalAreas()
    {
        var display = HomeGrid(ShopArea.DisplayCase).AnimalArea;
        var counter = HomeGrid(ShopArea.Counter).AnimalArea;
        RoamingAreas = Array.AsReadOnly(new[] { Storage.AnimalArea, counter, display });
        OverflowAreas = Array.AsReadOnly(new[] { counter, Storage.AnimalArea, display, HomeGrid(ShopArea.FrontCounter).AnimalArea });
        for (int i = 0; i < grids.Length; i++)
        {
            grids[i].Grid.Session = this;
            grids[i].Grid.Area = (ShopArea)i;
        }
    }

    /// <summary>Collect ownership afresh for each phase. A child born or moved during a phase never runs twice in that phase.</summary>
    public void ProcessNightItems()
    {
        armedAlarm = null;
        RunNightEarly();
        processingNight = true;
        try { Temperatures.AdvanceSeconds(360); }
        finally { processingNight = false; }
        HopperRoutes?.RunWindow(1);
        RunNightNormal();
        HopperRoutes?.RunWindow(2);
        RunNightLate();
        HopperRoutes?.RunWindow(3);
    }

    public void RunNightEarly() => RunPhase(items =>
    {
        ProjectorAttractiveness = 0;
        NightItemProcessing.RunBeforePower(items);
        NightItemProcessing.RunEarly(items);
    });
    public void RunNightNormal() => RunPhase(items =>
    {
        Machines.MoistureFarm.MeasureSharedAir(items);
        const int nightlyHeatLoss = 18;
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Lifecycle == ItemLifecycle.Alive && item.TryGet<IStolenGoods>(out var goods) &&
                goods.IsStolen && goods.Heat > 0 && Player.HeldItems.Contains(item))
                goods.SetHeat(Math.Max(0, goods.Heat - nightlyHeatLoss));
            NightItemProcessing.ProcessNormalItem(item);
        }
    });
    public void RunNightLate() => RunPhase(NightItemProcessing.RunLate);

    private bool processingNight;
    private void RunPhase(Action<IReadOnlyList<IGameItem>> process)
    {
        RequireAccess();
        if (processingNight) throw new InvalidOperationException("Night processing cannot be reentered.");
        processingNight = true;
        try { process(OwnedItems()); }
        finally { processingNight = false; }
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
