using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Licences held by this player for trading a category at a specific restriction level.</summary>
public interface ITradePermits : IComponent
{
    IEventSource<ResourceId> Changed { get; }
    bool Has(ResourceId category, int level);
    bool Covers(IGameItem item, int level);
    void Set(ResourceId category, int level, bool granted);
}

internal sealed class TradePermits : ITradePermits, IHostStateComponent, IHostComponentLifetime
{
    private readonly Player owner;
    private Dictionary<int, List<ResourceId>> levels = new();
    private readonly EventBus events = new(error => throw error);
    public IEventSource<ResourceId> Changed => events.GetSource<ResourceId>();
    internal TradePermits(Player owner) => this.owner = owner;
    public bool Has(ResourceId category, int level) => levels.TryGetValue(level, out var groups) && groups.Contains(category);
    public bool Covers(IGameItem item, int level)
    {
        if (levels.TryGetValue(level, out var groups))
            foreach (var category in groups)
                if (item.Categories.Contains(category)) return true;
        return false;
    }
    public void Set(ResourceId category, int level, bool granted)
    {
        owner.RequireAccess();
        Validate(category, level);
        if (!levels.TryGetValue(level, out var groups))
        {
            if (!granted) return;
            levels[level] = groups = new();
        }
        if (granted)
        {
            if (groups.Contains(category)) return;
            groups.Add(category);
        }
        else
        {
            if (!groups.Remove(category)) return;
            if (groups.Count == 0) levels.Remove(level);
        }
        events.Publish(category);
    }
    private static void Validate(ResourceId category, int level)
    {
        if (category.Kind != "category" || level <= 0) throw new ArgumentException("Invalid trade permit.");
    }
    public void OnRemoved() => events.Dispose();
    private static readonly ResourceId SnapshotId = new("probablystolen", "component", "trade_permits");
    ResourceId IHostStateComponent.StateId => SnapshotId;
    public JObject SaveState(IItemFactory factory)
    {
        var rows = new JArray();
        foreach (var pair in levels)
            foreach (var group in pair.Value) rows.Add(new JObject { ["category"] = group.FullId, ["level"] = pair.Key });
        return new JObject { ["permits"] = rows };
    }
    public void RestoreState(JObject state, IItemFactory factory)
    {
        if (state["permits"] is not JArray rows) throw new ArgumentException("Invalid trade permits.");
        var restored = new Dictionary<int, List<ResourceId>>();
        foreach (var row in rows)
        {
            var category = ResourceId.Parse((string)row["category"]);
            int level = (int)row["level"];
            Validate(category, level);
            if (!restored.TryGetValue(level, out var groups)) restored[level] = groups = new();
            if (groups.Contains(category)) throw new ArgumentException("Duplicate trade permit.");
            groups.Add(category);
        }
        levels = restored;
    }
}
