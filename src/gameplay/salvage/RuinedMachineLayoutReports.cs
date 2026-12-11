using System;
using System.Collections.Generic;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using static ProbablyOverhaul.Salvage.RuinedMachineLayoutAnalyzer;

namespace ProbablyOverhaul.Salvage;

/// <summary>Reads a machine's current section without opening it or generating hidden contents.</summary>
public interface IRuinedMachineLayoutInspection : IItemComponent
{
    AnalysisReport AnalyzeLayout(bool isInternal);
}

/// <summary>Valuation session for the layout editor. Sampling caches belong to this catalog and this request.</summary>
public sealed class RuinedMachineLayoutReports
{
    private readonly IItemFactory factory;
    private readonly IItemRegistry registry;
    private readonly Random random;
    private readonly Dictionary<string, double> itemValues = new();
    private readonly Dictionary<(string Id, int Size), double> cells = new();
    private readonly Dictionary<(int Score, int Size), double> caches = new();
    private readonly Dictionary<string, (double Sum, int Count)> moduleShapes = new();
    private double? moduleAverage;

    public RuinedMachineLayoutReports(IItemFactory factory, IItemRegistry registry, Random random = null)
    {
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
        this.random = random ?? new Random();
    }

    public AnalysisReport Analyze(SlotStorage storage, SlotGrid grid, int size, bool isInternal) =>
        RuinedMachineLayoutAnalyzer.Analyze(storage, grid, size, isInternal, this, null);

    public AnalysisReport AnalyzeTemplate(RuinedMachineLayoutDefinition layout)
    {
        if (layout == null) throw new ArgumentNullException(nameof(layout));
        var trays = RuinedMachineLayoutLoader.CreateScratch(layout.Size, factory);
        var grid = layout.IsInternal ? trays.Internal : trays.External;
        var entries = new Dictionary<IGameItem, RuinedMachineLayoutEntry>(ItemReferenceComparer.Instance);
        try
        {
            int skipped = RuinedMachineLayoutLoader.ApplyEntries(trays, grid, layout, layout.Size, factory, registry,
                false, false, false, false, null, random, entries.Add);
            var report = RuinedMachineLayoutAnalyzer.Analyze(trays.Slots, grid, layout.Size, layout.IsInternal, this, entries);
            if (skipped > 0) report.Errors.Add($"{skipped} template entries could not be placed.");
            return report;
        }
        finally { trays.ClearGridInternal(grid); }
    }

    public RuinedMachineLayoutStatistics SampleGenerated(int size, bool isInternal, int samples)
    {
        if (samples < 1) throw new ArgumentOutOfRangeException(nameof(samples));
        var rules = RuinedMachineLayoutParams.ForSize(size);
        var stats = new RuinedMachineLayoutStatistics();
        for (int i = 0; i < samples; i++)
        {
            var trays = RuinedMachineLayoutLoader.CreateScratch(size, factory);
            var grid = isInternal ? trays.Internal : trays.External;
            try
            {
                if (isInternal)
                    RuinedMachineGenerator.PopulateInternalGrid(trays, grid, rules, factory, registry, random: random);
                else
                    RuinedMachineGenerator.PopulateExternalGrid(trays, grid, rules, factory, registry, random);
                stats.Add(Analyze(trays.Slots, grid, size, isInternal));
            }
            finally { trays.ClearGridInternal(grid); }
        }
        return stats;
    }

    internal double PartValue(AnalyzedPart part, int size, RuinedMachineLayoutEntry template)
    {
        return part.Kind switch
        {
            PartKind.Screw => IdValue("nuts_metal") * (RuinedMachineLayoutParams.ScrewMetalScrewChance / 100.0),
            PartKind.Wire => IdValue("wire") * (RuinedMachineLayoutParams.WireSalvageChance / 100.0),
            PartKind.AccessPanel or PartKind.CachePanel or PartKind.Plating => IdValue("scrap_metal"),
            PartKind.Device => IdValue("common_electronic"),
            PartKind.Swiper or PartKind.Unsupported => 0,
            _ when template?.Id == "@random_module" => ModuleValue(RuinedMachineLayoutLoader.ShapeKey(part.Item)),
            PartKind.Cell when template != null && !int.TryParse(template.Opt, out _) => CellValue(template.Id, size),
            _ => ItemValue(part.Item)
        };
    }

