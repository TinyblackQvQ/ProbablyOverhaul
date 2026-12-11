using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Purifier;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Machines;

public interface IPurifierModule : IItemComponent
{
    int PerformanceBonus { get; }
    int QualityBonus { get; }
}

public sealed class PurifierCycleContext
{
    public IPurifierMachine Machine { get; }
    public IGameItem Owner => (Machine as IItemOwnedComponent)?.Owner;
    public ItemProcessTrigger Trigger { get; }
    public bool Execute { get; }
    public long PerformanceBonus { get; set; }
    public long QualityBonus { get; set; }
    public int RemovedMicroliters { get; set; }
    /// <summary>Per-chemical volume delta (microlitres removed) populated after a successful treatment cycle.</summary>
    public IReadOnlyDictionary<ResourceId, int> RemovedByChemical { get; set; }

    internal PurifierCycleContext(IPurifierMachine machine, ItemProcessTrigger trigger, bool execute, long performanceBonus, long qualityBonus)
    {
        Machine = machine;
        Trigger = trigger;
        Execute = execute;
        PerformanceBonus = performanceBonus;
        QualityBonus = qualityBonus;
    }
}

public sealed class PurifierDefinition : MachineDefinition
{
    public const int BatteryIndex = 0;
    public const int ContainerIndex = 1;
    public const int NoteIndex = 37;
    public static readonly SlotGrid ModuleGrid = new SlotGrid(2, 7, 5);
    public static readonly SlotGrid PelletGrid = new SlotGrid(38, 6, 4);
    internal I18n.TextRef RemovedText, PurityText;
    private readonly List<PurifierContaminant> contaminants = new();
    private PurifierRemovalMode removalMode;
    private PurifierTreatment treatment;
    private bool assembled;
    public Chemical Water { get; }
    public IReadOnlyList<PurifierContaminant> Contaminants => contaminants;
    public PurifierRemovalMode RemovalMode
    {
        get => removalMode;
        set
        {
            RequireEditableContaminants();
            if (removalMode == value) return;
            removalMode = value;
            treatment = null;
        }
    }
    public PurifierTreatment Treatment => treatment ??= new PurifierTreatment(Water, contaminants, removalMode);
    public int PowerUse { get; }
    /// <summary>Read-only rule for the budget and target. Both status previews and actual cycles call it.</summary>
    public HandlerSlot<Func<PurifierCycleInput, PurifierCycleLimits>> TreatmentLimitsHandler { get; }
    public HandlerSlot<Func<IGameItem, bool>> NoteInputHandler { get; }
    public HandlerSlot<Func<IGameItem, int, bool>> AcceptsInputHandler { get; }
    public HandlerSlot<Func<PurifierCycleContext, ProcessCheck>> ProcessCycleHandler { get; }

    public PurifierDefinition(ResourceId id, ShapeGrid shape, Chemical water,
        IEnumerable<PurifierContaminant> contaminants, Func<PurifierCycleInput, PurifierCycleLimits> treatmentLimits,
        Func<IGameItem, bool> acceptsNote = null, int powerUse = 4,
        PurifierRemovalMode removalMode = PurifierRemovalMode.Proportional)
        : base(id, shape)
    {
        if (powerUse < 0) throw new ArgumentOutOfRangeException(nameof(powerUse));
        Water = water ?? throw new ArgumentNullException(nameof(water));
        PowerUse = powerUse;
        this.removalMode = removalMode;
        SetContaminants(contaminants ?? throw new ArgumentNullException(nameof(contaminants)));
        TreatmentLimitsHandler = CreateHandler("treatment/limits", treatmentLimits ?? throw new ArgumentNullException(nameof(treatmentLimits)));
        NoteInputHandler = CreateHandler<Func<IGameItem, bool>>("input/note", acceptsNote ?? (_ => false));
        AcceptsInputHandler = CreateHandler<Func<IGameItem, int, bool>>("input/accepts", DefaultAcceptsInput);
        ProcessCycleHandler = CreateHandler<Func<PurifierCycleContext, ProcessCheck>>("process/cycle", RunDefaultCycle);
    }

