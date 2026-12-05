using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

public interface IAnimalWaste : IItemComponent { }

internal sealed class RatTexts
{
    private static readonly Regex GenderToken = new(@"\[g:([^\|\]\[]*)\|([^\|\]\[]*)(?:\|([^\|\]\[]*))?\]", RegexOptions.Compiled);
    internal readonly TextRef Header, SpeciesName, SexMale, SexFemale,
        StageInfant, StageJuvenile, StageAdolescent, StageAdult, StageElder,
        Age, Health, Hunger, Fertility, FertilityMod,
        StatGrowth, StatLitter, StatImmunity, StatMaxHealth, StatLongevity, StatHungerRate,
        Pregnancy, PregnancyDays,
        StatusDead, StatusStarving, StatusPregnant, StatusMiscarried, StatusNeutered,
        StatusDiseased, StatusPrion, StatusScratch, StatusMature, StrongImmunity, WeakImmunity, Crowding;

    private RatTexts(TextCatalog texts, ResourceId ratId)
    {
        TextRef B(string field, string fallback) => texts.Bind(ratId, field, fallback);
        Header = B("header", "{0} {1} {2}");
        SpeciesName = B("name", "Rat");
        SexMale = B("sex_male", "Male");
        SexFemale = B("sex_female", "Female");
        StageInfant = B("stage_infant", "Infant");
        StageJuvenile = B("stage_juvenile", "Juvenile");
        StageAdolescent = B("stage_adolescent", "Adolescent");
        StageAdult = B("stage_adult", "Adult");
        StageElder = B("stage_elder", "Elder");
        Age = B("age", "Age: {0} days | Weight: {1} g");
        Health = B("health", "Health: ");
        Hunger = B("hunger", "Hunger: ");
        Fertility = B("fertility", "Fertility: ");
        FertilityMod = B("fertility_mod", "{0}% (Base {1}%)");
        StatGrowth = B("stat_growth", "Growth Rate");
        StatLitter = B("stat_litter", "Litter Size");
        StatImmunity = B("stat_immunity", "Immunity");
        StatMaxHealth = B("stat_max_health", "Max Health");
        StatLongevity = B("stat_longevity", "Longevity");
        StatHungerRate = B("stat_hunger_rate", "Hunger Rate");
        Pregnancy = B("pregnancy", "Pregnancy: ");
        PregnancyDays = B("pregnancy_days", "{0}/{1} days");
        StatusDead = B("status_dead", "Dead");
        StatusStarving = B("status_starving", "Starving");
        StatusPregnant = B("status_pregnant", "Pregnant");
        StatusMiscarried = B("status_miscarried", "Miscarried");
        StatusNeutered = B("status_neutered", "Neutered");
        StatusDiseased = B("status_diseased", "Diseased");
        StatusPrion = B("status_prion", "Prion Disease");
        StatusScratch = B("status_scratch", "Scratched");
        StatusMature = B("status_mature", "Mature");
        StrongImmunity = B("strong_immunity", "Strong immunity");
        WeakImmunity = B("weak_immunity", "Immunocompromised");
        Crowding = B("crowding", "Overcrowded ({0})");
    }

    internal static RatTexts Bind(TextCatalog texts, ResourceId ratId) => new(texts, ratId);
    internal static RatTexts CreateFallback() => new(new I18n.I18n().ForSource(ResourceId.VanillaSource), Rat.Item("rat"));
    internal static string ResolveGender(string value, bool female) => GenderToken.Replace(value ?? "", m =>
        female ? m.Groups[2].Value : m.Groups[1].Value);
}