    private static double ItemValue(IGameItem item) =>
        (double)item.BaseUnitValue * (item.TryGet<IItemUnitCount>(out var units) ? Math.Max(1, units.UnitCount) : 1);

    private double IdValue(string id)
    {
        if (itemValues.TryGetValue(id, out double value)) return value;
        using var item = RuinedMachineGenerator.SpawnModuleOrItem(factory, registry, id, random);
        return itemValues[id] = item == null ? 0 : ItemValue(item);
    }

    private double ModuleValue(string shape)
    {
        if (!moduleAverage.HasValue)
        {
            double total = 0;
            int count = 0;
            moduleShapes.Clear();
            for (int i = 0; i < 150; i++)
            {
                using var item = RuinedMachineGenerator.SpawnModuleOrItem(factory, registry, "@random_module", random);
                if (item == null) continue;
                double value = ItemValue(item);
                string key = RuinedMachineLayoutLoader.ShapeKey(item);
                moduleShapes.TryGetValue(key, out var group);
                moduleShapes[key] = (group.Sum + value, group.Count + 1);
                total += value;
                count++;
            }
            moduleAverage = count == 0 ? 0 : total / count;
        }
        return moduleShapes.TryGetValue(shape, out var result) ? result.Sum / result.Count : moduleAverage.Value;
    }

    private double CellValue(string id, int size)
    {
        if (cells.TryGetValue((id, size), out double value)) return value;
        double sum = 0;
        for (int i = 0; i < 30; i++)
        {
            using var item = RuinedMachineGenerator.SpawnModuleOrItem(factory, registry, id, random);
            if (item == null) continue;
            RuinedMachineGenerator.RollCellCharge(item, size, random);
            sum += ItemValue(item);
        }
        return cells[(id, size)] = sum / 30;
    }

    internal double CacheValue(int size, IGameItem swiper, RuinedMachineLayoutEntry template)
    {
        if (swiper == null) return CacheLoot(1 + size, size);
        if (template == null || !string.IsNullOrEmpty(template.Opt))
        {
            string lockId = swiper.TryGet<IPuzzleCardSwiper>(out var card) ? card.LockId : null;
            return CacheLoot(1 + size + RuinedMachineLocks.GetScore(lockId), size);
        }
        double sum = 0;
        int total = 0;
        foreach (var (lockId, weight) in RuinedMachineLocks.CacheLocks)
        {
            sum += weight * CacheLoot(1 + size + RuinedMachineLocks.GetScore(lockId), size);
            total += weight;
        }
        return total == 0 ? 0 : sum / total;
    }

    private double CacheLoot(int score, int size)
    {
        if (caches.TryGetValue((score, size), out double value)) return value;
        double sum = 0;
        for (int i = 0; i < 60; i++)
        {
            var loot = RuinedMachineGenerator.RollCacheLoot(score, size, factory, registry, random);
            try
            {
                foreach (var item in loot)
                    if (item != null) sum += ItemValue(item);
            }
            finally { foreach (var item in loot) item?.Destroy(); }
        }
        return caches[(score, size)] = sum / 60;
    }
}

public sealed class RuinedMachineLayoutStatistics
{
    public int Samples { get; private set; }
    public int Unsolvable { get; private set; }
    public double ValueSum { get; private set; }
    public double ValueMin { get; private set; }
    public double ValueMax { get; private set; }
    public double ValueAverage => Samples == 0 ? 0 : ValueSum / Samples;
    private readonly Dictionary<string, (int Min, int Max, long Sum)> metrics = new();
    public IReadOnlyDictionary<string, (int Min, int Max, long Sum)> Metrics => metrics;

    internal void Add(AnalysisReport report)
    {
        double value = report.Value.Value;
        ValueMin = Samples == 0 ? value : Math.Min(ValueMin, value);
        ValueMax = Samples == 0 ? value : Math.Max(ValueMax, value);
        ValueSum += value;
        Samples++;
        if (!report.Solvable) Unsolvable++;
        foreach (var metric in report.Counts)
        {
            int n = metric.Value;
            metrics[metric.Key] = metrics.TryGetValue(metric.Key, out var old)
                ? (Math.Min(old.Min, n), Math.Max(old.Max, n), old.Sum + n)
                : (n, n, n);
        }
    }
}
