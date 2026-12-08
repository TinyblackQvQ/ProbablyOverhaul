using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

public interface ILivestockMeat : IAnimalFood
{
    ResourceId Species { get; }
    bool CarriesPrions { get; }
}

public interface IFeedTarget : IItemComponent
{
    int TargetPercent { get; }
    void SetTarget(int percent);
}

internal sealed class FeedDispenserTexts
{
    internal readonly TextRef Stored, SpeciesMeat, MysteryMeat, OtherFood, Pellet, Industrial, FeedUpTo, AutoOn, AutoOff;
    private readonly IReadOnlyDictionary<string, TextRef> speciesNames;

    private FeedDispenserTexts(TextCatalog texts, ResourceId id, IReadOnlyDictionary<string, TextRef> speciesNames)
    {
        TextRef B(string field, string fallback) => texts.Bind(id, field, fallback);
        Stored = B("stored", "Stored: {0}/{1} kcal");
        SpeciesMeat = B("species_meat", "{0} Meat: {1} kcal");
        MysteryMeat = B("mystery_meat", "Meat: {0} kcal");
        OtherFood = B("other", "Plant / Other: {0} kcal");
        Pellet = B("pellet", "Pellets: {0} kcal");
        Industrial = B("industrial", "Industrial Feed: {0} kcal");
        FeedUpTo = B("feed_up_to", "Feed up to: {0}% hunger");
        AutoOn = B("auto_on", "Auto-blend: ON");
        AutoOff = B("auto_off", "Auto-blend: OFF");
        this.speciesNames = speciesNames;
    }

    internal static FeedDispenserTexts Bind(TextCatalog texts, ResourceId id) => new(texts, id, new Dictionary<string, TextRef>
    {
        [Rat.RatSpecies.FullId] = texts.Bind(Rat.Item("rat"), "name", "Rat")
    });

    internal static FeedDispenserTexts CreateFallback() =>
        Bind(new I18n.I18n().ForSource(ResourceId.VanillaSource), new ResourceId(ResourceId.VanillaSource, "item", "livestock_feed_dispenser"));

    internal string ResolveSpecies(string fullId)
    {
        if (string.IsNullOrEmpty(fullId)) return null;
        if (speciesNames.TryGetValue(fullId, out var name)) return name.Value;
        int slash = fullId.LastIndexOf('/');
        return slash >= 0 ? fullId.Substring(slash + 1) : fullId;
    }
}

public sealed class LivestockFeedDispenser : ItemComponent, IFeedTarget, IFeedDispenser, IFeedReceiver, IItemStateComponent, IItemInfoProvider
{
    private enum FoodKind { Pellets, Industrial, Other, Meat }
    private sealed class Bin
    {
        public FoodKind Kind { get; set; }
        public string Species { get; set; }
        public int Calories { get; set; }
        public bool Prions { get; set; }
    }
    private readonly List<Bin> bins = new();
    private readonly FeedDispenserTexts texts;
    public int TargetPercent { get; private set; } = 85;
    public float TargetRatio => TargetPercent / 100f;
    public int Total { get; private set; }
    public int StoredCalories => Total;
    public int CapacityCalories => Capacity;
    public void ReadStoredBreakdown(out int mysteryMeat, out int otherFood, out int pellets, out int industrial, IDictionary<string, int> speciesMeat = null)
    {
        mysteryMeat = otherFood = pellets = industrial = 0;
        foreach (var bin in bins)
        {
            switch (bin.Kind)
            {
                case FoodKind.Meat:
                    if (!string.IsNullOrEmpty(bin.Species))
                    {
                        if (speciesMeat != null)
                        {
                            string key = texts.ResolveSpecies(bin.Species);
                            speciesMeat[key] = speciesMeat.TryGetValue(key, out int cur) ? cur + bin.Calories : bin.Calories;
                        }
                    }
                    else mysteryMeat += bin.Calories;
                    break;
                case FoodKind.Other: otherFood += bin.Calories; break;
                case FoodKind.Pellets: pellets += bin.Calories; break;
                case FoodKind.Industrial: industrial += bin.Calories; break;
            }
        }
    }
    public LivestockFeedDispenser() : this(null) { }
    internal LivestockFeedDispenser(FeedDispenserTexts info) => texts = info ?? FeedDispenserTexts.CreateFallback();
    public void SetTarget(int percent)
    {
        Owner?.Runtime?.RequireMainThread();
        int next = Math.Clamp(percent, 0, 100);
        if (next == TargetPercent) return;
        TargetPercent = next;
        MarkDataChanged();
    }