public sealed class RatState
{
    public bool Female { get; set; }
    public bool Dead { get; set; }
    public bool Diseased { get; set; }
    public bool Starving { get; set; }
    public bool Neutered { get; set; }
    public bool Miscarried { get; set; }
    public bool Scratched { get; set; }
    public bool PrionDisease { get; set; }
    public int CrowdingMark { get; set; }
    public int Matings { get; set; }
    public int PregnancyDays { get; set; }
    public Dictionary<string, AnimalAlleles> PartnerAlleles { get; set; }
    public int Age { get; set; }
    public float Weight { get; set; } = 5;
    public float Hunger { get; set; } = 500;
    public float Health { get; set; }
    public float Fertility { get; set; }
}

public sealed partial class Rat : ItemComponent, Shop.ISalvageTarget, ILivestockAnimal, ILivestockBreeder, INewbornLivestock, ILivestockCrowdingTarget, IItemProcessor, IItemStateComponent, IItemInfoProvider
{
    public static readonly ResourceId Growth = Gene("growth_rate"), HungerRate = Gene("hunger_rate"), Fertility = Gene("fertility"),
        Litter = Gene("litter_size"), Immunity = Gene("immunity"), MaxHealth = Gene("max_health"), Longevity = Gene("longevity");
    private static readonly int[] Ages = { 0, 1, 3, 5, 11, 14 }, Weights = { 5, 50, 200, 350, 450, 400 };
    private static readonly ResourceId[] Waste = { Item("feces_small"), Item("feces_medium"), Item("feces_large") };
    private readonly AnimalGenome genome;
    private readonly IItemFactory factory;
    private readonly RatTexts texts;
    private int crowdItemVersion = -1, crowdLayoutVersion = -1, displayedCrowding;
    private AnimalAlleleRow[] statRows;
    public RatState State { get; private set; } = new RatState();
    public bool Dead => State.Dead;
    float ILivestockCrowdingTarget.Weight => State.Weight;
    void ILivestockCrowdingTarget.ReceiveCrowdingAttack() { State.Scratched = true; Die(); }
    public int Overcrowding => State.CrowdingMark;
    public ResourceId Species { get; }
    public Rat(AnimalGenome genome, IItemFactory factory, ResourceId? species = null) : this(genome, factory, species, null) { }
    internal Rat(AnimalGenome genome, IItemFactory factory, ResourceId? species = null, RatTexts info = null)
    {
        this.genome = genome ?? throw new ArgumentNullException(nameof(genome));
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        Species = species ?? RatSpecies;
        texts = info ?? RatTexts.CreateFallback();
    }
    public static readonly ResourceId RatSpecies = new(ResourceId.VanillaSource, "species", "rat");
    private static ResourceId Gene(string id) => new ResourceId(ResourceId.VanillaSource, "animal_gene", id);
    internal static ResourceId Item(string id) => new ResourceId(ResourceId.VanillaSource, "item", id);
    public void InitializeNew()
    {
        genome.Initialize();
        State.Female = AnimalChance.Roll(50);
        State.Health = genome[MaxHealth].Expressed;
        State.Fertility = genome[Fertility].Expressed;
    }
    internal void PrepareStock(int age,bool female,bool defaultStats)
    {
        if (defaultStats) genome.ResetToSpecies();
        State.Female = female;
        State.Health = genome[MaxHealth].Expressed;
        State.Fertility = genome[Fertility].Expressed;
        InitializeTrapped(age);
    }
    internal void InitializeTrapped(int age)
    {
        State.Age = age;
        float rate = genome[Growth].Value;
        if (rate <= 0) rate = 1;
        for (int i = 0; i + 1 < Ages.Length && age > Ages[i]; i++)
        {
            int elapsed = Math.Min(age, Ages[i + 1]) - Ages[i];
            State.Weight = Weights[i] + (Weights[i + 1] - Weights[i]) * rate * elapsed / (Ages[i + 1] - Ages[i]);
        }
        // The factory has just created this animal. Its first placement uses the mature shape.
        if (Owner.Shape is IAnimalGrowthShape shape) shape.CommitStage(SizeStage());
        MarkDataChanged();
    }
    bool Shop.ISalvageTarget.CanSalvage(ResourceId tool, IGameItem source) => tool.Equals(Shop.SalvageContent.Cutter) && !Dead && !State.Neutered;
    bool Shop.ISalvageTarget.TrySalvage(ResourceId tool,IGameItem source)
    {
        if (!tool.Equals(Shop.SalvageContent.Cutter) || Dead || State.Neutered) return false;
        State.Neutered = true; MarkDataChanged(); return true;
    }
    internal void Die()
    {
        State.Dead = true; State.Health = 0; State.PartnerAlleles = null; State.PregnancyDays = 0; State.Starving = false;
        MarkDataChanged();
    }
    public bool ProcessOnce(ItemProcessTrigger trigger)
    {
        if (trigger != ItemProcessTrigger.Overnight || State.Dead) return false;
        Owner.Runtime?.RequireMainThread();
        State.Age++;
        if (State.Age >= 14 * genome[Longevity].Value && AnimalChance.Roll(75)) { Die(); return true; }
        State.Hunger = Math.Max(0, State.Hunger - genome[HungerRate].Value);
        var area = AnimalEnclosure.Of(Owner);
        Move(area);
        var residents = area.Residents();
        Feed(area, residents);
        if (State.Hunger <= 0 && State.Starving) { Die(); return true; }
        State.Starving = State.Hunger <= 0;
        int areaSize = area.Grid.Width * area.Grid.Height, used = 0, dirty = 0;
        foreach (var i in residents)
        {
            if (i.Lifecycle != ItemLifecycle.Alive) continue;
            int cells = i.Shape.Grid.OccupiedCount;
            if (i.TryGet<ILivestockAnimal>(out var a)) { used += cells; if (a.Dead) dirty += cells; }
            if (i.TryGet<IAnimalWaste>(out _)) dirty += cells;
        }
        int crowd = CrowdingLevel(used, areaSize);
        float dirt = areaSize > 0 ? (float)dirty / areaSize : 0;
        if (dirt >= .25f)
        {
            float risk = dirt < .35f ? (AnimalChance.Roll(15) ? .15f : 0) : (AnimalChance.Roll(35) ? .35f : 0);
            if (AnimalChance.Roll((risk + .2f * crowd) * 100)) State.Diseased = true;
        }
        float immune = genome[Immunity].Value, max = genome[MaxHealth].Value;
        if (!State.Diseased && immune < 50 && AnimalChance.Roll(25 - 20 * Math.Clamp(immune / 50, 0, 1))) State.Diseased = true;
        State.Health = Math.Clamp(State.Health + Math.Min(.3f, (immune - 25) / 25 * .3f) * max, 0, max);
        if (State.Diseased)
        {
            State.Health = Math.Max(0, State.Health - max * .25f);
            if (AnimalChance.Roll(immune)) State.Diseased = false;
        }
        if (State.Health <= 0) { Die(); return true; }
        if (crowd >= 2 && AnimalChance.Roll(crowd == 2 ? 5 : 15))
        {
            ILivestockCrowdingTarget weaker = null;
            foreach (var item in residents)
                if (item.TryGet<ILivestockCrowdingTarget>(out var rat) && !rat.Dead && rat.Weight < State.Weight &&
                    (weaker == null || rat.Weight < weaker.Weight)) weaker = rat;
            weaker?.ReceiveCrowdingAttack();
        }
        float penalty = Math.Max(0, (200 - State.Hunger) / 200) * .4f + (State.Age >= 11 * genome[Longevity].Value ? .15f : 0) +
            (State.Diseased ? .75f : 0) + .2f * crowd;
        State.Fertility = Math.Max(0, genome[Fertility].Value - genome[Fertility].Expressed * penalty);
        Grow(AnimalEnclosure.Of(Owner));
        State.Matings = 0;
        if (CanMate) State.Miscarried = false;
        LivestockMating.Pair(Owner, area);
        AdvancePregnancy(area);
        if (Owner.TryGet<IAnimalIngester>(out var ingester)) ingester.AdvanceDay();
        MarkDataChanged();
        return true;
    }
    private void Move(AnimalEnclosure area)
    {
        if (area.Storage == null) return;
        var areas = area.RoamingWorld()?.RoamingAreas;
        if (area.TryGetHost<IRatCage>(out var cage) && AnimalChance.Roll(cage.EscapeChance))
        {
            if (areas?.Count > 0) area.TryTransfer(Owner, areas[AnimalChance.Random.Next(areas.Count)]);
            return;
        }
        if (areas?.Count == 3)
        {
            for (int index = 0; index < 3; index++)
            {
                if (areas[index].Storage != area.Storage) continue;
                int offset = AnimalChance.Roll(50) ? 1 : 2;
                var first = areas[(index + offset) % 3];
                var second = areas[(index + 3 - offset) % 3];
                if (State.Hunger < 300)
                {
                    if (!HasLooseFood(area))
                    {
                        if (HasLooseFood(first)) area.TryTransfer(Owner, first);
                        else if (HasLooseFood(second)) area.TryTransfer(Owner, second);
                    }
                    return;
                }
                if (AnimalChance.Roll(40)) break;
                if (AnimalChance.Roll(30)) area.TryTransfer(Owner, first);
                return;
            }
        }
        area.Wander(Owner);
    }
    private static bool HasLooseFood(AnimalEnclosure area)
    {
        foreach (var item in area.Residents())
            if (item.TryGet<IItemCalories>(out var food) && food.Calories.HasValue &&
                (!item.TryGet<IAnimalFood>(out var kind) || !kind.Canned)) return true;
        return false;
    }
    private void Feed(AnimalEnclosure area, List<IGameItem> items)
    {
        if (State.Hunger >= 375) return;
        bool Draw(IFeedDispenser feeder)
        {
            if (feeder == null) return false;
            float target = 500 * feeder.TargetRatio;
            int wanted = (int)Math.Ceiling(target - State.Hunger);
            if (wanted <= 0) return false;
            var portion = feeder.Draw(wanted, true, true, false, Species);
            if (portion.SameSpecies) CheckCannibalism(portion.CarriesPrions);
            State.Hunger += Math.Min(Math.Max(0, target - State.Hunger), portion.Calories);
            return portion.Calories > 0;
        }
        bool fed = area.TryGetHost<IRatCage>(out var cage) && Draw(cage.Dispenser);
        if (!fed)
            foreach (var i in items)
                if (i.TryGet<IFeedDispenser>(out var d) && Draw(d)) break;
        if (State.Hunger >= 375) return;
        foreach (var i in items)
        {
            if (!i.TryGet<IItemCalories>(out var food) || food.Calories is not int kcal ||
                i.TryGet<IPortionedFishFeed>(out _) || (i.TryGet<IAnimalFood>(out var kind) && kind.Canned)) continue;
            if (kind is ILivestockMeat meat && meat.Species.Equals(Species)) CheckCannibalism(meat.CarriesPrions);
            i.Destroy(); State.Hunger = Math.Min(500, State.Hunger + kcal); break;
        }
    }
    private int SizeStage() => State.Weight >= 1000 ? 4 : State.Weight >= 600 ? 3 : State.Weight >= 400 ? 2 : State.Weight >= 180 ? 1 : 0;
    private void CheckCannibalism(bool guaranteed)
    {
        if (State.PrionDisease || !(guaranteed || AnimalChance.Roll(Math.Clamp(100 - AnimalChance.Round(genome[Immunity].Value), 0, 100)))) return;
        State.PrionDisease = true;
        genome[Growth].BonusPercent -= .2f;
        genome[Immunity].BonusPercent -= .2f;
        genome[Longevity].BonusPercent -= .2f;
    }
    private void Grow(AnimalEnclosure area)
    {
        int stage = 5;
        while (stage > 0 && State.Age < Ages[stage]) stage--;
        int segment = stage;
        if (stage == 5 && genome[Longevity].Value > 1 && State.Age < 14 * genome[Longevity].Value) segment = 4;
        float change = segment == 5 ? 0 : (float)(Weights[segment + 1] - Weights[segment]) / (Ages[segment + 1] - Ages[segment]) * genome[Growth].Value;
        change = State.Starving ? -Math.Abs(change) * .5f : change * (1 - Math.Max(0, (400 - State.Hunger) / 400) * .5f);
        int growth = AnimalChance.Round(change);
        State.Weight = Math.Max(AnimalChance.Round(Weights[stage] * .25f), State.Weight + growth);
        area.GrowOrMove(Owner, SizeStage(), 0);
        if (growth >= 30 && area.Storage != null)
        {
            var waste = factory.Create(Waste[State.Weight >= 1000 ? 2 : State.Weight >= 600 ? 1 : 0]);
            if (!area.TryPlace(waste)) waste.Destroy();
        }
    }
    public string StateKey => "probablystolen::component/rat";
    public int SchemaVersion => 1;
    private static int CrowdingLevel(int occupied, int capacity)
    {
        float ratio = capacity == 0 ? 0 : (float)occupied / capacity;
        return ratio > .9f ? 3 : ratio > .7f ? 2 : ratio > .55f ? 1 : 0;
    }
    private int CurrentCrowding(IGameItem item)
    {
        var area = AnimalEnclosure.Of(item);
        if (area.Storage == null) return 0;
        if (crowdItemVersion == item.Components.InformationVersion && crowdLayoutVersion == area.Storage.Version)
            return displayedCrowding;
        int occupied = 0;
        foreach (var p in area.Storage.Contents)
            if (p.IsGrid && area.Grid.ContainsIndex(p.OriginIndex) && p.Item.TryGet<ILivestockAnimal>(out _))
                occupied += p.Item.Shape.Grid.OccupiedCount;
        crowdItemVersion = item.Components.InformationVersion;
        crowdLayoutVersion = area.Storage.Version;
        return displayedCrowding = CrowdingLevel(occupied, area.Grid.Width * area.Grid.Height);
    }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
    var item = context.Item;
        string sex = (State.Female ? texts.SexFemale : texts.SexMale).Value;
        string stage = (State.Age >= Ages[4] ? texts.StageElder : State.Age >= Ages[3] ? texts.StageAdult :
            State.Age >= Ages[2] ? texts.StageAdolescent : State.Age >= Ages[1] ? texts.StageJuvenile : texts.StageInfant).Value;
        string header = RatTexts.ResolveGender(texts.Header.Format(sex, stage, texts.SpeciesName.Value), State.Female);
        output.Add(new ItemInfoEntry("<color=#42D8D8>" + header + "</color>"));
        output.Add(new ItemInfoEntry("<color=#9EE8E8>" + texts.Age.Format(State.Age, (int)Math.Round(State.Weight)) + "</color>"));

