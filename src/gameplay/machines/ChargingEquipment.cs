using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Components;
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
            void Add(ResourceId id, int cost, Action<NetworkBenefitBinding> benefit, params ResourceId[] prerequisites) =>
                w.Register(new NetworkUpgradeDefinition(id, new DialogueText("NetworkUpgrade",
                    "network_" + id.Id.ToUpperInvariant() + "_title"), cost, prerequisites: prerequisites, whileHeld: benefit,
                    isVisible: shop => !shop.Player.Properties.GetOrDefault(LocalPower.OffGrid)));
            static void GridAccess(NetworkBenefitBinding binding, decimal tariff)
            {
                binding.Contribute(binding.Shop.Get<ShopNightServices>().IncludedGridPower, true);
                binding.Contribute(binding.Shop.Get<ChargingRules>().GridTariff, tariff);
            }
            Add(Commercial, 350, binding =>
            {
                var rules = binding.Shop.Get<ChargingRules>();
                binding.Contribute(rules.AdjacentCharge, 2);
                binding.Contribute(rules.TrayCharge, 2);
            });
            Add(Hijack, 300, binding => GridAccess(binding, .85m));
            Add(Hijack2, 600, binding => GridAccess(binding, .75m), Hijack);
            Add(Hijack3, 1000, binding => GridAccess(binding, .5m), Hijack2);
            w.OnShopCreated(shop => shop.Set(new ChargingRules(shop)));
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
            }, "machine", "protected_property");
            Recharger.Register(w, sprites);
            w.Register(new CurrentConverterDefinition(w));
        });
    }
}

/// <summary>Charging amounts belong to each shop. Network benefits are derived from its entitlements.</summary>
public sealed class ChargingRules : IComponent, IHostComponentLifetime
{
    private readonly IShopElectricityAccount bill;
    public IWritableBaseProperty<decimal> GridTariff { get; } = new ModifiableProperty<decimal>(1m, Math.Min,
        static value => { if (value < 0) throw new ArgumentOutOfRangeException(nameof(value)); });
    public IWritableBaseProperty<int> AdjacentCharge { get; } = Charge(2);
    public IWritableBaseProperty<int> TrayCharge { get; } = Charge(3);

    private static ModifiableProperty<int> Charge(int amount) => new(amount, static (a, b) => checked(a * b),
        static value => { if (value < 0) throw new ArgumentOutOfRangeException(nameof(value)); });

    internal ChargingRules(ShopSession shop)
    {
        bill = shop.Get<IShopElectricityAccount>();
        GridTariff.Changed += RateChanged;
    }

    private void RateChanged(decimal previous, decimal rate)
    {
        if (rate == 1m) bill.RateMultiplier.RemoveModifier(this);
        else bill.RateMultiplier.SetModifier(this, rate);
    }

