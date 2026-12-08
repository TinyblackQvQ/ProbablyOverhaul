using System;
using System.Collections.Generic;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Resources;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Agriculture;

internal sealed class HarvestNutrition : ItemComponent, IItemCalories, IAnimalFood, Trading.ITradePriceSource
{
    private List<(ResourceId Gene, float Percent)> tasteSources;
    public void DescribePrice(int percent, Action<Trading.TradePriceLine> record)
    {
        if (tasteSources == null) return;
        foreach (var effect in tasteSources)
            record(new Trading.TradePriceLine(new Dialogue.DialogueText(effect.Gene,"name",null), (decimal)effect.Percent, true));
    }
    private void RecordTaste(IPlantGene source, float percent) => (tasteSources ??= new()).Add((source.Id, percent));
    private readonly IPlantGeneHost genome;
    private readonly Func<int?> baseCalories;
    private int revision = -1;
    private float multiplier;
    private int taste;
    private readonly ItemCategoryDefinition food;
    private bool edible;
    internal HarvestNutrition(IPlantGeneHost genome, ItemCategoryDefinition food, Func<int?> baseCalories)
    { this.genome = genome; this.food = food; this.baseCalories = baseCalories; }
    protected override void OnCreated()
    {
        Owner.Components.InformationChanged += Refresh;
        Refresh();
    }
    protected override void OnDestroyed()
    {
        if (Owner != null) Owner.Components.InformationChanged -= Refresh;
    }
    private void Refresh()
    {
        if (Owner.Lifecycle == ItemLifecycle.Destroyed) return;
        if (revision != genome.Revision)
        {
            multiplier = CropTraits.Multiplier(genome, PlantAttribute.Calories);
            tasteSources?.Clear();
            taste = (int)Math.Round(100d * (CropTraits.Multiplier(genome, PlantAttribute.Taste, RecordTaste) - 1));
            edible = false;
            foreach (var trait in genome.Traits) if (trait.Gene is IEdiblePlantGene) { edible = true; break; }
            revision = genome.Revision;
        }
        Owner.SetValueModifier(this, Owner.Categories.Contains(food) ? taste : 0);
    }
    public int? Calories
    {
        get
        {
            int? kcal = baseCalories() ?? (edible ? 100 : null);
            return kcal.HasValue ? Math.Max(1, checked((int)Math.Round(kcal.Value * multiplier))) : null;
        }
    }
    public bool Canned => false;
    public bool Meat => false;
    internal void Assemble(ItemBuilder b) { b.Add<IItemCalories>(this); b.Add<IAnimalFood>(this); }
}

/// <summary>An infused substance can make the harvested product restricted.</summary>
public interface IRestrictedPlantInfusion : IPlantInfusionGene { int ContrabandLevel { get; } }

/// <summary>A hydroponic module changes a gene's infused substance on harvest. A null product neutralizes it.</summary>
public interface IHarvestInfusionTreatment : IItemComponent
{
    Chemical Source { get; }
    Chemical Product { get; }
}
internal sealed class InfusionTreatment : IHarvestInfusionTreatment, ISharableComponent
{
    public Chemical Source { get; }
    public Chemical Product { get; }
    internal InfusionTreatment(Chemical source, Chemical product) { Source = source; Product = product; }
}

public interface IHarvestInfusedProduce : IItemComponent
{
    void Apply(IHarvestInfusionTreatment treatment);
}

public interface IHarvestBaseComposition : IItemComponent
{
    IComposableMatter BaseComposition { get; }
    void SetBaseComposition(IComposableMatter composition);
    void ModifyBaseComposition(Action<GameLiquid> edit);
}

internal sealed class HarvestIngredient : ItemComponent, IHarvestInfusedProduce, IHarvestBaseComposition, IBlendableIngredient, IContraband, IItemStateComponent
{
    private readonly IPlantGeneHost genome;
    private readonly Func<GameLiquid> formula;
    private readonly Func<Chemical> from, to;
    private GameLiquid customBase;
    private List<Action<GameLiquid>> baseModifiers;
    private int revision = -1;
    private GameLiquid basis, result;
    private readonly ItemCategoryDefinition contraband;
    private readonly Func<int> baseRestriction;
    private List<(Chemical Source, Chemical Product)> treatments;
    private int restriction, restrictionRevision = -1, nativeRestriction = -1;
    public int Level => Owner.Categories.Contains(contraband) ? restriction : 0;

    internal HarvestIngredient(IPlantGeneHost genome, Func<GameLiquid> formula, ItemCategoryDefinition contraband,
        Func<int> baseRestriction = null, Func<Chemical> from = null, Func<Chemical> to = null)
    { this.genome = genome; this.formula = formula; this.from = from; this.to = to; this.contraband = contraband; this.baseRestriction = baseRestriction; }
    internal void Assemble(ItemBuilder b)
    {
        b.Add<IHarvestInfusedProduce>(this);
        b.Add<IHarvestBaseComposition>(this);
        b.Add<IBlendableIngredient>(this);
        b.Add<IContraband>(this);
    }

    public IComposableMatter BaseComposition => ResolveBase();