        float maxHealth = Math.Max(1f, genome[MaxHealth].Value);
        int curHp = (int)Math.Round(State.Health), maxHp = (int)Math.Round(maxHealth);
        string hpColor = State.Health < maxHealth * 0.25f ? "#E87070" : State.Health < maxHealth * 0.6f ? "#E8D055" : "#7DD87D";
        output.Add(new ItemInfoEntry($"<color=#9EE8E8>{texts.Health.Value}</color><color={hpColor}>{curHp}/{maxHp}</color>"));

        int curHunger = (int)Math.Round(State.Hunger);
        output.Add(new ItemInfoEntry($"<color=#9EE8E8>{texts.Hunger.Value}{curHunger}/500</color>"));

        if (State.Age >= 3)
        {
            int curFert = (int)Math.Round(State.Fertility);
            int baseFert = (int)Math.Round(genome[Fertility].Expressed);
            if (curFert != baseFert)
            {
                string fertColor = curFert < baseFert ? "#E87070" : "#7DD87D";
                output.Add(new ItemInfoEntry($"<color=#9EE8E8>{texts.Fertility.Value}</color><color={fertColor}>{texts.FertilityMod.Format(curFert, baseFert)}</color>"));
            }
            else output.Add(new ItemInfoEntry($"<color=#9EE8E8>{texts.Fertility.Value}{baseFert}%</color>"));
        }

