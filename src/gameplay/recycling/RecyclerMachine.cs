using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Reloading;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Scavenging;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Recycling;

/// <summary>Overnight 3x3 workstation that breaks junk, glass, bare bottles, ammo, and 3D-printed items into fixed-point material pools.</summary>
public class RecyclerMachine : ProcessingWorkstation, IRecyclerMachine
{
    public const int BatterySlot = 0;
    public static readonly SlotGrid Input = new(36, 7, 5);
    public static readonly SlotGrid Output = new(71, 7, 5);
    public const int ManualSlot = 106;

    public static int BasePowerUse => 6;
    public static int BaseItemsPerNight => 4;
    public static int MinYieldPercent => 25;

    private static readonly ResourceId NoteId = StockItem.Item("postit");

    private readonly IItemRegistry registry;
    private readonly RecyclerCatalog catalog;
    private readonly Dictionary<ResourceId, int> progressX100 = new();
    private readonly IReadOnlyDictionary<ResourceId, int> readOnlyProgress;
    private readonly PendingSlotItems<int> remaining = new();
    private bool producing;
    private int lastNightCount;
    private int cachedModuleVersion = -1;
    private ModuleStats cachedModuleStats;
    private int lastPendingRetryVersion = -1;

    public IUnplacedItemContents RemainingBuffer => remaining;
    public int LastNightCount => lastNightCount;
    public IReadOnlyDictionary<ResourceId, int> ProgressX100 => readOnlyProgress;

    public int ItemsPerNight
    {
        get
        {
            var stats = ReadModuleStats();
            return Math.Max(1, (int)Math.Round(BaseItemsPerNight * (100.0 + stats.Performance) / 100.0, MidpointRounding.AwayFromZero));
        }
    }

    public int YieldPercent
    {
        get
        {
            var stats = ReadModuleStats();
            return (int)Math.Clamp(100L + stats.Quality, MinYieldPercent, int.MaxValue);
        }
    }

    public int DisplayedYieldPercent => Math.Min(YieldPercent, catalog.HighestUsefulYieldPercent);

    public override int PowerDraw
    {
        get
        {
            var stats = ReadModuleStats();
            return (int)Math.Clamp(BasePowerUse - (long)BasePowerUse * stats.Efficiency / 100, 1, int.MaxValue);
        }
    }

    public event Action<IGameItem, int> Recycled;

    public RecyclerMachine(WorkstationDefinition definition, IItemFactory factory, IItemRegistry registry, RecyclerCatalog catalog)
        : base(definition, factory, ManualSlot + 1, (item, slot) => AcceptsStatic(catalog, item, slot), null, null, true, Modules, Input, Output)
    {
        this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
        this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        readOnlyProgress = new ReadOnlyDictionary<ResourceId, int>(progressX100);
        PreferredOutput = Output;
    }

    private static bool AcceptsStatic(RecyclerCatalog catalog, IGameItem item, int slot)
    {
        if (item == null) return false;
        if (slot == BatterySlot) return item.TryGet<IItemPower>(out _);
        if (slot == ManualSlot) return item.Definition.Id.Equals(NoteId);
        if (Modules.ContainsIndex(slot)) return item.TryGet<IMachineModule>(out _);
        if (Input.ContainsIndex(slot)) return item.TryGet<IGridAccessory>(out _) || item.Components.Possession?.Owner is Player && catalog.FindRecipe(item) != null;
        if (Output.ContainsIndex(slot)) return item.TryGet<IGridAccessory>(out _);
        return false;
    }

    public bool CanAcceptInput(IGameItem item) =>
        item != null && item.Lifecycle == ItemLifecycle.Alive &&
        item.Components.Possession?.Owner is Player &&
        catalog.FindRecipe(item) != null;

    public override bool AcceptsSlotItem(IGameItem item, int index) =>
        producing && Output.ContainsIndex(index) || base.AcceptsSlotItem(item, index);

