using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Nutrition;

public interface IRefrigerator : IItemComponent
{
    SlotGrid Zone(RefrigeratorZone zone);
    int StorageUpgrades { get; }
    int EfficiencyUpgrades { get; }
    int PowerCost { get; }
    bool Upgrade(bool storage, IGameItem material);
}

public sealed class FridgeDefinition : MachineDefinition, IDeclaresSharedComponents
{
    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.RefrigeratedGoods, rules =>
        {
            ResourceId RuleId(string name) => new(ResourceId.VanillaSource, "refrigerated_product", name);
            rules.Register(new RefrigeratedProductRule(RuleId("beis_icecream"), targetItemId: StockItem.Item("beis_icecream"),
                chillCondition: ColdCondition.Ambient, freezeCondition: ColdCondition.Frozen));
            rules.Register(new RefrigeratedProductRule(RuleId("nudka"), targetItemId: StockItem.Item("nudka"),
                chillCondition: ColdCondition.Chilled, freezeCondition: ColdCondition.IceCold));
            rules.Register(new RefrigeratedProductRule(RuleId("bottled_water_premium"), targetItemId: StockItem.Item("bottled_water_premium"),
                chillCondition: ColdCondition.Chilled, freezeCondition: ColdCondition.Chilled));
            rules.Register(new RefrigeratedProductRule(RuleId("brevage"), targetCategoryId: StockItem.Category("brevage"),
                chillCondition: ColdCondition.Chilled, freezeCondition: ColdCondition.Chilled));
            rules.Register(new RefrigeratedProductRule(RuleId("water_ration"), targetCategoryId: StockItem.Category("water_ration"),
                chillCondition: ColdCondition.Chilled, freezeCondition: ColdCondition.Chilled));
        });
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            var fridge = new FridgeDefinition(w);
            w.Register(fridge);
            w.SetWindowBuilder(fridge.Id, ItemInventoryWindow.FromItem);
        });
        plan.OnPostRegister(BuiltInFlows.Items, (w, results) =>
            RefrigeratedGoods.ApplyRules(w, results.Get(BuiltInFlows.RefrigeratedGoods)));
    }

    public static readonly ResourceId Expand = new("ps", "upgrade", "fridge/storage"), Efficiency = new("ps", "upgrade", "fridge/efficiency");
    private static readonly ResourceId WineBottle = StockItem.Item("wine_bottle");
    private readonly ItemCategoryDefinition machines, storage;
    internal readonly TextRef Header, StorageHint, PowerHint, Scrap, Electronics;
    public HandlerSlot<Func<IGameItem, int, bool>> AcceptsInputHandler { get; }

    public FridgeDefinition(ItemWriter writer) : this(writer, StockItem.Item("fridge"), ShapeGrid.Rectangle(3, 3))
    {
        FarmArtwork.Stock(this, "Fridge", 100, "Items/items_ship", "fridge");
        AddCategory(machines);
        AddCategory(writer.Categories.Get(StockItem.Category("container")));
    }

    public FridgeDefinition(ItemWriter writer, ResourceId id, ShapeGrid bodyShape) : base(id, bodyShape)
    {
        if (writer == null) throw new ArgumentNullException(nameof(writer));
        machines = writer.Categories.Get(StockItem.Category("machine"));
        storage = writer.Categories.Get(StockItem.Category("storage"));
        var texts = writer.Texts.ForSource(ResourceId.VanillaSource);
        var vanillaFridge = StockItem.Item("fridge");
        Header = texts.Bind(vanillaFridge, "upgrades", "Upgrades");
        StorageHint = texts.Bind(vanillaFridge, "storage", "{0}: {1}/{2}");
        PowerHint = texts.Bind(vanillaFridge, "efficiency", "{0}: {1}/{2}");
        Scrap = texts.Bind(StockItem.Item("scrap_metal"), "name", "Scrap Metal");
        Electronics = texts.Bind(StockItem.Item("common_electronic"), "name", "Common Electronics");
        AcceptsInputHandler = CreateHandler<Func<IGameItem, int, bool>>("input/accepts", DefaultAccepts);
    }

    internal bool Accepts(IGameItem item, int index) => AcceptsInputHandler.Value(item, index);

    private bool DefaultAccepts(IGameItem item, int index)
    {
        if (index == 0) return item.TryGet<IItemPower>(out _);
        if (item.Categories.Contains(machines) || item.Categories.Contains(storage) || item.Definition.Id.Equals(WineBottle)) return false;
        return item.TryGet<IRefrigeratedProduct>(out _) || item.TryGet<IItemTemperature>(out _);
    }
    public void DeclareComponents(SharedItemComponents components)
    {
        UpgradeDefinition Rule(ResourceId id, string material, bool storageUpgrade)
        {
            var rule = new UpgradeDefinition(id, (r, item, parts) => parts?.Length == 1 && r.Matches(parts[0]) &&
                item.Get<IRefrigerator>().Upgrade(storageUpgrade, parts[0]), item =>
                (storageUpgrade ? item.Get<IRefrigerator>().StorageUpgrades : item.Get<IRefrigerator>().EfficiencyUpgrades) < 7);
            rule.UseItems.Add(StockItem.Item(material));
            return rule;
        }
        components.Add<IItemHandlingSound>(new ItemHandlingSound(new ResourceId("ps", "sound", "metal_machine_drag"),
            new ResourceId("ps", "sound", "metal_machine_drop")));
        components.Add<IUpgradable>(new Upgradable(components, Rule(Expand, "scrap_metal", true), Rule(Efficiency, "common_electronic", false)));
    }
    protected override void AssembleComponents(ItemBuilder b)
    {
        var machine = new Fridge(this, b.Factory);
        b.Add<IItemShape>(new ItemShape(BodyShape));
        b.Add<IMachinePowerDraw>(machine); b.Add<IItemMachine>(machine);
        b.Add<IWorkstationAccess>(machine);
        b.Add<IItemContents>(machine);
        b.Add<IRefrigerator>(machine);
        b.Add<IEnvironmentTemperature>(machine);
        b.Add<IItemProcessor>(machine);
        b.Add<ITurboBoostTarget>(machine);
        b.Add<IItemDropTarget>(machine);
        b.Add<IItemUnitValue>(machine);
        b.Add<IRechargeableMachine>(machine);
        b.Add<IItemInventoryPanel>(machine);
    }
}

