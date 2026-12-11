using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using Matter = ProbablyOverhaul.Chemistry.Chemical;

namespace ProbablyOverhaul.Machines;

public sealed class HydroponicDefinition : MachineDefinition
{
    public const int BatterySlot = 0, WaterSlot = 1, SeedSlot = 2, ManualSlot = 92;
    public HandlerSlot<Func<IGameItem, bool>> AcceptManual { get; }
    public static readonly SlotGrid Output = new SlotGrid(3, 9, 6);
    public static readonly SlotGrid Modules = new SlotGrid(57, 7, 5);
    public Matter Water { get; }
    public Matter Mineral { get; }
    public IReadOnlyList<Matter> Contaminants { get; }
    public int PowerUse { get; }
    public int ProcessingSpeed { get; }
    public int HarvestQualityBonus { get; }
    public HandlerSlot<Func<HydroponicCrop, int, int>> HarvestCountHandler { get; }
    public HandlerSlot<Func<HydroponicWaterCycleContext, int>> PrepareWaterCycleHandler { get; }

    public HydroponicDefinition(ResourceId id, ShapeGrid bodyShape, Matter water, Matter mineral,
        IReadOnlyList<Matter> contaminants = null, int powerUse = 8, int processingSpeed = 8, int harvestQualityBonus = 0,
        Func<HydroponicCrop, int, int> harvestCount = null, Func<IGameItem, bool> acceptManual = null,
        Func<HydroponicWaterCycleContext, int> prepareWaterCycle = null)
        : base(id, bodyShape)
    {
        if (water == null) throw new ArgumentNullException(nameof(water));
        if (!water.Catalog.Contains(mineral) || ReferenceEquals(water, mineral)) throw new ArgumentException("Mineral must be distinct from water and in its catalog.", nameof(mineral));
        if (powerUse < 0 || processingSpeed <= 0) throw new ArgumentException("Invalid hydroponic cycle parameters.");
        var copy = new List<Matter>();
        if (contaminants != null)
            foreach (var substance in contaminants)
            {
                if (!water.Catalog.Contains(substance) || ReferenceEquals(substance, water) || ReferenceEquals(substance, mineral) || copy.Contains(substance))
                    throw new ArgumentException("Contaminants must be distinct members of the same catalog.", nameof(contaminants));
                copy.Add(substance);
            }
        AcceptManual = CreateHandler<Func<IGameItem, bool>>("input/manual", acceptManual ?? (_ => false));
        Water = water;
        Mineral = mineral;
        Contaminants = copy.AsReadOnly();
        PowerUse = powerUse;
        ProcessingSpeed = processingSpeed;
        HarvestQualityBonus = harvestQualityBonus;
        HarvestCountHandler = CreateHandler<Func<HydroponicCrop, int, int>>("harvest/count", harvestCount ?? ((crop, _) => crop.HarvestCount));
        PrepareWaterCycleHandler = CreateHandler<Func<HydroponicWaterCycleContext, int>>(
            "cycle/prepare_water", prepareWaterCycle ?? HydroponicWater.PrepareCycle);
    }

    protected override void AssembleComponents(ItemBuilder builder)
    {
        builder.Add<IItemShape>(new ItemShape(BodyShape));
        Gameplay.ShabbyItemCondition.AttachTo(builder);
        var machine = new HydroponicMachine(this, builder.Factory);
        machine.BindModuleBay(builder, Modules);
        builder.Add<IMachinePowerDraw>(machine); builder.Add<IItemMachine>(machine);
        builder.Add<IItemInventoryPanel>(machine.Panel());
        builder.Add<IWorkstationAccess>(machine);
        builder.Add<IItemContents>(machine);
        builder.Add<IRechargeableMachine>(machine);
        builder.Add<IHydroponicMachine>(machine);
        builder.Add<IUnplacedItemContents>(machine.Reserve);
        builder.AddCheckedProcessor(machine);
        builder.Add<ITurboBoostTarget>(machine);
    }
}

