using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

public enum FishForm { Roe, Fry, Fish }
public enum FishDiet { Omnivore, Carnivore, Herbivore }

public sealed class FishGrowContext
{
    public FishStock Stock { get; }
    public AnimalEnclosure Tank { get; }
    public IItemFactory Factory { get; }
    public Action<IGameItem, float> ReportGain { get; }

    public FishGrowContext(FishStock stock, AnimalEnclosure tank, IItemFactory factory, Action<IGameItem, float> reportGain)
    {
        Stock = stock;
        Tank = tank;
        Factory = factory;
        ReportGain = reportGain;
    }
}

public sealed class FishFeedContext
{
    public FishStock Stock { get; }
    public AnimalEnclosure Tank { get; }
    public IFeedDispenser Dispenser { get; }
    public float? GrowthGain { get; }

    public FishFeedContext(FishStock stock, AnimalEnclosure tank, IFeedDispenser dispenser, float? growthGain)
    {
        Stock = stock;
        Tank = tank;
        Dispenser = dispenser;
        GrowthGain = growthGain;
    }
}

public sealed class FishForageFilterContext
{
    public FishStock Stock { get; }
    public AnimalEnclosure Tank { get; }
    public IGameItem Candidate { get; }

    public FishForageFilterContext(FishStock stock, AnimalEnclosure tank, IGameItem candidate)
    {
        Stock = stock;
        Tank = tank;
        Candidate = candidate;
    }
}

public sealed class FishLayEggsContext
{
    public FishStock Stock { get; }
    public AnimalEnclosure Tank { get; }
    public IItemFactory Factory { get; }

    public FishLayEggsContext(FishStock stock, AnimalEnclosure tank, IItemFactory factory)
    {
        Stock = stock;
        Tank = tank;
        Factory = factory;
    }
}

public sealed class FishMoveContext
{
    public FishStock Stock { get; }
    public AnimalEnclosure Tank { get; }

    public FishMoveContext(FishStock stock, AnimalEnclosure tank)
    {
        Stock = stock;
        Tank = tank;
    }
}

public sealed class FishWaterConditionContext
{
    public FishStock Stock { get; }
    public float WaterRatio { get; }
    public float WastePercent { get; }
    public bool Powered { get; }

    public FishWaterConditionContext(FishStock stock, float waterRatio, float wastePercent, bool powered)
    {
        Stock = stock;
        WaterRatio = waterRatio;
        WastePercent = wastePercent;
        Powered = powered;
    }
}

public sealed class FishTankTreatmentContext
{
    public FishStock Stock { get; }
    public Chemistry.GameLiquid Sample { get; }
    public Func<Chemistry.Chemical, Chemistry.Chemical, int, int> Convert { get; }
    public bool Powered { get; }
    public int TankCapacityMicrolitres { get; }

    public FishTankTreatmentContext(FishStock stock, Chemistry.GameLiquid sample,
        Func<Chemistry.Chemical, Chemistry.Chemical, int, int> convert, bool powered, int tankCapacityMicrolitres)
    {
        Stock = stock;
        Sample = sample;
        Convert = convert;
        Powered = powered;
        TankCapacityMicrolitres = tankCapacityMicrolitres;
    }
}