    public override bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null) =>
        producing && Output.ContainsIndex(index)
            ? item?.Lifecycle == ItemLifecycle.Alive && !ReferenceEquals(item, Owner)
            : base.CanPutItem(item, index, rotation, side);

    protected override bool AcceptsStoredItem(IGameItem item, int index) =>
        Output.ContainsIndex(index) || Input.ContainsIndex(index) && catalog.FindRecipe(item) != null || base.AcceptsStoredItem(item, index);

    public override bool IsSocketSlot(int slot) => slot == BatterySlot || slot == ManualSlot;

    public int GetProgressX100(ResourceId outputId) =>
        progressX100.TryGetValue(outputId, out int value) ? value : 0;

    private void SetProgressX100(ResourceId outputId, int value)
    {
        if (value <= 0) progressX100.Remove(outputId);
        else progressX100[outputId] = value;
    }

    private ModuleStats ReadModuleStats()
    {
        int version = Owner?.Components.InformationVersion ?? Storage.Version;
        if (cachedModuleVersion == version) return cachedModuleStats;
        cachedModuleStats = ModuleStats.FromBay(Storage, Modules);
        cachedModuleVersion = version;
        return cachedModuleStats;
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

    public override bool ProcessOnce(ItemProcessTrigger trigger)
    {
        if (Busy || Owner?.Lifecycle != ItemLifecycle.Alive) return false;
        if (trigger == ItemProcessTrigger.Overnight && OutingStashScope.IsPowerSuppressed(Owner)) return false;
        Busy = true;
        try
        {
            if (lastNightCount != 0)
            {
                lastNightCount = 0;
                MarkDataChanged();
            }
            if (remaining.Count > 0)
            {
                int before = remaining.Count;
                FlushRemaining();
                if (remaining.Count != before) MarkDataChanged();
            }

            if (progressX100.Count > 0) FlushOutputs();
            int itemsPerNight = ItemsPerNight;
            int yieldPercent = YieldPercent;
            int powerCost = PowerDraw;
            int recycled = 0;
            bool stop = false;
            var snapshot = ReloadComponent.ItemsInGridOrder(Storage, Input);
            for (int idx = 0; idx < snapshot.Count && !stop; idx++)
            {
                var item = snapshot[idx];
                if (item.Lifecycle != ItemLifecycle.Alive || item.Components.Possession?.Owner is not Player) continue;
                var recipe = catalog.FindRecipe(item);
                if (recipe == null) continue;
                bool isPacked = item.TryGet<IMaterialUnitSource>(out var packed);
                int count = isPacked ? packed.UnitCount : 1;
                for (int unit = 0; unit < count; unit++)
                {
                    if (recycled >= itemsPerNight) { stop = true; break; }
                    using var draw = isPacked ? new MaterialDraw() : null;
                    if (isPacked)
                    {
                        draw.Add(packed, 1);
                        if (!draw.Pay(At(0)?.Get<IItemPower>(), recycled == 0 ? powerCost : 0)) break;
                    }
                    else if (recycled == 0 && !Draw(powerCost)) { stop = true; break; }
                    var portion = isPacked ? (1, 1) : RecyclerCatalog.GetPortion(recipe, item);
                    if (!isPacked) item.Destroy();
                    for (int y = 0; y < recipe.Yields.Count; y++)
                    {
                        var spec = recipe.Yields[y];
                        int gain = RecyclerCatalog.ScaleGain(RecyclerCatalog.GetGain(spec.Progress, spec.MaxProgress, yieldPercent), portion);
                        if (gain > 0) SetProgressX100(spec.OutputId, (int)Math.Min(int.MaxValue, (long)GetProgressX100(spec.OutputId) + gain));
                    }
                    recycled++;
                    FlushOutputs();
                }
            }

            if (recycled > 0)
            {
                lastNightCount = recycled;
                ModuleAffixes.AfterRun(Storage, Modules);
                MarkDataChanged();
                Recycled?.Invoke(Owner, recycled);
                return true;
            }
            return false;
        }
        finally
        {
            Busy = false;
        }
    }

    private void FlushOutputs()
    {
        var standard = catalog.StandardOutputs;
        for (int i = 0; i < standard.Count; i++)
        {
            var outputId = standard[i];
            while (GetProgressX100(outputId) >= RecyclerCatalog.PayoutThreshold && registry.TryGet(outputId, out _))
                PlaceCreated(Factory.Create(outputId));
        }
        var supplies = catalog.SupplyOutputs;
        for (int i = 0; i < supplies.Count; i++)
        {
            var supplyId = supplies[i];
            while (GetProgressX100(supplyId) >= RecyclerCatalog.PayoutThreshold && registry.TryGet(supplyId, out _))
                if (!PlaceSupplyUse(supplyId)) break;
        }
    }

    private bool PlaceSupplyUse(ResourceId supplyId)
    {
        var ownerPlayer = Owner?.Components.Possession?.Owner as Player;
        foreach (var existing in ReloadComponent.ItemsInGridOrder(Storage, Output))
        {
            if (!existing.Definition.Id.Equals(supplyId)) continue;
            if (existing.Components.Possession?.Owner is not Player existingOwner) continue;
            if (ownerPlayer != null && !ReferenceEquals(existingOwner, ownerPlayer)) continue;
            if (existing.TryGet<IReloadComponent>(out var comp) && comp.IsSingle) continue;
            if (existing.TryGet<IUseCountItem>(out var counter) && counter.Uses < counter.MaxUses)
            {
                int before = counter.Uses;
                try { counter.SetUses(before + 1); }
                finally { if (counter.Uses > before) SpendProgress(supplyId); }
                return counter.Uses > before;
            }
        }
        var created = Factory.Create(supplyId);
        try
        {
            if ((!created.TryGet<IReloadComponent>(out var createdComp) || !createdComp.IsSingle) &&
                created.TryGet<IUseCountItem>(out var createdCounter) && createdCounter.MaxUses > 0)
                createdCounter.SetUses(1);
        }
        catch
        {
            created.Destroy();
            throw;
        }
        PlaceCreated(created);
        return true;
    }

    private void SpendProgress(ResourceId id) =>
        SetProgressX100(id, GetProgressX100(id) - RecyclerCatalog.PayoutThreshold);

    private void PlaceCreated(IGameItem made)
    {
        using var transfer = ItemPossession.BeginTransfer();
        bool delivered = false;
        try
        {
            if (Owner?.Components.Possession != null) ItemPossession.Transfer(made, Owner.Components.Possession);
            delivered = TryPutInOutput(made) || !OutingStashScope.IsPowerSuppressed(Owner) && TryDeliverOverflow(made);
            if (!delivered) remaining.Add(0, made);
        }
        finally
        {
            if (delivered || made.IsHeld() || made.Lifecycle != ItemLifecycle.Alive) SpendProgress(made.Definition.Id);
            else made.Destroy();
        }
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
        finally
        {
            producing = false;
        }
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
        int capacity = ItemsPerNight;
        output.Add(new ItemInfoEntry(
            Format(shop, "mech_recycler_tooltip_capacity", "Recycling Capacity: {0} Items per night", capacity),
            null, BonusStyle(capacity, BaseItemsPerNight)));
        int displayed = DisplayedYieldPercent;
        int delta = displayed - 100;
        string signed = (delta >= 0 ? "+" : "-") + Math.Abs(delta).ToString(CultureInfo.InvariantCulture);
        output.Add(new ItemInfoEntry(
            Format(shop, "mech_recycler_tooltip_yield_bonus", "Yield Bonus: {0}%", signed),
            null, BonusStyle(displayed, 100)));
        if (lastNightCount > 0)
        {
            output.Add(new ItemInfoEntry(
                Format(shop, "mech_recycler_tooltip_last_night", "Items Recycled (Last Night): {0}", lastNightCount),
                null, ItemHintStyle.Reward));
        }
        WriteProgressList(shop, output, catalog.StandardOutputs);
        WriteProgressList(shop, output, catalog.SupplyOutputs);
    }

    private void WriteProgressList(ShopSession shop, IItemInfoWriter output, IReadOnlyList<ResourceId> ids)
    {
        for (int i = 0; i < ids.Count; i++)
        {
            var id = ids[i];
            int current = GetProgressX100(id);
            if (current <= 0) continue;
            int pct = (int)Math.Clamp((long)current * 100L / RecyclerCatalog.PayoutThreshold, 0, 100);
            string fallback = registry.TryGet(id, out var def) ? def.DefaultName ?? id.Id : id.Id;
            string name = shop?.Texts?.ForSource(id.Source).Bind(id, "name", fallback).Value ?? fallback;
            output.Add(new ItemInfoEntry($"{name}: {pct}%", Math.Min(current, RecyclerCatalog.PayoutThreshold),
                RecyclerCatalog.PayoutThreshold, null, ItemHintStyle.Progress));
        }
    }

    private static ItemHintStyle BonusStyle(int value, int stock) =>
        value > stock ? ItemHintStyle.Reward : value < stock ? ItemHintStyle.Caution : ItemHintStyle.Label;

    public override JObject SaveData(IItemFactory operation)
    {
        var data = base.SaveData(operation);
        if (lastNightCount > 0) data["lastNightCount"] = lastNightCount;
        if (progressX100.Count > 0)
        {
            var map = new JObject();
            foreach (var pair in progressX100) map[pair.Key.FullId] = pair.Value;
            data["progress"] = map;
        }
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
            throw new ArgumentException("Invalid recycler snapshot.");
        int nextLast = 0;
        if (data["lastNightCount"] != null)
        {
            if (data["lastNightCount"].Type != JTokenType.Integer || data["lastNightCount"].Value<long>() is < 0 or > int.MaxValue)
                throw new ArgumentException("Invalid recycler lastNightCount.");
            nextLast = data["lastNightCount"].Value<int>();
        }
        var nextProgress = new Dictionary<ResourceId, int>();
        if (data["progress"] != null)
        {
            if (data["progress"] is not JObject map) throw new ArgumentException("Invalid recycler progress map.");
            foreach (var prop in map.Properties())
            {
                if (prop.Value.Type != JTokenType.Integer || prop.Value.Value<long>() is < 0 or > 10_000_000)
                    throw new ArgumentException("Invalid recycler progress value: " + prop.Name);
                var parsedId = ResourceId.Parse(prop.Name);
                if (parsedId.Kind != "item")
                    throw new ArgumentException("Invalid recycler progress item ID: " + prop.Name);
                int val = prop.Value.Value<int>();
                if (val > 0) nextProgress[parsedId] = val;
            }
        }
        var waitingArray = new JArray();
        if (data["waiting"] != null)
        {
            if (data["waiting"] is not JArray rawWaiting)
                throw new ArgumentException("Invalid recycler waiting queue.");
            foreach (var entry in rawWaiting)
            {
                if (entry is not JObject) throw new ArgumentException("Invalid recycler waiting item.");
                waitingArray.Add(entry);
            }
        }
        remaining.Restore(waitingArray, token => (0, operation.Restore((JObject)token)),
            () => base.ReadData(data, version, operation));
        cachedModuleVersion = -1;
        lastPendingRetryVersion = -1;
        lastNightCount = nextLast;
        progressX100.Clear();
        foreach (var pair in nextProgress) progressX100[pair.Key] = pair.Value;
    }

    protected override void OnDestroyed()
    {
        try { base.OnDestroyed(); }
        finally { remaining.Clear(); }
    }

    private static string Format(ShopSession shop, string key, string fallback, params object[] args)
    {
        string raw = shop?.Text("Mechanic", key);
        string template = string.IsNullOrEmpty(raw) || string.Equals(raw, key, StringComparison.Ordinal) ? fallback : raw;
        return args.Length == 0 ? template : string.Format(CultureInfo.CurrentCulture, template, args);
    }
}
