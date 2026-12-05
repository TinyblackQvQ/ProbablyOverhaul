using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Machines;

public interface IPurifierModule : IItemComponent
{
    int PerformanceBonus { get; }
    int QualityBonus { get; }
}

public sealed class PurifierDefinition : MachineDefinition
{
    public const int BatteryIndex = 0;
    public const int ContainerIndex = 1;
    public const int NoteIndex = 37;
    public static readonly SlotGrid ModuleGrid = new SlotGrid(2, 7, 5);
    internal I18n.TextRef RemovedText, PurityText;
    internal PurifierTreatment Treatment { get; }
    public int PowerUse { get; }
    /// <summary>Read-only rule for the budget and target. Both status previews and actual cycles call it.</summary>
    public HandlerSlot<Func<PurifierCycleInput, PurifierCycleLimits>> TreatmentLimitsHandler { get; }
    public HandlerSlot<Func<IGameItem, bool>> NoteInputHandler { get; }

    public PurifierDefinition(ResourceId id, ShapeGrid shape, Chemical water,
        IEnumerable<PurifierContaminant> contaminants, Func<PurifierCycleInput, PurifierCycleLimits> treatmentLimits,
        Func<IGameItem, bool> acceptsNote = null, int powerUse = 4)
        : base(id, shape)
    {
        if (powerUse < 0) throw new ArgumentOutOfRangeException(nameof(powerUse));
        PowerUse = powerUse;
        Treatment = new PurifierTreatment(water, contaminants);
        TreatmentLimitsHandler = CreateHandler("treatment/limits", treatmentLimits ?? throw new ArgumentNullException(nameof(treatmentLimits)));
        NoteInputHandler = CreateHandler<Func<IGameItem, bool>>("input/note", acceptsNote ?? (_ => false));
    }

    internal static ISlotBase[] BuildSlots()
    {
        var slots = new ISlotBase[NoteIndex + 1];
        slots[BatteryIndex] = new BasicSlot();
        slots[ContainerIndex] = new BasicSlot();
        slots[NoteIndex] = new BasicSlot();
        for (int i = 0; i < ModuleGrid.Width * ModuleGrid.Height; i++)
            slots[ModuleGrid.Start + i] = new BasicSlot();
        return slots;
    }

    protected override void AssembleComponents(ItemBuilder builder)
    {
        var machine = new PurifierMachine(this, builder.Factory);
        builder.Add<IItemShape>(new ItemShape(BodyShape));
        machine.BindModuleBay(builder, ModuleGrid);
        builder.Add<IMachinePowerDraw>(machine); builder.Add<IItemMachine>(machine);
        builder.Add<IWorkstationAccess>(machine);
        builder.Add<IItemContents>(machine);
        builder.Add<IRechargeableMachine>(machine);
        builder.Add<IPurifierMachine>(machine);
        builder.Add<IUnplacedItemContents>(machine.Reserve);
        builder.Add<Shop.IItemInventoryPanel>(machine.CreatePanel());
        builder.AddCheckedProcessor(machine);
        builder.Add<ITurboBoostTarget>(machine);
    }
}

public interface IPurifierMachine : IItemMachine
{
    int LastRemovedMicroliters { get; }
    int UnplacedItemCount { get; }
    int RunNightlyCycle();
    bool TryTakeUnplacedItem(int index, out IGameItem item);
}

/// <summary>Owns the purifier's equipment, contained liquid and last completed treatment result.</summary>
public sealed class PurifierMachine : ItemMachine, IMachinePowerDraw, IModuleBreakdownReceiver, IPurifierMachine, IWorkstationAccess, ISocketStorage, IItemDocumentStateComponent, ICheckedItemProcessor, ITurboBoostTarget, IRechargeableMachine, IItemInfoProvider
{
    bool IModuleBreakdownReceiver.TryReplaceModule(IGameItem installed, IGameItem product) =>
        Storage.TryGetPlacement(installed, out var position) && PurifierDefinition.ModuleGrid.ContainsIndex(position.OriginIndex) &&
        Accepts(product, position.OriginIndex) && Storage.TryReplaceGridItem(installed, product);

