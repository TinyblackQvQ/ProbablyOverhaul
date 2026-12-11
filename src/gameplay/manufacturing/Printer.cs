using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Manufacturing;

public static class PrinterSlots
{
    public const int Battery = 0, Chip = 1, Manual = 136;
    public static readonly SlotGrid Input = new(2, 9, 6), Output = new(56, 9, 5), Modules = new(101, 7, 5);
}

public readonly struct PrinterStatsContext
{
    public Printer Machine { get; }
    public long SpeedPercent { get; }
    public long EfficiencyPercent { get; }
    public IReadOnlyList<IPrinterModule> Modules { get; }

    public PrinterStatsContext(Printer machine, long speedPercent, long efficiencyPercent, IReadOnlyList<IPrinterModule> modules)
    {
        Machine = machine;
        SpeedPercent = speedPercent;
        EfficiencyPercent = efficiencyPercent;
        Modules = modules;
    }
}

public readonly struct PrinterQualityContext
{
    public Printer Machine { get; }
    public int InputBonus { get; }
    public long ModuleQualityTotal { get; }

    public PrinterQualityContext(Printer machine, int inputBonus, long moduleQualityTotal)
    {
        Machine = machine;
        InputBonus = inputBonus;
        ModuleQualityTotal = moduleQualityTotal;
    }
}

public class PrinterDefinition : WorkstationDefinition
{
    public HandlerSlot<Func<PrinterStatsContext, int>> PowerCostHandler { get; }
    public HandlerSlot<Func<PrinterStatsContext, int>> WorkPerCycleHandler { get; }
    public HandlerSlot<Func<PrinterQualityContext, int>> CompletedQualityHandler { get; }

    public PrinterDefinition(ResourceId id, ShapeGrid body, Action<ItemBuilder, WorkstationDefinition> assemble)
        : base(id, body, assemble)
    {
        PowerCostHandler = CreateHandler<Func<PrinterStatsContext, int>>(
            "printer/power_cost", static ctx => (int)Math.Clamp(8 - 8 * ctx.EfficiencyPercent / 100, 1, int.MaxValue));
        WorkPerCycleHandler = CreateHandler<Func<PrinterStatsContext, int>>(
            "printer/work_per_cycle", static ctx => (int)Math.Clamp(24 + 24 * ctx.SpeedPercent / 100, 0, int.MaxValue));
        CompletedQualityHandler = CreateHandler<Func<PrinterQualityContext, int>>(
            "printer/completed_quality", static ctx => (int)Math.Clamp(ctx.InputBonus + ctx.ModuleQualityTotal / 4, int.MinValue, int.MaxValue));
    }
}

public class PrinterTrays : Workstation, IModuleBreakdownReceiver
{
    bool IModuleBreakdownReceiver.TryReplaceModule(IGameItem installed, IGameItem product) =>
        Storage.TryGetPlacement(installed, out var position) && PrinterSlots.Modules.ContainsIndex(position.OriginIndex) &&
        Accepts(product, position.OriginIndex) && Storage.TryReplaceGridItem(installed, product);

