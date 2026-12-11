using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Gameplay;

namespace ProbablyOverhaul.Machines;

/// <summary>Purifier policy for a removable chemical. Omit chemicals the machine cannot convert.</summary>
public readonly struct PurifierContaminant
{
    public Chemical Chemical { get; }
    public int ParticleSize { get; }
    public bool RemoveLast { get; }
    public bool PurifierOnly { get; }

    public PurifierContaminant(Chemical chemical, int particleSize, bool removeLast = false, bool purifierOnly = false)
    {
        Chemical = chemical ?? throw new ArgumentNullException(nameof(chemical));
        if (particleSize < 0) throw new ArgumentOutOfRangeException(nameof(particleSize));
        ParticleSize = particleSize;
        RemoveLast = removeLast;
        PurifierOnly = purifierOnly;
    }

    internal (bool RemoveLast, int DescendingSize) Priority => (RemoveLast, -ParticleSize);
}

/// <summary>How much liquid can be treated and the maximum water purity, in hundredths of one percent.</summary>
public readonly struct PurifierCycleLimits
{
    public long BudgetMicroliters { get; }
    public int MaximumPurityBasisPoints { get; }

    public PurifierCycleLimits(long budgetMicroliters, int maximumPurityBasisPoints)
    {
        if (budgetMicroliters < 0) throw new ArgumentOutOfRangeException(nameof(budgetMicroliters));
        if ((uint)maximumPurityBasisPoints > 10000) throw new ArgumentOutOfRangeException(nameof(maximumPurityBasisPoints));
        BudgetMicroliters = budgetMicroliters;
        MaximumPurityBasisPoints = maximumPurityBasisPoints;
    }
}

/// <summary>Read-only facts for one powered cycle. The rule receives no live item or liquid references.</summary>
public readonly struct PurifierCycleInput
{
    public long VolumeMicroliters { get; }
    public int WaterMicroliters { get; }
    public int PurityBasisPoints { get; }
    public long PerformanceBonus { get; }
    public long QualityBonus { get; }

    internal PurifierCycleInput(long volume, int water, int purity, long performance, long quality)
    {
        VolumeMicroliters = volume;
        WaterMicroliters = water;
        PurityBasisPoints = purity;
        PerformanceBonus = performance;
        QualityBonus = quality;
    }
}

/// <summary>Strategy governing how a purifier divides its removal budget across removable contaminants.</summary>
public enum PurifierRemovalMode
{
    /// <summary>Removes all eligible contaminants proportionally (101-rev2 default), assigning rounding remainders to the largest leftover amount.</summary>
    Proportional,
    /// <summary>Removes contaminants group-by-group ordered by <see cref="PurifierContaminant.RemoveLast"/> and descending <see cref="PurifierContaminant.ParticleSize"/>.</summary>
    PriorityGroups,
    /// <summary>Removes non-<see cref="PurifierContaminant.PurifierOnly"/> contaminants proportionally first, then allocates leftover budget proportionally to <see cref="PurifierContaminant.PurifierOnly"/> contaminants (used by vanilla <c>water_purifier</c> since 101-rev4).</summary>
    OthersThenPurifierOnly
}

/// <summary>Prepared once by the definition. A productive cycle creates a detached replacement sample.</summary>
public class PurifierTreatment
{
    private readonly Chemical water;
    private readonly Chemical[][] groups;
    private readonly Chemical[] allContaminants;
    private readonly Chemical[] primaryContaminants;
    private readonly Chemical[] purifierOnlyContaminants;
    public PurifierRemovalMode RemovalMode { get; }
    public IReadOnlyList<Chemical> Contaminants => allContaminants;

    public PurifierTreatment(Chemical water, IEnumerable<PurifierContaminant> contaminants,
        PurifierRemovalMode removalMode = PurifierRemovalMode.Proportional)
    {
        this.water = water ?? throw new ArgumentNullException(nameof(water));
        if (contaminants == null) throw new ArgumentNullException(nameof(contaminants));
        RemovalMode = removalMode;
        var ordered = new SortedDictionary<(bool RemoveLast, int DescendingSize), List<Chemical>>();
        var exists = new bool[water.Catalog.Count];
        var flat = new List<Chemical>();
        var primary = new List<Chemical>();
        var exclusive = new List<Chemical>();
        foreach (var entry in contaminants)
        {
            var chemical = entry.Chemical;
            if (!water.Catalog.Contains(chemical) || ReferenceEquals(chemical, water) || exists[chemical.Index])
                throw new ArgumentException("Purifier policy requires distinct non-water chemicals from the water catalog.", nameof(contaminants));
            exists[chemical.Index] = true;
            flat.Add(chemical);
            (entry.PurifierOnly ? exclusive : primary).Add(chemical);
            if (!ordered.TryGetValue(entry.Priority, out var group))
                ordered.Add(entry.Priority, group = new List<Chemical>());
            group.Add(chemical);
        }
        flat.Sort((a, b) => a.Index.CompareTo(b.Index));
        primary.Sort((a, b) => a.Index.CompareTo(b.Index));
        exclusive.Sort((a, b) => a.Index.CompareTo(b.Index));
        allContaminants = flat.ToArray();
        primaryContaminants = primary.ToArray();
        purifierOnlyContaminants = exclusive.ToArray();
        groups = ordered.Values.Select(group => group.OrderBy(chemical => chemical.Index).ToArray()).ToArray();
    }

    public bool Accepts(IItemLiquid sample) => sample != null && ReferenceEquals(sample.Catalog, water.Catalog);

