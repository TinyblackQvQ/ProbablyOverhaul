using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Resources;
using static ProbablyOverhaul.Agriculture.HusbandryContent;

namespace ProbablyOverhaul.Agriculture;

public enum StockHabitat { Land, Water }

/// <summary>A species supplies its own yields. CreateCuts yields one detached, newly created item at a time.</summary>
public interface IHarvestableStock : IItemComponent
{
    StockHabitat Habitat { get; }
    ResourceId Species { get; }
    float Weight { get; }
    int Age { get; }
    bool Dead { get; }
    bool Female { get; }
    void Kill();
    IEnumerable<IGameItem> CreateCuts(IItemFactory factory);
}

public interface ILandHarvestTraits : IItemComponent
{
    bool Neutered { get; }
    bool Pregnant { get; }
    bool Sick { get; }
    bool CarriesPrions { get; }
    ResourceId? ButcherSound => null;
}

public interface IEggLayer : IItemComponent
{
    bool IsEggLayer { get; }
}

public interface IHarvestProtection : IItemComponent
{
    bool Protected { get; }
}

public enum AnimalInk { Red, Purple, Green, Blue, Orange }

public interface IAnimalMark : IItemComponent, Unity.Visuals.IRenderState
{
    AnimalInk? Ink { get; }
    void SetInk(AnimalInk? ink);
}

public sealed class AnimalIdentity : ItemComponent, IAnimalMark, IHarvestProtection, IItemStateComponent
{
    private string nameBeforeAttachment;
    /// <summary>Alias for the host item's custom name, also usable during assembly.</summary>
    public string CustomName
    {
        get => Owner == null ? nameBeforeAttachment : Owner.CustomName;
        set { if (Owner == null) nameBeforeAttachment = value; else Owner.CustomName = value; }
    }
    public AnimalInk? Ink { get; private set; }
    public event Action Changed;
    private ShapeGrid markedShape;
    private int markedRotation;
    public void SetInk(AnimalInk? ink)
    {
        Owner?.Runtime?.RequireMainThread();
        if (ink.HasValue && (uint)ink.Value > (uint)AnimalInk.Orange) throw new ArgumentOutOfRangeException(nameof(ink));
        if (Ink == ink) return;
        Ink = ink;
        markedShape = Owner?.Shape?.Grid;
        markedRotation = Owner?.Shape?.Rotation ?? 0;
        Changed?.Invoke();
        MarkDataChanged();
    }
    private void ShapeChanged()
    {
        if (!Ink.HasValue || markedShape == Owner.Shape.Grid && markedRotation == Owner.Shape.Rotation) return;
        markedShape = Owner.Shape.Grid;
        markedRotation = Owner.Shape.Rotation;
        Changed?.Invoke();
    }
    protected override void OnDestroyed() { if (Owner != null) Owner.Components.InformationChanged -= ShapeChanged; }
    public bool Protected => Ink.HasValue || !string.IsNullOrEmpty(CustomName);
    public string StateKey => "probablystolen::component/animal_identity";
    public int SchemaVersion => 3;
    public JObject SaveData() => new JObject { ["ink"] = (int?)Ink };
    protected override void OnCreated()
    {
        Owner.Components.InformationChanged += ShapeChanged;
        if (Owner.CustomName == null && nameBeforeAttachment != null) Owner.CustomName = nameBeforeAttachment;
        nameBeforeAttachment = null;
    }
    public void ReadData(JObject data, int version)
    {
        if (version != SchemaVersion) throw new ArgumentException("Unknown animal identity version.");
        nameBeforeAttachment = null;
        SetInk((AnimalInk?)data.Value<int?>("ink"));
    }
}

public interface IHarvestProduct : IItemComponent
{
    bool RouteToFishFeed { get; }
}

public interface IHarvestProductState : IItemComponent
{
    void SetOrigin(ResourceId species, bool prions, bool pelletTainted, int? calories = null);
}

public class MeatCut : ItemComponent, IHarvestProductState, IHarvestProduct, IAnimalFood, IItemCalories, IItemStateComponent
{
    private readonly int standardCalories;
    private readonly ItemCategoryDefinition food;
    internal MeatCut(int calories, bool route, ItemCategoryDefinition food = null) { this.food = food; standardCalories = calories; Calories = calories; RouteToFishFeed = route; }
    internal static IGameItem Create(IItemFactory factory, ResourceId id, ResourceId species, bool prions, bool tainted, int? calories = null)
    {
        var piece = factory.Create(id);
        try
        {
            if (piece.TryGet<IHarvestProductState>(out var state)) state.SetOrigin(species, prions, tainted, calories);
            return piece;
        }
        catch { piece.Destroy(); throw; }
    }
    public bool RouteToFishFeed { get; }
    public bool Meat => true;
    public bool Canned => false;
    public ResourceId Species { get; internal set; }
    public bool CarriesPrions { get; internal set; }
    public bool PelletTainted { get; internal set; }
    public int? Calories { get; internal set; }
    public void SetOrigin(ResourceId species, bool prions, bool pelletTainted, int? calories = null)
    {
        Owner?.Runtime?.RequireMainThread();
        if (calories < 0) throw new ArgumentOutOfRangeException(nameof(calories));
        Species = species; CarriesPrions = prions; PelletTainted = pelletTainted;
        if (calories.HasValue) Calories = calories;
        if (food != null && (pelletTainted || Owner.Definition.HasCategory(food))) Owner.Categories.Set(food, !pelletTainted);
        MarkDataChanged();
    }
    public string StateKey => "probablystolen::component/meat_cut";
    public int SchemaVersion => 1;
    public JObject SaveData() => new JObject { ["species"] = Species.FullId, ["prions"] = CarriesPrions, ["tainted"] = PelletTainted, ["kcal"] = Calories };
    public void ReadData(JObject data, int version)
    {
        int kcal = data.Value<int?>("kcal") ?? standardCalories;
        if (version != 1 || kcal < 0) throw new ArgumentException("Invalid meat cut.");
        Species = data.Value<string>("species") is string id ? ResourceId.Parse(id) : default;
        CarriesPrions = data.Value<bool>("prions"); PelletTainted = data.Value<bool>("tainted"); Calories = kcal;
    }
}