    public void SetBaseComposition(IComposableMatter composition)
    {
        if (composition == null) throw new ArgumentNullException(nameof(composition));
        var catalog = formula().Catalog;
        var next = new GameLiquid(catalog);
        if (composition is IItemLiquid itemLiquid) next.CopyFrom(itemLiquid);
        else
            for (int i = 0; i < catalog.Count; i++)
            {
                var chemical = catalog.GetAt(i);
                next.SetAmount(chemical, composition.GetAmount(chemical));
            }
        customBase = next;
        revision = -1;
    }

    public void ModifyBaseComposition(Action<GameLiquid> edit)
    {
        if (edit == null) throw new ArgumentNullException(nameof(edit));
        (baseModifiers ??= new()).Add(edit);
        revision = -1;
    }

    private GameLiquid ResolveBase()
    {
        var source = customBase ?? formula();
        if (baseModifiers == null) return source;
        var modified = new GameLiquid(source.Catalog);
        modified.CopyFrom(source);
        foreach (var edit in baseModifiers) edit(modified);
        return modified;
    }

    protected override void OnCreated()
    {
        Owner.Components.InformationChanged += RefreshRestriction;
        RefreshRestriction();
    }
    protected override void OnDestroyed()
    {
        if (Owner != null) Owner.Components.InformationChanged -= RefreshRestriction;
    }
    private void RefreshRestriction()
    {
        if (Owner.Lifecycle == ItemLifecycle.Destroyed) return;
        int native = baseRestriction?.Invoke() ?? 0;
        if (restrictionRevision == genome.Revision && nativeRestriction == native) return;
        nativeRestriction = native;
        restrictionRevision = genome.Revision;
        restriction = native;
        foreach (var (gene, _) in genome.Traits)
            if (gene is IRestrictedPlantInfusion restricted &&
                Resolve(formula().Catalog.Get(restricted.Substance), from?.Invoke(), to?.Invoke()) != null)
                restriction = Math.Max(restriction, restricted.ContrabandLevel);
        Owner.Categories.Set(contraband, restriction > 0);
    }

    private Chemical Resolve(Chemical source, Chemical formSource, Chemical formProduct)
    {
        if (treatments != null)
            foreach (var entry in treatments) if (source == entry.Source) return entry.Product;
        return source == formSource ? formProduct : source;
    }
    public void Apply(IHarvestInfusionTreatment treatment)
    {
        if (treatment?.Source == null) throw new ArgumentException("An infusion treatment must name its source.");
        Owner.Runtime?.RequireMainThread();
        var list = treatments ??= new();
        int index = list.FindIndex(e => e.Source == treatment.Source);
        // A neutralizer takes precedence when both modules are installed.
        if (index < 0) list.Add((treatment.Source, treatment.Product));
        else if (treatment.Product == null) list[index] = (treatment.Source, null);
        else return;
        revision = restrictionRevision = -1;
        MarkDataChanged();
    }
    public string StateKey => "ps::component/harvest_infusion";
    public int SchemaVersion => 1;
    public JObject SaveData()
    {
        var data = new JObject();
        if (treatments != null)
            foreach (var entry in treatments) data.Add(entry.Source.Id.FullId, entry.Product == null ? JValue.CreateNull() : new JValue(entry.Product.Id.FullId));
        return data;
    }
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data == null) throw new ArgumentException("Invalid harvest infusion.");
        var catalog = formula().Catalog;
        List<(Chemical, Chemical)> next = null;
        foreach (var pair in data.Properties())
        {
            var source = catalog.Get(ResourceId.Parse(pair.Name));
            var product = pair.Value.Type == JTokenType.Null ? null : catalog.Get(ResourceId.Parse((string)pair.Value));
            (next ??= new()).Add((source, product));
        }
        treatments = next;
        revision = restrictionRevision = -1;
        MarkDataChanged();
    }

    public IComposableMatter Composition
    {
        get
        {
            var current = ResolveBase();
            if (basis != current || revision != genome.Revision)
            {
                result = Mix(current, from?.Invoke(), to?.Invoke());
                basis = current;
                revision = genome.Revision;
            }
            return result;
        }
    }
    private GameLiquid Mix(GameLiquid source, Chemical convertedFrom, Chemical convertedTo)
    {
        var active = new List<Chemical>();
        var mix = new GameLiquid(source.Catalog);
        mix.CopyFrom(source);
        double potency = 1;
        foreach (var (gene, rank) in genome.Traits)
        {
            float scale = MathF.Pow(rank, .75f);
            if (gene is IPlantPotencyGene strength) potency *= Math.Max(.0001, 1 + (strength.Multiplier - 1) * scale);
            if (gene is not IPlantInfusionGene infusion) continue;
            var part = source.Catalog.Get(infusion.Substance);
            part = Resolve(part, convertedFrom, convertedTo);
            if (part == null) continue;
            mix.SetAmount(part, checked(mix.GetAmount(part) + (int)Math.Round(infusion.Microlitres * scale)));
            if (!active.Contains(part)) active.Add(part);
        }
        foreach (var part in active) mix.SetAmount(part, checked((int)Math.Round(mix.GetAmount(part) * potency)));
        return mix;
    }
}
