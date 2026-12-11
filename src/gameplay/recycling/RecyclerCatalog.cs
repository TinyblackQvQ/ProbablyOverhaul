using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Reloading;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Recycling;

/// <summary>Per-catalog compiled recycler recipe table built lazily from flows without reading per-instance print records.</summary>
public sealed class RecyclerCatalog
{
    public static int StockRecoveryPercent => 60;
    public static int ProgressScale => 100;
    public static int PayoutThreshold => 10000;
    public static int ChemicalBottleProgressPerCell => 8;
    public static int ChemicalBottleMaxProgressPerCell => 12;

    private static readonly ResourceId GlassCulletId = StockItem.Item("glass_cullet");
    private static readonly ResourceId ScrapMetalId = StockItem.Item("scrap_metal");
    private static readonly ResourceId PrinterPlasticId = StockItem.Item("printer_plastic");
    private static readonly ResourceId CommonElectronicId = StockItem.Item("common_electronic");
    private static readonly ResourceId WineBottleId = StockItem.Item("wine_bottle");
    private static readonly ResourceId SmallBottledWaterId = StockItem.Item("small_bottled_water");
    private static readonly ResourceId AmmoPressId = StockItem.Item("ammo_press");

    private sealed class UsedRecipeCache
    {
        internal ResourceId CleanId { get; set; }
        internal int Capacity { get; set; }
        internal long Cleaned { get; set; }
        internal RecycleResolvedRecipe Recipe { get; set; }
    }

    private readonly ConditionalWeakTable<IGameItem, UsedRecipeCache> usedRecipes = new();
    private readonly Dictionary<ResourceId, int> capacities = new();

    private static readonly HashSet<ResourceId> ChemicalBottleIds = new()
    {
        StockItem.Item("med_bottle_red"),
        StockItem.Item("med_bottle_blue"),
        StockItem.Item("med_bottle_small_pink"),
        StockItem.Item("med_bottle_sulfur"),
        StockItem.Item("med_bottle_catalytic_culture"),
        StockItem.Item("med_bottle_violet"),
        StockItem.Item("med_bottle_orange"),
        StockItem.Item("med_bottle_saltpeter")
    };

    private static readonly HashSet<ResourceId> WaterBottleIds = new()
    {
        StockItem.Item("mini_bottle"),
        StockItem.Item("bottled_water"),
        StockItem.Item("large_bottled_water"),
        StockItem.Item("water_jug")
    };

    private sealed class SupplyInfo
    {
        internal ResourceId Id { get; set; }
        internal ReloadComponentKind Kind { get; set; }
        internal int Caliber { get; set; }
        internal ResourceId OutputAmmoId { get; set; }
        internal bool RequiresPrimer { get; set; }
        internal int PowderUses { get; set; }
        internal double ValuePerUse { get; set; }
    }

    private readonly IItemRegistry items;
    private readonly IItemFactory factory;
    private readonly PublishedDefinitions<PrintProgramDefinition> printPrograms;
    private readonly List<RecycleRecipeDefinition> explicitRecipes;
    private readonly RecycleResolvedRecipe[] resolvedExplicitRecipes;
    private readonly Dictionary<ResourceId, RecycleRecoveryRuleDefinition> baseRecovery = new();
    private readonly Dictionary<ResourceId, RecycleRecoveryRuleDefinition> reloadRecovery = new();
    private readonly object buildLock = new();

    private volatile bool built;
    private Dictionary<ResourceId, RecycleResolvedRecipe> printedRecipes;
    private Dictionary<ResourceId, RecycleResolvedRecipe> packedRecipes;
    private Dictionary<string, RecycleResolvedRecipe> bottleRecipes;
    private IReadOnlyList<ResourceId> standardOutputs;
    private IReadOnlyList<ResourceId> supplyOutputs;
    private HashSet<ResourceId> supplyOutputSet;
    private (int Stock, int Max, int Cells) printedBottleRate;
    private volatile int highestUsefulYieldPercent = 100;

