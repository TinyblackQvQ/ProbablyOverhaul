using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Upgrades;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Machines;

public enum RasSlotRole { Battery, WaterTank, Filter, Dispenser, Butcher, Tank }

/// <summary>This machine instance's current slot definition, not the shared resource definition.</summary>
public sealed class RasSlotsDefinition
{
    public int FilterCount { get; }
    public SlotGrid Tank { get; }
    public int DispenserIndex => 2 + FilterCount;
    public int ButcherIndex => 3 + FilterCount;
    public int Count => Tank.Start + Tank.Width * Tank.Height;
    public RasSlotsDefinition(int filterCount, int width, int height)
    {
        if (filterCount < 0) throw new ArgumentOutOfRangeException(nameof(filterCount));
        FilterCount = filterCount;
        Tank = new SlotGrid(checked(4 + filterCount), width, height);
    }
    public ISlotBase[] CreateSlots()
    {
        var result = new ISlotBase[Count];
        for (int i = 0; i < result.Length; i++) result[i] = new BasicSlot();
        return result;
    }
    public int Index(RasSlotRole role, int x = 0, int y = 0)
    {
        switch (role)
        {
            case RasSlotRole.Battery: return 0;
            case RasSlotRole.WaterTank: return 1;
            case RasSlotRole.Filter: return (uint)x < (uint)FilterCount ? 2 + x : -1;
            case RasSlotRole.Dispenser: return DispenserIndex;
            case RasSlotRole.Butcher: return ButcherIndex;
            case RasSlotRole.Tank: return (uint)x < (uint)Tank.Width && (uint)y < (uint)Tank.Height ? Tank.Index(x, y) : -1;
            default: return -1;
        }
    }
    public RasSlotRole Locate(int index, out int x, out int y)
    {
        if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
        x = y = 0;
        if (index == 0) return RasSlotRole.Battery;
        if (index == 1) return RasSlotRole.WaterTank;
        if (index < DispenserIndex) { x = index - 2; return RasSlotRole.Filter; }
        if (index == DispenserIndex) return RasSlotRole.Dispenser;
        if (index == ButcherIndex) return RasSlotRole.Butcher;
        x = (index - Tank.Start) % Tank.Width; y = (index - Tank.Start) / Tank.Width;
        return RasSlotRole.Tank;
    }
}

internal sealed class RasTexts
{
    internal readonly I18n.TextRef NoWaterTank, Water, Waste, Stock, StockDead, EelPower, DispenserStored,
        Upgrades, StorageUpgrade, EfficiencyUpgrade, ScrapMetal, MetalIngot, Electronics,
        Carcasses, NoWater, NoPower;

    private RasTexts(I18n.TextCatalog texts, ResourceId rasId)
    {
        I18n.TextRef B(string field, string fallback) => texts.Bind(rasId, field, fallback);
        NoWaterTank = B("no_water_tank", "No water tank installed");
        Water = B("water", "Water: {0} / {1} mL");
        Waste = B("waste", "Waste: {0}%");
        Stock = B("stock", "Stock: {0}");
        StockDead = B("stock_dead", "Stock: {0} ({1} dead)");
        EelPower = B("eel_power", "Eel power: +{0}");
        DispenserStored = texts.Bind(new ResourceId(ResourceId.VanillaSource, "item", "livestock_feed_dispenser"), "stored", "Stored: {0}/{1} kcal");
        Upgrades = B("upgrades", "Upgrades:");
        StorageUpgrade = B("storage_upgrade", "  {0}: {1}/{2}");
        EfficiencyUpgrade = B("efficiency_upgrade", "  {0}: {1}/{2}");
        ScrapMetal = texts.Bind(new ResourceId(ResourceId.VanillaSource, "item", "scrap_metal"), "name", "Scrap Metal");
        MetalIngot = texts.Bind(new ResourceId(ResourceId.VanillaSource, "item", "metal_ingot"), "name", "Metal Ingot");
        Electronics = texts.Bind(new ResourceId(ResourceId.VanillaSource, "item", "common_electronic"), "name", "Common Electronics");
        Carcasses = B("carcasses", "Only carcasses remain in the tank.");
        NoWater = B("no_water", "No water. Tank circulation is stopped.");
        NoPower = B("no_power", "Insufficient power for tank circulation.");
    }