    public void AddContaminant(PurifierContaminant contaminant)
    {
        RequireEditableContaminants();
        if (contaminant.Chemical == null || ReferenceEquals(contaminant.Chemical, Water) || !Water.Catalog.Contains(contaminant.Chemical))
            throw new ArgumentException("Purifier policy requires non-water chemicals from the water catalog.", nameof(contaminant));
        RemoveContaminant(contaminant.Chemical);
        contaminants.Add(contaminant);
        treatment = null;
    }

    public bool RemoveContaminant(Chemical chemical)
    {
        RequireEditableContaminants();
        if (chemical == null) return false;
        for (int i = 0; i < contaminants.Count; i++)
        {
            if (!ReferenceEquals(contaminants[i].Chemical, chemical)) continue;
            contaminants.RemoveAt(i);
            treatment = null;
            return true;
        }
        return false;
    }

    public void ClearContaminants()
    {
        RequireEditableContaminants();
        contaminants.Clear();
        treatment = null;
    }

    public void SetContaminants(IEnumerable<PurifierContaminant> items)
    {
        if (items == null) throw new ArgumentNullException(nameof(items));
        RequireEditableContaminants();
        contaminants.Clear();
        var probe = new List<PurifierContaminant>(items);
        _ = new PurifierTreatment(Water, probe);
        contaminants.AddRange(probe);
        treatment = null;
    }

    private void RequireEditableContaminants()
    {
        if (assembled) throw new InvalidOperationException("Edit purifier contaminants before machine instantiation.");
    }

    private bool DefaultAcceptsInput(IGameItem item, int index) => index switch
    {
        BatteryIndex => item.TryGet<IItemPower>(out _),
        ContainerIndex => item.TryGet<ILiquidContainer>(out var liquid) && Treatment.Accepts(liquid.Contents),
        NoteIndex => NoteInputHandler.Value(item),
        _ => ModuleGrid.ContainsIndex(index) && (item.TryGet<IMachineModule>(out _) || item.TryGet<IPurifierModule>(out _))
    };

    private static ProcessCheck RunDefaultCycle(PurifierCycleContext context) =>
        ((PurifierMachine)context.Machine).ExecuteTreatment(context);

    internal static ISlotBase[] BuildSlots()
    {
        var slots = new ISlotBase[PelletGrid.Start + PelletGrid.Width * PelletGrid.Height];
        slots[BatteryIndex] = new BasicSlot();
        slots[ContainerIndex] = new BasicSlot();
        slots[NoteIndex] = new BasicSlot();
        for (int i = 0; i < ModuleGrid.Width * ModuleGrid.Height; i++)
            slots[ModuleGrid.Start + i] = new BasicSlot();
        for (int i = 0; i < PelletGrid.Width * PelletGrid.Height; i++)
            slots[PelletGrid.Start + i] = new BasicSlot();
        return slots;
    }