    public RecyclerCatalog(IItemRegistry items, IItemFactory factory,
        PublishedDefinitions<PrintProgramDefinition> printPrograms,
        PublishedDefinitions<RecycleRecipeDefinition> explicitRecipes,
        PublishedDefinitions<RecycleRecoveryRuleDefinition> recoveryRules)
    {
        this.items = items ?? throw new ArgumentNullException(nameof(items));
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        this.printPrograms = printPrograms ?? throw new ArgumentNullException(nameof(printPrograms));
        this.explicitRecipes = new List<RecycleRecipeDefinition>(explicitRecipes ?? throw new ArgumentNullException(nameof(explicitRecipes)));
        this.explicitRecipes.Sort(static (a, b) =>
        {
            int byOrder = a.Order.CompareTo(b.Order);
            return byOrder != 0 ? byOrder : string.CompareOrdinal(a.Id.FullId, b.Id.FullId);
        });
        resolvedExplicitRecipes = new RecycleResolvedRecipe[this.explicitRecipes.Count];
        for (int i = 0; i < this.explicitRecipes.Count; i++)
        {
            var def = this.explicitRecipes[i];
            resolvedExplicitRecipes[i] = new RecycleResolvedRecipe(def.Id.FullId, def.Yields, item => def.Accepts.Value(item), item => def.Portion.Value(item));
        }
        foreach (var rule in recoveryRules ?? throw new ArgumentNullException(nameof(recoveryRules)))
        {
            if (rule.ReloadChipsOnly) reloadRecovery[rule.InputMaterialId] = rule;
            else baseRecovery[rule.InputMaterialId] = rule;
        }
    }

    public IReadOnlyList<ResourceId> StandardOutputs { get { EnsureBuilt(); return standardOutputs; } }
    public IReadOnlyList<ResourceId> SupplyOutputs { get { EnsureBuilt(); return supplyOutputs; } }
    public bool IsSupplyOutput(ResourceId id) { EnsureBuilt(); return supplyOutputSet.Contains(id); }
    public int HighestUsefulYieldPercent { get { EnsureBuilt(); return highestUsefulYieldPercent; } }

    public RecycleResolvedRecipe FindRecipe(IGameItem item)
    {
        if (item == null || item.Lifecycle != ItemLifecycle.Alive) return null;
        EnsureBuilt();

        for (int i = 0; i < resolvedExplicitRecipes.Length; i++)
        {
            var recipe = resolvedExplicitRecipes[i];
            if (recipe.Accepts(item))
                return recipe;
        }

        if (item.TryGet<IMaterialUnitSource>(out var packed))
            return FindPackedRecipe(packed.MaterialId);

        if (item.TryGet<IUsedCasing>(out var used) && IsBare(item) && UsedRecipe(item, used) is {} cleaned)
            return cleaned;

        if (printedRecipes.TryGetValue(item.Definition.Id, out var printed) && printed.Accepts(item))
            return printed;

        return FindBottleRecipe(item);
    }

    public static (int Part, int Whole) GetPortion(RecycleResolvedRecipe recipe, IGameItem item)
    {
        if (item == null) return (1, 1);
        if (item.TryGet<IMaterialUnitSource>(out _)) return (1, 1);
        if (recipe?.Portion != null) return recipe.Portion(item);
        if (item.TryGet<IReloadComponent>(out _)) return GetUsesPortion(item);
        return (1, 1);
    }

    public static (int Part, int Whole) GetUsesPortion(IGameItem item)
    {
        if (item == null) return (1, 1);
        if (item.TryGet<IReloadComponent>(out var comp) && comp.IsSingle) return (1, 1);
        if (item.TryGet<IUseCountItem>(out var counter) && counter.MaxUses > 0)
            return (Math.Max(0, counter.Uses), counter.MaxUses);
        return (1, 1);
    }

    public static int GetGain(int progress, int maxProgress, int yieldPercent) =>
        (int)Math.Min(int.MaxValue, Math.Min((long)maxProgress * ProgressScale, Math.Max(1, (long)progress * yieldPercent)));

    public static int ScaleGain(int gain, (int Part, int Whole) portion)
    {
        if (portion.Whole <= 0 || portion.Part >= portion.Whole) return gain;
        if (portion.Part <= 0) return 0;
        return (int)((long)gain * portion.Part / portion.Whole);
    }