    internal static RasTexts Bind(I18n.TextCatalog texts, ResourceId rasId) => new(texts, rasId);
    internal static RasTexts CreateFallback() =>
        Bind(new I18n.I18n().ForSource(ResourceId.VanillaSource), Gameplay.RasRules.RasId);
}

public sealed class RasDefinition : MachineDefinition, IDeclaresSharedComponents
{
    private RasTexts texts;
    internal RasTexts Texts => texts ??= RasTexts.CreateFallback();
    internal void BindTexts(I18n.TextCatalog catalog) => texts = RasTexts.Bind(catalog, Id);
    private int filterSlotCount = 4;
    private int tankBaseWidth = 8;
    private int tankBaseHeight = 4;
    private int widthPerUpgrade = 1;
    private int heightPerUpgrade = 1;
    private int maxWidthUpgrades = 4;
    private int maxHeightUpgrades = 4;
    private int maxPowerUpgrades = 12;
    private int basePowerUse = 5;
    private int widthPowerIncrease = 2;
    private int heightPowerIncrease = 3;
    private int powerReduction = 2;
    public int FilterSlotCount { get => filterSlotCount; set { RequireEditable(); filterSlotCount = value; } }
    public int TankBaseWidth { get => tankBaseWidth; set { RequireEditable(); tankBaseWidth = value; } }
    public int TankBaseHeight { get => tankBaseHeight; set { RequireEditable(); tankBaseHeight = value; } }
    public int WidthPerUpgrade { get => widthPerUpgrade; set { RequireEditable(); widthPerUpgrade = value; } }
    public int HeightPerUpgrade { get => heightPerUpgrade; set { RequireEditable(); heightPerUpgrade = value; } }
    public int MaxWidthUpgrades { get => maxWidthUpgrades; set { RequireEditable(); maxWidthUpgrades = value; } }
    public int MaxHeightUpgrades { get => maxHeightUpgrades; set { RequireEditable(); maxHeightUpgrades = value; } }
    public int MaxPowerUpgrades { get => maxPowerUpgrades; set { RequireEditable(); maxPowerUpgrades = value; } }
    public int BasePowerUse { get => basePowerUse; set { RequireEditable(); basePowerUse = value; } }
    public int WidthPowerIncrease { get => widthPowerIncrease; set { RequireEditable(); widthPowerIncrease = value; } }
    public int HeightPowerIncrease { get => heightPowerIncrease; set { RequireEditable(); heightPowerIncrease = value; } }
    public int PowerReduction { get => powerReduction; set { RequireEditable(); powerReduction = value; } }
    private readonly HandlerSlot<Func<IGameItem, bool>>[] inputHandlers = new HandlerSlot<Func<IGameItem, bool>>[6];
    private static readonly Func<IGameItem, bool> RejectInput = _ => false;
    private readonly Func<CategoryRegistry, RasSlotRole, Func<IGameItem, bool>> bindInput;
    private IReadOnlyList<RasRemediationRule> remediationRules;

    private readonly Func<SharedItemComponents, IUpgradable> createUpgrades;

    public IReadOnlyList<RasRemediationRule> RemediationRules => remediationRules ?? Machines.RasWaterCycle.DefaultRules;
    public HandlerSlot<Func<RasProcessContext, ProcessCheck>> ProcessTankHandler { get; }
    public HandlerSlot<Func<RasTreatmentContext, float>> TreatWaterHandler { get; }

