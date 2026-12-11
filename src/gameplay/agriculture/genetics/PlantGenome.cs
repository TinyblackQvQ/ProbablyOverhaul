using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

public interface IPlantTraits
{
    IReadOnlyList<(IPlantGene Gene, int Rank)> Traits { get; }
    int Rank(IPlantGene gene);
}

/// <summary>One seed owns the complete genome, including its initial ranks. Rank zero removes a trait.</summary>
public interface IPlantGeneHost : ICreatureGeneHost, IItemOwnedComponent, IPlantTraits
{
    IReadOnlyList<(IPlantGene Gene, int Rank)> InitialTraits { get; }
    long Complexity { get; }
    int Heat { get; }
    /// <summary>Changes when ranks change. Heat alone does not alter expressed traits.</summary>
    int Revision { get; }
    void SetRank(IPlantGene gene, int rank);
    void SetHeat(int heat);
    void Inherit(IPlantTraits parent);
    void SetInitialTraits(IEnumerable<(IPlantGene Gene, int Rank)> traits);
    void SetInitialRank(IPlantGene gene, int rank);
}

public interface IPlantGrowthGene : IPlantGene
{
    float GrowthSpeedMultiplier { get; }
    float HarvestQuantityMultiplier { get; }
}

public interface IPerennialPlantGene : IPlantGene { }

/// <summary>Runs once on a newly formed, detached product, after grading and before delivery.</summary>
public interface IPlantProduceGene : IPlantGene
{
    bool AppliesToSeedProduce { get; }
    void ApplyToProduce(IGameItem product, int rank);
}

public interface IEdiblePlantGene : IPlantProduceGene { }

// Produce receives harvest traits but cannot be used as a seed by genetics equipment.
public interface IHarvestedPlantTraits : IItemOwnedComponent
{
    void Inherit(IPlantTraits parent);
    void SetInitialTraits(IEnumerable<(IPlantGene Gene, int Rank)> traits);
    void SetInitialRank(IPlantGene gene, int rank);
}

public sealed class PlantGenome : ItemComponent, IPlantGeneHost, IHarvestedPlantTraits, IItemStateComponent
{
    private readonly IReadOnlyDictionary<ResourceId, IPlantGene> catalog;
    private readonly IReadOnlyList<(IPlantGene Gene, int Rank)> definitionTraits;
    private List<(IPlantGene Gene, int Rank)> traits;
    public IReadOnlyList<(IPlantGene Gene, int Rank)> Traits { get; private set; }
    public IReadOnlyList<(IPlantGene Gene, int Rank)> InitialTraits { get; private set; }
    public long Complexity { get; private set; }
    private long ComplexityOf(IPlantGene gene, int rank)
    {
        int initial = 0;
        foreach (var entry in InitialTraits) if (ReferenceEquals(entry.Gene, gene)) { initial = entry.Rank; break; }
        long delta = (long)rank - initial;
        long cost = delta < 0 ? Math.Abs((long)gene.Complexity) * -delta : gene.Complexity * delta;
        return cost + (gene is IPlantGenomeComplexity modifier ? (long)modifier.OffsetPerRank * rank : 0);
    }
    public int Heat { get; private set; }
    public int Revision { get; private set; }
    public string StateKey => "probablystolen::component/plant_genome";
    public int SchemaVersion => 1;

    public PlantGenome(IReadOnlyDictionary<ResourceId, IPlantGene> catalog, IEnumerable<(IPlantGene Gene, int Rank)> initial)
    {
        this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        definitionTraits = InitialTraits = Copy(initial).AsReadOnly();
        Replace(new(InitialTraits), 0);
    }

    public int Rank(IPlantGene gene)
    {
        foreach (var trait in traits) if (ReferenceEquals(gene, trait.Gene)) return trait.Rank;
        return 0;
    }

    public void SetRank(IPlantGene gene, int rank)
    {
        Owner?.Runtime?.RequireMainThread();
        Verify(gene);
        if (rank < 0) throw new ArgumentOutOfRangeException(nameof(rank));
        int index = traits.FindIndex(t => ReferenceEquals(t.Gene, gene));
        if ((index < 0 && rank == 0) || (index >= 0 && traits[index].Rank == rank)) return;
        Complexity += ComplexityOf(gene, rank) - ComplexityOf(gene, index < 0 ? 0 : traits[index].Rank);
        if (index < 0) traits.Add((gene, rank));
        else if (rank == 0) traits.RemoveAt(index);
        else traits[index] = (gene, rank);
        Revision++;
        MarkDataChanged();
    }