    public static bool IsBare(IGameItem item)
    {
        if (item == null) return false;
        if (item.Components.Contents?.PhysicalChildren is { } children)
            foreach (var child in children)
                if (child != null) return false;
        if (item.TryGet<ILiquidContainer>(out var liquid) && liquid.Contents != null && liquid.Contents.Volume > 0)
            return false;
        return true;
    }

    private static bool IsEmptyWineBottle(IGameItem item) =>
        item != null && item.Definition.Id.Equals(WineBottleId) &&
        (!item.TryGet<IWineBottle>(out var wine) || wine.Stage == WineStage.Preparing) &&
        IsBare(item);

    public static int CountCells(ShapeGrid grid)
    {
        if (grid == null) return 0;
        int cells = 0;
        for (int y = 0; y < grid.Height; y++)
            for (int x = 0; x < grid.Width; x++)
                if (grid.Contains(x, y)) cells++;
        return cells;
    }

    private void EnsureBuilt()
    {
        if (built) return;
        lock (buildLock)
        {
            if (built) return;
            printedRecipes = new Dictionary<ResourceId, RecycleResolvedRecipe>();
            packedRecipes = new Dictionary<ResourceId, RecycleResolvedRecipe>();
            bottleRecipes = new Dictionary<string, RecycleResolvedRecipe>(StringComparer.Ordinal);
            var supplies = new List<ResourceId>();
            supplyOutputSet = new HashSet<ResourceId>();
            var standard = new List<ResourceId> { GlassCulletId, ScrapMetalId, PrinterPlasticId, CommonElectronicId };
            var standardSet = new HashSet<ResourceId>(standard);

            foreach (var rule in baseRecovery.Values.Concat(reloadRecovery.Values))
                if (standardSet.Add(rule.OutputItemId))
                    standard.Add(rule.OutputItemId);

            BuildPrintedRecipes(GetCapacity);
            AddAmmoRecipes(GetCapacity, supplies);
            for (int i = 0; i < explicitRecipes.Count; i++)
                for (int j = 0; j < explicitRecipes[i].Yields.Count; j++)
                {
                    var outputId = explicitRecipes[i].Yields[j].OutputId;
                    if (!supplyOutputSet.Contains(outputId) && standardSet.Add(outputId))
                        standard.Add(outputId);
                }
            ComputePrintedBottleRate();
            highestUsefulYieldPercent = ComputeHighestUsefulYield();
            standardOutputs = standard.AsReadOnly();
            supplyOutputs = supplies.AsReadOnly();
            built = true;
        }
    }