    public RasDefinition(ResourceId id, ShapeGrid bodyShape,
        Func<CategoryRegistry, RasSlotRole, Func<IGameItem, bool>> bindInput = null,
        Func<SharedItemComponents, IUpgradable> createUpgrades = null) : base(id, bodyShape)
    {
        this.bindInput = bindInput;
        this.createUpgrades = createUpgrades;
        inputHandlers[(int)RasSlotRole.Battery] = CreateHandler("input/battery", RejectInput);
        inputHandlers[(int)RasSlotRole.WaterTank] = CreateHandler("input/water_tank", RejectInput);
        inputHandlers[(int)RasSlotRole.Filter] = CreateHandler("input/filter", RejectInput);
        inputHandlers[(int)RasSlotRole.Dispenser] = CreateHandler("input/dispenser", RejectInput);
        inputHandlers[(int)RasSlotRole.Butcher] = CreateHandler("input/butcher", RejectInput);
        inputHandlers[(int)RasSlotRole.Tank] = CreateHandler("input/tank", RejectInput);
        ProcessTankHandler = CreateHandler<Func<RasProcessContext, ProcessCheck>>(
            "process/tank", static ctx => ctx.Machine is IRasTankCycle cycle ? cycle.ProcessTank(ctx.Execute) : ProcessCheck.Blocked("The tank supplies no stock cycle.", "ras_no_cycle"));
        TreatWaterHandler = CreateHandler<Func<RasTreatmentContext, float>>(
            "process/treat_water", ctx => Machines.RasWaterCycle.Treat(ctx, RemediationRules));
    }

    public void SetRemediationRules(IEnumerable<RasRemediationRule> rules)
    {
        RequireEditable();
        if (rules == null) throw new ArgumentNullException(nameof(rules));
        var ordered = new List<RasRemediationRule>(rules);
        if (ordered.Contains(null)) throw new ArgumentException("Null remediation rule.", nameof(rules));
        ordered.Sort(static (left, right) => right.Priority.CompareTo(left.Priority));
        remediationRules = ordered.AsReadOnly();
    }

    public void DeclareComponents(SharedItemComponents components) =>
        components.Add<IUpgradable>(createUpgrades == null ? new Upgradable(components) : createUpgrades(components));

    public RasSlotsDefinition InitialSlots() => new RasSlotsDefinition(FilterSlotCount, TankBaseWidth, TankBaseHeight);

    protected internal override void Publish(CategoryRegistry categories)
    {
        base.Publish(categories);
        if (remediationRules != null)
        {
            SetRemediationRules(remediationRules);
            foreach (var rule in remediationRules) rule.Freeze();
        }
        if (bindInput != null)
            for (int i = 0; i < inputHandlers.Length; i++)
                if (ReferenceEquals(inputHandlers[i].Value, RejectInput))
                    inputHandlers[i].Value = bindInput(categories, (RasSlotRole)i) ?? RejectInput;
        _ = InitialSlots();
        if (WidthPerUpgrade <= 0 || HeightPerUpgrade <= 0 || MaxWidthUpgrades < 0 || MaxHeightUpgrades < 0 || MaxPowerUpgrades < 0)
            throw new InvalidOperationException("Invalid RAS upgrade parameters.");
    }
    protected override void AssembleComponents(ItemBuilder builder)
    {
        builder.Add<IItemShape>(new ItemShape(BodyShape));
        var machine = new RasMachine(this, builder.Factory);
        Gameplay.ShabbyItemCondition.AttachTo(builder, () => checked(DefaultUnitValue + machine.UpgradeValue));
        builder.Add<IMachinePowerDraw>(machine); builder.Add<IItemMachine>(machine); builder.Add<IRasMachine>(machine);
        builder.Add<IUnplacedItemContents>(machine.Reserve); builder.Add<IWorkstationAccess>(machine);
        builder.Add<Shop.IItemInventoryPanel>(machine.Panel());
        builder.Add<IAnimalBreedMachine>(machine);
        builder.Add<IAquaticHabitat>(machine);
        builder.Add<IButcherSocket>(machine);
        builder.Add<IInstalledFeedReceiver>(machine);
        builder.Add<IItemContents>(machine);
        builder.Add<IEarlyItemProcessor>(machine);
        builder.AddCheckedProcessor(machine);
        builder.Add<IRechargeableMachine>(machine);
        builder.Add<IItemDropTarget>(machine);
    }
    public HandlerSlot<Func<IGameItem, bool>> GetInputHandler(RasSlotRole role)
    {
        if ((uint)role >= (uint)inputHandlers.Length) throw new ArgumentOutOfRangeException(nameof(role));
        return inputHandlers[(int)role];
    }
}

