using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity.Visuals;

namespace ProbablyOverhaul.Machines;

internal static class ChargingEquipment
{
    internal const string Atlas = "Items/items_tool";
    internal static readonly ResourceId Commercial = new("ps", "network_upgrade", "commercial_power");
    internal static readonly ResourceId Hijack = new("ps", "network_upgrade", "power_hijack");
    internal static readonly ResourceId Hijack2 = new("ps", "network_upgrade", "power_hijack2");
    internal static readonly ResourceId Hijack3 = new("ps", "network_upgrade", "power_hijack3");
    internal static readonly ItemHandlingSound Handling = new(new ResourceId("ps", "sound", "small_machine_drag"),
        new ResourceId("ps", "sound", "small_machine_drop"));
    internal static ShopSession ShopOf(IGameItem item) => (item?.Components.Possession?.Owner as Player)?.Inventory?.Session;
    internal static void Configure(RegistrationPlan plan, ISpriteLayerSource sprites)
    {
        plan.OnRegister(BuiltInFlows.NetworkUpgrades, w =>
        {
            void Add(ResourceId id, int cost, params ResourceId[] prerequisites) =>
                w.Register(new NetworkUpgradeDefinition(id, new DialogueText("NetworkUpgrade",
                    "network_" + id.Id.ToUpperInvariant() + "_title"), cost, null, prerequisites));
            Add(Commercial, 350);
            Add(Hijack, 300);
            Add(Hijack2, 600, Hijack);
            Add(Hijack3, 1000, Hijack2);
        });
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            var off = new ShopSpriteReference(Atlas, "powerblock");
            var on = new ShopSpriteReference(Atlas, "powerblock_on");
            StockItem.Define(w, "powerblock", "Power Block", 200, Atlas, "powerblock", 2, 2, b =>
            {
                var block = new PowerBlock();
                b.Add<IEarlyItemProcessor>(block);
                b.Add<IItemSpriteVariant>(new FarmArtwork(_ => block.Powered ? on : off));
                b.Add<IItemHandlingSound>(Handling);
            }, "machine", "important_tag");
            Recharger.Register(w, sprites);
            w.Register(new CurrentConverterDefinition(w));
        });
    }
}

internal sealed class PowerBlock : ItemComponent, IEarlyItemProcessor, IItemStateComponent
{
    internal bool Powered { get; private set; }
    public string StateKey => "ps::component/power_block";
    public int SchemaVersion => 1;
    public void ProcessEarly(ItemProcessTrigger trigger)
    {
        if (trigger != ItemProcessTrigger.Overnight) return;
        var shop = ChargingEquipment.ShopOf(Owner);
        SetPowered(shop?.PowerOn == true);
        if (Powered)
            PowerCharging.ChargeAdjacent(Owner, shop.HasNetworkUpgrade(ChargingEquipment.Commercial) ? 4 : 2);
    }
    private void SetPowered(bool value)
    {
        if (Powered == value) return;
        Powered = value;
        MarkDataChanged();
    }
    public JObject SaveData() => new() { ["powered"] = Powered };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["powered"]?.Type != JTokenType.Boolean) throw new ArgumentException("Invalid power block state.");
        SetPowered((bool)data["powered"]);
    }
}

internal interface IRechargerDisplay : IItemComponent, IRenderState
{
    IGameItem Cell(int index);
    bool Powered { get; }
}

internal sealed class Recharger : Workstation, IItemProcessor, IRechargerDisplay
{
    private static readonly SlotGrid Tray = new(0, 4, 2);
    private static readonly ResourceId Insert = new("ps", "sound", "battery_insert"), Remove = new("ps", "sound", "battery_removed");
    private readonly IGameItem[] visible = new IGameItem[8];
    public bool Powered => ChargingEquipment.ShopOf(Owner)?.PowerOn == true;
    public event Action Changed;
    private Recharger(WorkstationDefinition def, IItemFactory factory)
        : base(def, factory, 8, (item, slot) => item.TryGet<IRechargeablePower>(out _), null, new[] { Tray }, true) { }

    public IGameItem Cell(int index) => visible[index];
    protected override void OnCreated()
    {
        base.OnCreated();
        Owner.Components.InformationChanged += Refresh;
        Refresh();
    }
    protected override void OnDestroyed()
    {
        if (Owner != null) Owner.Components.InformationChanged -= Refresh;
        base.OnDestroyed();
    }
    private void Refresh()
    {
        Array.Clear(visible, 0, visible.Length);
        foreach (var placement in Storage.Contents) visible[placement.OriginIndex] = placement.Item;
        Changed?.Invoke();
    }
    public override bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null)
    {
        if (!base.TryPutItem(item, index, rotation, side)) return false;
        ItemSound.Play(Owner, Insert);
        return true;
    }
    public override bool TryExportItem(int index, out IGameItem item, string side = null)
    {
        if (!base.TryExportItem(index, out item, side)) return false;
        ItemSound.Play(Owner, Remove);
        return true;
    }
    public bool ProcessOnce(ItemProcessTrigger trigger)
    {
        if (trigger != ItemProcessTrigger.Overnight) return false;
        var shop = ChargingEquipment.ShopOf(Owner);
        bool charged = false;
        if (shop?.PowerOn == true)
        {
            int amount = shop.HasNetworkUpgrade(ChargingEquipment.Commercial) ? 6 : 3;
            // A third-party recharge callback can move another battery out of the tray.
            foreach (var cell in new List<IGameItem>(Storage.Items))
                if (Storage.ContainsItem(cell) && cell.TryGet<IRechargeablePower>(out var battery))
                    charged |= battery.Recharge(amount) > 0;
        }
        Changed?.Invoke();
        return charged;
    }
    internal static void Register(ItemWriter writer, ISpriteLayerSource sprites)
    {
        var def = new WorkstationDefinition(StockItem.Item("recharger"), ShapeGrid.Rectangle(4, 2), (b, definition) =>
        {
            var station = new Recharger(definition, b.Factory);
            b.Add<IItemMachine>(station);
            b.Add<IWorkstationAccess>(station);
            b.Add<IItemContents>(station);
            b.Add<IItemProcessor>(station);
            b.Add<IRechargerDisplay>(station);
            b.Add<IItemHandlingSound>(ChargingEquipment.Handling);
            b.Add<IItemInventoryPanel>(new FarmPanel(() => station.Storage, new FarmPanel.Section(Tray, "mech_recharger_label_battery")));
        });
        FarmArtwork.Stock(def, "Battery Recharger", 150, ChargingEquipment.Atlas, "recharger_base");
        foreach (var id in new[] { "machine", "container", "important_tag", "manufacture" }) def.AddCategory(writer.Categories.Get(StockItem.Category(id)));
        if (sprites != null) RechargerArtwork.Bind(def, sprites);
        writer.Register(def);
        writer.SetWindowBuilder(def.Id, ItemInventoryWindow.FromItem);
    }
}
