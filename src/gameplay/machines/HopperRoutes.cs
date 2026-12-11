using ProbablyOverhaul.Resources;
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Machines;

/// <summary>Portable inventory equipment installed in a grid alongside its ordinary contents.</summary>
public interface IGridAccessory : IItemComponent { }

/// <summary>One shop's live intakes and its settings clipboard. Bind and unbind on item placement.</summary>
internal sealed class HopperRoutes : IHostStateComponent, IHostComponentLifetime
{
    private readonly ShopSession shop;
    private readonly List<Hopper> intakes = new();
    private readonly LinkedList<Hopper> pending = new();
    private int label;
    private bool running;
    internal JObject Clipboard;
    internal static HopperRoutes Of(ShopSession shop) =>
        shop != null && shop.TryGet<HopperRoutes>(out var routes) ? routes : null;

    internal HopperRoutes(ShopSession shop)
    {
        this.shop = shop;
        shop.FixedStep += OnFixedStep;
    }
    private void OnFixedStep(double seconds) => FlushPending();
    internal void Attach(Hopper port, bool intake)
    {
        if (intake && !intakes.Contains(port)) intakes.Add(port);
        if (port.Owner.CustomName == null && shop.Player.HeldItems.Contains(port.Owner)) port.Owner.CustomName = "#" + ++label;
    }
    internal void Detach(Hopper port)
    {
        intakes.Remove(port);
        if (port.PendingTransfer?.List == pending) pending.Remove(port.PendingTransfer);
    }
    internal void Schedule(Hopper port)
    {
        if (!running && !shop.IsOutside && port.PendingTransfer is { List: null } node) pending.AddLast(node);
    }
    internal void FlushPending()
    {
        if (running || pending.Count == 0) return;
        if (shop.IsOutside) { pending.Clear(); return; }
        running = true;
        try
        {
            for (int i = 0; i < 64 && pending.First != null; i++)
            {
                var port = pending.First.Value;
                pending.RemoveFirst();
                if (port.Owner != null && shop.Player.HeldItems.Contains(port.Owner)) port.Transfer(shop);
            }
        }
        finally { running = false; }
    }
    internal void RunWindow(int window)
    {
        if (running || shop.IsOutside || intakes.Count == 0) return;
        var work = intakes.FindAll(i => (i.Order - 1) / 5 + 1 == window);
        work.Sort(Compare);
        Run(work);
    }
    private static int Compare(Hopper a, Hopper b)
    {
        int result = a.Order.CompareTo(b.Order);
        return result != 0 ? result : a.Owner.InstanceId.CompareTo(b.Owner.InstanceId);
    }
    private int Run(IEnumerable<Hopper> ports)
    {
        if (running || shop.IsOutside) return 0;
        running = true;
        int moved = 0;
        try
        {
            foreach (var port in ports)
                if (port.Owner != null && shop.Player.HeldItems.Contains(port.Owner)) moved += port.Transfer(shop);
        }
        finally { running = false; }
        return moved;
    }
    internal int RunPort(Hopper port)
    {
        if (port.IsIntake) return Run(new[] { port });
        return Run(intakes.FindAll(i => ReferenceEquals(i.OutletItem, port.Owner)));
    }
    internal bool TryOverflow(InventoryRegion origin, IGameItem product)
    {
        if (product?.Lifecycle != ItemLifecycle.Alive || product.IsHeld()) return false;
        return TryOverflowInto(origin, product, dest =>
        {
            Hopper.FlushDestination(dest);
            return dest.TryPlace(product);
        });
    }
    internal bool TryOverflowInto(InventoryRegion origin, IGameItem filtered, Func<InventoryRegion, bool> place)
    {
        if (running || shop.IsOutside || intakes.Count == 0 || origin.Storage == null || filtered == null || place == null) return false;
        var work = intakes.FindAll(i => origin.Contains(i.Owner) && shop.Player.HeldItems.Contains(i.Owner) && i.Passes(filtered));
        work.Sort(Compare);
        running = true;
        try
        {
            foreach (var port in work)
            {
                if (port.Destination(shop, origin) is not { } dest) continue;
                if (ReferenceEquals(dest.Storage, origin.Storage) && dest.Grid.Start == origin.Grid.Start) continue;
                if (place(dest)) return true;
            }
            return false;
        }
        finally { running = false; }
    }
    internal static bool TryOverflow(IGameItem owner, SlotStorage storage, SlotGrid tray, IGameItem product) =>
        Of(ChargingEquipment.ShopOf(owner))?.TryOverflow(new InventoryRegion(storage,tray),product) == true;
    internal static bool TryOverflowInto(IGameItem owner, SlotStorage storage, SlotGrid tray, IGameItem filtered, Func<InventoryRegion, bool> place) =>
        Of(ChargingEquipment.ShopOf(owner))?.TryOverflowInto(new InventoryRegion(storage, tray), filtered, place) == true;
    private static readonly ResourceId SnapshotId = new("probablystolen", "component", "hopper_routes");
    ResourceId IHostStateComponent.StateId => SnapshotId;
    public JObject SaveState(IItemFactory factory) => new() { ["label"] = label };
    public void RestoreState(JObject data, IItemFactory factory)
    {
        if (data?["label"]?.Type != JTokenType.Integer || (int)data["label"] < 0) throw new ArgumentException("Invalid hopper label counter.");
        label = (int)data["label"];
    }
    public void OnRemoved() { shop.FixedStep -= OnFixedStep; intakes.Clear(); pending.Clear(); Clipboard = null; }
}
