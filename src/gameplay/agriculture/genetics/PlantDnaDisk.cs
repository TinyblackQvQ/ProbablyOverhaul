using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Agriculture;

public enum PlantDiskColor { Neutral, Positive, Negative, Special, Chemical }

/// <summary>Distinct traits in the same non-null group cannot coexist on one seed.</summary>
public interface IGroupedPlantGene : IPlantGene
{
    ResourceId? ConflictGroup { get; }
}

public static class PlantGeneGroups
{
    public static readonly ResourceId Growth = Group("growth"), Yield = Group("yield"), Taste = Group("taste"),
        Nutrition = Group("nutrition"), Resilience = Group("resilience"), SeedYield = Group("seed_yield"),
        WaterUse = Group("water_use"), Potency = Group("potency"), WaterQuality = Group("water_quality");
    private static ResourceId Group(string id) => new(ResourceId.VanillaSource, "plant_gene_group", id);
}

/// <summary>Optional editing policy supplied by the gene definition. The seed owns its rank and heat.</summary>
public interface IPlantEditingRule : IGroupedPlantGene
{
    PlantDiskColor DiskColor { get; }
    int MaxRank { get; }
    bool CanExtract { get; }
    bool CanApply(IGameItem seed);
}

internal static class PlantEditing
{
    internal static bool Extractable(IPlantGene g) => g is IPlantEditingRule rule ? rule.CanExtract : g is not IPlantGenomeComplexity;
    internal static int MaxRank(IPlantGene g) => g is IPlantEditingRule rule ? rule.MaxRank :
        g is IPerennialPlantGene or IEdiblePlantGene ? 1 : int.MaxValue;
    internal static PlantDiskColor Color(IPlantGene g) => g is IPlantEditingRule rule ? rule.DiskColor :
        g is IPlantInfusionGene or IPlantWaterGene ? PlantDiskColor.Chemical : g is IPerennialPlantGene ? PlantDiskColor.Special :
        IsNegative(g) ? PlantDiskColor.Negative : PlantDiskColor.Positive;
    internal static bool IsNegative(IPlantGene g) => g.Complexity < 0 || g is IPlantGenomeComplexity { OffsetPerRank: > 0 }
        || g is IPlantEditingRule { DiskColor: PlantDiskColor.Negative };
    internal static ResourceId? Group(IPlantGene gene) => (gene as IGroupedPlantGene)?.ConflictGroup;

    internal static bool Conflicts(IPlantGene gene, IPlantGene other)
    {
        if (ReferenceEquals(gene, other)) return false;
        if (Group(gene) is ResourceId group && Group(other) is ResourceId otherGroup && group.Equals(otherGroup)) return true;
        return gene is IPerennialPlantGene && ReducesSeedYield(other) || other is IPerennialPlantGene && ReducesSeedYield(gene);
    }

    private static bool ReducesSeedYield(IPlantGene gene) => gene is IPlantAttributeGene attribute &&
        attribute.Percent(PlantAttribute.SeedCopies, 1) < 0;

    internal static bool RequiresSeedYield(IPlantGene gene) => PlantGeneGroups.SeedYield.Equals(Group(gene).GetValueOrDefault());
    internal static bool RequiresSeparateProduce(IPlantGene gene)
    {
        var group = Group(gene).GetValueOrDefault();
        return PlantGeneGroups.Taste.Equals(group) || PlantGeneGroups.Nutrition.Equals(group) ||
            gene is IPlantProduceGene { AppliesToSeedProduce: false };
    }

    internal static bool Compatible(IGameItem seed, IPlantGene g)
    {
        if (seed == null || g == null) return true;
        if (g is IPlantEditingRule rule ? !rule.CanApply(seed) : g is IPlantGenomeComplexity) return false;
        var genome = seed.Get<IPlantGeneHost>();
        if (genome.Rank(g) >= MaxRank(g)) return false;
        bool activeLiquid = false;
        foreach (var (other, _) in genome.Traits)
        {
            activeLiquid |= other is IPlantInfusionGene;
            if (Conflicts(g, other)) return false;
        }
        if (g is IPlantPotencyGene && !activeLiquid) return false;
        var crop = seed.Get<IItemHydroponicSeed>().BaseCrop;
        if (g is IPlantDurabilityGene && !crop.ProducesDurableGoods) return false;
        if (RequiresSeedYield(g) && !crop.ReturnsSeeds) return false;
        return !crop.HarvestItem.Equals(seed.Definition.Id) ||
            !RequiresSeparateProduce(g);
    }
}

public interface IPlantDnaDisk : IItemComponent
{
    IPlantGene Gene { get; }
    int Rank { get; }
    int Uses { get; }
    bool TryWrite(IPlantGene gene, int rank, int uses);
    bool SpendUse();
}