public enum HydroponicNightResult { NoSeed, NoPower, NoWater, OutputBlocked, Growing, Harvested, WaterDeclined, NoProgress }

/// <summary>Derived values for the actual installed modules and the current growing seed.</summary>
public interface IHydroponicModuleStatus
{
    long ModuleEfficiency { get; }
    long ModulePerformance { get; }
    long ModuleQuality { get; }
    IItemHydroponicSeed GrowingSeed { get; }
}

public interface IHydroponicMachine : IItemMachine
{
    bool HasGrowingSupplies { get; }
    int ProcessingSpeed { get; }
    HydroponicNightResult AdvanceNight();
    bool TryRemovePlant();
    int UnplacedItemCount { get; }
    bool TryTakeUnplacedItem(int index, out IGameItem item);
    int RestoreUnplacedItems();
}

/// <summary>One cultivation step. Growth, liquids, power, and produced items persist through the normal item factory.</summary>
/// <remarks>
/// A night pass or a turbo activation runs this step on the runtime thread for mounted items. A supplied cycle copies one liquid sample,
/// evaluates the active plant's nutrient steps and declared contaminants, and apportions withdrawal across the sample's catalog.
/// Harvest creation scales with the active crop's yield and searches up to 54 local output cells per item. A custom harvest runs
/// once per ripe cycle with an output maximum declared by its crop. One blocked harvest batch
/// pauses subsequent cycles. Unplaced items are retried on night entry or when the holder exports an item. No frame scan or file I/O.
/// </remarks>
public sealed class HydroponicMachine : ItemMachine, IMachinePowerDraw, IModuleBreakdownReceiver, IHydroponicMachine, IHydroponicModuleStatus, IWorkstationAccess, ISocketStorage, IItemDocumentStateComponent, ICheckedItemProcessor, ITurboBoostTarget, IRechargeableMachine, IItemInfoProvider
{
    bool IModuleBreakdownReceiver.TryReplaceModule(IGameItem installed, IGameItem product) =>
        Storage.TryGetPlacement(installed, out var position) && HydroponicDefinition.Modules.ContainsIndex(position.OriginIndex) &&
        AcceptsInputCapability(product, position.OriginIndex) && Storage.TryReplaceGridItem(installed, product);