    public void SetHeat(int heat)
    {
        Owner?.Runtime?.RequireMainThread();
        if (heat < 0) throw new ArgumentOutOfRangeException(nameof(heat));
        if (Heat == heat) return;
        Heat = heat;
        MarkDataChanged();
    }

    public void Inherit(IPlantTraits parent)
    {
        Owner?.Runtime?.RequireMainThread();
        Replace(Copy(parent?.Traits ?? throw new ArgumentNullException(nameof(parent))), 0);
        MarkDataChanged();
    }

    public void SetInitialTraits(IEnumerable<(IPlantGene Gene, int Rank)> initialTraits)
    {
        Owner?.Runtime?.RequireMainThread();
        var copy = Copy(initialTraits ?? throw new ArgumentNullException(nameof(initialTraits)));
        InitialTraits = copy.AsReadOnly();
        Replace(new List<(IPlantGene, int)>(copy), Heat);
        MarkDataChanged();
    }

    public void SetInitialRank(IPlantGene gene, int rank)
    {
        Owner?.Runtime?.RequireMainThread();
        Verify(gene);
        if (rank < 0) throw new ArgumentOutOfRangeException(nameof(rank));
        List<(IPlantGene Gene, int Rank)> WithRank(IReadOnlyList<(IPlantGene Gene, int Rank)> source)
        {
            var result = new List<(IPlantGene Gene, int Rank)>(source.Count + 1);
            foreach (var entry in source)
                if (!ReferenceEquals(entry.Gene, gene) && !(rank > 0 && PlantEditing.Conflicts(gene, entry.Gene)))
                    result.Add(entry);
            if (rank > 0) result.Add((gene, rank));
            return result;
        }
        var expression = WithRank(traits);
        InitialTraits = WithRank(InitialTraits).AsReadOnly();
        Replace(expression, Heat);
        MarkDataChanged();
    }

    private void Verify(IPlantGene gene)
    {
        if (gene == null || !catalog.TryGetValue(gene.Id, out var entry) || !ReferenceEquals(entry, gene))
            throw new ArgumentException("The plant gene is not registered in this catalog.", nameof(gene));
    }

    private List<(IPlantGene Gene, int Rank)> Copy(IEnumerable<(IPlantGene Gene, int Rank)> source)
    {
        var result = new List<(IPlantGene Gene, int Rank)>();
        foreach (var entry in source)
        {
            Verify(entry.Gene);
            if (entry.Rank < 1 || result.Exists(t => ReferenceEquals(t.Gene, entry.Gene)))
                throw new ArgumentException("Invalid plant trait rank or duplicate gene.");
            result.Add(entry);
        }
        return result;
    }

    private void Replace(List<(IPlantGene Gene, int Rank)> next, int heat)
    {
        Complexity = 0;
        foreach (var (gene, rank) in InitialTraits) Complexity += Math.Abs((long)gene.Complexity) * rank;
        foreach (var (gene, rank) in next) Complexity += ComplexityOf(gene, rank) - ComplexityOf(gene, 0);
        traits = next;
        Traits = next.AsReadOnly();
        Heat = heat;
        Revision++;
    }

    public JObject SaveData()
    {
        var data = new JObject { ["ranks"] = SaveRanks(traits), ["heat"] = Heat };
        if (!ReferenceEquals(InitialTraits, definitionTraits)) data["initialRanks"] = SaveRanks(InitialTraits);
        return data;
    }

    private static JObject SaveRanks(IReadOnlyList<(IPlantGene Gene, int Rank)> entries)
    {
        var ranks = new JObject();
        foreach (var entry in entries) ranks.Add(entry.Gene.Id.FullId, entry.Rank);
        return ranks;
    }

    public void ReadData(JObject data, int schemaVersion)
    {
        Owner?.Runtime?.RequireMainThread();
        if (schemaVersion != SchemaVersion || data?["ranks"] is not JObject ranks ||
            data["heat"]?.Type != JTokenType.Integer || (int)data["heat"] < 0)
            throw new ArgumentException("Invalid plant genome.");
        var expression = ReadRanks(ranks);
        var initial = data["initialRanks"] switch
        {
            null => definitionTraits,
            JObject initialRanks => ReadRanks(initialRanks).AsReadOnly(),
            _ => throw new ArgumentException("Invalid initial plant gene ranks.")
        };
        InitialTraits = initial;
        Replace(expression, (int)data["heat"]);
        MarkDataChanged();
    }

    private List<(IPlantGene, int)> ReadRanks(JObject ranks)
    {
        var next = new List<(IPlantGene, int)>(ranks.Count);
        foreach (var p in ranks.Properties())
        {
            if (!catalog.TryGetValue(ResourceId.Parse(p.Name), out var gene) || p.Value.Type != JTokenType.Integer || (int)p.Value < 1)
                throw new ArgumentException("Invalid plant gene or rank.");
            next.Add((gene, (int)p.Value));
        }
        return Copy(next);
    }
}