    private static readonly Shop.ShopSpriteReference BottleBackdrop = new("Items/water_container4", "xl");
    internal Shop.IItemInventoryPanel CreatePanel() => new MachineServicePanel(() => Storage, PurifierDefinition.ModuleGrid,
        new(PurifierDefinition.ContainerIndex,1,1), PurifierDefinition.NoteIndex, "mech_purifier_label_container", BottleBackdrop);
    public bool IsSocketSlot(int index) => index is PurifierDefinition.BatteryIndex or PurifierDefinition.ContainerIndex or PurifierDefinition.NoteIndex;

    private MachineStatusText statusInfo;
    private QuantityTooltip removedRow, purityRow;
    private long nextLimitCheck;
    private int limitVersion, maximumPurity;
    public static ItemInfo BuildDefaultInfo(PurifierMachine machine) => machine.statusInfo.Build(machine.Owner, machine);
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
    var item = context.Item;
        if (purifier.PurityText == null) return;
        if (LastRemovedMicroliters != 0)
            output.Add(removedRow.Get(purifier.RemovedText, LastRemovedMicroliters / 1000m, "0.#"));
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        int version = item.Components.InformationVersion;
        if (nextLimitCheck == 0 || limitVersion != version || now >= nextLimitCheck)
        {
            var stats = ModuleBonuses();
            var sample = GetSlot(PurifierDefinition.ContainerIndex).Item?.Get<ILiquidContainer>().Contents;
            maximumPurity = purifier.Treatment.Limits(sample, stats.Performance, stats.Quality,
                purifier.TreatmentLimitsHandler.Value).MaximumPurityBasisPoints;
            limitVersion = version;
            nextLimitCheck = now + System.Diagnostics.Stopwatch.Frequency;
        }
        output.Add(purityRow.Get(purifier.PurityText, maximumPurity / 100m, "0.##"));
    }

    public void Recharge(int amount) => PowerCharging.ChargeBattery(GetSlot(PurifierDefinition.BatteryIndex).Item, amount);
    public int PowerDraw => purifier.PowerUse;
    private readonly PurifierDefinition purifier;
    private readonly IItemFactory factory;
    internal IUnplacedItemContents Reserve => unplaced;
    private readonly PendingSlotItems<int> unplaced = new();
    private bool changing;

    public int LastRemovedMicroliters { get; private set; }
    public int UnplacedItemCount => unplaced.Count;
    public override string StateKey => "probablystolen::component/purifier";
    public override int SchemaVersion => 2;

    public int FindInput(IGameItem item) => WorkstationSlots.FindInput(this, item);
    public int NextExport()
    {
        if (GetSlot(PurifierDefinition.ContainerIndex).Item != null) return PurifierDefinition.ContainerIndex;
        foreach (var placement in Storage.Contents) return placement.MainIndex;
        return -1;
    }

    internal PurifierMachine(PurifierDefinition definition, IItemFactory factory)
        : base(definition, PurifierDefinition.BuildSlots())
    {
        purifier = definition;
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
    }

    protected override bool CanExport(int index, string side) =>
        base.CanExport(index,side) && (!PurifierDefinition.ModuleGrid.ContainsIndex(index) || CanRemoveInstalledModule(index));
    public override bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null)
    {
        if (changing || Owner?.Lifecycle != ItemLifecycle.Alive || !Accepts(item, index)) return false;
        if (!PurifierDefinition.ModuleGrid.ContainsIndex(index)) return Storage.CanPutSingle(item, index);
        var grid = PurifierDefinition.ModuleGrid;
        var shape = item.Shape;
        int offset = index - grid.Start;
        return Storage.CanPutGrid(item, grid, offset % grid.Width, offset / grid.Width, rotation ?? shape.Rotation, SlotUsable);
    }

    public override bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null)
    {
        RequireRuntimeMutation();
        if (changing || Owner?.Lifecycle != ItemLifecycle.Alive) return false;
        changing = true;
        try
        {
            if (!CompleteInsertion(index, Place(item, index, rotation))) return false;
            RecoverUnplaced();
            return true;
        }
        finally { changing = false; }
    }

    public override bool TryExportItem(int index, out IGameItem item, string side = null)
    {
        item = null;
        if (changing) return false;
        changing = true;
        try
        {
            if (!base.TryExportItem(index, out item, side)) return false;
            RecoverUnplaced();
            return true;
        }
        finally { changing = false; }
    }

    protected override bool IsBatterySocket(int index) => index == PurifierDefinition.BatteryIndex;
    private bool Accepts(IGameItem item, int index)
    {
        if (item == null || ReferenceEquals(item, Owner) || item.Lifecycle != ItemLifecycle.Alive ||
            Storage.TryGetPlacement(item, out var before) && !CanExport(before.MainIndex,null)) return false;
        return index switch
        {
            PurifierDefinition.BatteryIndex => item.TryGet<IItemPower>(out _),
            PurifierDefinition.ContainerIndex => item.TryGet<ILiquidContainer>(out var liquid) &&
                purifier.Treatment.Accepts(liquid.Contents),
            PurifierDefinition.NoteIndex => purifier.NoteInputHandler.Value(item),
            _ => PurifierDefinition.ModuleGrid.ContainsIndex(index) && (item.TryGet<IMachineModule>(out _) || item.TryGet<IPurifierModule>(out _))
        };
    }

    private bool Place(IGameItem item, int index, int? rotation = null)
    {
        if (!Accepts(item, index)) return false;
        var grid = PurifierDefinition.ModuleGrid;
        if (!grid.ContainsIndex(index)) return Storage.TryPutSingle(item, index);
        var shape = item.Shape;
        int offset = index - grid.Start;
        return Storage.TryPutGrid(item, grid, offset % grid.Width, offset / grid.Width, rotation ?? shape.Rotation, SlotUsable);
    }

    public int RunNightlyCycle() => TryProcess(ItemProcessTrigger.Overnight).CanRun ? LastRemovedMicroliters : 0;
    bool IItemProcessor.ProcessOnce(ItemProcessTrigger trigger) => TryProcess(trigger).CanRun;
    public ProcessCheck CheckProcess(ItemProcessTrigger trigger) => EvaluateCycle(trigger, execute: false);
    public ProcessCheck TryProcess(ItemProcessTrigger trigger) => EvaluateCycle(trigger, execute: true);

    /// <summary>One treatment. Power is drawn only for an actual conversion.</summary>
    private ProcessCheck EvaluateCycle(ItemProcessTrigger trigger, bool execute)
    {
        RequireRuntimeMutation();
        if (Owner?.Lifecycle != ItemLifecycle.Alive) return ProcessCheck.Blocked("The purifier is unavailable.");
        if (changing) return ProcessCheck.Blocked("The purifier is busy.");
        changing = true;
        bool usedModules = false;
        try
        {
            if (execute && trigger == ItemProcessTrigger.Overnight && LastRemovedMicroliters != 0)
            {
                LastRemovedMicroliters = 0;
                MarkDataChanged();
            }
            var battery = GetSlot(PurifierDefinition.BatteryIndex).Item;
            var bottle = GetSlot(PurifierDefinition.ContainerIndex).Item;
            if (battery?.TryGet<IItemPower>(out var power) != true) return ProcessCheck.Blocked("Install a power source.");
            if (bottle?.TryGet<ILiquidContainer>(out var liquid) != true) return ProcessCheck.Blocked("Insert a liquid container.");
            if (!power.CanSupply(purifier.PowerUse)) return ProcessCheck.Blocked("The power source has insufficient charge.");

            var (performance, quality) = ModuleBonuses();
            var check = purifier.Treatment.Evaluate(liquid.Contents, performance, quality, purifier.TreatmentLimitsHandler.Value,
                execute, out var next, out int removed);
            if (!execute || !check.CanRun) return check;
            bool supplied = true;
            if (!liquid.SetContents(next, () => supplied = power.TrySupply(purifier.PowerUse)))
                return ProcessCheck.Blocked(supplied ? "The container declined treatment." : "The power source could not deliver the required charge.");
            usedModules = true;
            LastRemovedMicroliters = removed;
            MarkDataChanged();
            return check;
        }
        finally { changing = false; if (usedModules) ModuleAffixes.AfterRun(Storage,PurifierDefinition.ModuleGrid); }
    }

    private (long Performance, long Quality) ModuleBonuses()
    {
        long performance = 0, quality = 0;
        foreach (var placement in Storage.Contents)
        {
            if (!PurifierDefinition.ModuleGrid.ContainsIndex(placement.OriginIndex)) continue;
            if (placement.Item.TryGet<IMachineModule>(out var universal))
            {
                var stats = universal.Contribution;
                performance += stats.Performance; quality += stats.Quality;
            }
            else if (placement.Item.TryGet<IPurifierModule>(out var module))
            {
                performance += module.PerformanceBonus; quality += module.QualityBonus;
            }
        }
        return (performance, quality);
    }

    public bool TryTakeUnplacedItem(int index, out IGameItem item)
    {
        RequireRuntimeMutation();
        item = null;
        if (changing || Owner?.Lifecycle != ItemLifecycle.Alive || !unplaced.TryTake(index, out item)) return false;
        MarkDataChanged();
        return true;
    }

    private void RecoverUnplaced() => unplaced.Retry((slot, item) => Place(item, slot));

    public override JObject SaveData() => SaveData(factory);

    public JObject SaveData(IItemFactory operationFactory)
    {
        var contents = new JArray();
        foreach (var placement in Storage.Contents)
            contents.Add(SavePlacement(placement.OriginIndex, placement.Item, operationFactory));
        foreach (var entry in unplaced.Entries)
            contents.Add(SavePlacement(entry.Position, entry.Item, operationFactory));
        var data = new JObject { ["lastRemoved"] = LastRemovedMicroliters, ["contents"] = contents };
        ModuleBay.Save(data);
        return data;
    }

    private static JObject SavePlacement(int slot, IGameItem item, IItemFactory operationFactory) =>
        new JObject { ["slot"] = slot, ["item"] = operationFactory.Save(item) };

    public override void ReadData(JObject data, int schemaVersion) => ReadData(data, schemaVersion, factory);

    public void ReadData(JObject data, int schemaVersion, IItemFactory operationFactory)
    {
        RequireRuntimeMutation();
        if (changing) throw new InvalidOperationException("Finish the current purifier operation before restoring its state.");
        if (schemaVersion != SchemaVersion || data?["lastRemoved"]?.Type != JTokenType.Integer ||
            !(data["contents"] is JArray contents))
            throw new ArgumentException("Invalid purifier snapshot.", nameof(data));
        int level = MachineModuleBay.Read(data);
        int lastRemoved = data.Value<int>("lastRemoved");
        if (lastRemoved < 0) throw new ArgumentException("Invalid last purifier removal.", nameof(data));

        changing = true;
        try
        {
            unplaced.Restore(contents, entry =>
            {
                if (!(entry is JObject record) || record["slot"]?.Type != JTokenType.Integer ||
                    !(record["item"] is JObject child))
                    throw new ArgumentException("Invalid saved purifier slot.", nameof(data));
                int slot = record.Value<int>("slot");
                return (slot, operationFactory.Restore(child));
            }, Storage.DestroyContents);
            if (Owner?.Lifecycle == ItemLifecycle.Alive) Storage.Start();
            ModuleBay.Restore(level);
            LastRemovedMicroliters = lastRemoved;
            MarkDataChanged();
            RecoverUnplaced();
        }
        finally { changing = false; }
    }

    protected override void OnDestroyed()
    {
        try { base.OnDestroyed(); }
        finally { unplaced.Clear(); }
    }
}