/// <summary>RAS-specific editing vocabulary stays in gameplay; Core only handles a typed exclusive slot.</summary>
public static class RasContentExtensions
{
    public static void ReplaceHandler(this ContentContext context, RasDefinition machine, RasSlotRole role, Func<IGameItem, bool> handler)
    {
        if (machine == null) throw new ArgumentNullException(nameof(machine));
        context.ReplaceHandler(machine, machine.GetInputHandler(role), handler);
    }
}

/// <summary>Runs the tank owner's stock cycle, including its side-effect-free preview.</summary>
public interface IRasTankCycle
{
    ProcessCheck ProcessTank(bool execute);
}

public interface IRasMachine : IItemMachine
{
    bool HasStock { get; }
    RasSlotsDefinition SlotsDefinition { get; }
    int UnplacedItemCount { get; }
    bool TryTakeUnplacedItem(int index, out IGameItem item);
    int RestoreUnplacedItems();
    int WidthUpgrades { get; }
    int HeightUpgrades { get; }
    int PowerUpgrades { get; }
    int PowerUse { get; }
    bool TryApplySlotsDefinition(RasSlotsDefinition definition);
    bool TrySetUpgradeLevels(int width, int height, int power, long additionalValue = 0);
}

public sealed partial class RasMachine : ItemMachine, IMachinePowerDraw, IRasMachine, IRasTankCycle, IWorkstationAccess, ISocketStorage, IItemDocumentStateComponent, IAquaticHabitatConditions, IButcherSocket, IInstalledFeedReceiver, IEarlyItemProcessor, IItemProcessor, IItemDropTarget
{
    public ItemDropHandlers OnDropItem { get; }
    private readonly List<Upgrade> upgrades = new();
    protected override bool IsBatterySocket(int index) => index == SlotsDefinition.Index(RasSlotRole.Battery);
    public bool IsSocketSlot(int index) => index >= 0 && index < SlotsDefinition.Tank.Start;
    internal Shop.IItemInventoryPanel Panel() => new FarmPanel(Storage,
            new(FarmPanel.Socket(0), backdrop: FarmPanel.Battery, icon: FarmPanel.Power),
            new(FarmPanel.Socket(1), "mech_hydroponic_label_water", FarmPanel.Tank),
            new(() => SlotsDefinition.FilterCount == 0 ? default : new SlotGrid(2, SlotsDefinition.FilterCount, 1),
                "mech_ras_label_filters", FarmPanel.Filter),
            new(() => FarmPanel.Socket(SlotsDefinition.DispenserIndex), "mech_ras_label_dispenser", FarmPanel.Dispenser),
            new(() => SlotsDefinition.Tank, "mech_ras_label_tank"),
            new(() => FarmPanel.Socket(SlotsDefinition.ButcherIndex), "mech_auto_butcher_label_slot", FarmPanel.Butcher));

