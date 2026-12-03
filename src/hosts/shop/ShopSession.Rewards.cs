using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed partial class ShopSession
{
    private readonly Dictionary<ResourceId, bool> introducedServices = new();
    internal Func<string, string, string> Localize { get; set; }
    internal string Text(string table, string key) => Localize?.Invoke(table, key) ?? key;

    public void IntroduceService(ResourceId service)
    {
        RequireAccess();
        if (service.Kind != "store_service") throw new ArgumentException("Expected a store service.");
        introducedServices[service] = true;
    }
    public bool IsServiceIntroduced(ResourceId service) => introducedServices.ContainsKey(service);
    public bool IsServiceUnlocked(ResourceId service) => introducedServices.TryGetValue(service, out var enabled) && enabled;
    public void SetServiceUnlocked(ResourceId service, bool value)
    {
        RequireAccess();
        if (!IsServiceIntroduced(service)) throw new InvalidOperationException("Introduce the service first.");
        introducedServices[service] = value;
    }

    /// <summary>Accept a detached live instance. A full target owns it until a fitting cell is free.
    /// Repeating the return to the same target is harmless. May be called from a shop item action.</summary>
    public void RestoreItem(IGameItem item, ShopArea target = ShopArea.Counter)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireSessionThread();
        var grid = HomeGrid(target);
        if (item == null) throw new ArgumentNullException(nameof(item));
        if (item.Lifecycle != ItemLifecycle.Alive) throw new InvalidOperationException("Only live items can be returned.");
        if (grid.Owns(item)) return;
        if (item.IsMounted || item.Components.InventoryHolder != null || item.Components.Possession != null)
            throw new InvalidOperationException("Detach the item before returning it.");
        if (!Accepts(item, target)) throw new ArgumentException("The selected shop area does not accept this item.", nameof(target));
        bool prior = changing;
        changing = true;
        try { grid.RestoreDetached(item); }
        finally { changing = prior; }
    }

    /// <summary>Return each instance in order, including after a placement observer reports a failure.</summary>
    public void RestoreItems(IReadOnlyList<IGameItem> items, ShopArea target = ShopArea.Counter)
    {
        if (items == null) throw new ArgumentNullException(nameof(items));
        List<Exception> failures = null;
        foreach (var item in items)
        {
            try { RestoreItem(item, target); }
            catch (Exception error) { (failures ??= new()).Add(error); }
        }
        if (failures != null) throw new AggregateException("Some shop returns reported errors.", failures);
    }

    public bool GiveCounterItem(ResourceId id, ShopArea counter, Action<IGameItem> prepare = null, bool nearCenter = false)
    {
        if (!PlaceCounterItem(id, counter, prepare, nearCenter, out var item)) return false;
        ActiveTrade?.UpdateItem(CurrentVisit, item);
        return true;
    }

    private bool PlaceCounterItem(ResourceId id, ShopArea counter, Action<IGameItem> prepare, bool nearCenter, out IGameItem item)
    {
        RequireAccess();
        if (counter != ShopArea.Counter && counter != ShopArea.FrontCounter) throw new ArgumentOutOfRangeException(nameof(counter));
        var grid = GetGrid(counter);
        item = factory.Create(id);
        try
        {
            prepare?.Invoke(item);
            return PlaceDetached(grid, item, nearCenter);
        }
        finally { if (!grid.Contains(item)) item.Destroy(); }
    }
    internal static bool PlaceDetached(ShopGrid grid, IGameItem item, bool nearCenter = false)
    {
        if (nearCenter)
        {
            var shape = item.Shape;
            int cx = (grid.Width - shape.Grid.GetWidth(shape.Rotation)) / 2;
            int cy = (grid.Height - shape.Grid.GetHeight(shape.Rotation)) / 2;
            for (int dy = 0; dy <= cy; dy++)
                for (int dx = 0; dx <= cx; dx++)
                {
                    if (grid.Place(item, cx - dx, cy - dy)) return true;
                    if ((dx != 0 || dy != 0) && grid.Place(item, cx + dx, cy + dy)) return true;
                }
        }
        return grid.PlaceInFirstSpace(item);
    }
    private void WriteIntroductions(JObject data)
    {
        if (introducedServices.Count == 0) return;
        var state = new JObject();
        foreach (var entry in introducedServices) state[entry.Key.FullId] = entry.Value;
        data["introducedServices"] = state;
    }
    private void ReadIntroductions(JObject data)
    {
        introducedServices.Clear();
        if (data["introducedServices"] == null) return;
        if (data["introducedServices"] is not JObject state) throw new ArgumentException("Invalid store services.");
        foreach (var entry in state.Properties())
        {
            var id = ResourceId.Parse(entry.Name);
            if (id.Kind != "store_service" || entry.Value.Type != JTokenType.Boolean) throw new ArgumentException("Invalid store service.");
            introducedServices.Add(id, (bool)entry.Value);
        }
    }
}