    public PurifierCycleLimits Limits(IItemLiquid sample, long performance, long quality, Func<PurifierCycleInput, PurifierCycleLimits> rule)
    {
        long volume = sample?.Volume ?? 0;
        int amount = sample?.GetAmount(water) ?? 0;
        return rule(new PurifierCycleInput(volume, amount, volume == 0 ? 0 : (int)(amount * 10000L / volume), performance, quality));
    }

    public ProcessCheck Evaluate(IItemLiquid source, long performanceBonus, long qualityBonus,
        Func<PurifierCycleInput, PurifierCycleLimits> limitsRule, bool prepare, out GameLiquid next, out int removed)
    {
        next = null;
        removed = 0;
        int waterAmount = source.GetAmount(water);
        if (source.Volume == 0) return ProcessCheck.Blocked("The liquid container is empty.");
        if (waterAmount == 0) return ProcessCheck.Blocked("The container holds no water.");

        long volume = source.Volume;
        var limits = Limits(source, performanceBonus, qualityBonus, limitsRule);
        int remainingImpurity = 10000 - limits.MaximumPurityBasisPoints;
        long reserve = volume / 10000 * remainingImpurity + volume % 10000 * remainingImpurity / 10000;
        long removable = volume - waterAmount - reserve;
        if (removable <= 0) return ProcessCheck.Blocked("The water has reached the purifier's purity limit.");
        if (limits.BudgetMicroliters == 0) return ProcessCheck.Blocked("The current settings give zero treatment capacity.");
        if (waterAmount == int.MaxValue) return ProcessCheck.Blocked("The container has reached its water quantity limit.");
        long amount = Math.Min(Math.Min(limits.BudgetMicroliters, removable), int.MaxValue - waterAmount);

        if (RemovalMode is PurifierRemovalMode.Proportional or PurifierRemovalMode.OthersThenPurifierOnly)
        {
            bool hasAny = false;
            for (int i = 0; i < allContaminants.Length; i++)
                if (source.GetAmount(allContaminants[i]) > 0) { hasAny = true; break; }
            if (hasAny)
            {
                if (!prepare) return ProcessCheck.Ready();
                long converted = 0;
                if (RemovalMode == PurifierRemovalMode.Proportional)
                {
                    converted = TakeInProportion(source, allContaminants, amount, ref next);
                }
                else
                {
                    converted = TakeInProportion(source, primaryContaminants, amount, ref next);
                    converted += TakeInProportion(source, purifierOnlyContaminants, amount - converted, ref next);
                }
                removed = (int)converted;
            }
        }
        else
        {
            foreach (var group in groups)
            {
                if (amount == 0) break;
                long total = 0;
                int last = -1;
                for (int i = 0; i < group.Length; i++)
                {
                    int quantity = source.GetAmount(group[i]);
                    if (quantity == 0) continue;
                    if (!prepare) return ProcessCheck.Ready();
                    total += quantity;
                    last = i;
                }
                if (total == 0) continue;
                long target = Math.Min(total, amount);
                long converted = 0;
                for (int i = 0; i <= last; i++)
                {
                    var chemical = group[i];
                    int old = source.GetAmount(chemical);
                    int reduction = (int)Math.Min(old, i == last ? target - converted : old * target / total);
                    if (reduction == 0) continue;
                    if (next == null)
                    {
                        next = new GameLiquid(source.Catalog, source.Temperature);
                        next.CopyFrom(source);
                    }
                    next.SetAmount(chemical, old - reduction);
                    converted += reduction;
                }
                removed += (int)converted;
                amount -= converted;
            }
        }
        if (next == null) return ProcessCheck.Blocked("The purifier cannot remove the remaining substances.");
        next.SetAmount(water, waterAmount + removed);
        return ProcessCheck.Ready();
    }

    private static long TakeInProportion(IItemLiquid source, Chemical[] pool, long budget, ref GameLiquid next)
    {
        if (budget <= 0 || pool.Length == 0) return 0;
        long total = 0;
        int activeCount = 0;
        for (int i = 0; i < pool.Length; i++)
        {
            int quantity = source.GetAmount(pool[i]);
            if (quantity <= 0) continue;
            total += quantity;
            activeCount++;
        }
        if (total <= 0) return 0;
        var active = new Chemical[activeCount];
        var present = new int[activeCount];
        var take = new long[activeCount];
        int idx = 0;
        for (int i = 0; i < pool.Length; i++)
        {
            int quantity = source.GetAmount(pool[i]);
            if (quantity <= 0) continue;
            active[idx] = pool[i];
            present[idx] = quantity;
            idx++;
        }
        long target = Math.Min(total, budget);
        long converted = 0;
        for (int i = 0; i < activeCount; i++)
        {
            take[i] = present[i] * target / total;
            converted += take[i];
        }
        while (converted < target)
        {
            int best = -1;
            long bestRemaining = -1;
            for (int i = 0; i < activeCount; i++)
            {
                long rem = present[i] - take[i];
                if (rem > 0 && rem > bestRemaining)
                {
                    best = i;
                    bestRemaining = rem;
                }
            }
            if (best < 0) break;
            take[best]++;
            converted++;
        }
        if (converted > 0)
        {
            if (next == null)
            {
                next = new GameLiquid(source.Catalog, source.Temperature);
                next.CopyFrom(source);
            }
            for (int i = 0; i < activeCount; i++)
                if (take[i] > 0) next.SetAmount(active[i], present[i] - (int)take[i]);
        }
        return converted;
    }
}