    protected override void AssembleComponents(ItemBuilder builder)
    {
        assembled = true;
        var machine = new PurifierMachine(this, builder.Factory);
        builder.Add<IItemShape>(new ItemShape(BodyShape));
        machine.BindModuleBay(builder, ModuleGrid);
        builder.Add<IMachinePowerDraw>(machine); builder.Add<IItemMachine>(machine);
        builder.Add<IWorkstationAccess>(machine);
        builder.Add<IItemContents>(machine);
        builder.Add<IRechargeableMachine>(machine);
        builder.Add<IPurifierMachine>(machine);
        builder.Add<IUnplacedItemContents>(machine.Reserve);
        var panel = machine.CreatePanel();
        builder.Add<Shop.IItemInventoryPanel>(panel);
        if (panel is IMachineSectionLayout layout) builder.Add<IMachineSectionLayout>(layout);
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
public class PurifierMachine : ItemMachine, IMachinePowerDraw, IModuleBreakdownReceiver, IPurifierByproductHost, IWorkstationAccess, ISocketStorage, IItemDocumentStateComponent, IItemStateReadComplete, ICheckedItemProcessor, ITurboBoostTarget, IRechargeableMachine, IItemInfoProvider
{
    bool IModuleBreakdownReceiver.TryReplaceModule(IGameItem installed, IGameItem product) =>
        Storage.TryGetPlacement(installed, out var position) && PurifierDefinition.ModuleGrid.ContainsIndex(position.OriginIndex) &&
        Accepts(product, position.OriginIndex) && Storage.TryReplaceGridItem(installed, product);

    private static readonly Shop.ShopSpriteReference BottleBackdrop = new("Items/water_container4", "xl");
    internal Shop.IItemInventoryPanel CreatePanel() => new PurifierPanel(() => Storage, BottleBackdrop, () => this);
    private List<IPurifierByproductAttachment> byproducts;
    public IEnumerable<IGameItem> ByproductItems
    {
        get
        {
            foreach (var placement in Storage.Contents)
                if (PurifierDefinition.PelletGrid.ContainsIndex(placement.OriginIndex)) yield return placement.Item;
        }
    }
    public IReadOnlyList<IPurifierByproductAttachment> Byproducts => (IReadOnlyList<IPurifierByproductAttachment>)byproducts ?? Array.Empty<IPurifierByproductAttachment>();
    public bool HasActiveByproductTray
    {
        get
        {
            if (byproducts == null) return false;
            for (int i = 0; i < byproducts.Count; i++)
                if (byproducts[i].IsInstalled && byproducts[i].UsesByproductTray) return true;
            return false;
        }
    }
    public void AttachByproduct(IPurifierByproductAttachment attachment)
    {
        if (attachment == null) throw new ArgumentNullException(nameof(attachment));
        byproducts ??= new List<IPurifierByproductAttachment>();
        if (!byproducts.Contains(attachment)) byproducts.Add(attachment);
    }
    public bool TryStoreByproduct(IGameItem item)
    {
        if (item == null || item.Lifecycle != ItemLifecycle.Alive) return false;
        var grid = PurifierDefinition.PelletGrid;
        for (int y = 0; y < grid.Height; y++)
            for (int x = 0; x < grid.Width; x++)
                if (Storage.TryPutGrid(item, grid, x, y, item.Shape.Rotation, SlotUsable))
                    return true;
        if (Owner != null && Shop.OutingStashScope.IsPowerSuppressed(Owner))
            return false;
        if (Owner?.FindHolder<IItemOverflowDestination>() is { } overflow && overflow.TryPlaceOverflow(item))
            return true;
        var holder = Owner != null ? Shop.SalvageContent.ShopHolder(Owner) : null;
        if (holder?.Session != null) { holder.Session.RestoreItem(item); return item.IsHeld(); }
        return false;
    }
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

    public PurifierMachine(PurifierDefinition definition, IItemFactory factory)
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
        var grid = GridForSlot(index);
        if (!grid.HasValue) return Storage.CanPutSingle(item, index);
        var shape = item.Shape;
        int offset = index - grid.Value.Start;
        return Storage.CanPutGrid(item, grid.Value, offset % grid.Value.Width, offset / grid.Value.Width, rotation ?? shape.Rotation, SlotUsable);
    }

    private static SlotGrid? GridForSlot(int index) =>
        PurifierDefinition.ModuleGrid.ContainsIndex(index) ? PurifierDefinition.ModuleGrid :
        PurifierDefinition.PelletGrid.ContainsIndex(index) ? PurifierDefinition.PelletGrid : null;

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
        if (PurifierDefinition.PelletGrid.ContainsIndex(index))
        {
            if (byproducts == null) return false;
            for (int i = 0; i < byproducts.Count; i++)
                if (byproducts[i].AcceptsOutputItem(item)) return true;
            return false;
        }
        return purifier.AcceptsInputHandler.Value(item, index);
    }