        statRows ??= new AnimalAlleleRow[6];
        int statIndex = 0;
        void Stat(TextRef label, ResourceId gene, bool higherIsBetter)
        {
            var trait = genome[gene];
            float expressed = trait.Expressed, current = trait.Value;
            float eRound = (float)Math.Round(expressed * 100f) / 100f;
            float cRound = (float)Math.Round(current * 100f) / 100f;
            string text;
            if (Math.Abs(current - expressed) > expressed * 0.001f)
            {
                string color = (current > expressed) == higherIsBetter ? "#7DD87D" : "#E87070";
                text = $"<color=#9EE8E8>{label.Value}: </color><color={color}>{cRound} ({eRound})</color>";
            }
            else text = $"<color=#9EE8E8>{label.Value}: {eRound}</color>";
            ref var row = ref statRows[statIndex++];
            if (row == null || !row.Matches(trait)) row = new AnimalAlleleRow(trait, higherIsBetter);
            output.Add(new ItemInfoEntry(text, null, row));
        }
        Stat(texts.StatGrowth, Growth, true);
        Stat(texts.StatLitter, Litter, true);
        Stat(texts.StatImmunity, Immunity, true);
        Stat(texts.StatMaxHealth, MaxHealth, true);
        Stat(texts.StatLongevity, Longevity, true);
        Stat(texts.StatHungerRate, HungerRate, false);

