using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Reloading;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Salvage;
using ProbablyOverhaul.Scavenging;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Recycling;

/// <summary>Overnight 3x4 workstation that safely strips and dismantles ruined machines, auto-packing yields into its 13x8 output grid.</summary>
public class DeconstructorMachine : ProcessingWorkstation, IDeconstructorMachine
{
    private const int LegacyOutputWidth = 11;
    private const int LegacyManualSlot = 126;

    public const int BatterySlot = 0;
    public static readonly SlotGrid Input = new(36, 6, 4);
    public static readonly SlotGrid Output = new(60, 13, 8);
    public const int ManualSlot = 164;

    public static int BasePowerUse => 8;
    public static int BasePartsPerNight => 16;
    public static int QualityPerYieldPoint => 2;

    private static readonly ShopArea[] StoreSpillAreas = { ShopArea.Counter, ShopArea.Storage, ShopArea.DisplayCase, ShopArea.FrontCounter };

    private static readonly ResourceId NoteId = StockItem.Item("postit");
    private static readonly ResourceId MachineCategory = StockItem.Category("machine");
    private static readonly ResourceId BackpackCategory = StockItem.Category("backpack");
    private static readonly ResourceId SupplyCrateCategory = StockItem.Category("supply_crate");

    private readonly MaterialCompactorCatalog compactors;
    private readonly PendingSlotItems<int> remaining = new();
    private bool producing;
    private int lastNightParts;
    private int cachedModuleVersion = -1;
    private ModuleStats cachedModuleStats;
    private int lastPendingRetryVersion = -1;

    public IUnplacedItemContents RemainingBuffer => remaining;
    public int LastNightParts => lastNightParts;

    private ModuleStats ReadModuleStats()
    {
        int version = Storage.Version;
        if (cachedModuleVersion == version) return cachedModuleStats;
        ModuleStats stats = default;
        foreach (var p in Storage.Contents)
            if (Modules.ContainsIndex(p.OriginIndex) && p.Item.TryGet<IMachineModule>(out var module))
                stats += module.Contribution;
        cachedModuleStats = stats;
        cachedModuleVersion = version;
        return stats;
    }

    public override void OnFixedUpdate(double elapsedSeconds)
    {
        base.OnFixedUpdate(elapsedSeconds);
        if (!Busy && remaining.Count > 0 && Storage.Version != lastPendingRetryVersion)
        {
            lastPendingRetryVersion = Storage.Version;
            int before = remaining.Count;
            FlushRemaining();
            if (remaining.Count != before) MarkDataChanged();
        }
    }

    public int PartsPerNight
    {
        get
        {
            var stats = ReadModuleStats();
            return Math.Max(1, (int)Math.Round(BasePartsPerNight * (100.0 + stats.Performance) / 100.0, MidpointRounding.AwayFromZero));
        }
    }

    public int YieldPercent
    {
        get
        {
            var stats = ReadModuleStats();
            return Math.Max(0, 100 + stats.Quality / Math.Max(1, QualityPerYieldPoint));
        }
    }

    public override int PowerDraw
    {
        get
        {
            var stats = ReadModuleStats();
            return Math.Max(1, BasePowerUse - BasePowerUse * stats.Efficiency / 100);
        }
    }

    public event Action<IGameItem, int> Deconstructed;

    public DeconstructorMachine(WorkstationDefinition definition, IItemFactory factory, MaterialCompactorCatalog compactors)
        : base(definition, factory, ManualSlot + 1, AcceptsStatic, null, null, false, Modules, Input, Output)
    {
        this.compactors = compactors ?? throw new ArgumentNullException(nameof(compactors));
        PreferredOutput = Output;
    }

    private static bool AcceptsStatic(IGameItem item, int slot)
    {
        if (item == null) return false;
        if (slot == BatterySlot) return item.TryGet<IItemPower>(out _);
        if (slot == ManualSlot) return item.Definition.Id.Equals(NoteId);
        if (Modules.ContainsIndex(slot)) return item.TryGet<IMachineModule>(out _);
        if (Input.ContainsIndex(slot))
            return item.TryGet<IGridAccessory>(out _) || item.Components.Possession?.Owner is Player && item.TryGet<IRuinedMachine>(out _);
        if (Output.ContainsIndex(slot))
            return item.TryGet<IGridAccessory>(out _) ||
                   item.Components.Possession?.Owner is Player &&
                   !item.Categories.Contains(MachineCategory) &&
                   !item.Categories.Contains(BackpackCategory) &&
                   !item.Categories.Contains(SupplyCrateCategory);
        return false;
    }