internal sealed class LandMeatCut : MeatCut, ILivestockMeat
{
    internal LandMeatCut(int calories) : base(calories, false) { }
}

public class RatHarvest : IHarvestableStock, ILandHarvestTraits
{
    private readonly Rat rat;
    public RatHarvest(Rat rat) { this.rat = rat; }
    public StockHabitat Habitat => StockHabitat.Land;
    public ResourceId Species => rat.Species;
    public float Weight => rat.State.Weight;
    public int Age => rat.State.Age;
    public bool Dead => rat.Dead;
    public bool Female => rat.State.Female;
    private static readonly ResourceId RatKill = new("ps", "sound", "rat_kill");
    public ResourceId? ButcherSound => RatKill;
    public bool Neutered => rat.State.Neutered;
    public bool Pregnant => rat.State.PartnerAlleles != null;
    public bool Sick => rat.State.Diseased;
    public bool CarriesPrions => rat.State.PrionDisease;
    public void Kill() => rat.Die();

    private static readonly (ResourceId Id, int Grams)[] Cuts = { (Item("raw_meat"), 400), (Item("small_raw_meat"), 200), (Item("morsel"), 100), (Item("small_morsel"), 50) };
    public virtual IEnumerable<IGameItem> CreateCuts(IItemFactory factory)
    {
        int weight = Math.Max(0, AnimalChance.Round(Weight));
        if (Sick) weight = AnimalChance.Round(weight * .75f);
        foreach (var cut in Cuts)
        {
            int count = weight / cut.Grams;
            weight %= cut.Grams;
            if (cut.Grams == 50 && weight > 0) count++;
            for (int i = 0; i < count; i++)
                yield return MeatCut.Create(factory, cut.Id, Species, CarriesPrions, false);
        }
    }
}

public class FishHarvest : IAquaticHarvestTraits, IEggLayer
{
    private readonly FishStock fish;
    private readonly bool pelletProof;
    private readonly int gramsPerGraft;
    private readonly (ResourceId Id, int Kcal)[] portions;
    public FishHarvest(FishStock fish, bool pelletProof = false, int gramsPerGraft = 0, bool eelCuts = false)
    {
        this.fish = fish;
        this.pelletProof = pelletProof;
        this.gramsPerGraft = gramsPerGraft;
        portions = eelCuts ? EelFillets : Fillets;
    }
    public bool PelletProof => pelletProof;
    public StockHabitat Habitat => StockHabitat.Water;
    public ResourceId Species => fish.Species.Fish;
    public float Weight => fish.WeightGrams;
    public int Age => fish.State.Age;
    public bool Dead => fish.State.Dead;
    public bool Female => fish.State.Female;
    public bool IsEggLayer => fish.Species.EggGramsPerNight > 0 && fish.Stage >= 4;
    public void Kill() => fish.Die();

    private static readonly (ResourceId Id, int Kcal)[] Fillets = { (Item("large_fish_fillet"), 900), (Item("fish_fillet"), 400), (Item("small_fish_fillet"), 200), (Item("tiny_fish_fillet"), 100) };
    private static readonly (ResourceId Id, int Kcal)[] EelFillets = { (Item("eel_fillet"), 500), (Item("small_eel_fillet"), 250), (Item("tiny_fish_fillet"), 100) };
    private static readonly ResourceId Caviar = Item("caviar"), Graft = Item("tilapia_skin_graft"), Scrap = Item("fish_scrap");

    public virtual IEnumerable<IGameItem> CreateCuts(IItemFactory factory)
    {
        bool tainted = !pelletProof && fish.State.Eaten > 0 && fish.State.PelletKcal / fish.State.Eaten > .25f;
        IGameItem Cut(ResourceId id, int? kcal = null) => MeatCut.Create(factory, id, Species, false, tainted, kcal);
        if (fish.Species.EggGramsPerNight > 0)
        {
            int jars = (int)Math.Clamp((double)fish.State.EggGrams / 100, 0, int.MaxValue);
            for (int i = 0; i < jars; i++) yield return Cut(Caviar);
        }
        if (gramsPerGraft > 0)
        {
            int grafts = fish.WeightGrams / gramsPerGraft;
            for (int i = 0; i < grafts; i++) yield return factory.Create(Graft);
        }
        int left = Dead ? fish.State.CarcassKcal : fish.MeatCalories;
        foreach (var cut in portions)
        {
            while (left >= cut.Kcal) { left -= cut.Kcal; yield return Cut(cut.Id); }
        }
        if (left >= 25) yield return Cut(Scrap, left);
    }
}