    private static readonly ResourceId Note = new("ps", "item", "postit");
    public PrinterTrays(MachineDefinition def, IItemFactory factory) : base(def, factory, PrinterSlots.Manual + 1, Accepts,
        null, new[] { PrinterSlots.Input, PrinterSlots.Output, PrinterSlots.Modules }, true) { PreferredOutput = PrinterSlots.Output; }
    protected override bool IsModuleSocket(int index) => index == PrinterSlots.Chip || base.IsModuleSocket(index);
    protected override bool IsBatterySocket(int index) => index == PrinterSlots.Battery;
    protected override int InputPriority(IGameItem item, int slot) => PrinterSlots.Input.ContainsIndex(slot) ? 0 : 1;
    protected override bool CanExport(int index, string side) =>
        base.CanExport(index,side) && (!PrinterSlots.Modules.ContainsIndex(index) || CanRemoveInstalledModule(index));
    protected override bool AcceptsStoredItem(IGameItem item, int index) =>
        PrinterSlots.Output.ContainsIndex(index) || base.AcceptsStoredItem(item, index);
    private static bool Accepts(IGameItem item, int index) => index switch
    {
        PrinterSlots.Battery => item.TryGet<IItemPower>(out _),
        PrinterSlots.Manual => item.Definition.Id.Equals(Note),
        PrinterSlots.Chip => item.TryGet<IPrintProgram>(out _),
        _ => PrinterSlots.Output.ContainsIndex(index) && item.TryGet<IGridAccessory>(out _) || PrinterSlots.Input.ContainsIndex(index) && item.Components.Contents == null && !item.TryGet<ITurboBooster>(out _) ||
            PrinterSlots.Modules.ContainsIndex(index) && (item.TryGet<IMachineModule>(out _) || item.TryGet<IPrinterModule>(out _))
    };
}

public interface IPrintJob : IItemComponent
{
    bool IsActive => ProductsRemaining > 0 || WorkRemaining > 0;
    int WorkRemaining { get; }
    int ProductsRemaining { get; }
    ResourceId? Product { get; }
}

public class Printer : ItemComponent, IMachinePowerDraw, IUnplacedItemContents, IPrintJob, ICheckedItemProcessor, ITurboBoostTarget, IRechargeableMachine, Shop.IItemContextActions, IItemDocumentStateComponent
{
    private readonly PrinterTrays trays;
    private readonly IItemFactory factory;
    private readonly IItemRegistry items;
    private int remainingWork, remainingOutputs, totalOutputs, deliveredOutputs, quality;
    private Dictionary<ResourceId, int> batchMaterials;
    private ResourceId product;
    private IGameItem awaitingSpace;
    public System.Collections.Generic.IEnumerable<IGameItem> UnplacedItems
    {
        get { if (awaitingSpace != null) yield return awaitingSpace; }
    }
    private void SetPending(IGameItem item)
    {
        using var transfer = ItemPossession.BeginTransfer();
        if (awaitingSpace != null)
        {
            awaitingSpace.Destroyed -= PendingDestroyed;
            if (ReferenceEquals(awaitingSpace.Components.InventoryHolder, this)) awaitingSpace.Components.InventoryHolder = null;
        }
        awaitingSpace = item;
        if (item == null) return;
        item.Components.InventoryHolder = this;
        item.Destroyed += PendingDestroyed;
        ItemPossession.Transfer(item, Owner.Components.Possession);
    }
    private int remainingUses;
    private void PendingDestroyed(IGameItem item)
    {
        awaitingSpace = null;
        if (remainingUses > 0 && item.TryGet<Gameplay.IUseCountItem>(out var counter))
        {
            remainingUses = Math.Max(0, remainingUses - counter.Uses);
            remainingOutputs = remainingUses > 0 ? 1 : 0;
        }
        else
        {
            remainingOutputs = Math.Max(0, remainingOutputs - 1);
        }
        MarkDataChanged();
    }
    public int WorkRemaining => remainingWork;
    public int ProductsRemaining => remainingOutputs;
    public int UsesRemaining => remainingUses;
    public ResourceId? Product => Active ? product : null;
    public bool IsActive => Active;
    private bool Active => remainingOutputs > 0 || remainingUses > 0;
    public Printer(PrinterTrays trays, IItemFactory factory, IItemRegistry items)
    {
        this.trays = trays; this.factory = factory; this.items = items;
        trays.Locked = slot => Active && (slot == PrinterSlots.Chip || PrinterSlots.Modules.ContainsIndex(slot) && CurrentWorkPerCycle() > 0);
    }
    private int CurrentWorkPerCycle()
    {
        var modules = new List<IPrinterModule>();
        var (speed, efficiency) = ModuleRates(modules);
        return ComputeWork(speed, efficiency, modules);
    }
    public bool Cancel()
    {
        Owner.Runtime?.RequireMainThread();
        if (trays.Busy || !Active || remainingWork <= 0) return false;
        remainingWork = 0; remainingOutputs = 0; totalOutputs = 0; deliveredOutputs = 0; remainingUses = 0; quality = 0; product = default;
        batchMaterials = null;
        MarkDataChanged();
        ItemSound.Play(Owner, GameAudio.ModuleRemove);
        return true;
    }
    public void GetActions(IGameItem item, Players.Player player, ICollection<Shop.ItemContextAction> actions)
    {
        if (player?.HeldItems.Contains(item) != true) return;
        actions.Add(new Shop.ItemContextAction(Dialogue.ItemActionText.Cancel, () =>
        {
            if (!player.HeldItems.Contains(item) || !Active || remainingWork <= 0) return;
            if (player.Inventory?.Session is { } shop)
                shop.RequestConfirmation(Dialogue.ItemActionText.PrinterCancelConfirm, Cancel);
            else
                Cancel();
        }, () => player.HeldItems.Contains(item) && Active && remainingWork > 0));
    }
    public void Recharge(int amount) => PowerCharging.ChargeBattery(trays.GetSlot(PrinterSlots.Battery).Item, amount);
    public ProcessCheck CheckProcess(ItemProcessTrigger trigger) => Process(false, trigger);
    public ProcessCheck TryProcess(ItemProcessTrigger trigger) => Process(true, trigger);
    public bool ProcessOnce(ItemProcessTrigger trigger) => TryProcess(trigger).CanRun;

