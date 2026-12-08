using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Machines;

public interface IPlantWaterTreatment : IItemComponent { void Treat(LiquidReaction sample); }
public interface IHydroponicModule : IItemComponent { int EfficiencyPercent { get; } }

/// <summary>Category removed from a qualifying live seed after a supplied growing cycle.</summary>
public interface IGrowingPlantCategoryTreatment : IItemComponent
{
    ItemCategoryDefinition RemoveFrom(IGameItem seed);
}

public interface IHydroponicPerformanceModule : IHydroponicModule { int PerformancePercent { get; } }

/// <summary>Published effective plant stats and harvest rules.</summary>
public sealed class HydroponicCrop
{
    public bool ReturnsSeeds { get; }
    public bool ProducesDurableGoods { get; }
    public ResourceId HarvestItem { get; }
    public int GrowthRequired { get; }
    public int RefruitRequired { get; }
    public bool Perennial => RefruitRequired != 0;
    public int HarvestCount { get; }
    public long WaterPerNight { get; }
    public int NutrientLevel { get; }
    public int NutrientRange { get; }
    public int MineralUsePerStep { get; }
    public int StartingHealth { get; }
    public double ContaminantEffect { get; }
    public double ContaminantSensitivity { get; }
    internal Func<HydroponicHarvestContext, IReadOnlyList<HydroponicHarvestOutput>> Harvest { get; }
    public const int MaxStandardHarvestCount = 1024;
    public int CustomHarvestLimit { get; }

    internal HydroponicCrop Express(IPlantTraits traits)
    {
        float speed = CropTraits.Multiplier(traits, PlantAttribute.Growth);
        int ClampScaled(double value, int min, int max) =>
            double.IsNaN(value) || value <= min ? min : value >= max ? max : (int)Math.Round(value, MidpointRounding.AwayFromZero);
        int Work(int value) => ClampScaled(speed <= 0 ? int.MaxValue : value / (double)speed, 1, int.MaxValue);
        bool perennial = false;
        foreach (var entry in traits.Traits) if (entry.Gene is IPerennialPlantGene) { perennial = true; break; }
        int refruit = RefruitRequired > 0 ? RefruitRequired : Math.Max(1, (int)Math.Round(GrowthRequired * .5));
        return new HydroponicCrop(HarvestItem, Work(GrowthRequired),
            ClampScaled((double)HarvestCount * CropTraits.Multiplier(traits, PlantAttribute.Yield), 0, MaxStandardHarvestCount),
            ClampScaled((WaterPerNight / 1000.0) * CropTraits.Multiplier(traits, PlantAttribute.Water), 0, int.MaxValue),
            Harvest, CustomHarvestLimit, NutrientLevel, NutrientRange, MineralUsePerStep, StartingHealth,
            ContaminantEffect, ContaminantSensitivity * CropTraits.Multiplier(traits, PlantAttribute.Sensitivity),
            perennial ? Work(refruit) : 0, ReturnsSeeds, ProducesDurableGoods);
    }

    public HydroponicCrop(ResourceId harvestItem, int growthRequired, int harvestCount, int waterMillilitresPerNight,
        int nutrientLevel = 50, int nutrientRange = 50, int mineralUsePerStep = 50, int startingHealth = 100,
        double contaminantEffect = 1, double contaminantSensitivity = 1, int? refruitRequired = null, bool returnsSeeds = false, bool producesDurableGoods = false)
        : this(harvestItem, growthRequired, harvestCount, waterMillilitresPerNight, null, 54, nutrientLevel, nutrientRange,
            mineralUsePerStep, startingHealth, contaminantEffect, contaminantSensitivity, refruitRequired, returnsSeeds, producesDurableGoods) { }