    private void BuildPrintedRecipes(Func<ResourceId, int> getCapacity)
    {
        var shares = new Dictionary<ResourceId, Dictionary<ResourceId, (long Amount, int Count)>>();
        foreach (var program in printPrograms)
        {
            if (program.Count <= 0 || program.Materials.Count == 0 || program.Target.Kind != "item") continue;
            int count = program.Count;
            if (program.Kind == PrintKind.Parts) count = Math.Max(count, 5);
            int capacityMultiplier = 1;
            bool isReloadChip = program.OutputInUses;
            if (isReloadChip)
            {
                if (program.IngotUnitsPercent is { Length: > 0 } percents)
                {
                    int maxPct = percents[percents.Length - 1];
                    int scaled = Math.Max(1, (int)Math.Round(count * (maxPct / 100.0), MidpointRounding.ToEven));
                    count = Math.Max(count, scaled);
                }
                capacityMultiplier = Math.Max(1, getCapacity(program.Target));
            }

            var chipTotals = new Dictionary<ResourceId, long>();
            for (int i = 0; i < program.Materials.Count; i++)
            {
                var mat = program.Materials[i];
                if (mat.Count <= 0) continue;
                if (!baseRecovery.TryGetValue(mat.ItemId, out var rule) &&
                    !(isReloadChip && reloadRecovery.TryGetValue(mat.ItemId, out rule)))
                    continue;
                chipTotals.TryGetValue(rule.OutputItemId, out long prev);
                chipTotals[rule.OutputItemId] = prev + (long)mat.Count * rule.ProgressPerUnit * capacityMultiplier;
            }

            if (!shares.TryGetValue(program.Target, out var existing))
            {
                existing = new Dictionary<ResourceId, (long, int)>();
                foreach (var pair in chipTotals) existing[pair.Key] = (pair.Value, count);
                shares[program.Target] = existing;
                continue;
            }
            foreach (var key in existing.Keys.ToList())
            {
                if (!chipTotals.TryGetValue(key, out long newAmount))
                {
                    existing.Remove(key);
                    continue;
                }
                var (prevAmount, prevCount) = existing[key];
                if (newAmount * prevCount < prevAmount * count)
                    existing[key] = (newAmount, count);
            }
        }

        foreach (var pair in shares)
        {
            var yields = new List<RecycleYieldSpec>();
            foreach (var entry in pair.Value)
            {
                long amount = entry.Value.Amount;
                int count = entry.Value.Count;
                int progress = (int)Math.Max(1L, amount * StockRecoveryPercent / ((long)count * 100L));
                int maxProgress = (int)Math.Max(progress, (amount + count - 1L) / count - 1L);
                yields.Add(new RecycleYieldSpec(entry.Key, progress, maxProgress));
            }
            if (yields.Count == 0) continue;
            var targetId = pair.Key;
            bool isWine = targetId.Equals(WineBottleId);
            bool usesPortion = items.TryGet(targetId, out _) && IsReloadComponentItem(targetId);
            printedRecipes[targetId] = new RecycleResolvedRecipe(
                targetId.FullId,
                yields.AsReadOnly(),
                item => item.Definition.Id.Equals(targetId) && (isWine ? IsEmptyWineBottle(item) : IsBare(item)),
                usesPortion ? GetUsesPortion : null);
        }
    }

    private bool IsReloadComponentItem(ResourceId id)
    {
        var probe = factory.Create(id);
        try { return probe.TryGet<IReloadComponent>(out _); }
        finally { probe.Destroy(); }
    }

    private int GetCapacity(ResourceId id)
    {
        if (capacities.TryGetValue(id, out var capacity)) return capacity;
        capacity = 1;
        if (items.TryGet(id, out _))
        {
            var probe = factory.Create(id);
            try
            {
                if (!(probe.TryGet<IReloadComponent>(out var supply) && supply.IsSingle) &&
                    probe.TryGet<IUseCountItem>(out var count))
                    capacity = Math.Max(1, count.MaxUses);
            }
            finally { probe.Destroy(); }
        }
        return capacities[id] = capacity;
    }

    private static int UsesCapacity(IGameItem item) =>
        item.TryGet<IUseCountItem>(out var count) ? Math.Max(1, count.MaxUses) : 1;

    private RecycleResolvedRecipe UsedRecipe(IGameItem item, IUsedCasing used)
    {
        var cleanId = used.CleanCasingId;
        if (!printedRecipes.TryGetValue(cleanId, out var clean)) return null;
        var usedId = item.Definition.Id;
        int capacity = UsesCapacity(item);
        lock (buildLock)
        {
            long cleaned = items.TryGet(AmmoPressId, out var definition) && definition is AmmoPressDefinition press
                ? press.CleanYieldHandler.Value(capacity, press.MaxSpeedUpgrades)
                : capacity + (long)capacity / 2;
            if (cleaned <= 0) return null;
            var cached = usedRecipes.GetOrCreateValue(item);
            if (cached.Recipe != null && cached.CleanId.Equals(cleanId) && cached.Capacity == capacity && cached.Cleaned == cleaned)
                return cached.Recipe;
            int cleanCapacity = GetCapacity(cleanId);
            int Scale(int value) => (int)Math.Clamp(value * cleaned / cleanCapacity, 1L, int.MaxValue);
            var yields = new List<RecycleYieldSpec>(clean.Yields.Count);
            foreach (var output in clean.Yields)
                yields.Add(new RecycleYieldSpec(output.OutputId, Scale(output.Progress), Scale(output.MaxProgress)));
            cached.CleanId = cleanId;
            cached.Capacity = capacity;
            cached.Cleaned = cleaned;
            cached.Recipe = new RecycleResolvedRecipe(usedId.FullId, yields.AsReadOnly(),
                candidate => candidate.Definition.Id.Equals(usedId) && candidate.TryGet<IUsedCasing>(out var casing) &&
                    casing.CleanCasingId.Equals(cleanId) && UsesCapacity(candidate) == capacity && IsBare(candidate), GetUsesPortion);
            UpdateHighestUsefulYield(yields);
            return cached.Recipe;
        }
    }