    private (long Speed, long Efficiency) ModuleRates(List<IPrinterModule> modules = null)
    {
        long speed = 0, efficiency = 0;
        foreach (var p in trays.Slots.Contents)
        {
            if (!PrinterSlots.Modules.ContainsIndex(p.OriginIndex)) continue;
            p.Item.TryGet<IPrinterModule>(out var module);
            if (module != null) modules?.Add(module);
            if (p.Item.TryGet<IMachineModule>(out var universal))
            {
                var stats = universal.Contribution;
                speed += stats.Performance; efficiency += stats.Efficiency;
            }
            else if (module != null) { speed += module.SpeedPercent; efficiency += module.EfficiencyPercent; }
        }
        return (speed, efficiency);
    }

    private int ComputeCost(long speed, long efficiency, IReadOnlyList<IPrinterModule> modules) =>
        trays.Definition is PrinterDefinition def
            ? def.PowerCostHandler.Value(new PrinterStatsContext(this, speed, efficiency, modules))
            : (int)Math.Clamp(8 - 8 * efficiency / 100, 1, int.MaxValue);

    private int ComputeWork(long speed, long efficiency, IReadOnlyList<IPrinterModule> modules) =>
        trays.Definition is PrinterDefinition def
            ? def.WorkPerCycleHandler.Value(new PrinterStatsContext(this, speed, efficiency, modules))
            : (int)Math.Clamp(24 + 24 * speed / 100, 0, int.MaxValue);

    public int PowerDraw
    {
        get
        {
            var modules = new List<IPrinterModule>();
            var (speed, efficiency) = ModuleRates(modules);
            return ComputeCost(speed, efficiency, modules);
        }
    }