    public override bool AcceptsSlotItem(IGameItem item, int index) =>
        producing && Output.ContainsIndex(index) || base.AcceptsSlotItem(item, index);

    public override bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null) =>
        producing && Output.ContainsIndex(index)
            ? item?.Lifecycle == ItemLifecycle.Alive && !ReferenceEquals(item, Owner)
            : base.CanPutItem(item, index, rotation, side);

    protected override bool AcceptsStoredItem(IGameItem item, int index) =>
        Output.ContainsIndex(index) || Input.ContainsIndex(index) && item.TryGet<IRuinedMachine>(out _) || base.AcceptsStoredItem(item, index);

    public override bool IsSocketSlot(int slot) => slot == BatterySlot || slot == ManualSlot;

    protected override int InputPriority(IGameItem item, int slot) => Output.ContainsIndex(slot) ? 0 : 1;

    public static int RollUnits(float chancePercent, int yieldPercent, Random random = null)
    {
        if (chancePercent <= 0f || yieldPercent <= 0) return 0;
        double expected = (chancePercent / 100.0) * (yieldPercent / 100.0);
        int whole = (int)Math.Floor(expected);
        double fractional = expected - whole;
        if (fractional > 0.0001 && (random ?? GameplayRandom.Current).NextDouble() < fractional)
            whole++;
        return whole;
    }

    public override bool ProcessOnce(ItemProcessTrigger trigger)
    {
        if (Busy || Owner?.Lifecycle != ItemLifecycle.Alive) return false;
        if (trigger == ItemProcessTrigger.Overnight && OutingStashScope.IsPowerSuppressed(Owner)) return false;
        Busy = true;
        try
        {
            if (remaining.Count > 0)
            {
                int before = remaining.Count;
                FlushRemaining();
                if (remaining.Count != before) MarkDataChanged();
            }
            int partsPerNight = PartsPerNight;
            int yieldPercent = YieldPercent;
            int powerCost = PowerDraw;
            int stripped = 0;
            bool powerDrawn = false;
            bool halt = false;

            bool EnsurePower()
            {
                if (powerDrawn) return true;
                if (!Draw(powerCost)) return false;
                powerDrawn = true;
                return true;
            }

            var machines = ReloadComponent.ItemsInGridOrder(Storage, Input);
            for (int i = 0; i < machines.Count && !halt; i++)
            {
                var machineItem = machines[i];
                if (machineItem.Lifecycle != ItemLifecycle.Alive ||
                    machineItem.Components.Possession?.Owner is not Player ||
                    !machineItem.TryGet<IRuinedMachine>(out var ruined))
                    continue;
                while (machineItem.Lifecycle == ItemLifecycle.Alive)
                {
                    bool isEmpty = !ruined.HasPartsLeft();
                    if (!isEmpty && stripped >= partsPerNight) { halt = true; break; }
                    if (isEmpty)
                    {
                        if (!EnsurePower()) { halt = true; break; }
                        int sizeMultiplier = 1 + Math.Clamp(ruined.Size, 0, 2);
                        for (int d = 0; d < RuinedMachineLocks.DismantleYield.Length; d++)
                        {
                            var (matKey, count) = RuinedMachineLocks.DismantleYield[d];
                            var matId = StockItem.Item(matKey);
                            int total = count * sizeMultiplier;
                            for (int c = 0; c < total; c++) PlaceMaterial(matId);
                        }
                        machineItem.Destroy();
                        break;
                    }
                    if (!EnsurePower()) { halt = true; break; }
                    var step = ruined.StripNextPart();
                    if (step == null)
                    {
                        if (!ruined.HasPartsLeft()) continue;
                        break;
                    }
                    if (step.Loot != null)
                    {
                        if (!CarryOutLoot(ruined, step.Loot)) { halt = true; break; }
                    }
                    else if (step.YieldId is { } yieldId)
                    {
                        int units = RollUnits(step.YieldChance, yieldPercent);
                        for (int u = 0; u < units; u++) PlaceMaterial(yieldId);
                    }
                    stripped++;
                }
            }

            bool lastChanged = lastNightParts != stripped;
            lastNightParts = stripped;
            if (powerDrawn)
            {
                ModuleAffixes.AfterRun(Storage, Modules);
                MarkDataChanged();
                Deconstructed?.Invoke(Owner, stripped);
                return true;
            }
            if (lastChanged) MarkDataChanged();
            return false;
        }
        finally
        {
            Busy = false;
        }
    }

    private bool CarryOutLoot(IRuinedMachine ruined, IGameItem loot)
    {
        var previousHolder = loot.ImmediateHolder();
        bool absorbed = false;
        ruined.RunWithoutTamper(() =>
        {
            if (loot.TryGet<IModuleFastening>(out var fastening) && fastening.Stuck)
                fastening.Stuck = false;
            using var transfer = ItemPossession.BeginTransfer();
            if (Owner?.Components.Possession != null) ItemPossession.Transfer(loot, Owner.Components.Possession);
            bool packable = compactors.TryGetByMaterial(loot.Definition.Id, out var kind) &&
                MaterialCompactorCatalog.IsPackable(kind, loot, requireOwned: false);
            if (packable && TryPack(kind, MaterialCompactorCatalog.UnitValueOf(loot)))
            {
                loot.Destroy();
                absorbed = true;
                return;
            }
            if (loot.IsHeld() && !MaterialCompactorCatalog.TryDetachFromHolder(loot)) return;
            if (!TryPutInOutput(loot))
            {
                if (packable && !OutingStashScope.IsPowerSuppressed(Owner) && TryPackSpill(kind, loot))
                {
                    loot.Destroy();
                    absorbed = true;
                    return;
                }
                if (OutingStashScope.IsPowerSuppressed(Owner) || !TryDeliverOverflow(loot))
                    remaining.Add(0, loot);
            }
        });
        return absorbed || loot.Lifecycle != ItemLifecycle.Alive || !ReferenceEquals(loot.ImmediateHolder(), previousHolder);
    }

    private void PlaceMaterial(ResourceId materialId)
    {
        var unit = Factory.Create(materialId);
        using var transfer = ItemPossession.BeginTransfer();
        if (Owner?.Components.Possession != null) ItemPossession.Transfer(unit, Owner.Components.Possession);
        if (compactors.TryGetByMaterial(materialId, out var kind) && TryPack(kind, MaterialCompactorCatalog.UnitValueOf(unit)))
        {
            unit.Destroy();
            return;
        }
        if (!TryPutInOutput(unit))
        {
            if (kind != null && !OutingStashScope.IsPowerSuppressed(Owner) && TryPackSpill(kind, unit))
            {
                unit.Destroy();
                return;
            }
            if (OutingStashScope.IsPowerSuppressed(Owner) || !TryDeliverOverflow(unit))
                remaining.Add(0, unit);
        }
    }

    private bool TryPack(MaterialCompactorKindDefinition kind, long unitValue)
    {
        producing = true;
        try { return MaterialCompactorCatalog.TryPackUnitInto(Storage, Output, Factory, kind, unitValue, Owner?.Components.Possession); }
        finally { producing = false; }
    }

    private bool TryPutInOutput(IGameItem item)
    {
        producing = true;
        try
        {
            for (int y = 0; y < Output.Height; y++)
                for (int x = 0; x < Output.Width; x++)
                    if (Storage.TryPutGrid(item, Output, x, y, 0))
                        return true;
            return false;
        }
        finally { producing = false; }
    }

    private bool TryPackSpill(MaterialCompactorKindDefinition kind, IGameItem unit)
    {
        if (kind == null || unit == null) return false;
        long unitValue = MaterialCompactorCatalog.UnitValueOf(unit);
        var possession = Owner?.Components.Possession;
        if (HopperRoutes.TryOverflowInto(Owner, Storage, Output, unit, dest =>
            MaterialCompactorCatalog.TryPackUnitInto(dest.Storage, dest.Grid, Factory, kind, unitValue, possession)))
            return true;
        var shopGrid = SalvageContent.ShopHolder(Owner);
        var session = shopGrid?.Session ?? (possession?.Owner as Player)?.Inventory?.Session;
        if (session == null) return false;
        for (int i = 0; i < StoreSpillAreas.Length; i++)
        {
            var region = session.GetGrid(StoreSpillAreas[i]).InventoryRegion;
            if (region.Storage != null && MaterialCompactorCatalog.TryPackUnitInto(region.Storage, region.Grid, Factory, kind, unitValue, possession))
                return true;
        }
        return false;
    }

    private bool TryDeliverOverflow(IGameItem item)
    {
        if (HopperRoutes.TryOverflow(Owner, Storage, Output, item)) return true;
        var shopGrid = SalvageContent.ShopHolder(Owner);
        var session = shopGrid?.Session ?? (Owner?.Components.Possession?.Owner as Player)?.Inventory?.Session;
        if (MaterialCompactorCatalog.TryDeliverToShop(shopGrid, session, item)) return true;
        var overflow = Owner?.FindHolder<IItemOverflowDestination>();
        return overflow?.TryPlaceOverflow(item) == true;
    }

    private void FlushRemaining() =>
        remaining.Retry((_, item) => TryPutInOutput(item) || !OutingStashScope.IsPowerSuppressed(Owner) && TryDeliverOverflow(item));

    public override void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        var shop = context.Host as ShopSession;
        int capacity = PartsPerNight;
        output.Add(new ItemInfoEntry(
            Format(shop, "mech_deconstructor_tooltip_capacity", "Deconstruction Capacity: {0} Parts per night", capacity),
            null, BonusStyle(capacity, BasePartsPerNight)));
        int yield = YieldPercent;
        output.Add(new ItemInfoEntry(
            Format(shop, "mech_deconstructor_tooltip_yield", "Material Yield: {0}%", yield),
            null, BonusStyle(yield, 100)));
    }

    private static ItemHintStyle BonusStyle(int value, int stock) =>
        value > stock ? ItemHintStyle.Reward : value < stock ? ItemHintStyle.Caution : ItemHintStyle.Label;

    public override JObject SaveData(IItemFactory operation)
    {
        var data = base.SaveData(operation);
        data["outputWidth"] = Output.Width;
        if (lastNightParts > 0) data["lastNightParts"] = lastNightParts;
        if (remaining.Count > 0)
        {
            var waiting = new JArray();
            foreach (var entry in remaining.Entries) waiting.Add(operation.Save(entry.Item));
            data["waiting"] = waiting;
        }
        return data;
    }

    public override void ReadData(JObject data, int version, IItemFactory operation)
    {
        if (Busy || version != 1 || data?["contents"] is not JArray)
            throw new ArgumentException("Invalid deconstructor snapshot.");
        int nextParts = 0;
        if (data["lastNightParts"] != null)
        {
            if (data["lastNightParts"].Type != JTokenType.Integer || data["lastNightParts"].Value<long>() is < 0 or > int.MaxValue)
                throw new ArgumentException("Invalid deconstructor lastNightParts.");
            nextParts = data["lastNightParts"].Value<int>();
        }
        var waitingArray = new JArray();
        if (data["waiting"] != null)
        {
            if (data["waiting"] is not JArray rawWaiting)
                throw new ArgumentException("Invalid deconstructor waiting queue.");
            foreach (var entry in rawWaiting)
            {
                if (entry is not JObject) throw new ArgumentException("Invalid deconstructor waiting item.");
                waitingArray.Add(entry);
            }
        }
        var effectiveData = RemapLegacyLayoutIfNeeded(data);
        remaining.Restore(waitingArray, token => (0, operation.Restore((JObject)token)),
            () => base.ReadData(effectiveData, version, operation));
        cachedModuleVersion = -1;
        lastPendingRetryVersion = -1;
        lastNightParts = nextParts;
    }

    protected override void OnDestroyed()
    {
        try { base.OnDestroyed(); }
        finally { remaining.Clear(); }
    }

    private static JObject RemapLegacyLayoutIfNeeded(JObject data)
    {
        var widthToken = data["outputWidth"];
        if (widthToken != null)
        {
            if (widthToken.Type != JTokenType.Integer || widthToken.Value<long>() != Output.Width)
                throw new ArgumentException("Invalid deconstructor outputWidth.");
            return data;
        }
        var rawContents = (JArray)data["contents"];
        var mapped = new JArray();
        for (int i = 0; i < rawContents.Count; i++)
        {
            if (rawContents[i] is not JObject entry || entry["slot"]?.Type != JTokenType.Integer)
            {
                mapped.Add(rawContents[i]);
                continue;
            }
            long rawSlot = entry["slot"].Value<long>();
            if (rawSlot is < 0 or > LegacyManualSlot)
                throw new ArgumentException("Invalid legacy deconstructor slot.");
            int slot = (int)rawSlot;
            int nextSlot = slot == LegacyManualSlot
                ? ManualSlot
                : slot >= Output.Start
                    ? Output.Start + ((slot - Output.Start) / LegacyOutputWidth) * Output.Width + (slot - Output.Start) % LegacyOutputWidth
                    : slot;
            if (nextSlot == slot) mapped.Add(entry);
            else
            {
                var copy = (JObject)entry.DeepClone();
                copy["slot"] = nextSlot;
                mapped.Add(copy);
            }
        }
        var clone = new JObject();
        foreach (var prop in data.Properties())
            clone[prop.Name] = string.Equals(prop.Name, "contents", StringComparison.Ordinal) ? mapped : prop.Value.DeepClone();
        return clone;
    }

    private static string Format(ShopSession shop, string key, string fallback, params object[] args)
    {
        string raw = shop?.Text("Mechanic", key);
        string template = string.IsNullOrEmpty(raw) || string.Equals(raw, key, StringComparison.Ordinal) ? fallback : raw;
        return args.Length == 0 ? template : string.Format(CultureInfo.CurrentCulture, template, args);
    }
}