    private void AddAmmoRecipes(Func<ResourceId, int> getCapacity, List<ResourceId> outputs)
    {
        var supplies = new List<SupplyInfo>();
        var candidates = new HashSet<ResourceId>()
        {
            BlackPowderContent.GunpowderId,
            StockItem.Item("primer")
        };
        foreach (var program in printPrograms)
            if (program.OutputInUses && program.Target.Kind == "item")
                candidates.Add(program.Target);
        var allDefs = items as IEnumerable<ItemDefinition> ?? Array.Empty<ItemDefinition>();
        foreach (var def in allDefs)
            if (HasCategory(def, BlackPowderContent.SecuritySupplyCategory))
                candidates.Add(def.Id);
        foreach (var id in candidates)
        {
            if (!items.TryGet(id, out _)) continue;
            var probe = factory.Create(id);
            try
            {
                if (!probe.TryGet<IReloadComponent>(out var comp)) continue;
                int cap = comp.IsSingle ? 1 : Math.Max(1, getCapacity(id));
                var info = new SupplyInfo
                {
                    Id = id,
                    Kind = comp.Kind,
                    Caliber = comp.Caliber,
                    ValuePerUse = (double)comp.FullValue / cap
                };
                if (probe.TryGet<IReloadProjectile>(out var proj))
                {
                    info.OutputAmmoId = proj.OutputAmmoId;
                    info.RequiresPrimer = proj.RequiresPrimer;
                    info.PowderUses = proj.PowderUses;
                }
                supplies.Add(info);
            }
            finally { probe.Destroy(); }
        }

        SupplyInfo Cheapest(ReloadComponentKind kind, int caliber)
        {
            SupplyInfo best = null;
            for (int i = 0; i < supplies.Count; i++)
            {
                var s = supplies[i];
                if (s.Kind == kind && (caliber < 0 || s.Caliber == caliber) && (best == null || s.ValuePerUse < best.ValuePerUse))
                    best = s;
            }
            return best;
        }

        for (int i = 0; i < supplies.Count; i++)
        {
            var proj = supplies[i];
            if (proj.Kind != ReloadComponentKind.Projectile || proj.OutputAmmoId.Kind != "item") continue;
            if (!items.TryGet(proj.OutputAmmoId, out _) || printedRecipes.ContainsKey(proj.OutputAmmoId)) continue;
            var yields = new List<RecycleYieldSpec>();
            void Add(SupplyInfo supply, int uses)
            {
                if (supply == null || uses <= 0) return;
                yields.Add(new RecycleYieldSpec(supply.Id, StockRecoveryPercent * uses, 100 * uses - 1));
                if (supplyOutputSet.Add(supply.Id)) outputs.Add(supply.Id);
            }
            Add(proj, 1);
            Add(Cheapest(ReloadComponentKind.Casing, proj.Caliber), 1);
            Add(Cheapest(ReloadComponentKind.Powder, -1), proj.PowderUses);
            if (proj.RequiresPrimer) Add(Cheapest(ReloadComponentKind.Primer, -1), 1);
            if (yields.Count == 0) continue;
            var ammoId = proj.OutputAmmoId;
            printedRecipes[ammoId] = new RecycleResolvedRecipe(
                ammoId.FullId,
                yields.AsReadOnly(),
                item => item.Definition.Id.Equals(ammoId) && IsBare(item));
        }
    }