public class Fridge : Workstation, IMachinePowerDraw, IRefrigerator, IEnvironmentTemperature, IItemProcessor, ITurboBoostTarget, IItemDropTarget,
    IRechargeableMachine, ISocketStorage, IMachineInventoryPanel, IItemUnitValue, IItemInfoProvider
{
    public ItemDropHandlers OnDropItem { get; }
    private static readonly SlotGrid chill = new(1, 5, 9), freeze = new(46, 3, 9);
    private readonly FridgeDefinition definition;
    private readonly List<SlotPlacement> batch = new();
    private long installedValue;
    public Fridge(FridgeDefinition definition, IItemFactory factory) : base(definition, factory, 73, definition.Accepts, chill, freeze)
    {
        this.definition = definition;
        OnDropItem = new ItemDropHandlers(this, TryDrop, AcceptsDrop);
    }
    public int StorageUpgrades { get; private set; }
    public int EfficiencyUpgrades { get; private set; }
    public int PowerDraw => PowerCost;
    public int PowerCost => Math.Max(2, 2 + 2 * (StorageUpgrades - EfficiencyUpgrades));
    public long UnitValue => checked(definition.DefaultUnitValue + installedValue);
    public SlotGrid Zone(RefrigeratorZone zone) => zone == RefrigeratorZone.Chill
        ? new SlotGrid(chill.Start, chill.Width, 2 + StorageUpgrades) : new SlotGrid(freeze.Start, freeze.Width, 2 + StorageUpgrades);
    protected override bool IsSlotUsable(int index) => index == 0 || Zone(RefrigeratorZone.Chill).ContainsIndex(index) || Zone(RefrigeratorZone.Freeze).ContainsIndex(index);
    public bool IsSocketSlot(int index) => index == 0;
    protected override bool IsBatterySocket(int index) => index == 0;
    public void Recharge(int amount) => PowerCharging.ChargeBattery(GetSlot(0).Item, amount);
    private IItemPower Power => GetSlot(0).Item?.TryGet<IItemPower>(out var power) == true ? power : null;
    public int SectionCount => 3;
    public SlotGrid Region(int section) => section switch { 0 => FarmPanel.Socket(0), 1 => Zone(RefrigeratorZone.Chill), 2 => Zone(RefrigeratorZone.Freeze), _ => throw new ArgumentOutOfRangeException(nameof(section)) };
    public int VisibleWidth(int section) => Region(section).Width;
    public string SectionTitleKey(int section) => section == 0 ? null : section == 1 ? "mech_fridge_label_chill" : "mech_fridge_label_freeze";
    public ShopSpriteReference HeaderIcon(int section) => section == 0 ? FarmPanel.Power : null;
    public ShopSpriteReference SocketBackdrop(int section) => section == 0 ? FarmPanel.Battery : null;
    public bool TryGetPlacement(IGameItem item, out SlotPlacement p) => Storage.TryGetPlacement(item, out p);
    public int Revision => Storage.Version;

    private bool HasUpgrade(bool expand, IGameItem material)
    {
        return !Busy && (expand ? StorageUpgrades : EfficiencyUpgrades) < 7 &&
            Owner.Get<IUpgradable>().CanUpgrade(Owner,expand ? FridgeDefinition.Expand : FridgeDefinition.Efficiency,material);
    }
    public bool AcceptsDrop(IGameItem material) => HasUpgrade(true, material) || HasUpgrade(false, material);
    public bool TryDrop(IGameItem material)
    {
        bool expand = HasUpgrade(true, material);
        return (expand || HasUpgrade(false, material)) && Owner.Get<IUpgradable>().TryUpgrade(Owner,
            expand ? FridgeDefinition.Expand : FridgeDefinition.Efficiency, new[] { material });
    }
    public bool Upgrade(bool expand, IGameItem material)
    {
        RequireRuntimeMutation();
        if (!HasUpgrade(expand, material)) return false;
        long next = checked(installedValue + material.UnitValue);
        _ = checked(next + definition.DefaultUnitValue);
        Busy = true;
        try
        {
            if (expand) StorageUpgrades++; else EfficiencyUpgrades++;
            installedValue = next;
            UpgradeMaterial.Consume(material);
            ItemSound.Play(Owner, GameAudio.Ratchet);
            return true;
        }
        finally
        {
            Busy = false;
            if (expand) Storage.NotifyHolderChanged();
            else MarkDataChanged();
        }
    }
    private void Collect()
    {
        batch.Clear();
        foreach (var entry in Storage.Contents) if (entry.OriginIndex != 0) batch.Add(entry);
    }
    private static readonly TemperatureConditions chilled = new(3, .5, ThermalZones.FridgeChill, 50_000),
        frozen = new(-18, 1, ThermalZones.FridgeFreeze, 100_000);
    public TemperatureConditions? AtSlot(int originIndex)
    {
        if (originIndex <= 0 || Power?.CanSupply(1) != true) return null;
        if (freeze.ContainsIndex(originIndex)) return frozen;
        return chill.ContainsIndex(originIndex) ? chilled : null;
    }
    public bool ProcessOnce(ItemProcessTrigger trigger)
    {
        RequireRuntimeMutation();
        if (Busy || Power is not { } power) return false;
        Busy = true;
        try
        {
            Collect();
            if (batch.Count == 0 || !power.TrySupply(PowerCost)) return false;
            foreach (var p in batch)
            {
                if (!Storage.ContainsItem(p.Item)) continue;
                var zone = freeze.ContainsIndex(p.OriginIndex) ? RefrigeratorZone.Freeze : RefrigeratorZone.Chill;
                if (p.Item.TryGet<IRefrigeratedProduct>(out var product)) product.KeepCold(zone);
                PreserveContents(p.Item, zone);
            }
            return true;
        }
        finally { batch.Clear(); Busy = false; }
    }
    private static void PreserveContents(IGameItem parent, RefrigeratorZone zone)
    {
        if (parent.Components.Contents?.PhysicalChildren is not { } contents) return;
        foreach (var item in contents)
        {
            if (item.TryGet<IRefrigeratedProduct>(out var product)) product.KeepCold(zone);
            PreserveContents(item, zone);
        }
    }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        output.Add(new ItemInfoEntry(definition.StorageHint.Format(definition.Scrap.Value, StorageUpgrades, 7), definition.Header.Value));
        output.Add(new ItemInfoEntry(definition.PowerHint.Format(definition.Electronics.Value, EfficiencyUpgrades, 7)));
    }
    public override string StateKey => "ps::component/fridge";
    public override JObject SaveData(IItemFactory operation)
    {
        var data = base.SaveData(operation);
        data["storage"] = StorageUpgrades; data["efficiency"] = EfficiencyUpgrades; data["installedValue"] = installedValue;
        return data;
    }
    public override void ReadData(JObject data, int version, IItemFactory operation)
    {
        if (Busy || data?["storage"]?.Type != JTokenType.Integer || data["efficiency"]?.Type != JTokenType.Integer ||
            data["installedValue"]?.Type != JTokenType.Integer) throw new ArgumentException("Invalid fridge upgrades.");
        int storage = (int)data["storage"], efficiency = (int)data["efficiency"];
        long value = (long)data["installedValue"];
        if ((uint)storage > 7 || (uint)efficiency > 7 || value < 0 || value > long.MaxValue - definition.DefaultUnitValue)
            throw new ArgumentException("Invalid fridge upgrades.");
        var previous = (StorageUpgrades, EfficiencyUpgrades, installedValue);
        var oldStorage = Storage;
        (StorageUpgrades, EfficiencyUpgrades, installedValue) = (storage, efficiency, value);
        try { base.ReadData(data, version, operation); }
        catch
        {
            if (ReferenceEquals(oldStorage, Storage)) (StorageUpgrades, EfficiencyUpgrades, installedValue) = previous;
            throw;
        }
    }
}