    private ProcessCheck Process(bool execute, ItemProcessTrigger trigger)
    {
        Owner.Runtime?.RequireMainThread();
        if (trays.Busy) return ProcessCheck.BlockedKey("printer_busy");
        if (Active && remainingWork == 0)
        {
            if (trigger == ItemProcessTrigger.TurboBoost) return ProcessCheck.BlockedKey("printer_printed");
            if (!execute) return ProcessCheck.ReadyKey("printer_waiting");
            return DeliverLocked() ? ProcessCheck.Ready() : ProcessCheck.BlockedKey("printer_space");
        }
        var chip = trays.GetSlot(PrinterSlots.Chip).Item;
        if (chip == null || !chip.TryGet<IPrintProgram>(out var program) ||
            (program is IProgrammablePrintChip programmable && !programmable.HasActiveProgram))
            return ProcessCheck.BlockedKey("printer_chip");
        var modules = new List<IPrinterModule>();
        var (speed, efficiency) = ModuleRates(modules);
        int work = ComputeWork(speed, efficiency, modules);
        if (work == 0) return ProcessCheck.BlockedKey("printer_speed");
        int cost = ComputeCost(speed, efficiency, modules);
        var battery = trays.GetSlot(PrinterSlots.Battery).Item;
        if (battery == null || !battery.TryGet<IItemPower>(out var power) || !power.CanSupply(cost))
            return ProcessCheck.BlockedKey("printer_power");
        var inputs = new List<IGameItem>();
        var wholeInputs = new List<IGameItem>();
        List<(Gameplay.IUseCountItem Counter, int Take)> useInputs = null;
        List<(Recycling.IMaterialUnitSource Source, ResourceId MaterialId, int Take)> packedInputs = null;
        if (!Active)
        {
            if (program.Work <= 0 || !program.AcceptsModules(modules)) return ProcessCheck.BlockedKey("printer_configuration");
            Span<bool> selected = stackalloc bool[PrinterSlots.Input.Width * PrinterSlots.Input.Height];
            selected.Clear();
            Dictionary<int, int> reservedUses = null;
            foreach (var material in program.Materials)
            {
                int needed = material.Count;
                foreach (var p in trays.Slots.Contents)
                {
                    if (!PrinterSlots.Input.ContainsIndex(p.OriginIndex)) continue;
                    bool exactMatch = p.Item.Definition.Id.Equals(material.Item);
                    Recycling.IMaterialUnitSource packed = null;
                    if (!exactMatch && (material.CountedInUses || !p.Item.TryGet(out packed) || !packed.MaterialId.Equals(material.Item) || packed.UnitCount <= 0))
                        continue;
                    int cell = p.OriginIndex - PrinterSlots.Input.Start;
                    if (material.CountedInUses)
                    {
                        if (selected[cell]) continue;
                        if (!p.Item.TryGet<Gameplay.IUseCountItem>(out var counter) || counter.Uses <= 0) continue;
                        int alreadyTaken = reservedUses != null && reservedUses.TryGetValue(cell, out int used) ? used : 0;
                        int available = counter.Uses - alreadyTaken;
                        if (available <= 0) continue;
                        int take = Math.Min(needed, available);
                        (reservedUses ??= new Dictionary<int, int>())[cell] = alreadyTaken + take;
                        (useInputs ??= new List<(Gameplay.IUseCountItem, int)>()).Add((counter, take));
                        if (!inputs.Contains(p.Item)) inputs.Add(p.Item);
                        needed -= take;
                        if (needed == 0) break;
                        continue;
                    }
                    if (packed != null)
                    {
                        if (selected[cell]) continue;
                        int alreadyTaken = reservedUses != null && reservedUses.TryGetValue(cell, out int used) ? used : 0;
                        int available = packed.UnitCount - alreadyTaken;
                        if (available <= 0) continue;
                        int take = Math.Min(needed, available);
                        (reservedUses ??= new Dictionary<int, int>())[cell] = alreadyTaken + take;
                        (packedInputs ??= new List<(Recycling.IMaterialUnitSource, ResourceId, int)>()).Add((packed, packed.MaterialId, take));
                        if (!inputs.Contains(p.Item)) inputs.Add(p.Item);
                        needed -= take;
                        if (needed == 0) break;
                        continue;
                    }
                    if (selected[cell] || reservedUses?.ContainsKey(cell) == true) continue;
                    selected[cell] = true;
                    inputs.Add(p.Item);
                    wholeInputs.Add(p.Item);
                    if (--needed == 0) break;
                }
                if (needed != 0) return ProcessCheck.BlockedKey("printer_material", material.DisplayName);
            }
        }
        if (!execute) return Active ? ProcessCheck.ReadyKey("printer_progress", remainingWork.ToString()) : ProcessCheck.Ready();
        trays.Busy = true;
        bool usedModules = false;
        try
        {
            bool starting = !Active;
            var batch = starting ? program.MakeBatch(inputs, modules) : default;
            if (starting && (batch.Count <= 0 && batch.TotalUses <= 0 || !items.TryGet(batch.Product, out _))) return ProcessCheck.BlockedKey("printer_output");
            using var materialDraw = packedInputs == null ? null : new Recycling.MaterialDraw();
            if (packedInputs != null)
                foreach (var (source, _, take) in packedInputs) materialDraw.Add(source, take);
            if (!(materialDraw?.Pay(power, cost) ?? power.TrySupply(cost))) return ProcessCheck.BlockedKey("printer_draw");
            if (starting)
            {
                remainingWork = program.Work;
                remainingUses = batch.TotalUses;
                remainingOutputs = batch.TotalUses > 0 ? 1 : batch.Count;
                totalOutputs = batch.TotalUses > 0 ? 0 : batch.Count;
                deliveredOutputs = 0;
                if (batch.TotalUses == 0 && (wholeInputs.Count > 0 || packedInputs != null))
                {
                    batchMaterials = new Dictionary<ResourceId, int>();
                    for (int i = 0; i < wholeInputs.Count; i++)
                    {
                        var matId = wholeInputs[i].Definition.Id;
                        batchMaterials[matId] = batchMaterials.TryGetValue(matId, out int cur) ? cur + 1 : 1;
                    }
                    if (packedInputs != null)
                        for (int i = 0; i < packedInputs.Count; i++)
                        {
                            var (_, matId, take) = packedInputs[i];
                            batchMaterials[matId] = batchMaterials.TryGetValue(matId, out int cur) ? cur + take : take;
                        }
                }
                else
                {
                    batchMaterials = null;
                }
                product = batch.Product;
                quality = batch.Quality;
                foreach (var item in wholeInputs) item.Destroy();
                if (useInputs != null)
                    foreach (var (counter, take) in useInputs)
                        counter.TryUse(take);
            }
            remainingWork = Math.Max(0, remainingWork - work);
            MarkDataChanged();
            usedModules = true;
            if (remainingWork == 0)
            {
                // REV13 settles module quality on the final cycle, before advancing its affixes.
                quality = CompletedQuality(quality);
                Deliver();
            }
            return ProcessCheck.Ready();
        }
        finally { trays.Busy = false; if (usedModules) ModuleAffixes.AfterRun(trays.Slots,PrinterSlots.Modules); }
    }