    private void ComputePrintedBottleRate()
    {
        printedBottleRate = default;
        if (!printedRecipes.TryGetValue(SmallBottledWaterId, out var recipe)) return;
        int stock = 0, max = 0;
        for (int i = 0; i < recipe.Yields.Count; i++)
            if (recipe.Yields[i].OutputId.Equals(PrinterPlasticId))
            {
                stock = recipe.Yields[i].Progress;
                max = recipe.Yields[i].MaxProgress;
            }
        if (stock <= 0 || !items.TryGet(SmallBottledWaterId, out _)) return;
        var bottleProbe = factory.Create(SmallBottledWaterId);
        try { printedBottleRate = (stock, max, CountCells(bottleProbe.Shape.Grid)); }
        finally { bottleProbe.Destroy(); }
    }

    private RecycleResolvedRecipe FindPackedRecipe(ResourceId materialId)
    {
        lock (buildLock)
        {
            if (packedRecipes.TryGetValue(materialId, out var cached)) return cached;
            packedRecipes[materialId] = null;
            RecycleResolvedRecipe resolved = null;
            if (items.TryGet(materialId, out _))
            {
                var probe = factory.Create(materialId);
                try { resolved = FindRecipe(probe); }
                finally { probe.Destroy(); }
            }
            packedRecipes[materialId] = resolved;
            return resolved;
        }
    }

    private RecycleResolvedRecipe FindBottleRecipe(IGameItem item)
    {
        var id = item.Definition.Id;
        if (printedRecipes.ContainsKey(id) || !IsBare(item)) return null;
        bool isChemical = ChemicalBottleIds.Contains(id);
        if (!isChemical && !WaterBottleIds.Contains(id)) return null;
        int cells = CountCells(item.Shape.Grid);
        if (cells <= 0) return null;
        string key = (isChemical ? "chemical_bottle_" : "water_bottle_") + cells;
        lock (buildLock)
        {
            if (bottleRecipes.TryGetValue(key, out var cached)) return cached;
            int progress, maxProgress;
            if (isChemical)
            {
                progress = ChemicalBottleProgressPerCell * cells;
                maxProgress = ChemicalBottleMaxProgressPerCell * cells;
            }
            else
            {
                if (printedBottleRate.Cells <= 0) return null;
                progress = Math.Max(1, printedBottleRate.Stock * cells / printedBottleRate.Cells);
                maxProgress = Math.Max(progress, printedBottleRate.Max * cells / printedBottleRate.Cells);
            }
            var recipe = new RecycleResolvedRecipe(
                key,
                new[] { new RecycleYieldSpec(PrinterPlasticId, progress, maxProgress) },
                other => (isChemical ? ChemicalBottleIds.Contains(other.Definition.Id) : WaterBottleIds.Contains(other.Definition.Id)) &&
                         !printedRecipes.ContainsKey(other.Definition.Id) && IsBare(other) && CountCells(other.Shape.Grid) == cells);
            bottleRecipes[key] = recipe;
            UpdateHighestUsefulYield(recipe.Yields);
            return recipe;
        }
    }

    private int ComputeHighestUsefulYield()
    {
        int best = 100;
        for (int i = 0; i < explicitRecipes.Count; i++)
            best = Math.Max(best, MaxYieldFor(explicitRecipes[i].Yields));
        foreach (var recipe in printedRecipes.Values)
            best = Math.Max(best, MaxYieldFor(recipe.Yields));
        return best;
    }

    private void UpdateHighestUsefulYield(IReadOnlyList<RecycleYieldSpec> yields) =>
        highestUsefulYieldPercent = Math.Max(highestUsefulYieldPercent, MaxYieldFor(yields));

    private static int MaxYieldFor(IReadOnlyList<RecycleYieldSpec> yields)
    {
        int best = 100;
        for (int i = 0; i < yields.Count; i++)
        {
            var y = yields[i];
            if (y.Progress > 0)
            {
                long ceiling = ((long)y.MaxProgress * 100 + y.Progress - 1) / y.Progress;
                best = Math.Max(best, (int)Math.Min(int.MaxValue, ceiling));
            }
        }
        return best;
    }

    private static bool HasCategory(ItemDefinition def, ResourceId categoryId)
    {
        var list = def.Categories;
        for (int i = 0; i < list.Count; i++)
            if (list[i].Id.Equals(categoryId)) return true;
        return false;
    }
}