        if (State.PartnerAlleles != null)
            output.Add(new ItemInfoEntry($"<color=#9EE8E8>{texts.Pregnancy.Value}{texts.PregnancyDays.Format(State.PregnancyDays, 3)}</color>"));

        var statuses = new StringBuilder();
        void AddStatus(bool active, TextRef label, string color)
        {
            if (!active) return;
            statuses.Append("<color=").Append(color).Append(">[").Append(RatTexts.ResolveGender(label.Value, State.Female)).Append("]</color> ");
        }
        AddStatus(State.Dead, texts.StatusDead, "#E87070");
        AddStatus(State.Starving, texts.StatusStarving, "#E8A855");
        AddStatus(State.PartnerAlleles != null, texts.StatusPregnant, "#7DD87D");
        AddStatus(State.Miscarried, texts.StatusMiscarried, "#E87070");
        AddStatus(State.Neutered, texts.StatusNeutered, "#42D8D8");
        AddStatus(State.Diseased, texts.StatusDiseased, "#E87070");
        AddStatus(State.PrionDisease, texts.StatusPrion, "#E87070");
        AddStatus(State.Scratched, texts.StatusScratch, "#E87070");
        AddStatus(State.Age >= 3, texts.StatusMature, "#42D8D8");
        float immunity = genome[Immunity].Value;
        AddStatus(immunity >= 50, texts.StrongImmunity, "#7DD87D");
        AddStatus(immunity < 25, texts.WeakImmunity, "#E8A855");
        int crowd = CurrentCrowding(item);
        if (crowd > 0)
            statuses.Append("<color=#E87070>[").Append(RatTexts.ResolveGender(texts.Crowding.Format(crowd), State.Female)).Append("]</color> ");
        if (statuses.Length > 0) output.Add(new ItemInfoEntry(statuses.ToString().TrimEnd()));
    }
    public JObject SaveData() => JObject.FromObject(State);
    public void ReadData(JObject data, int schemaVersion)
    {
        if (schemaVersion != 1 || data?["Health"] == null) throw new ArgumentException("Invalid rat state.");
        State = data.ToObject<RatState>();
        MarkDataChanged();
    }
}