    private MachineStatusText statusInfo;
    public static ItemInfo BuildDefaultInfo(HydroponicMachine machine) => machine.statusInfo.Build(machine.Owner, machine);
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        BuildDefaultInfo(this).Write(context.View, output);
        if (GetSeed(out _) is { IsGrowing: true } seed)
            output.Add(new ItemInfoEntry($"{seed.Progress}/{seed.TargetProgress}", seed.Progress, Math.Max(1, seed.TargetProgress),
                null, Presentation.ItemHintStyle.Progress));
    }

    public void Recharge(int amount) => PowerCharging.ChargeBattery(GetSlot(HydroponicDefinition.BatterySlot).Item, amount);
    private const int HarvestOverflow = -1;
    private readonly IItemFactory factory;
    internal IUnplacedItemContents Reserve => waiting;
    private readonly PendingSlotItems<int> waiting = new();
    private bool changing;
    private HydroponicDefinition Hydroponic => (HydroponicDefinition)Definition;
    public override string StateKey => "probablystolen::component/hydroponic";
    public override int SchemaVersion => 1;
    public int UnplacedItemCount => waiting.Count;

    internal HydroponicMachine(HydroponicDefinition definition, IItemFactory factory) : base(definition, CreateSlots(), observeContents: true)
    { this.factory = factory ?? throw new ArgumentNullException(nameof(factory)); }

    protected override bool IsBatterySocket(int index) => index == HydroponicDefinition.BatterySlot;
    public bool IsSocketSlot(int index) => index is >= 0 and <= HydroponicDefinition.SeedSlot or HydroponicDefinition.ManualSlot;
    internal IItemInventoryPanel Panel() => new FarmPanel(Storage,
        new(FarmPanel.Socket(0), backdrop: FarmPanel.Battery, icon: FarmPanel.Power),
        new(HydroponicDefinition.Modules, "mech_hydroponic_label_module"),
        new(FarmPanel.Socket(1), "mech_hydroponic_label_water", new("Items/water_container4", "xl")),
        new(FarmPanel.Socket(2), "mech_hydroponic_label_seed", new("Items/items_hydroponic_plant", "nutrifruit_seed")),
        new(HydroponicDefinition.Output, "mech_hydroponic_label_output"),
        new(FarmPanel.Socket(HydroponicDefinition.ManualSlot), backdrop: FarmPanel.Note, icon: FarmPanel.NoteIcon));

    private static ISlotBase[] CreateSlots()
    {
        var slots = new ISlotBase[HydroponicDefinition.ManualSlot + 1];
        for (int i = 0; i < slots.Length; i++) slots[i] = new BasicSlot();
        return slots;
    }

    private bool ModulePlacement(IGameItem item, int index, int rotation, bool put)
    {
        var grid = HydroponicDefinition.Modules;
        int offset = index - grid.Start;
        return put ? Storage.TryPutGrid(item, grid, offset % grid.Width, offset / grid.Width, rotation, SlotUsable) :
            Storage.CanPutGrid(item, grid, offset % grid.Width, offset / grid.Width, rotation, SlotUsable);
    }
    public override bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null)
    {
        if (changing || !AcceptsInput(item, index) || !CanExport(index, side) ||
            Storage.TryGetPlacement(item, out var old) && !CanExport(old.MainIndex, side)) return false;
        return HydroponicDefinition.Modules.ContainsIndex(index) ?
            ModulePlacement(item, index, rotation ?? item.Shape.Rotation, false) : Storage.CanPutSingle(item, index);
    }

    public override bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null) =>
        CanPutItem(item, index, rotation, side) && CompleteInsertion(index, HydroponicDefinition.Modules.ContainsIndex(index) ?
            ModulePlacement(item, index, rotation ?? item.Shape.Rotation, true) : Storage.TryPutSingle(item, index));

    public int FindInput(IGameItem item)
    {
        for (int i = 0; i <= HydroponicDefinition.SeedSlot; i++) if (CanPutItem(item, i)) return i;
        for (int i = HydroponicDefinition.Modules.Start; i < SlotCount; i++) if (CanPutItem(item, i)) return i;
        return -1;
    }
    public int NextExport()
    {
        int first = -1;
        foreach (var p in Storage.Contents)
        {
            if (!CanExport(p.MainIndex, null)) continue;
            if (HydroponicDefinition.Output.ContainsIndex(p.MainIndex)) return p.MainIndex;
            if (first < 0 || p.MainIndex < first) first = p.MainIndex;
        }
        return first;
    }

    private bool AcceptsInput(IGameItem item, int slot)
    {
        if (item?.Lifecycle != ItemLifecycle.Alive || Owner?.Lifecycle != ItemLifecycle.Alive || item.TryGet<IItemMachine>(out _) ||
            (ReferenceEquals(item, GetSlot(HydroponicDefinition.SeedSlot).Item) && GetSeed(out _)?.IsGrowing == true)) return false;
        return AcceptsInputCapability(item, slot);
    }

    private bool AcceptsInputCapability(IGameItem item, int slot) => slot switch
    {
        HydroponicDefinition.ManualSlot => Hydroponic.AcceptManual.Value(item),
        HydroponicDefinition.BatterySlot => item.TryGet<IItemPower>(out _),
        HydroponicDefinition.WaterSlot => item.TryGet<ILiquidContainer>(out var liquid) && Hydroponic.Water.Catalog == liquid.Contents.Catalog,
        HydroponicDefinition.SeedSlot => item.TryGet<IItemHydroponicSeed>(out _),
        _ when HydroponicDefinition.Modules.ContainsIndex(slot) => item.TryGet<IMachineModule>(out _) || item.TryGet<IHydroponicModule>(out _),
        _ => false
    };

    protected override bool CanExport(int index, string side) =>
        base.CanExport(index,side) && (!HydroponicDefinition.Modules.ContainsIndex(index) || CanRemoveInstalledModule(index)) && !changing && (!(index == HydroponicDefinition.SeedSlot || HydroponicDefinition.Modules.ContainsIndex(index)) || GetSeed(out _)?.IsGrowing != true);

    public override bool TryExportItem(int index, out IGameItem item, string side = null)
    {
        if (!base.TryExportItem(index, out item, side)) return false;
        RestoreUnplacedItems();
        return true;
    }

    public bool HasGrowingSupplies
    {
        get
        {
            var seed = GetSeed(out _);
            if (seed == null || GetComponentFromSlot<ILiquidContainer>(HydroponicDefinition.WaterSlot) is not { } liquid ||
                liquid.Contents.Volume < seed.Crop.WaterPerNight || GetComponentFromSlot<IItemPower>(0) is not { } power) return false;
            return power.CanSupply(RequiredPower(ModuleTotals().Efficiency));
        }
    }
    private (long Efficiency, long Performance, long Quality) ModuleTotals()
    {
        long efficiency = 0, performance = 0, quality = 0;
        foreach (var p in Storage.Contents)
        {
            if (!HydroponicDefinition.Modules.ContainsIndex(p.OriginIndex)) continue;
            if (p.Item.TryGet<IMachineModule>(out var universal))
            {
                var stats = universal.Contribution;
                efficiency += stats.Efficiency; performance += stats.Performance; quality += stats.Quality;
            }
            else if (p.Item.TryGet<IHydroponicModule>(out var module))
            {
                efficiency += module.EfficiencyPercent;
                if (module is IHydroponicPerformanceModule speed) performance += speed.PerformancePercent;
            }
        }
        return (efficiency, performance, quality);
    }
    private int statusRevision = -1;
    private long sampledAt;
    private (long Efficiency, long Performance, long Quality) moduleStatus;
    private (long Efficiency, long Performance, long Quality) ReadModuleStatus()
    {
        int version = Owner.Components.InformationVersion;
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (version != statusRevision || now - sampledAt >= System.Diagnostics.Stopwatch.Frequency)
        {
            moduleStatus = ModuleTotals();
            sampledAt = now;
            statusRevision = version;
        }
        return moduleStatus;
    }
    public long ModuleEfficiency => ReadModuleStatus().Efficiency;
    public long ModulePerformance => ReadModuleStatus().Performance;
    public long ModuleQuality => ReadModuleStatus().Quality;
    public IItemHydroponicSeed GrowingSeed => GetSeed(out _) is { IsGrowing: true } seed ? seed : null;
    public int PowerDraw => RequiredPower(ModuleTotals().Efficiency);
    public int ProcessingSpeed => CalculateSteps(ModuleTotals().Performance);
    private int CalculateSteps(long performance) => (int)Math.Clamp(
        Hydroponic.ProcessingSpeed + decimal.Truncate((decimal)Hydroponic.ProcessingSpeed * performance / 2) / 100, 0, int.MaxValue);
    private int RequiredPower(long efficiency) => (int)Math.Clamp(Hydroponic.PowerUse -
        decimal.Truncate((decimal)Hydroponic.PowerUse * efficiency / 100m), Hydroponic.PowerUse == 0 ? 0 : 1, int.MaxValue);

    private IItemHydroponicSeed GetSeed(out IGameItem item)
    {
        item = GetSlot(HydroponicDefinition.SeedSlot).Item;
        return item != null && item.TryGet<IItemHydroponicSeed>(out var seed) ? seed : null;
    }

    private T GetComponentFromSlot<T>(int index) where T : class, IItemComponent
    {
        var item = GetSlot(index).Item;
        return item != null && item.TryGet<T>(out var component) ? component : null;
    }

    public HydroponicNightResult AdvanceNight()
    {
        if (changing || Owner?.Lifecycle != ItemLifecycle.Alive) throw new InvalidOperationException("Hydroponic cycle is unavailable.");
        EvaluateCycle(ItemProcessTrigger.Overnight, true, out var result);
        return result;
    }
    bool IItemProcessor.ProcessOnce(ItemProcessTrigger trigger) => TryProcess(trigger).CanRun;
    public ProcessCheck CheckProcess(ItemProcessTrigger trigger) => EvaluateCycle(trigger, false, out _);
    public ProcessCheck TryProcess(ItemProcessTrigger trigger) => EvaluateCycle(trigger, true, out _);
    private ProcessCheck EvaluateCycle(ItemProcessTrigger trigger, bool execute, out HydroponicNightResult result)
    {
        result = HydroponicNightResult.NoSeed;
        RequireRuntimeMutation();
        if (Owner?.Lifecycle != ItemLifecycle.Alive) return ProcessCheck.Blocked("The hydroponic machine is unavailable.", "hydro_unavailable");
        if (changing) return ProcessCheck.Blocked("The hydroponic machine is busy.", "hydro_busy");
        changing = true;
        bool usedModules = false;
        try
        {
            if (execute && trigger == ItemProcessTrigger.Overnight) RestoreWaitingCore();
            foreach (var entry in waiting.Entries)
                if (entry.Position == HarvestOverflow)
                {
                    result = HydroponicNightResult.OutputBlocked;
                    return ProcessCheck.Blocked("Make space for the previous harvest. Delivery is retried overnight.", "hydro_output_blocked");
                }
            var seed = GetSeed(out var seedItem);
            if (seed == null) return ProcessCheck.Blocked("Insert a seed.", "hydro_no_seed");
            var power = GetComponentFromSlot<IItemPower>(HydroponicDefinition.BatterySlot);
            var water = GetComponentFromSlot<ILiquidContainer>(HydroponicDefinition.WaterSlot);
            bool hasWater = water != null && water.Contents.Volume >= seed.Crop.WaterPerNight;
            var (efficiency, performance, quality) = ModuleTotals();
            int steps = CalculateSteps(performance);
            if (steps == 0)
            {
                result = HydroponicNightResult.NoProgress;
                return ProcessCheck.Blocked("The installed modules leave no growing speed.", "hydro_no_speed");
            }
            int powerUse = RequiredPower(efficiency);
            if (power == null || !power.CanSupply(powerUse))
            {
                result = HydroponicNightResult.NoPower;
                if (!hasWater) return ProcessCheck.Blocked("Supply both power and water.", "hydro_no_power_water");
                return power == null
                    ? ProcessCheck.Blocked("Install a power source.", "hydro_no_power")
                    : ProcessCheck.Blocked("The power source has insufficient charge.", "hydro_low_power");
            }
            if (!hasWater)
            {
                result = HydroponicNightResult.NoWater;
                return water == null
                    ? ProcessCheck.Blocked("Insert a water container.", "hydro_no_water")
                    : ProcessCheck.Blocked("There is too little water for one growing cycle.", "hydro_low_water");
            }
            if (!execute) return ProcessCheck.Ready();
            result = AdvanceCycle(seedItem, seed, power, water, powerUse, steps,
                (int)Math.Clamp(Hydroponic.HarvestQualityBonus + quality / 2, int.MinValue, int.MaxValue));
            usedModules = result is HydroponicNightResult.Growing or HydroponicNightResult.Harvested;
            return result switch
            {
                HydroponicNightResult.NoPower => ProcessCheck.Blocked("The power source could not deliver the required charge.", "hydro_draw_failed"),
                HydroponicNightResult.WaterDeclined => ProcessCheck.Blocked("The container declined the water withdrawal.", "hydro_water_declined"),
                _ => ProcessCheck.Ready()
            };
        }
        finally { changing = false; if (usedModules) ModuleAffixes.AfterRun(Storage,HydroponicDefinition.Modules); }
    }

    private HydroponicNightResult AdvanceCycle(IGameItem seedItem, IItemHydroponicSeed seed, IItemPower power, ILiquidContainer water, int powerUse, int steps, int quality)
    {
        int progress = seed.Progress + Math.Min(seed.TargetProgress - seed.Progress, steps);
        bool ripe = progress == seed.TargetProgress;
        bool perennial = seed.Crop.Perennial;
        var prepared = new GameLiquid(water.Contents.Catalog);
        prepared.CopyFrom(water.Contents);
        int health = Hydroponic.PrepareWaterCycleHandler.Value(new HydroponicWaterCycleContext(Hydroponic, seed, prepared, steps));
        if (seedItem.TryGet<IPlantWaterTreatment>(out var treatment)) treatment.Treat(new LiquidReaction(prepared));
        List<ItemCategoryDefinition> categoriesToRemove = null;
        foreach (var slot in Storage.Contents)
            if (HydroponicDefinition.Modules.ContainsIndex(slot.OriginIndex) &&
                slot.Item.TryGet<IGrowingPlantCategoryTreatment>(out var modifier) &&
                modifier.RemoveFrom(seedItem) is { } category && seedItem.Categories.Contains(category))
                (categoriesToRemove ??= new List<ItemCategoryDefinition>()).Add(category);
        var harvest = ripe ? PrepareHarvest(seedItem, seed, health, steps, quality) : null;
        try
        {
            bool supplied = true;
            bool drawn = seed.Crop.WaterPerNight == 0 && !prepared.DiffersFrom(GameLiquid.Materialize(water.Contents))
                ? (supplied = power.TrySupply(powerUse))
                : water.SetContents(prepared, () => supplied = power.TrySupply(powerUse));
            if (!drawn)
                return supplied ? HydroponicNightResult.WaterDeclined : HydroponicNightResult.NoPower;
            seed.Grow(progress, health);
            if (categoriesToRemove != null)
                foreach (var category in categoriesToRemove) seedItem.Categories.Set(category, false);
            if (ripe)
            {
                foreach (var entry in harvest) waiting.Add(entry.Slot, entry.Item);
                bool hasHarvest = harvest.Count > 0;
                harvest.Clear();
                if (hasHarvest) MarkDataChanged();
                if (perennial) seed.Refruit();
            }
            if (ripe && !perennial) seedItem.Destroy();
            if (!ripe) return HydroponicNightResult.Growing;
            RestoreWaitingCore();
            return HydroponicNightResult.Harvested;
        }
        finally { if (harvest != null) DestroyItems(harvest); }
    }

    private List<(int Slot, IGameItem Item)> PrepareHarvest(IGameItem seedItem, IItemHydroponicSeed seed, int health, int steps, int quality)
    {
        var crop = seed.Crop;
        int count = Hydroponic.HarvestCountHandler.Value(crop, quality);
        if (count < 0) throw new InvalidOperationException("A harvest rule returned a negative quantity.");
        var modules = crop.Harvest == null ? null : new List<IHydroponicModule>();
        List<IHarvestInfusionTreatment> treatments = null;
        foreach (var placement in Storage.Contents)
        {
            if (!HydroponicDefinition.Modules.ContainsIndex(placement.OriginIndex)) continue;
            if (modules != null && placement.Item.TryGet<IHydroponicModule>(out var module)) modules.Add(module);
            if (placement.Item.TryGet<IHarvestInfusionTreatment>(out var treatment)) (treatments ??= new()).Add(treatment);
        }
        HydroponicHarvestOutput[] outputs;
        if (crop.Harvest != null)
        {
            outputs = ReadCustomHarvest(new HydroponicHarvestContext(seedItem, seed, Hydroponic, health, count, modules.AsReadOnly(), steps, quality), out count);
        }
        else
            outputs = count == 0 ? Array.Empty<HydroponicHarvestOutput>() : new[] { new HydroponicHarvestOutput(crop.HarvestItem, count) };
        seedItem.TryGet<IPlantGeneHost>(out var parent);
        float copies = parent == null ? 1 : CropTraits.Multiplier(parent, PlantAttribute.SeedCopies);
        var result = new List<(int Slot, IGameItem Item)>(count);
        try
        {
            foreach (var output in outputs)
            {
                bool ownSeed = parent != null && output.Item.Equals(seedItem.Definition.Id);
                int remainingCustom = Math.Max(0, crop.CustomHarvestLimit - result.Count);
                int cap = crop.Harvest != null
                    ? (remainingCustom == int.MaxValue ? int.MaxValue : remainingCustom + 1)
                    : Math.Max(0, HydroponicCrop.MaxStandardHarvestCount - result.Count);
                int quantity = ownSeed ? SeedCopies(output.Count, copies, cap) : output.Count;
                if (crop.Harvest != null)
                {
                    if (quantity > remainingCustom)
                        throw new InvalidOperationException("The custom harvest exceeds its output limit.");
                }
                else
                    quantity = Math.Clamp(quantity, 0, cap);
                for (int i = 0; i < quantity; i++)
                {
                    var item = factory.Create(output.Item);
                    result.Add((HarvestOverflow, item));
                    if (parent != null)
                    {
                        if (ownSeed && item.TryGet<IPlantGeneHost>(out var offspring))
                            offspring.Inherit(parent);
                        else if (item.TryGet<IHarvestedPlantTraits>(out var produce)) produce.Inherit(parent);
                    }
                    output.InitializeItem?.Invoke(item);
                    if (parent != null && (!item.TryGet<IItemHydroponicSeed>(out _) || ownSeed && crop.HarvestItem.Equals(output.Item)))
                    {
                        if (treatments != null && item.TryGet<IHarvestInfusedProduce>(out var infused))
                            foreach (var treatment in treatments) infused.Apply(treatment);
                        foreach (var (gene, rank) in parent.Traits)
                            if (gene is IPlantProduceGene effect && (!ownSeed || effect.AppliesToSeedProduce))
                                effect.ApplyToProduce(item, rank);
                    }
                }
            }
            return result;
        }
        catch { DestroyItems(result); throw; }
    }

    private static int SeedCopies(int attempts, float multiplier, int maxCount)
    {
        if (attempts <= 0 || multiplier <= 0 || maxCount <= 0) return 0;
        double wholeValue = Math.Floor(multiplier);
        if (wholeValue >= maxCount || wholeValue * attempts >= maxCount) return maxCount;
        int whole = (int)wholeValue;
        long count = (long)whole * attempts;
        double chance = multiplier - wholeValue;
        if (chance > 0)
            for (int i = 0; i < attempts && count < maxCount; i++)
                if (GameplayRandom.Current.NextDouble() < chance) count++;
        return (int)Math.Min(count, maxCount);
    }

    private static HydroponicHarvestOutput[] ReadCustomHarvest(HydroponicHarvestContext context, out int count)
    {
        var outputs = context.Crop.Harvest(context) ?? throw new InvalidOperationException("A custom harvest must return an output list.");
        int groups = outputs.Count;
        int limit = context.Crop.CustomHarvestLimit;
        if ((uint)groups > (uint)limit) throw new InvalidOperationException("The custom harvest exceeds its output limit.");
        var snapshot = new HydroponicHarvestOutput[groups];
        count = 0;
        for (int i = 0; i < groups; i++)
        {
            var output = outputs[i];
            if (output.Count < 1) throw new InvalidOperationException("A custom harvest output needs a positive quantity.");
            if (output.Count > limit - count) throw new InvalidOperationException("The custom harvest exceeds its output limit.");
            snapshot[i] = output;
            count += output.Count;
        }
        return snapshot;
    }

    public bool TryRemovePlant()
    {
        RequireRuntimeMutation();
        var seed = GetSeed(out var seedItem);
        if (changing || seed == null || !seed.IsGrowing) return false;
        changing = true;
        try
        {
            seedItem.Destroy();
            RestoreWaitingCore();
            return true;
        }
        finally { changing = false; }
    }

    public bool TryTakeUnplacedItem(int index, out IGameItem item)
    {
        RequireRuntimeMutation();
        item = null;
        if (changing || Owner?.Lifecycle != ItemLifecycle.Alive || !waiting.TryTake(index, out item)) return false;
        MarkDataChanged();
        return true;
    }

    public int RestoreUnplacedItems()
    {
        RequireRuntimeMutation();
        if (changing || Owner?.Lifecycle != ItemLifecycle.Alive || waiting.Count == 0) return 0;
        changing = true;
        try { return RestoreWaitingCore(); }
        finally { changing = false; }
    }

    private int RestoreWaitingCore()
    {
        int before = waiting.Count;
        waiting.Retry(TryPlaceWaiting);
        return before - waiting.Count;
    }

    private bool TryPlaceWaiting(int slot, IGameItem item)
    {
        var grid = HydroponicDefinition.Output;
        if (item.Lifecycle != ItemLifecycle.Alive) return false;
        int rotation = item.Shape.Rotation;
        if (slot == HarvestOverflow)
        {
            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                    if (Storage.TryPutGrid(item, grid, x, y, rotation)) return true;
            return false;
        }
        if (grid.ContainsIndex(slot))
        {
            int offset = slot - grid.Start;
            return Storage.TryPutGrid(item, grid, offset % grid.Width, offset / grid.Width, rotation);
        }
        if (!AcceptsInputCapability(item, slot)) return false;
        return HydroponicDefinition.Modules.ContainsIndex(slot) ?
            ModulePlacement(item, slot, rotation, true) : Storage.TryPutSingle(item, slot);
    }

    public override JObject SaveData() => SaveData(factory);
    public JObject SaveData(IItemFactory operationFactory)
    {
        var contents = new JArray();
        foreach (var position in Storage.Contents) contents.Add(SaveItem(position.OriginIndex, position.Item, operationFactory));
        foreach (var entry in waiting.Entries) contents.Add(SaveItem(entry.Position, entry.Item, operationFactory));
        var data = new JObject { ["contents"] = contents };
        ModuleBay.Save(data);
        return data;
    }

    private static JObject SaveItem(int slot, IGameItem item, IItemFactory operationFactory) =>
        new JObject { ["slot"] = slot, ["item"] = operationFactory.Save(item) };

    public override void ReadData(JObject data, int schemaVersion) => ReadData(data, schemaVersion, factory);
    public void ReadData(JObject data, int schemaVersion, IItemFactory operationFactory)
    {
        RequireRuntimeMutation();
        if (changing) throw new InvalidOperationException("Cannot replace contents during a hydroponic cycle.");
        if (schemaVersion != SchemaVersion) throw new ArgumentException("Unsupported hydroponic schema version.", nameof(schemaVersion));
        int level = MachineModuleBay.Read(data);
        if (!(data?["contents"] is JArray contents)) throw new ArgumentException("Missing hydroponic contents.", nameof(data));
        changing = true;
        try
        {
            waiting.Restore(contents, entry =>
            {
                if (!(entry is JObject position) || position["slot"]?.Type != JTokenType.Integer || !(position["item"] is JObject child))
                    throw new ArgumentException("Invalid hydroponic placement.", nameof(data));
                return (position.Value<int>("slot"), operationFactory.Restore(child));
            }, Storage.DestroyContents);
            ModuleBay.Restore(level);
            MarkDataChanged();
            if (Owner?.Lifecycle == ItemLifecycle.Alive) Storage.Start();
            RestoreWaitingCore();
        }
        finally
        {
            changing = false;
        }
    }

    protected override void OnDestroyed()
    {
        try { base.OnDestroyed(); }
        finally { waiting.Clear(); }
    }

    private static void DestroyItems(List<(int Slot, IGameItem Item)> contents)
    {
        List<Exception> errors = null;
        foreach (var entry in contents)
            try { entry.Item.Destroy(); }
            catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
        contents.Clear();
        if (errors != null) throw new AggregateException("Hydroponic item cleanup failed.", errors);
    }
}
