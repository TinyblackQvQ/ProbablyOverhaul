using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Machines;

public interface IHopperPort : IGridAccessory, IItemOwnedComponent { bool IsIntake { get; } }

/// <summary>Optional hook for containers that batch/defer ingestion (e.g., auto-blending feeders) so hoppers can flush space between items.</summary>
public interface IAutoFlushStorage : IItemComponent
{
    bool FlushPending();
}

public interface IHopperIntake : IHopperPort
{
    IGameItem OutletItem { get; }
    bool TryLink(IHopperPort outlet);
    int Order { get; set; }
    int KeepPerType { get; set; }
    int Run();
}

internal static class HopperContent
{
    internal static readonly ResourceId Intake = StockItem.Item("intake_hopper"), Outlet = StockItem.Item("outlet_hopper");
    internal static readonly string[] fields = { "transfer", "unlink", "on_add", "on_move", "order", "keep", "all", "allow", "block",
        "color", "linked", "unlinked", "filter", "copy", "paste", "add", "before", "after_machines", "after_all" };
    internal static void Register(ItemWriter w)
    {
        var text = new Dictionary<string, TextRef>();
        foreach (string field in fields) text.Add(field,w.Texts.Bind(Intake, field));
        RegisterPort(true); RegisterPort(false);
        void RegisterPort(bool intake)
        {
            string graphic = intake ? "hopper_intake" : "hopper_outlet";
            var sprites = new ShopSpriteReference[9];
            for (int i=0; i<sprites.Length; i++) sprites[i] = HeavyEquipment.Sprite(i == 0 ? graphic : graphic + "_" + i);
            var def = new ItemDefinition(intake ? Intake : Outlet, ShapeGrid.Rectangle(2,2), b =>
            {
                var port = new Hopper(intake, text);
                b.Add<IHopperPort>(port); b.Add<IGridAccessory>(port); b.Add<IItemTargetTool>(port);
                if (intake) b.Add<IHopperIntake>(port);
                b.Add<IItemWindow>(port); b.Add<IItemDropTarget>(port); b.Add<IItemInfoProvider>(port);
                b.Add<IItemSpriteVariant>(new FarmArtwork(_ => sprites[port.Color]));
            });
            HeavyEquipment.Register(w,def,intake ? "Intake Hopper" : "Outlet Hopper",300,graphic,"protected_property");
        }
    }
}