internal sealed class PlantDnaDisk : ItemComponent, IPlantDnaDisk, IItemStateComponent, IItemInfoProvider
{
    private readonly IReadOnlyDictionary<ResourceId,IPlantGene> catalog;
    private readonly I18n.TextRef usesText, blankText;
    private readonly IReadOnlyDictionary<ResourceId,DiskTraitInfo> details;
    private DiskTraitInfo detail;
    private string rankLabel;
    internal PlantDnaDisk(IReadOnlyDictionary<ResourceId,IPlantGene> catalog,
        IReadOnlyDictionary<ResourceId,DiskTraitInfo> details, I18n.TextRef usesText,I18n.TextRef blankText)
    { this.catalog = catalog; this.details = details; this.usesText = usesText; this.blankText = blankText; }
    public IPlantGene Gene { get; private set; }
    public int Rank { get; private set; }
    public int Uses { get; private set; }
    public bool TryWrite(IPlantGene gene, int rank, int uses)
    {
        if (gene == null || rank < 1 || uses < 1 || !catalog.TryGetValue(gene.Id, out var registered) || registered != gene ||
            Gene != null && (Gene != gene || Rank != rank) || uses > int.MaxValue - Uses) return false;
        SetGene(gene,rank); Uses += uses; MarkDataChanged(); return true;
    }
    public bool SpendUse()
    {
        if (Uses <= 0) return false;
        if (--Uses == 0) Owner.Destroy(); else MarkDataChanged();
        return true;
    }
    public string StateKey => "ps::component/plant_dna_disk";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["gene"] = Gene?.Id.FullId, ["rank"] = Rank, ["uses"] = Uses };
    public void ReadData(JObject data, int version)
    {
        var id = (string)data["gene"]; int rank = (int)data["rank"], uses = (int)data["uses"];
        IPlantGene gene = null;
        if (version != 1 || (id == null ? rank != 0 || uses != 0 : rank < 1 || uses < 1 || !catalog.TryGetValue(ResourceId.Parse(id),out gene)))
            throw new ArgumentException("Invalid plant disk.");
        SetGene(gene,rank); Uses = uses; MarkDataChanged();
    }
    private void SetGene(IPlantGene gene,int rank)
    {
        Gene = gene; Rank = rank;
        detail = gene == null ? null : details[gene.Id];
        rankLabel = DiskTraitInfo.RankLabel(rank);
    }
    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output)
    {
        if (Gene == null) { output.Add(new ItemInfoEntry(blankText.Value)); return; }
        output.Add(new ItemInfoEntry(detail.Name.Value + " " + rankLabel));
        detail.Write(output, Rank);
        output.Add(new ItemInfoEntry(usesText.Format(Uses)));
    }
    internal static IReadOnlyDictionary<ResourceId,I18n.TextRef> Register(ItemWriter w, IReadOnlyDictionary<ResourceId,IPlantGene> genes)
    {
        var names = new Dictionary<ResourceId,I18n.TextRef>();
        foreach (var gene in genes.Values)
            names.Add(gene.Id,w.Texts.ForSource(gene.Id.Source).Bind(gene.Id,"name",gene.Id.Id.Replace('_',' ')));
        var id = StockItem.Item("plant_dna_disk");
        var catalog = w.Texts.ForSource(w.Source);
        var details = DiskTraitInfo.Bind(w, genes, names);
        var uses = catalog.Bind(id,"uses","Remaining uses: {0}");
        var blank = catalog.Bind(id,"blank","Blank disk");
        string[] variants = { "black_empty","black_full","green_full","red_full","blue_full","purple_full" };
        var sprites = Array.ConvertAll(variants,n => new ShopSpriteReference("Items/items_hydroponic_plant","dna_disk_"+n));
        StockItem.Define(w,"plant_dna_disk","Plant DNA Disk",140,"Items/items_hydroponic_plant","dna_disk_black_empty",2,1,b =>
        {
            var disk = new PlantDnaDisk(genes,details,uses,blank);
            b.Add<IPlantDnaDisk>(disk);
            b.Add<IItemSpriteVariant>(new FarmArtwork(_ => sprites[disk.Gene == null ? 0 : 1 + (int)PlantEditing.Color(disk.Gene)]));
        });
        return names;
    }
}

public enum PlantModuleMode { Stabilizer, PositiveFilter, NegativeFilter, Precision }
public interface IPlantDnaModule : IItemComponent
{
    PlantModuleMode Mode { get; }
    ModuleStats Contribution { get; }
    IPlantGene SelectedGene { get; }
}
internal sealed class PlantModule : ItemComponent, IPlantDnaModule, IItemTargetTool, IItemStateComponent, IItemInfoProvider
{
    public PlantModuleMode Mode { get; }
    public ModuleStats Contribution { get; }
    public IPlantGene SelectedGene { get; private set; }
    private readonly IReadOnlyDictionary<ResourceId,IPlantGene> genes;
    private readonly IReadOnlyDictionary<ResourceId,I18n.TextRef> names;
    private I18n.TextRef selectedName;
    internal PlantModule(PlantModuleMode mode, IReadOnlyDictionary<ResourceId,IPlantGene> genes,IReadOnlyDictionary<ResourceId,I18n.TextRef> names)
    {
        this.genes = genes; this.names = names; Mode = mode;
        Contribution = mode switch { PlantModuleMode.Precision => new(-75,-75,0), PlantModuleMode.Stabilizer => new(-50,-25,0), _ => new(0,-25,0) };
    }
    public bool CanUseOn(IGameItem target) => Mode == PlantModuleMode.Precision && Owner?.Components.Possession != null && target?.TryGet<IPlantDnaDisk>(out var disk) == true && disk.Gene != null;
    public bool TryUseOn(IGameItem target)
    {
        if (!CanUseOn(target)) return false;
        SelectedGene = target.Get<IPlantDnaDisk>().Gene; selectedName = names[SelectedGene.Id]; MarkDataChanged(); return true;
    }
    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output)
    { if (selectedName != null) output.Add(new ItemInfoEntry(selectedName.Value)); }
    public string StateKey => "ps::component/plant_module";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["selected"] = SelectedGene?.Id.FullId };
    public void ReadData(JObject data, int version)
    {
        string id = (string)data["selected"];
        if (version != 1 || id != null && (Mode != PlantModuleMode.Precision || !genes.ContainsKey(ResourceId.Parse(id))))
            throw new ArgumentException("Invalid plant module.");
        SelectedGene = id == null ? null : genes[ResourceId.Parse(id)];
        selectedName = SelectedGene == null ? null : names[SelectedGene.Id];
    }
}
