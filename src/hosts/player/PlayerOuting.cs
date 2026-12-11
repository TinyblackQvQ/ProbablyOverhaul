using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Players;

/// <summary>The route taken by one player and the business day of their last departure.</summary>
public sealed class PlayerOuting : IHostStateComponent, IHostComponentLifetime
{
    private static readonly ResourceId SnapshotId = new("ps", "component", "outing");
    ResourceId IHostStateComponent.StateId => SnapshotId;
    JObject IHostStateComponent.SaveState(IItemFactory factory) => LastOutingDay > 0 || Destination.HasValue ? Save(factory) : null;
    void IHostStateComponent.RestoreState(JObject state, IItemFactory factory) => Read(state, factory);
    void IHostComponentLifetime.OnRemoved() => EndVisit();

    private readonly Player traveller;
    internal PlayerOuting(Player traveller) => this.traveller = traveller;

    public ResourceId? Destination { get; internal set; }
    public int LastOutingDay { get; internal set; }

    public ShopGrid Ground { get; private set; }
    public bool IsOnGround(IGameItem item) => Ground != null && ReferenceEquals(ItemRootHolder(item), Ground);
    internal static ISlotStorageOwner ItemRootHolder(IGameItem item)
    {
        while (item?.Components.InventoryHolder is SlotStorage or IIndependentItemStorage)
        {
            var holder = item.ImmediateHolder();
            if (holder is not IItemOwnedComponent nested) return holder;
            item = nested.Owner;
        }
        return null;
    }
    public JObject VisitData { get; private set; } = new();
    internal void BeginVisit(ItemRuntimeContext runtime, ItemTemperatureScope temperatures = null)
    {
        if (Ground != null) throw new InvalidOperationException("An outing is already active.");
        Ground = new ShopGrid(12, 9, outingTraveller: traveller);
        Ground.SetTemperatureScope(temperatures);
        if (runtime != null) Ground.Mount(runtime);
    }
    internal void EndVisit()
    {
        if (Ground != null)
        {
            Ground.LeaveOuting();
            Ground.Unmount();
            Ground.DestroyContents();
        }
        Ground = null;
        VisitData = new JObject();
    }
    private void Read(JObject data, IItemFactory factory)
    {
        var route = data["destination"];
        if (route != null && route.Type != JTokenType.String) throw new ArgumentException("Invalid outing destination.");
        ResourceId? destination = route == null ? null : ResourceId.Parse(route.Value<string>());
        if (destination.HasValue && destination.Value.Kind != "outside_destination") throw new ArgumentException("Invalid outing destination.");
        if (data["lastOutingDay"]?.Type != JTokenType.Integer) throw new ArgumentException("Invalid last outing day.");
        long day = data.Value<long>("lastOutingDay");
        if (day < 0 || day > int.MaxValue) throw new ArgumentException("Invalid last outing day.");
        LastOutingDay = (int)day; Destination = destination;
        if (destination.HasValue && Ground == null)
        {
            BeginVisit(null);
            if (data["ground"] is JObject grid) Ground.Restore(factory ?? throw new ArgumentException("Missing outing factory."),grid);
            if (data["visitData"] is JObject state) VisitData = (JObject)state.DeepClone();
        }
    }
    internal JObject Save(IItemFactory factory)
    {
        var data = new JObject { ["lastOutingDay"] = LastOutingDay };
        if (Destination.HasValue)
        {
            data["destination"] = Destination.Value.FullId;
            if (Ground != null && !Ground.IsEmpty) data["ground"] = Ground.Save(factory);
            if (VisitData.Count != 0) data["visitData"] = VisitData.DeepClone();
        }
        return data;
    }
}