internal sealed partial class Hopper : ItemComponent, IHopperIntake, IItemTargetTool, IItemDropTarget, IItemWindow,
    IItemDocumentStateComponent, IItemRuntimeLifecycle, IItemInfoProvider
{
    private readonly Dictionary<string,TextRef> text;
    private ItemReference outlet;
    private SlotStorage storage;
    private HopperRoutes routes;
    internal LinkedListNode<Hopper> PendingTransfer { get; }
    private int order = 6, keep, filterMode;
    private readonly List<ResourceId> filter = new();
    private bool onAdd, onMove, selecting;
    private bool mounted;
    public int Color { get; private set; }
    public bool IsIntake { get; }
    public IGameItem OutletItem => outlet?.Target;
    public ItemDropHandlers OnDropItem { get; }
    public int Order { get => order; set { order = Math.Clamp(value,1,15); MarkDataChanged(); } }
    public int KeepPerType { get => keep; set { keep = Math.Clamp(value,0,20); MarkDataChanged(); } }
    internal Hopper(bool intake, Dictionary<string,TextRef> text)
    {
        IsIntake = intake; this.text = text;
        if (intake) PendingTransfer = new LinkedListNode<Hopper>(this);
        OnDropItem = new ItemDropHandlers(this, UseFilter, CanFilter);
    }
    private bool CanFilter(IGameItem item) => IsIntake && selecting && !item.TryGet<IHopperPort>(out _);
    private bool UseFilter(IGameItem item)
    {
        if (!CanFilter(item)) return false;
        if (!filter.Remove(item.Definition.Id)) filter.Add(item.Definition.Id);
        MarkDataChanged(); return true;
    }
    public bool CanUseOn(IGameItem target) => target?.TryGet<IHopperPort>(out var peer) == true &&
        peer.IsIntake != IsIntake && Owner?.Components.Possession is { } title && title.Contains(target);
    public bool TryUseOn(IGameItem target)
    {
        if (!CanUseOn(target)) return false;
        return IsIntake ? TryLink(target.Get<IHopperPort>()) :
            target.TryGet<IHopperIntake>(out var intake) && intake.TryLink(this);
    }
    public bool TryLink(IHopperPort port)
    {
        if (!IsIntake || port?.IsIntake != false || port.Owner?.Lifecycle != ItemLifecycle.Alive ||
            Owner.Components.Possession?.Contains(port.Owner) != true) return false;
        outlet = ItemReference.To(port.Owner);
        MarkDataChanged();
        return true;
    }
    protected override void OnCreated() { Owner.Components.InformationChanged += RefreshLocation; }
    protected override void OnDestroyed()
    {
        StopPicking();
        if (Owner != null) Owner.Components.InformationChanged -= RefreshLocation;
        OnUnmount();
    }
    public void OnMount(ItemRuntimeContext context) { mounted = true; RefreshLocation(); }
    public void OnUnmount()
    {
        mounted = false;
        if (storage != null) storage.ItemPlaced -= Placed;
        storage = null;
        routes?.Detach(this); routes = null;
    }
    private void RefreshLocation()
    {
        if (!mounted) return;
        var next = Owner.Slots();
        if (next == storage) return;
        if (storage != null) storage.ItemPlaced -= Placed;
        routes?.Detach(this);
        storage = next;
        routes = HopperRoutes.Of(Owner.FindHolder<ShopGrid>()?.Session) ?? HopperRoutes.Of(ChargingEquipment.ShopOf(Owner));
        routes?.Attach(this, IsIntake);
        if (!IsIntake || storage == null) return;
        storage.ItemPlaced += Placed;
        if (onMove) routes?.Schedule(this);
    }
    private void Placed(IGameItem added, int origin)
    {
        if (!onAdd || added.TryGet<IHopperPort>(out _) || storage?.GridOf(Owner) is not SlotGrid region ||
            !region.ContainsIndex(origin)) return;
        routes?.Schedule(this);
    }
    internal bool Passes(IGameItem item) => filterMode == 0 || filter.Contains(item.Definition.Id) == (filterMode == 1);
    internal InventoryRegion? Destination(ShopSession shop, InventoryRegion source)
    {
        var item = OutletItem;
        if (item == null || !shop.Player.HeldItems.Contains(item) || item.ImmediateHolder() is ILockableStorage { IsLocked: true }) return null;
        var dest = InventoryRegion.Of(item);
        return dest.Storage != null && (dest.Storage != source.Storage || dest.Grid.Start != source.Grid.Start) ? dest : null;
    }
    internal int Transfer(ShopSession shop)
    {
        var source = InventoryRegion.Of(Owner);
        if (source.Storage == null || Destination(shop,source) is not { } dest) return 0;
        var eligible = source.Residents();
        var counts = new Dictionary<ItemDefinition,int>();
        eligible.RemoveAll(item => !shop.Player.HeldItems.Contains(item) || item.TryGet<IGridAccessory>(out _) ||
            InventoryOrganization.IsPinned(item) ||
            source.Storage.Holder is IItemExportPolicy policy && !policy.CanExportItem(item) || !Passes(item));
        foreach (var item in eligible) counts[item.Definition] = counts.GetValueOrDefault(item.Definition) + 1;
        int moved = 0;
        foreach (var item in eligible)
        {
            if (counts[item.Definition] <= keep || !source.Contains(item)) continue;
            FlushDestination(dest);
            if (!source.TryTransfer(item,dest)) continue;
            counts[item.Definition]--; moved++;
        }
        if (moved > 0) FlushDestination(dest);
        return moved;
    }
    internal static bool FlushDestination(InventoryRegion dest) =>
        dest.Storage?.Holder is IItemOwnedComponent owned &&
        owned.Owner?.TryGet<IAutoFlushStorage>(out var flush) == true &&
        flush.FlushPending();
    public int Run() => routes?.RunPort(this) ?? 0;
    public string StateKey => "probablystolen::component/hopper";
    public int SchemaVersion => 1;
    internal JObject Settings()
    {
        var entries = new JArray();
        foreach (var id in filter) entries.Add(id.FullId);
        return new JObject { ["order"]=order, ["keep"]=keep, ["filterMode"]=filterMode, ["filter"]=entries, ["onAdd"]=onAdd, ["onMove"]=onMove };
    }
    internal void Apply(JObject data)
    {
        if (data?["order"]?.Type != JTokenType.Integer || (int)data["order"] is < 1 or > 15 ||
            data["keep"]?.Type != JTokenType.Integer || (uint)(int)data["keep"] > 20 ||
            data["filterMode"]?.Type != JTokenType.Integer || (uint)(int)data["filterMode"] > 2 ||
            data["onAdd"]?.Type != JTokenType.Boolean || data["onMove"]?.Type != JTokenType.Boolean || data["filter"] is not JArray filters)
            throw new ArgumentException("Invalid hopper settings.");
        var ids = new List<ResourceId>();
        foreach (var token in filters)
        {
            var id = ResourceId.Parse((string)token);
            if (id.Kind != "item" || ids.Contains(id)) throw new ArgumentException("Invalid hopper filter.");
            ids.Add(id);
        }
        filter.Clear(); filter.AddRange(ids);
        order=(int)data["order"]; keep=(int)data["keep"]; filterMode=(int)data["filterMode"];
        onAdd=(bool)data["onAdd"]; onMove=(bool)data["onMove"]; MarkDataChanged();
    }
    public JObject SaveData() { var state = Settings(); state["color"]=Color; return state; }
    public JObject SaveData(IItemFactory operation)
    {
        var state = SaveData();
        if (outlet != null) state["outlet"] = operation.Document.WriteReference(outlet);
        return state;
    }
    public void ReadData(JObject data,int version)
    {
        if (version != 1 || data?["color"]?.Type != JTokenType.Integer || (uint)(int)data["color"] > 8)
            throw new ArgumentException("Invalid hopper.");
        Apply(data); Color = (int)data["color"]; outlet=null; MarkDataChanged();
    }
    public void ReadData(JObject data,int version,IItemFactory operation)
    {
        ReadData(data,version); outlet = operation.Document.ReadReference(data["outlet"]);
    }
}