public sealed class FishSpeciesDefinition : FunctionDefinition
{
    public ResourceId Fish => Id;
    public ResourceId? Roe { get; }
    public ResourceId? Fry { get; }
    public IReadOnlyList<int> Days { get; }
    public IReadOnlyList<int> Weights { get; }
    public IReadOnlyList<int> WaterNeeds { get; }
    public int GroupCount { get; set; } = 6;
    public int OldAge { get; set; } = 27;
    public float Upkeep { get; set; } = 2;
    public float GrowthCost { get; set; } = 1.2f;
    public float Efficiency { get; set; } = .9f;
    public float MaxHunger { get; set; } = 700;
    public float MaxHealth { get; set; } = 100;
    public float Waste { get; set; } = .5f;
    public float WasteSensitivity { get; set; } = 1;
    public float Remediation { get; set; }
    public bool IgnoresWaste { get; set; }
    public bool AllowsFeedDispenser { get; set; } = true;
    public bool AllowsPelletFeed { get; set; } = true;
    public bool AllowsIndustrialFeed { get; set; } = true;
    public bool AllowsTankForage { get; set; } = true;
    public bool UsesStandardRemediation { get; set; } = true;
    public HandlerSlot<Func<FishSpeciesDefinition, FishForm, FishStock>> CreateStock { get; }
    public HandlerSlot<Func<FishStock, IHarvestableStock>> CreateHarvest { get; }
    public HandlerSlot<Action<FishGrowContext>> GrowHandler { get; }
    public HandlerSlot<Action<FishFeedContext>> FeedHandler { get; }
    public HandlerSlot<Func<FishForageFilterContext, bool>> AcceptsFeedItemHandler { get; }
    public HandlerSlot<Action<FishLayEggsContext>> LayEggsHandler { get; }
    public HandlerSlot<Action<FishMoveContext>> MoveHandler { get; }
    public HandlerSlot<Action<FishWaterConditionContext>> WaterConditionHandler { get; }
    public HandlerSlot<Action<FishTankTreatmentContext>> TankTreatHandler { get; }
    public FishDiet Diet { get; set; }
    public float MeatGrowthBonus { get; set; }
    public int BreedChance { get; set; }
    public float BreedHungerRatio { get; set; } = .5f;
    public int[] StagePower { get; set; }
    public float EggGramsPerNight { get; set; }
    public bool FemaleOnly { get; set; }
    public ShapeGrid[] FishShapes { get; set; }
    internal FishTexts Texts { get; set; }
    internal I18n.TextRef DisplayNameText { get; set; }

    public FishSpeciesDefinition(ResourceId fish, ResourceId? roe, ResourceId? fry, int[] days, int[] weights, int[] water,
        Func<FishSpeciesDefinition, FishForm, FishStock> createStock = null, Func<FishStock, IHarvestableStock> harvest = null) : base(fish)
    {
        if (days?.Length != 6 || weights?.Length != 6 || water?.Length != 6 || roe.HasValue != fry.HasValue)
            throw new ArgumentException("A species needs six growth stages and a paired roe and fry definition.");
        for (int i = 0; i < 6; i++)
            if (days[i] < 0 || (i > 0 && days[i] < days[i - 1]) || weights[i] < 0 || water[i] < 0)
                throw new ArgumentException("Invalid fish growth stage.");
        Roe = roe; Fry = fry;
        CreateStock = DefineFunction<Func<FishSpeciesDefinition, FishForm, FishStock>>(createStock ?? (static (species, form) => new FishStock(species, form)), nameof(CreateStock));
        CreateHarvest = DefineFunction<Func<FishStock, IHarvestableStock>>(harvest ?? (static stock => new FishHarvest(stock)), nameof(CreateHarvest));
        GrowHandler = DefineFunction<Action<FishGrowContext>>(static ctx => ctx.Stock.GrowCore(ctx.Tank, ctx.Factory, ctx.ReportGain), nameof(GrowHandler));
        FeedHandler = DefineFunction<Action<FishFeedContext>>(static ctx => ctx.Stock.FeedCore(ctx.Tank, ctx.Dispenser, ctx.GrowthGain), nameof(FeedHandler));
        AcceptsFeedItemHandler = DefineFunction<Func<FishForageFilterContext, bool>>(FishStock.DefaultAcceptsFeedItem, nameof(AcceptsFeedItemHandler));
        LayEggsHandler = DefineFunction<Action<FishLayEggsContext>>(static ctx => ctx.Stock.TryLayEggsCore(ctx.Tank, ctx.Factory), nameof(LayEggsHandler));
        MoveHandler = DefineFunction<Action<FishMoveContext>>(static ctx => ctx.Stock.MoveCore(ctx.Tank), nameof(MoveHandler));
        WaterConditionHandler = DefineFunction<Action<FishWaterConditionContext>>(static ctx => ctx.Stock.ApplyWaterConditionsCore(ctx.WaterRatio, ctx.WastePercent, ctx.Powered), nameof(WaterConditionHandler));
        TankTreatHandler = DefineFunction<Action<FishTankTreatmentContext>>(static _ => { }, nameof(TankTreatHandler));
        Days = Array.AsReadOnly((int[])days.Clone());
        Weights = Array.AsReadOnly((int[])weights.Clone());
        WaterNeeds = Array.AsReadOnly((int[])water.Clone());
    }