    public HydroponicCrop(ResourceId harvestItem, int growthRequired, int harvestCount, int waterMillilitresPerNight,
        Func<HydroponicHarvestContext, IReadOnlyList<HydroponicHarvestOutput>> harvest, int customHarvestLimit = 54,
        int nutrientLevel = 50, int nutrientRange = 50, int mineralUsePerStep = 50, int startingHealth = 100,
        double contaminantEffect = 1, double contaminantSensitivity = 1, int? refruitRequired = null, bool returnsSeeds = false, bool producesDurableGoods = false)
    {
        if (harvestItem.Kind != "item" || string.IsNullOrEmpty(harvestItem.Id)) throw new ArgumentException("A harvest item is required.", nameof(harvestItem));
        if (growthRequired <= 0 || harvestCount < 0 || waterMillilitresPerNight < 0 ||
            nutrientLevel < 0 || nutrientRange < 0 || mineralUsePerStep < 0 || startingHealth < 1 || startingHealth > 100 ||
            !(contaminantEffect >= 0) || double.IsInfinity(contaminantEffect) ||
            !(contaminantSensitivity >= 0) || double.IsInfinity(contaminantSensitivity) || refruitRequired < 0 || customHarvestLimit < 0)
            throw new ArgumentException("Invalid hydroponic crop parameters.");
        HarvestItem = harvestItem;
        ReturnsSeeds = returnsSeeds;
        ProducesDurableGoods = producesDurableGoods;
        GrowthRequired = growthRequired;
        RefruitRequired = refruitRequired.GetValueOrDefault();
        HarvestCount = harvestCount;
        WaterPerNight = waterMillilitresPerNight * 1000L;
        NutrientLevel = nutrientLevel;
        NutrientRange = nutrientRange;
        MineralUsePerStep = mineralUsePerStep;
        StartingHealth = startingHealth;
        ContaminantEffect = contaminantEffect;
        ContaminantSensitivity = contaminantSensitivity;
        Harvest = harvest;
        CustomHarvestLimit = customHarvestLimit;
    }
}

/// <summary>One output group created by the item factory. An empty list represents no crop output.</summary>
public readonly struct HydroponicHarvestOutput
{
    public ResourceId Item { get; }
    public int Count { get; }
    public Action<IGameItem> InitializeItem { get; }

    public HydroponicHarvestOutput(ResourceId item, int count)
        : this(item, count, null) { }

    public HydroponicHarvestOutput(ResourceId item, int count, Action<IGameItem> initializeItem)
    {
        if (item.Kind != "item" || string.IsNullOrEmpty(item.Id)) throw new ArgumentException("A harvest item is required.", nameof(item));
        if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
        Item = item;
        Count = count;
        InitializeItem = initializeItem;
    }
}

/// <summary>Read-only inputs from a ripe cycle before the machine commits resource use or seed state.</summary>
public readonly struct HydroponicHarvestContext
{
    public HydroponicCrop Crop { get; }
    public ResourceId SeedId { get; }
    public IPlantTraits Traits { get; }
    public ResourceId MachineId { get; }
    public int HealthPercent { get; }
    public bool IsEstablished { get; }
    public int PreviousProgress { get; }
    public int TargetProgress { get; }
    public int ProcessingSteps { get; }
    public int QualityBonus { get; }
    public int DefaultCount { get; }
    public IReadOnlyList<IHydroponicModule> Modules { get; }

    internal HydroponicHarvestContext(IGameItem seedItem, IItemHydroponicSeed seed, HydroponicDefinition machine, int health, int count,
        IReadOnlyList<IHydroponicModule> modules, int processingSteps, int qualityBonus)
    {
        Crop = seed.Crop;
        SeedId = seedItem.Definition.Id;
        seedItem.TryGet<IPlantGeneHost>(out var genome);
        Traits = genome;
        MachineId = machine.Id;
        HealthPercent = health / 100;
        IsEstablished = seed.IsEstablished;
        PreviousProgress = seed.Progress;
        TargetProgress = seed.TargetProgress;
        ProcessingSteps = processingSteps;
        QualityBonus = qualityBonus;
        DefaultCount = count;
        Modules = modules;
    }
}

public interface IItemHydroponicSeed : IItemComponent
{
    /// <summary>Species parameters before this seed's traits are applied.</summary>
    HydroponicCrop BaseCrop { get; }
    /// <summary>Effective parameters of this individual seed.</summary>
    HydroponicCrop Crop { get; }
    bool IsGrowing { get; }
    bool IsEstablished { get; }
    int Progress { get; }
    int TargetProgress { get; }
    /// <summary>Current health in hundredths of a percent. Damage can take health below zero.</summary>
    int HealthPoints { get; }
    int HealthPercent { get; }
    /// <summary>Commit one supplied cycle with absolute progress and health, making the seed a growing plant.</summary>
    void Grow(int progress, int healthPoints);
    /// <summary>After a perennial harvest, begin the next fruiting cycle on this plant.</summary>
    void Refruit();
}