    private int CompletedQuality(int inputBonus)
    {
        long total = 0;
        foreach (var p in trays.Slots.Contents)
        {
            if (!PrinterSlots.Modules.ContainsIndex(p.OriginIndex)) continue;
            if (p.Item.TryGet<IMachineModule>(out var generic)) total += generic.Contribution.Quality;
            else if (p.Item.TryGet<IPrinterModule>(out var module)) total += module.QualityPercent;
        }
        return trays.Definition is PrinterDefinition def
            ? def.CompletedQualityHandler.Value(new PrinterQualityContext(this, inputBonus, total))
            : (int)Math.Clamp(inputBonus + total / 4, int.MinValue, int.MaxValue);
    }

    private bool DeliverLocked()
    {
        trays.Busy = true;
        try { return Deliver(); } finally { trays.Busy = false; }
    }
    private bool Deliver()
    {
        bool placed = false;
        var grid = PrinterSlots.Output;
        var overflow = Owner.FindHolder<IItemOverflowDestination>();
        using var handoff = ItemPossession.BeginTransfer();
        while (remainingOutputs > 0 || remainingUses > 0)
        {
            int pendingUses = 0;
            if (awaitingSpace == null)
            {
                var item = factory.Create(product);
                try
                {
                    if (remainingUses > 0)
                    {
                        if (item.TryGet<Gameplay.IUseCountItem>(out var counter) && counter.MaxUses > 0)
                        {
                            pendingUses = Math.Min(remainingUses, counter.MaxUses);
                            counter.SetUses(pendingUses);
                        }
                        else
                        {
                            pendingUses = 1;
                        }
                    }
                    if (item.TryGet<IPrintedProduct>(out var printed)) printed.FinishPrint(quality);
                    if (remainingUses == 0 && batchMaterials != null && totalOutputs > 0)
                        PrintMaterialRecord.StampShare(item, batchMaterials, deliveredOutputs, totalOutputs);
                }
                catch { item.Destroy(); throw; }
                SetPending(item);
            }
            else if (remainingUses > 0)
            {
                pendingUses = awaitingSpace.TryGet<Gameplay.IUseCountItem>(out var counter) && counter.MaxUses > 0
                    ? Math.Min(remainingUses, counter.Uses)
                    : 1;
            }
            var output = awaitingSpace;
            output.Components.InventoryHolder = null;
            bool accepted = false;
            try
            {
                if (remainingUses > 0 && pendingUses > 0)
                {
                    foreach (var p in trays.Slots.Contents)
                    {
                        if (!grid.ContainsIndex(p.OriginIndex) || !p.Item.Definition.Id.Equals(product)) continue;
                        if (!p.Item.TryGet<Gameplay.IUseCountItem>(out var existing) || !existing.Transferable) continue;
                        int room = existing.MaxUses - existing.Uses;
                        if (room <= 0) continue;
                        int moved = Math.Min(pendingUses, room);
                        existing.SetUses(existing.Uses + moved);
                        remainingUses -= moved;
                        pendingUses -= moved;
                        placed = true;
                        if (output.TryGet<Gameplay.IUseCountItem>(out var outCounter) && pendingUses > 0)
                            outCounter.SetUses(pendingUses);
                        if (pendingUses == 0)
                        {
                            SetPending(null);
                            output.Destroy();
                            remainingOutputs = remainingUses > 0 ? 1 : 0;
                            accepted = true;
                            break;
                        }
                    }
                }
                if (!accepted)
                {
                    for (int y = 0; y < grid.Height && !accepted; y++)
                        for (int x = 0; x < grid.Width && !accepted; x++)
                            accepted = trays.Slots.TryPutGrid(output, grid, x, y, output.Shape.Rotation);
                    if (!accepted) accepted = HopperRoutes.TryOverflow(Owner, trays.Slots, PrinterSlots.Output, output) || overflow?.TryPlaceOverflow(output) == true;
                }
                if (!accepted) break;
            }
            finally
            {
                if (awaitingSpace != null && (accepted || output.Components.InventoryHolder != null))
                {
                    SetPending(null);
                    if (remainingUses > 0)
                    {
                        remainingUses = Math.Max(0, remainingUses - pendingUses);
                        remainingOutputs = remainingUses > 0 ? 1 : 0;
                    }
                    else
                    {
                        remainingOutputs--;
                        deliveredOutputs++;
                        if (remainingOutputs <= 0)
                        {
                            totalOutputs = 0;
                            deliveredOutputs = 0;
                            batchMaterials = null;
                        }
                    }
                    placed = true;
                }
                else if (awaitingSpace != null) output.Components.InventoryHolder = this;
            }
        }
        if (placed) MarkDataChanged();
        return placed;
    }
    public string StateKey => "probablystolen::component/print_job";
    public int SchemaVersion => 1;
    protected override void OnDestroyed()
    {
        var item = awaitingSpace;
        SetPending(null);
        item?.Destroy();
    }
    public JObject SaveData() => SaveData(factory);
    public JObject SaveData(IItemFactory operation)
    {
        if (!Active) return new JObject();
        var data = new JObject
        {
            ["work"] = remainingWork,
            ["count"] = remainingOutputs,
            ["product"] = product.FullId,
            ["quality"] = quality,
            ["awaitingSpace"] = awaitingSpace == null ? null : operation.Save(awaitingSpace)
        };
        if (remainingUses > 0) data["uses"] = remainingUses;
        if (totalOutputs > 0) data["totalOutputs"] = totalOutputs;
        if (deliveredOutputs > 0) data["deliveredOutputs"] = deliveredOutputs;
        if (batchMaterials != null && batchMaterials.Count > 0)
        {
            var mats = new JObject();
            foreach (var entry in batchMaterials) mats[entry.Key.FullId] = entry.Value;
            data["batchMaterials"] = mats;
        }
        return data;
    }
    public void ReadData(JObject data, int version) => ReadData(data, version, factory);
    public void ReadData(JObject data, int version, IItemFactory operation)
    {
        if (version != 1 || trays.Busy) throw new ArgumentException("Invalid print job.");
        int count = data.Value<int?>("count") ?? 0, work = data.Value<int?>("work") ?? 0, uses = data.Value<int?>("uses") ?? 0;
        if (count < 0 || work < 0 || uses < 0 || count == 0 && uses == 0 && work != 0) throw new ArgumentException("Invalid print progress.");
        bool hasJob = count > 0 || uses > 0;
        var id = !hasJob ? default : ResourceId.Parse((string)data["product"]);
        if (hasJob && id.Kind != "item") throw new ArgumentException("Invalid print product.");
        int restoredQuality = data.Value<int>("quality");
        IGameItem pending = null;
        if (data["awaitingSpace"] is JObject saved)
        {
            if (!hasJob || work != 0) throw new ArgumentException("Invalid pending print product.");
            pending = operation.Restore(saved);
            if (!pending.Definition.Id.Equals(id))
            {
                pending.Destroy();
                throw new ArgumentException("Pending product differs from the active batch.");
            }
        }
        int ReadOptionalNonNegInt(string key)
        {
            var token = data[key];
            if (token == null || token.Type == JTokenType.Null) return 0;
            if (token.Type != JTokenType.Integer) throw new ArgumentException("Invalid print output counters.");
            long raw = (long)token;
            if (raw < 0 || raw > int.MaxValue) throw new ArgumentException("Invalid print output counters.");
            return (int)raw;
        }
        int restoredTotal = ReadOptionalNonNegInt("totalOutputs");
        int restoredDelivered = ReadOptionalNonNegInt("deliveredOutputs");
        if (restoredTotal > 0 && restoredDelivered > restoredTotal) throw new ArgumentException("Invalid print output counters.");
        Dictionary<ResourceId, int> restoredMaterials = null;
        var batchMatsToken = data["batchMaterials"];
        if (batchMatsToken != null && batchMatsToken.Type != JTokenType.Null && batchMatsToken.Type != JTokenType.Object)
            throw new ArgumentException("Invalid print batch materials.");
        if (batchMatsToken is JObject matsObj)
        {
            restoredMaterials = new Dictionary<ResourceId, int>();
            foreach (var prop in matsObj.Properties())
            {
                if (prop.Value.Type != JTokenType.Integer)
                    throw new ArgumentException("Invalid print batch material count.");
                long rawCount = (long)prop.Value;
                if (rawCount <= 0 || rawCount > int.MaxValue)
                    throw new ArgumentException("Invalid print batch material count.");
                restoredMaterials[ResourceId.Parse(prop.Name)] = (int)rawCount;
            }
        }
        var previous = awaitingSpace;
        SetPending(pending);
        product = id; quality = restoredQuality; remainingWork = work; remainingOutputs = uses > 0 ? 1 : count; remainingUses = uses;
        totalOutputs = uses > 0 ? 0 : restoredTotal;
        deliveredOutputs = uses > 0 ? 0 : restoredDelivered;
        batchMaterials = uses > 0 ? null : restoredMaterials;
        previous?.Destroy();
    }
}
