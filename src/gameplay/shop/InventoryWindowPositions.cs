using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

/// <summary>Content-window positions belong to the shop save and never own the corresponding items.</summary>
internal sealed class InventoryWindowPositions : IHostStateComponent
{
    internal static void Register(ProbablyOverhaul.Content.RegistrationPlan plan) =>
        plan.OnRegister(ProbablyOverhaul.Content.BuiltInFlows.Customers, writer =>
            writer.OnShopCreated(shop => shop.Set(new InventoryWindowPositions())));

    private sealed class Entry
    {
        internal ItemReference Item;
        internal (float x, float y) Position;
        internal void Move(float x, float y) => Position = (x, y);
    }

    private readonly ConditionalWeakTable<IGameItem, Entry> positions = new();
    private List<Entry> restored;
    public string StateKey => "ps::component/inventory_window_positions";

    private void BindRestored()
    {
        // Other roots (e.g. the destination merchant's counter) can be decoded after the shop components.
        if (restored == null) return;
        foreach (var entry in restored)
            if (entry.Item.Target is { } item) positions.Add(item, entry);
        restored = null;
    }

    internal bool TryGet(IGameItem item, out (float x, float y) position)
    {
        BindRestored();
        bool found = positions.TryGetValue(item, out var entry);
        position = found ? entry.Position : default;
        return found;
    }

    internal Action<float, float> Track(IGameItem item, float x, float y)
    {
        BindRestored();
        var entry = positions.GetValue(item, static key => new Entry { Item = ItemReference.To(key) });
        entry.Position = (x, y);
        return entry.Move;
    }

    public JObject SaveState(IItemFactory factory)
    {
        BindRestored();
        JArray rows = null;
        foreach (var pair in positions)
            if (pair.Value.Item.Target is { } item)
                (rows ??= new()).Add(new JObject { ["item"] = factory.WriteReference(item),
                    ["x"] = pair.Value.Position.x, ["y"] = pair.Value.Position.y });
        return rows == null ? null : new JObject { ["windows"] = rows };
    }

    public void RestoreState(JObject data, IItemFactory factory)
    {
        positions.Clear();
        restored = null;
        foreach (JObject row in (JArray)data["windows"])
            if (factory.ReadReference(row["item"]) is { } reference)
                (restored ??= new()).Add(new Entry { Item = reference, Position = ((float)row["x"], (float)row["y"]) });
    }
}