public sealed class ItemHydroponicSeed : ItemComponent, IItemHydroponicSeed, IItemInfoProvider, IItemStateComponent
{
    private int target;
    private HydroponicCrop definition;
    private readonly IPlantGeneHost genome;
    private HydroponicCrop effective;
    private int revision;
    public HydroponicCrop BaseCrop => definition;
    public void SetBaseCrop(HydroponicCrop crop)
    {
        definition = crop ?? throw new ArgumentNullException(nameof(crop));
        effective = null;
        revision = -1;
        MarkDataChanged();
    }
    public HydroponicCrop Crop
    {
        get
        {
            if (genome == null) return definition;
            if (effective == null || revision != genome.Revision)
            {
                effective = definition.Express(genome);
                revision = genome.Revision;
            }
            return effective;
        }
    }
    public bool IsGrowing => target > 0;
    public bool IsEstablished { get; private set; }
    public int Progress { get; private set; }
    public int TargetProgress => IsGrowing ? target : Crop.GrowthRequired;
    public int HealthPercent => HealthPoints / 100;
    public int HealthPoints { get; private set; }
    public string StateKey => "probablystolen::component/hydroponic_seed";
    public int SchemaVersion => 1;

    public ItemHydroponicSeed(HydroponicCrop crop, IPlantGeneHost genome = null)
    { definition = crop ?? throw new ArgumentNullException(nameof(crop)); this.genome = genome; }

    public void Grow(int progress, int healthPoints)
    {
        Owner?.Runtime?.RequireMainThread();
        if (progress < Progress || progress > TargetProgress) throw new ArgumentOutOfRangeException(nameof(progress));
        if (healthPoints > 10000) throw new ArgumentOutOfRangeException(nameof(healthPoints));
        target = TargetProgress;
        Progress = progress;
        HealthPoints = healthPoints;
        MarkDataChanged();
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (!IsGrowing) return;
        if (context.Item?.Components.InventoryHolder is SlotStorage { Holder: HydroponicMachine machine })
            HydroponicMachine.BuildDefaultInfo(machine).Write(context.View, output);
        output.Add(new ItemInfoEntry($"({Progress}/{TargetProgress})", Progress, Math.Max(1, TargetProgress),
            null, Presentation.ItemHintStyle.Progress));
    }

    public void Refruit()
    {
        Owner?.Runtime?.RequireMainThread();
        if (!Crop.Perennial || Progress != TargetProgress) throw new InvalidOperationException("Only a ripe perennial can start fruiting again.");
        IsEstablished = true;
        target = Crop.RefruitRequired;
        Progress = 0;
        HealthPoints = Crop.StartingHealth * 100;
        MarkDataChanged();
    }

    public JObject SaveData() => new JObject {
        ["target"] = target, ["progress"] = Progress, ["established"] = IsEstablished, ["health"] = HealthPoints
    };

    public void ReadData(JObject data, int schemaVersion)
    {
        Owner?.Runtime?.RequireMainThread();
        if (schemaVersion != SchemaVersion) throw new ArgumentException("Unsupported hydroponic seed schema version.", nameof(schemaVersion));
        if (data?["target"]?.Type != JTokenType.Integer || data["progress"]?.Type != JTokenType.Integer ||
            data["established"]?.Type != JTokenType.Boolean || data["health"]?.Type != JTokenType.Integer)
            throw new ArgumentException("Missing hydroponic seed state.", nameof(data));
        int savedTarget = data.Value<int>("target"), savedProgress = data.Value<int>("progress"), savedHealth = data.Value<int>("health");
        bool established = data.Value<bool>("established");
        if (savedTarget < 0 || savedProgress < 0 || savedProgress > savedTarget || savedHealth > 10000 ||
            (savedTarget == 0 && (established || savedHealth != 0)))
            throw new ArgumentException("Invalid hydroponic seed state.", nameof(data));
        target = savedTarget;
        Progress = savedProgress;
        IsEstablished = established;
        HealthPoints = savedHealth;
        MarkDataChanged();
    }
}