    public int Stage(int age)
    {
        for (int stage = 5; stage > 0; stage--) if (age >= Days[stage]) return stage;
        return 0;
    }
    public int WeightAt(int age)
    {
        int s = Stage(age);
        if (s == 5) return Weights[s];
        return AnimalChance.Round(Weights[s] + (Weights[s + 1] - Weights[s]) * ((float)(age - Days[s]) / (Days[s + 1] - Days[s])));
    }
    public float Drain(int age, float gain) => WeightAt(age) / 100f * Upkeep * (Stage(age) == 5 ? .5f : 1) +
        Math.Max(0, gain) * GrowthCost;

    public float InitialKcal => Roe.HasValue ? Weights[2] * GrowthCost : 0;
    public int BodyWeight(float kcal)
    {
        float before = InitialKcal;
        int weight = Weights[2];
        if (kcal <= before) return weight;
        for (int age = Days[2] + 1; age <= Days[5]; age++)
        {
            int next = WeightAt(age);
            float cost = Drain(age, next - weight);
            if (kcal <= before + cost) return AnimalChance.Round(weight + (next - weight) * (kcal - before) / cost);
            before += cost; weight = next;
        }
        return AnimalChance.Round(weight + (kcal - before) / GrowthCost);
    }
}

public sealed class FishState
{
    public int Age { get; set; }
    public int Count { get; set; }
    public bool Female { get; set; }
    public bool Fertilized { get; set; }
    public bool Dead { get; set; }
    public bool Starving { get; set; }
    public float Health { get; set; }
    public float Hunger { get; set; }
    public float Grown { get; set; }
    public float Eaten { get; set; }
    public float PelletKcal { get; set; }
    public float IndustrialKcal { get; set; }
    public float RecentKcal { get; set; }
    public float RecentIndustrial { get; set; }
    public float RecentMeat { get; set; }
    public float IndustrialDiet { get; set; }
    public float MeatDiet { get; set; }
    public float GrowthProgress { get; set; }
    public float EggGrams { get; set; }
    public int CarcassKcal { get; set; }
}

public readonly struct AquaticWaterLoad
{
    public float WasteMl { get; }
    public float RemediationMl { get; }
    public int WaterDemandMl { get; }
    public AquaticWaterLoad(float wasteMl, float remediationMl, int waterDemandMl)
    { WasteMl = wasteMl; RemediationMl = remediationMl; WaterDemandMl = waterDemandMl; }
}

public interface IAquaticStock : IItemComponent
{
    FishForm Form { get; }
    bool Dead { get; }
    int GeneratedPower { get; }
    AquaticWaterLoad WaterLoad { get; }
    /// <summary>Include this resident's reported remediation in the ordinary tank treatment.</summary>
    bool UsesStandardRemediation => true;
    /// <summary>Optional resident-specific treatment after ordinary remediation and before filters.</summary>
    void TreatWater(Chemistry.GameLiquid sample, Func<Chemistry.Chemical, Chemistry.Chemical, int, int> convert,
        bool powered, int tankCapacityMicrolitres) { }
    /// <summary>First phase when circulation cannot operate, including an empty water tank.</summary>
    void OnPowerLoss();
    /// <summary>After feeding and filtration. Water ratio compares actual millilitres with total live demand.</summary>
    void ApplyWaterConditions(float waterRatio, float wastePercent, bool powered);
}

/// <summary>A tank runs growth before feeding. Newly hatched juveniles can report their own night's gain.</summary>
public interface IAquaticGrowth : IItemComponent
{
    void Grow(AnimalEnclosure tank, IItemFactory factory, Action<IGameItem, float> reportGain);
    void Feed(AnimalEnclosure tank, IFeedDispenser dispenser, float? gain);
    void Move(AnimalEnclosure tank);
}

public interface IAquaticYoung : IItemComponent
{
    void InitializeYoung(int count, float hunger, float grown, float eaten, float pelletKcal);
}

public interface IAquaticReproduction : IItemComponent
{
    bool Fertilized { get; }
    bool CanFertilize(ResourceId species);
    void TryLayEggs(AnimalEnclosure tank, IItemFactory factory);
}

public interface IAquaticPrey : IItemComponent
{
    int WeightGrams { get; }
    int DrawCarcass(int requested);
    FeedPortion Consume();
}