    public void OnRemoved()
    {
        GridTariff.Changed -= RateChanged;
        bill.RateMultiplier.RemoveModifier(this);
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
        var shop = OutingStashScope.IsPowerSuppressed(Owner) ? null : ChargingEquipment.ShopOf(Owner);
        SetPowered(shop?.Get<ShopNightServices>().PowerOn == true);
        if (Powered)
        {
            int amount = shop.Get<ChargingRules>().AdjacentCharge.Value;
            if (!shop.Get<NetworkAccount>().HasNetworkUpgrade(ChargingEquipment.Commercial) && LocalPower.HasDoubledOutput(shop))
                amount = checked(amount * 2);
            PowerCharging.ChargeAdjacent(Owner, amount);
        }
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

internal interface IRechargerDisplay : IItemComponent
{
    RechargerFace Face { get; }
}

// Only the visual state is ticked by a visible render binding. ItemMachine ticks the tray in simulation.
internal sealed class RechargerFace : IRenderState, Runtime.IFixedUpdatable
{
    private readonly Recharger machine;
    private bool lastPower;
    internal RechargerFace(Recharger machine) => this.machine = machine;
    internal IGameItem Battery(int index) => machine.DisplayedBattery(index);
    internal bool Powered => !OutingStashScope.IsPowerSuppressed(machine.Owner) && ChargingEquipment.ShopOf(machine.Owner)?.Get<ShopNightServices>().PowerOn == true;
    public event Action Changed;
    public void OnFixedUpdate(double elapsedSeconds)
    {
        if (Powered != lastPower) Refresh();
    }
    internal void Refresh()
    {
        lastPower = Powered;
        Changed?.Invoke();
    }
}

internal sealed class Recharger : Workstation, IItemProcessor, IRechargerDisplay
{
    private static readonly SlotGrid Tray = new(0, 4, 2);
    private readonly List<IGameItem> installed = new(8);
    private int observedVersion = -1;
    protected override bool IsBatterySocket(int index) => Tray.ContainsIndex(index);
    public RechargerFace Face { get; }
    private Recharger(WorkstationDefinition def, IItemFactory factory)
        : base(def, factory, 8, (item, slot) => item.TryGet<IRechargeablePower>(out _), null, new[] { Tray }, true)
        => Face = new RechargerFace(this);

    internal IGameItem DisplayedBattery(int index) => (uint)index < installed.Count ? installed[index] : null;
    protected override IEnumerable<SlotPlacement> StoredPlacements
    {
        get
        {
            foreach (var cell in installed)
                if (Storage.TryGetPlacement(cell, out var position)) yield return position;
        }
    }
    protected override void OnCreated()
    {
        base.OnCreated();
        Owner.Components.InformationChanged += Refresh;
        Refresh();
    }
    protected override void OnDestroyed()
    {
        if (Owner != null) Owner.Components.InformationChanged -= Refresh;
        installed.Clear();
        base.OnDestroyed();
    }
    private void Refresh()
    {
        if (observedVersion != Storage.Version)
        {
            observedVersion = Storage.Version;
            // REV13 arranges the faceplate by insertion order, independently of the tray coordinates.
            for (int i = installed.Count - 1; i >= 0; i--)
                if (!Storage.ContainsItem(installed[i])) installed.RemoveAt(i);
            foreach (var placement in Storage.Contents)
                if (!installed.Contains(placement.Item)) installed.Add(placement.Item);
        }
        Face.Refresh();
    }
    public bool ProcessOnce(ItemProcessTrigger trigger)
    {
        if (trigger != ItemProcessTrigger.Overnight) return false;
        var shop = OutingStashScope.IsPowerSuppressed(Owner) ? null : ChargingEquipment.ShopOf(Owner);
        bool charged = false;
        if (shop?.Get<ShopNightServices>().PowerOn == true)
        {
            int amount = shop.Get<ChargingRules>().TrayCharge.Value;
            if (!shop.Get<NetworkAccount>().HasNetworkUpgrade(ChargingEquipment.Commercial) && LocalPower.HasDoubledOutput(shop))
                amount = checked(amount * 2);
            // A third-party recharge callback can move another battery out of the tray.
            foreach (var cell in new List<IGameItem>(Storage.Items))
                if (Storage.ContainsItem(cell) && cell.TryGet<IRechargeablePower>(out var battery))
                    charged |= battery.Recharge(amount) > 0;
        }
        Face.Refresh();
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
            var panel = FarmPanel.Create(() => station.Storage, () => station, new FarmPanel.Section(Tray, "mech_recharger_label_battery", sectionType: MachineSectionTypes.Power));
            b.Add<IItemInventoryPanel>(panel);
            b.Add<IMachineSectionLayout>(panel);
        });
        FarmArtwork.Stock(def, "Battery Recharger", 150, ChargingEquipment.Atlas, "recharger_base");
        foreach (var id in new[] { "machine", "container", "protected_property", "manufacture" }) def.AddCategory(writer.Categories.Get(StockItem.Category(id)));
        if (sprites != null) RechargerArtwork.Bind(def, sprites);
        writer.Register(def);
        writer.SetWindowBuilder(def.Id, ItemInventoryWindow.FromItem);
    }
}