    public int FindInput(IGameItem item) => WorkstationSlots.FindInput(this, item);
    public int NextExport() => WorkstationSlots.NextExport(Storage, SlotsDefinition.Tank);
    private readonly IItemFactory factory;
    internal IUnplacedItemContents Reserve => unplaced;
    private readonly PendingSlotItems<(RasSlotRole Role, int X, int Y)> unplaced = new();
    private bool restoringUnplaced;
    private int stockRevision = -1;
    private bool stockPresent;
    public bool HasStock
    {
        get
        {
            if (stockRevision == Storage.Version) return stockPresent;
            stockPresent = false;
            foreach (var placement in Storage.Contents)
                if (placement.IsGrid && SlotsDefinition.Tank.ContainsIndex(placement.OriginIndex) && placement.Item.TryGet<IAquaticStock>(out _))
                { stockPresent = true; break; }
            stockRevision = Storage.Version;
            return stockPresent;
        }
    }
    private RasDefinition Ras => (RasDefinition)Definition;
    public RasSlotsDefinition SlotsDefinition { get; private set; }
    public int UnplacedItemCount => unplaced.Count;
    int IButcherSocket.ButcherIndex => SlotsDefinition.ButcherIndex;
    StockHabitat IButcherSocket.Habitat => StockHabitat.Water;
    IFeedReceiver IInstalledFeedReceiver.FeedReceiver => GetSlot(SlotsDefinition.DispenserIndex).Item?.TryGet<IFeedReceiver>(out var receiver) == true ? receiver : null;
    public int WidthUpgrades { get; private set; }
    public int HeightUpgrades { get; private set; }
    public int PowerUpgrades { get; private set; }
    internal long UpgradeValue { get; private set; }
    public int PowerDraw => PowerUse;
    public int PowerUse => (int)Math.Clamp(Ras.BasePowerUse + (decimal)WidthUpgrades * Ras.WidthPowerIncrease +
        (decimal)HeightUpgrades * Ras.HeightPowerIncrease - (decimal)PowerUpgrades * Ras.PowerReduction, 1, int.MaxValue);
    public override string StateKey => "probablystolen::component/ras";
    public override int SchemaVersion => 1;
    public RasMachine(RasDefinition definition, IItemFactory factory) : this(definition, factory, definition.InitialSlots()) { }
    private RasMachine(RasDefinition definition, IItemFactory factory, RasSlotsDefinition slots) : base(definition, slots.CreateSlots(), observeContents: true)
    {
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        SlotsDefinition = slots;
        OnDropItem = new ItemDropHandlers(this, TryDropItem, AcceptsDropItem);
    }
    private bool AcceptsDropItem(IGameItem dropped) =>
        UpgradableDrop.Accepts(Owner, dropped, upgrades) || TransferTankLiquid(dropped, ItemDropPhase.Preview);
    private bool TryDropItem(IGameItem dropped) =>
        UpgradableDrop.TryApply(Owner, dropped, upgrades) || TransferTankLiquid(dropped, ItemDropPhase.Use);
    // The machine exterior provides a shortcut for pouring vessels and drawing with a dropper.
    // Inspection, labelling and other uses target the installed tank directly.
    private bool TransferTankLiquid(IGameItem vessel, ItemDropPhase phase) =>
        vessel.TryGet<Chemistry.ILiquidContainer>(out _) &&
        GetSlot(1).Item?.TryGet<Chemistry.ILiquidPourTarget>(out var receiver) == true &&
        receiver.OnDropItem.Invoke(vessel, phase) == ItemDropResult.Accept;
    public override bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null)
    {
        if (!Accepts(item, index, out var role, out int x, out int y)) return false;
        if (role != RasSlotRole.Tank) return CompleteInsertion(index, Storage.TryPutSingle(item, index, SlotUsable));
        int candidate = rotation ?? item.Shape.Rotation;
        return Storage.TryPutGrid(item, SlotsDefinition.Tank, x, y, candidate, SlotUsable);
    }
    public override bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null)
    {
        if (!Accepts(item, index, out var role, out int x, out int y)) return false;
        if (role != RasSlotRole.Tank) return Storage.CanPutSingle(item, index, SlotUsable);
        int candidate = rotation ?? item.Shape.Rotation;
        return Storage.CanPutGrid(item, SlotsDefinition.Tank, x, y, candidate, SlotUsable);
    }
    private bool Accepts(IGameItem item, int index, out RasSlotRole role, out int x, out int y)
    {
        role = default; x = y = 0;
        if (Owner == null || Owner.Lifecycle != ItemLifecycle.Alive || item?.Lifecycle != ItemLifecycle.Alive || ReferenceEquals(item, Owner) || (uint)index >= (uint)SlotCount) return false;
        role = SlotsDefinition.Locate(index, out x, out y);
        return Ras.GetInputHandler(role).Value(item);
    }
    protected override bool CanExport(int index, string side) => index != 1;

    /// <summary>Transfers ownership of an intact item whose saved position could not be restored.</summary>
    public bool TryTakeUnplacedItem(int index, out IGameItem item)
    {
        RequireRuntimeMutation();
        item = null;
        if (restoringUnplaced || Owner?.Lifecycle != ItemLifecycle.Alive || !unplaced.TryTake(index, out item)) return false;
        MarkDataChanged();
        return true;
    }

    /// <summary>Call after a completed item move to retry saved positions for this machine's unplaced items.</summary>
    public int RestoreUnplacedItems()
    {
        if (Owner?.Lifecycle != ItemLifecycle.Alive) return 0;
        RequireRuntimeMutation();
        return RecoverUnplaced();
    }

    private int RecoverUnplaced()
    {
        if (unplaced.Count == 0 || restoringUnplaced) return 0;
        int before = unplaced.Count;
        restoringUnplaced = true;
        try { unplaced.Retry((p, item) => TryRestorePlacement(p.Role, p.X, p.Y, item)); }
        finally { restoringUnplaced = false; }
        return before - unplaced.Count;
    }

    public bool TryApplySlotsDefinition(RasSlotsDefinition definition)
    {
        RequireRuntimeMutation();
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        if (Owner != null && Owner.Lifecycle == ItemLifecycle.Destroyed) return false;
        var mapping = new int[SlotCount];
        for (int i = 0; i < mapping.Length; i++)
        {
            var role = SlotsDefinition.Locate(i, out int x, out int y);
            mapping[i] = definition.Index(role, x, y);
        }
        var next = new ISlotBase[definition.Count];
        for (int i = 0; i < mapping.Length; i++) if (mapping[i] >= 0) next[mapping[i]] = Storage.GetSlot(i);
        for (int i = 0; i < next.Length; i++) if (next[i] == null) next[i] = new BasicSlot();
        if (!Storage.Reconfigure(next, mapping, _ => definition.Tank)) return false;
        SlotsDefinition = definition;
        MarkDataChanged();
        return true;
    }

    public bool TrySetUpgradeLevels(int width, int height, int power, long additionalValue = 0)
    {
        RequireRuntimeMutation();
        if (width < 0 || height < 0 || power < 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (additionalValue < 0 || additionalValue > long.MaxValue - UpgradeValue ||
            (decimal)Definition.DefaultUnitValue + UpgradeValue + additionalValue > long.MaxValue) return false;
        if (Owner != null && Owner.Lifecycle == ItemLifecycle.Destroyed) return false;
        int oldWidth = WidthUpgrades, oldHeight = HeightUpgrades;
        if (width == oldWidth && height == oldHeight)
        {
            if (PowerUpgrades != power)
            {
                PowerUpgrades = power;
                UpgradeValue += additionalValue;
                MarkDataChanged();
            }
            return true;
        }
        long columns = SlotsDefinition.Tank.Width + (long)(width - oldWidth) * Ras.WidthPerUpgrade;
        long rows = SlotsDefinition.Tank.Height + (long)(height - oldHeight) * Ras.HeightPerUpgrade;
        if (columns <= 0 || rows <= 0 || columns > (int.MaxValue - SlotsDefinition.Tank.Start) / rows) return false;
        var next = new RasSlotsDefinition(SlotsDefinition.FilterCount, (int)columns, (int)rows);
        if (!TryApplySlotsDefinition(next)) return false;
        WidthUpgrades = width; HeightUpgrades = height; PowerUpgrades = power;
        UpgradeValue += additionalValue;
        MarkDataChanged();
        return true;
    }

    public override JObject SaveData() => SaveData(factory);
    public JObject SaveData(IItemFactory operationFactory)
    {
        var contents = new JArray();
        foreach (var placement in Storage.Contents)
        {
            var role = SlotsDefinition.Locate(placement.OriginIndex, out int x, out int y);
            contents.Add(SavePlacement(role, x, y, placement.Item, operationFactory));
        }
        foreach (var (p, item) in unplaced.Entries)
            contents.Add(SavePlacement(p.Role, p.X, p.Y, item, operationFactory));
        return new JObject {
            ["widthUpgrades"] = WidthUpgrades, ["heightUpgrades"] = HeightUpgrades, ["powerUpgrades"] = PowerUpgrades,
            ["slots"] = new JObject { ["filters"] = SlotsDefinition.FilterCount, ["width"] = SlotsDefinition.Tank.Width, ["height"] = SlotsDefinition.Tank.Height },
            ["contents"] = contents, ["upgradeValue"] = UpgradeValue
        };
    }

    private static JObject SavePlacement(RasSlotRole role, int x, int y, IGameItem item, IItemFactory operationFactory) =>
        new JObject { ["role"] = role.ToString(), ["x"] = x, ["y"] = y, ["item"] = operationFactory.Save(item) };

    public override void ReadData(JObject data, int schemaVersion) => ReadData(data, schemaVersion, factory);
    public void ReadData(JObject data, int schemaVersion, IItemFactory operationFactory)
    {
        RequireRuntimeMutation();
        if (restoringUnplaced) throw new InvalidOperationException("Cannot replace RAS contents during placement recovery.");
        if (schemaVersion != SchemaVersion || !(data?["slots"] is JObject slots) || !(data["contents"] is JArray contents))
            throw new ArgumentException("Invalid RAS snapshot.", nameof(data));
        int width = ReadInt(data, "widthUpgrades"), height = ReadInt(data, "heightUpgrades"), power = ReadInt(data, "powerUpgrades");
        long value = data.Value<long>("upgradeValue");
        if (width < 0 || height < 0 || power < 0 || value < 0 || (decimal)Definition.DefaultUnitValue + value > long.MaxValue)
            throw new ArgumentException("Invalid upgrade state.", nameof(data));
        var restoredDefinition = new RasSlotsDefinition(ReadInt(slots, "filters"), ReadInt(slots, "width"), ReadInt(slots, "height"));
        unplaced.Restore(contents, token =>
        {
            if (!(token is JObject entry) || entry["role"]?.Type != JTokenType.String || !(entry["item"] is JObject child))
                throw new ArgumentException("Invalid RAS placement.", nameof(data));
            var role = entry.Value<string>("role") switch {
                "Battery" => RasSlotRole.Battery, "WaterTank" => RasSlotRole.WaterTank, "Filter" => RasSlotRole.Filter,
                "Dispenser" => RasSlotRole.Dispenser, "Butcher" => RasSlotRole.Butcher, "Tank" => RasSlotRole.Tank,
                _ => throw new ArgumentException("Unknown RAS slot role.", nameof(data))
            };
            return ((role, ReadInt(entry, "x"), ReadInt(entry, "y")), operationFactory.Restore(child));
        }, () =>
        {

            var slotsForRestore = restoredDefinition.CreateSlots();
            var clearMapping = new int[SlotCount];
            Array.Fill(clearMapping, -1);
            Storage.DestroyContents();
            Storage.Reconfigure(slotsForRestore, clearMapping);
            SlotsDefinition = restoredDefinition;
            WidthUpgrades = width; HeightUpgrades = height; PowerUpgrades = power;
            UpgradeValue = value;
        });
        if (Owner?.Lifecycle == ItemLifecycle.Alive) Storage.Start();
        RecoverUnplaced();
        MarkDataChanged();
    }

    private static int ReadInt(JObject data, string name) => data[name]?.Type == JTokenType.Integer ? data.Value<int>(name) :
        throw new ArgumentException("Expected an integer for RAS field " + name + ".", nameof(data));

    private bool TryRestorePlacement(RasSlotRole role, int x, int y, IGameItem item)
    {
        if (role != RasSlotRole.Tank) return Storage.TryPutSingle(item, SlotsDefinition.Index(role, x, y), SlotUsable);
        return item.Lifecycle == ItemLifecycle.Alive && Storage.TryPutGrid(item, SlotsDefinition.Tank, x, y, item.Shape.Rotation, SlotUsable);
    }

    protected override void OnDestroyed()
    {
        try { base.OnDestroyed(); }
        finally { unplaced.Clear(); }
    }

}