    private void Store(FoodKind kind, int calories, string species = null, bool prions = false)
    {
        if (calories <= 0) return;
        var bin = bins.Find(b => b.Kind == kind && b.Species == species);
        if (bin == null) { bin = new Bin { Kind = kind, Species = species }; bins.Add(bin); }
        bin.Calories += calories;
        bin.Prions |= prions;
        Total += calories;
    }
    public const int Capacity = 40_000;
    public int RemainingCalories => Capacity - Total;
    internal void Empty()
    {
        Owner?.Runtime?.RequireMainThread();
        bins.Clear();
        Total = 0;
        MarkDataChanged();
    }
    public bool TryStoreCuts(IReadOnlyList<IGameItem> portions)
    {
        Owner?.Runtime?.RequireMainThread();
        if (portions == null) throw new ArgumentNullException(nameof(portions));
        var seen = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        var deposits = new List<(FoodKind Kind, int Calories, string Species, bool Prions)>(portions.Count);
        int free = RemainingCalories;
        foreach (var piece in portions)
        {
            if (piece?.Lifecycle != ItemLifecycle.Alive || !seen.Add(piece) || piece.TryGet<IPortionedFishFeed>(out _) ||
                !piece.TryGet<IItemCalories>(out var food) || food.Calories is not int kcal || kcal <= 0 || kcal > free)
                return false;
            free -= kcal;
            deposits.Add(Describe(piece, kcal));
        }
        foreach (var deposit in deposits) Store(deposit.Kind, deposit.Calories, deposit.Species, deposit.Prions);
        if (deposits.Count > 0) MarkDataChanged();
        return true;
    }
    public bool TryLoad(IGameItem food)
    {
        Owner?.Runtime?.RequireMainThread();
        if (food?.Lifecycle != ItemLifecycle.Alive || !food.TryGet<IItemCalories>(out var edible) ||
            edible.Calories is not int calories || calories <= 0 || calories > RemainingCalories) return false;
        if (food.TryGet<IPortionedFishFeed>(out var feed))
        {
            var portion = feed.Draw(calories);
            Store(FoodKind.Pellets, portion.Pellets);
            Store(FoodKind.Industrial, portion.Industrial);
            Store(FoodKind.Meat, portion.Meat);
            Store(FoodKind.Other, portion.Calories - portion.Pellets - portion.Industrial - portion.Meat);
            if (portion.Calories > 0) MarkDataChanged();
            return portion.Calories > 0;
        }
        var deposit = Describe(food, calories);
        try { food.Destroy(); }
        finally
        {
            if (food.Lifecycle == ItemLifecycle.Destroyed)
            {
                Store(deposit.Kind, deposit.Calories, deposit.Species, deposit.Prions);
                MarkDataChanged();
            }
        }
        return true;
    }
    private static (FoodKind Kind, int Calories, string Species, bool Prions) Describe(IGameItem food, int calories)
    {
        food.TryGet<IAnimalFood>(out var kind);
        var meat = kind as ILivestockMeat;
        return (kind?.Meat == true ? FoodKind.Meat : FoodKind.Other, calories, meat?.Species.FullId, meat?.CarriesPrions == true);
    }
    public FeedPortion Draw(int requested, bool allowMeat, bool allowPlants, bool allowFishFeed, ResourceId? consumer = null)
    {
        Owner?.Runtime?.RequireMainThread();
        bool Eligible(Bin bin) => bin.Kind switch
        {
            FoodKind.Meat => allowMeat,
            FoodKind.Other => allowPlants,
            _ => allowFishFeed
        };
        int available = 0;
        foreach (var bin in bins) if (Eligible(bin)) available += bin.Calories;
        int wanted = Math.Min(available, requested);
        if (wanted <= 0) return default;

        // Largest remainders give the requested whole kcal from the eligible bins without rounding loss.
        var draws = new int[bins.Count];
        var remainders = new long[bins.Count];
        int left = wanted;
        for (int i = 0; i < bins.Count; i++)
        {
            if (!Eligible(bins[i])) { remainders[i] = -1; continue; }
            long share = (long)wanted * bins[i].Calories;
            draws[i] = (int)(share / available);
            remainders[i] = share % available;
            left -= draws[i];
        }
        while (left > 0)
        {
            int best = 0;
            for (int i = 1; i < bins.Count; i++)
                if (remainders[i] > remainders[best] || (remainders[i] == remainders[best] && bins[i].Calories > bins[best].Calories)) best = i;
            draws[best]++;
            remainders[best] = -1;
            left--;
        }
        int meat = 0, industrial = 0, pellets = 0;
        bool sameSpecies = false, prions = false;
        for (int i = 0; i < bins.Count; i++)
        {
            int draw = draws[i];
            if (draw == 0) continue;
            var bin = bins[i];
            bin.Calories -= draw;
            if (bin.Kind == FoodKind.Meat)
            {
                meat += draw;
                if (consumer.HasValue && bin.Species == consumer.Value.FullId) { sameSpecies = true; prions |= bin.Prions; }
            }
            if (bin.Kind == FoodKind.Pellets) pellets += draw;
            if (bin.Kind == FoodKind.Industrial) industrial += draw;
        }
        Total -= wanted;
        bins.RemoveAll(b => b.Calories == 0);
        MarkDataChanged();
        return new FeedPortion(wanted, meat, industrial, pellets, sameSpecies, prions);
    }
    public string StateKey => "probablystolen::component/feed_dispenser";
    public int SchemaVersion => 1;
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        output.Add(new ItemInfoEntry("<color=#9EE8E8>" + texts.Stored.Format(Total, Capacity) + "</color>"));
        int mysteryMeat = 0, other = 0, pellet = 0, industrial = 0;
        foreach (var bin in bins)
        {
            switch (bin.Kind)
            {
                case FoodKind.Meat:
                    if (!string.IsNullOrEmpty(bin.Species))
                        output.Add(new ItemInfoEntry("  <color=#9EE8E8>" + texts.SpeciesMeat.Format(texts.ResolveSpecies(bin.Species), bin.Calories) + "</color>"));
                    else mysteryMeat += bin.Calories;
                    break;
                case FoodKind.Other: other += bin.Calories; break;
                case FoodKind.Pellets: pellet += bin.Calories; break;
                case FoodKind.Industrial: industrial += bin.Calories; break;
            }
        }
        if (mysteryMeat > 0) output.Add(new ItemInfoEntry("  <color=#9EE8E8>" + texts.MysteryMeat.Format(mysteryMeat) + "</color>"));
        if (other > 0) output.Add(new ItemInfoEntry("  <color=#9EE8E8>" + texts.OtherFood.Format(other) + "</color>"));
        if (pellet > 0) output.Add(new ItemInfoEntry("  <color=#9EE8E8>" + texts.Pellet.Format(pellet) + "</color>"));
        if (industrial > 0) output.Add(new ItemInfoEntry("  <color=#9EE8E8>" + texts.Industrial.Format(industrial) + "</color>"));
        output.Add(new ItemInfoEntry("<color=#9EE8E8>" + texts.FeedUpTo.Format(TargetPercent) + "</color>"));
        bool auto = Owner != null && Owner.TryGet<IFeedBlender>(out var blender) && blender.AutoBlend;
        output.Add(new ItemInfoEntry($"<color={(auto ? "#7DD87D" : "#E87070")}><b>{(auto ? texts.AutoOn.Value : texts.AutoOff.Value)}</b></color>"));
    }
    public JObject SaveData() => new JObject { ["bins"] = JArray.FromObject(bins), ["target"] = TargetPercent };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data["bins"] is not JArray array) throw new ArgumentException("Invalid feed bins.");
        var restored = array.ToObject<List<Bin>>();
        long total = 0;
        foreach (var bin in restored)
        {
            if (bin == null || bin.Calories <= 0 || !Enum.IsDefined(typeof(FoodKind), bin.Kind)) throw new ArgumentException("Invalid stored feed.");
            total += bin.Calories;
        }
        if (total > Capacity) throw new ArgumentException("Dispenser capacity exceeded.");
        bins.Clear();
        bins.AddRange(restored);
        Total = (int)total;
        TargetPercent = Math.Clamp(data.Value<int>("target"), 0, 100);
        MarkDataChanged();
    }
}