/// <summary>A habitat that takes over the nightly processing of the fish placed in its water grid.</summary>
public interface IAquaticHabitat : IAnimalBreedMachine { }

/// <summary>Optional readings supplied by the habitat that manages this fish.</summary>
public interface IAquaticHabitatConditions : IAquaticHabitat
{
    void GetTankCondition(out bool hasWaterTank, out float waterRatio, out float wastePercent, out bool powered);
}

public partial class FishStock : ItemComponent, IAquaticStock, IAquaticGrowth, IAquaticYoung, IAquaticReproduction, IAquaticPrey, IItemStateComponent, IItemProcessor
{
    public FishSpeciesDefinition Species { get; }
    public FishForm Form { get; }
    public FishState State { get; private set; }
    public FishStock(FishSpeciesDefinition species, FishForm form)
    {
        Species = species ?? throw new ArgumentNullException(nameof(species));
        Form = form;
        State = new FishState
        {
            Age = species.Days[(int)form],
            Count = form == FishForm.Fish ? 1 : species.GroupCount,
            Health = species.MaxHealth,
            Hunger = species.MaxHunger * (form == FishForm.Fish ? .85f : .5f),
            Grown = form == FishForm.Fish ? species.InitialKcal : 0,
            Eaten = form == FishForm.Fish ? species.InitialKcal : 0
        };
    }
    public bool ProcessOnce(ItemProcessTrigger trigger)
    {
        if (trigger != ItemProcessTrigger.Overnight || Form == FishForm.Roe || State.Dead) return false;
        var space = AnimalEnclosure.Of(Owner);
        if (space.TryGetHost<IAquaticHabitat>(out var habitat) && habitat.Enclosure.Contains(Owner)) return false;
        Die();
        return true;
    }
    public bool Dead => State.Dead;
    public virtual int GeneratedPower => !Dead && Form == FishForm.Fish && !State.Starving ? Species.StagePower?[Stage] ?? 0 : 0;
    public virtual AquaticWaterLoad WaterLoad
    {
        get
        {
            float mass = WeightGrams / 100f;
            return new AquaticWaterLoad(mass * Species.Waste, !Dead && Form == FishForm.Fish ? mass * Species.Remediation : 0,
                Dead ? 0 : Species.WaterNeeds[Stage]);
        }
    }

    public bool UsesStandardRemediation => Species.UsesStandardRemediation;
    public virtual void TreatWater(Chemistry.GameLiquid sample, Func<Chemistry.Chemical, Chemistry.Chemical, int, int> convert,
        bool powered, int tankCapacityMicrolitres) => Species.TankTreatHandler.Value(
            new FishTankTreatmentContext(this, sample, convert, powered, tankCapacityMicrolitres));

    public virtual void OnPowerLoss() => State.Health = Math.Max(0, State.Health - .34f * Species.MaxHealth);

    public virtual void ApplyWaterConditions(float waterRatio, float wastePercent, bool powered) =>
        Species.WaterConditionHandler.Value(new FishWaterConditionContext(this, waterRatio, wastePercent, powered));

    internal void ApplyWaterConditionsCore(float waterRatio, float wastePercent, bool powered)
    {
        float sensitivity = Math.Max(.01f, Species.WasteSensitivity);
        float harmful = 3f / sensitivity, lethal = 8f / sensitivity;
        if (waterRatio < .5f || !Species.IgnoresWaste && wastePercent >= lethal) State.Health = 0;
        else
        {
            float damage = Math.Max(0, 1 - waterRatio);
            if (!Species.IgnoresWaste && wastePercent > harmful) damage += .5f * (wastePercent - harmful) / (lethal - harmful);
            if (damage > 0) State.Health -= Species.MaxHealth * damage;
            else if (powered && (Form == FishForm.Roe || State.Hunger >= Species.MaxHunger * .5f))
                State.Health = Math.Min(Species.MaxHealth, State.Health + Species.MaxHealth * .1f);
        }
        if (State.Health <= 0) Die();
        else MarkDataChanged();
    }
    public string StateKey => "probablystolen::component/fish";
    public int SchemaVersion => 1;
    public JObject SaveData() => JObject.FromObject(State);
    public void ReadData(JObject data, int schemaVersion)
    {
        if (schemaVersion != 1 || data?["Health"] == null) throw new ArgumentException("Invalid fish state.");
        State = data.ToObject<FishState>();
    }
}