    private bool Place(IGameItem item, int index, int? rotation = null)
    {
        if (!Accepts(item, index)) return false;
        var grid = GridForSlot(index);
        if (!grid.HasValue) return Storage.TryPutSingle(item, index);
        var shape = item.Shape;
        int offset = index - grid.Value.Start;
        return Storage.TryPutGrid(item, grid.Value, offset % grid.Value.Width, offset / grid.Value.Width, rotation ?? shape.Rotation, SlotUsable);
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
            if (execute && byproducts != null)
                for (int i = 0; i < byproducts.Count; i++)
                    byproducts[i].OnBeginCycle(this, trigger);
            var (performance, quality) = ModuleBonuses();
            var context = new PurifierCycleContext(this, trigger, execute, performance, quality);
            var check = purifier.ProcessCycleHandler.Value(context);
            if (execute && check.CanRun)
            {
                usedModules = true;
                if (context.RemovedMicroliters != LastRemovedMicroliters)
                {
                    LastRemovedMicroliters = context.RemovedMicroliters;
                    MarkDataChanged();
                }
            }
            return check;
        }
        finally { changing = false; if (usedModules) ModuleAffixes.AfterRun(Storage,PurifierDefinition.ModuleGrid); }
    }

    internal ProcessCheck ExecuteTreatment(PurifierCycleContext context)
    {
        var battery = GetSlot(PurifierDefinition.BatteryIndex).Item;
        var bottle = GetSlot(PurifierDefinition.ContainerIndex).Item;
        if (battery?.TryGet<IItemPower>(out var power) != true) return ProcessCheck.Blocked("Install a power source.");
        if (bottle?.TryGet<ILiquidContainer>(out var liquid) != true) return ProcessCheck.Blocked("Insert a liquid container.");
        if (!power.CanSupply(purifier.PowerUse)) return ProcessCheck.Blocked("The power source has insufficient charge.");

        var beforeLiquid = liquid.Contents;
        var check = purifier.Treatment.Evaluate(beforeLiquid, context.PerformanceBonus, context.QualityBonus,
            purifier.TreatmentLimitsHandler.Value, context.Execute, out var next, out int removed);
        if (!context.Execute || !check.CanRun) return check;
        Dictionary<ResourceId, int> removedByChemical = null;
        if (removed > 0)
        {
            var catalog = beforeLiquid.Catalog;
            for (int i = 0; i < catalog.Count; i++)
            {
                var chemical = catalog.GetAt(i);
                int delta = beforeLiquid.GetAmount(chemical) - next.GetAmount(chemical);
                if (delta > 0) (removedByChemical ??= new Dictionary<ResourceId, int>())[chemical.Id] = delta;
            }
        }
        bool supplied = true;
        if (!liquid.SetContents(next, () => supplied = power.TrySupply(purifier.PowerUse)))
            return ProcessCheck.Blocked(supplied ? "The container declined treatment." : "The power source could not deliver the required charge.");
        context.RemovedMicroliters = removed;
        context.RemovedByChemical = removedByChemical;
        LastRemovedMicroliters = removed;
        if (removedByChemical != null && byproducts != null)
            for (int i = 0; i < byproducts.Count; i++)
                byproducts[i].OnChemicalsRemoved(this, removedByChemical, context.Trigger);
        MarkDataChanged();
        return check;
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

    public void AfterRead()
    {
        if (changing || unplaced.Count == 0) return;
        changing = true;
        try { RecoverUnplaced(); }
        finally { changing = false; }
    }

    protected override void OnDestroyed()
    {
        try { base.OnDestroyed(); }
        finally { unplaced.Clear(); }
    }
}