// This definition holds factory inputs. Every assembly, including direct-created produce, allocates its own genome.
public sealed class PlantGeneDefinition
{
    private readonly IReadOnlyDictionary<ResourceId, IPlantGene> catalog;
    private readonly List<(IPlantGene Gene, int Rank)> initial;
    public IReadOnlyDictionary<ResourceId, IPlantGene> Catalog => catalog;
    public IReadOnlyList<(IPlantGene Gene, int Rank)> InitialTraits => initial.AsReadOnly();

    public PlantGeneDefinition(IReadOnlyDictionary<ResourceId, IPlantGene> catalog, params (IPlantGene Gene, int Rank)[] initial)
    {
        this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        if (initial == null) throw new ArgumentNullException(nameof(initial));
        this.initial = new List<(IPlantGene, int)>(initial);
    }

    public PlantGeneDefinition SetTrait(IPlantGene gene, int rank)
    {
        if (gene == null) throw new ArgumentNullException(nameof(gene));
        if (rank < 0) throw new ArgumentOutOfRangeException(nameof(rank));
        if (rank == 0) { RemoveTrait(gene); return this; }
        if (!catalog.TryGetValue(gene.Id, out var known) || !ReferenceEquals(known, gene))
            throw new ArgumentException("Gene is not registered: " + gene.Id, nameof(gene));
        int index = initial.FindIndex(x => ReferenceEquals(x.Gene, gene) || x.Gene.Id.Equals(gene.Id));
        if (index >= 0) initial[index] = (gene, rank);
        else initial.Add((gene, rank));
        return this;
    }

    public bool RemoveTrait(IPlantGene gene)
    {
        if (gene == null) return false;
        int index = initial.FindIndex(x => ReferenceEquals(x.Gene, gene) || x.Gene.Id.Equals(gene.Id));
        if (index < 0) return false;
        initial.RemoveAt(index);
        return true;
    }

    public void ClearTraits() => initial.Clear();

    public PlantGenome BindSeed(ItemBuilder builder, ChemicalCatalog chemicals, HydroponicCrop crop)
    {
        var genome = new PlantGenome(catalog, initial.ToArray());
        builder.Add<ICreatureGeneHost>(genome);
        builder.Add<IPlantGeneHost>(genome);
        var seed = new ItemHydroponicSeed(crop, genome);
        builder.Add<IItemHydroponicSeed>(seed);
        builder.Add<IEditableHydroponicSeed>(seed);
        builder.Add<IPlantWaterTreatment>(new PlantWaterTreatment(chemicals, genome));
        return genome;
    }

    public PlantGenome BindProduce(ItemBuilder builder)
    {
        var genome = new PlantGenome(catalog, initial.ToArray());
        builder.Add<IHarvestedPlantTraits>(genome);
        return genome;
    }
}

internal sealed class PlantWaterTreatment : IPlantWaterTreatment
{
    private readonly ChemicalCatalog catalog;
    private readonly IPlantGeneHost genome;
    private readonly List<Action<LiquidReaction>> treatments = new();
    private int revision = -1;
    internal PlantWaterTreatment(ChemicalCatalog catalog, IPlantGeneHost genome)
    { this.catalog = catalog; this.genome = genome; }
    public void Treat(LiquidReaction sample)
    {
        if (revision != genome.Revision)
        {
            treatments.Clear();
            foreach (var (gene, rank) in genome.Traits)
                if (gene is IPlantWaterGene water) treatments.Add(water.Bind(catalog, rank));
            revision = genome.Revision;
        }
        foreach (var treatment in treatments) treatment(sample);
    }
}

internal sealed class PerennialGene : IPlantGrowthGene, IPerennialPlantGene
{
    internal static readonly ResourceId GeneId = ResourceId.Parse("ps::plant_gene/perennial");
    public ResourceId Id => GeneId;
    public int Complexity => 5;
    public float GrowthSpeedMultiplier => .8f;
    public float HarvestQuantityMultiplier => .75f;
}

internal sealed class EdibleGene : IEdiblePlantGene
{
    internal static readonly ResourceId GeneId = ResourceId.Parse("ps::plant_gene/edible");
    public ResourceId Id => GeneId;
    public int Complexity => 2;
    private readonly ItemCategoryDefinition food;
    internal EdibleGene(ItemCategoryDefinition food) => this.food = food;
    public bool AppliesToSeedProduce => false;
    public void ApplyToProduce(IGameItem product, int rank) => product.Categories.Set(food, true);
}
