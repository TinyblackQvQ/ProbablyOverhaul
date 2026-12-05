using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Nutrition;

namespace ProbablyOverhaul.Agriculture;

public partial class FishStock
{
    public int Stage => Form == FishForm.Fish ? Species.Stage(State.Age) : (int)Form;
    public int WeightGrams => Form != FishForm.Fish ? Species.Weights[Stage] :
        Species.BodyWeight(Math.Max(0, State.Grown - State.EggGrams * 2.5f));

    public int MeatCalories =>
        (int)Math.Clamp((double)(Math.Max(0, State.Eaten - State.EggGrams * 2.5f) * Species.Efficiency), 0, int.MaxValue);

    public virtual void Die()
    {
        if (Form != FishForm.Fish) { Owner.Destroy(); return; }
        if (Dead) return;
        State.Health = 0;
        State.Dead = true;
        State.Starving = false;
        State.CarcassKcal = MeatCalories;
        MarkDataChanged();
    }

    private bool FedAdult => Form == FishForm.Fish && !Dead && Stage >= 4 && State.Hunger >= Species.MaxHunger * Species.BreedHungerRatio;
    public bool Fertilized => State.Fertilized;
    public virtual bool CanFertilize(ResourceId species) => !State.Female && FedAdult && Species.Fish.Equals(species);

    public virtual void TryLayEggs(AnimalEnclosure tank, IItemFactory factory) =>
        Species.LayEggsHandler.Value(new FishLayEggsContext(this, tank, factory));

    internal void TryLayEggsCore(AnimalEnclosure tank, IItemFactory factory)
    {
        if (!FedAdult || !State.Female || !Species.Roe.HasValue || !AnimalChance.Roll(Species.BreedChance)) return;
        var eggs = factory.Create(Species.Roe.Value);
        try { if (!tank.TryPlace(eggs)) eggs.Destroy(); }
        catch { if (!tank.Contains(eggs)) eggs.Destroy(); throw; }
    }

    public virtual void Move(AnimalEnclosure tank) =>
        Species.MoveHandler.Value(new FishMoveContext(this, tank));

    internal void MoveCore(AnimalEnclosure tank)
    {
        if (Form != FishForm.Roe && !Dead) tank.GrowOrMove(Owner, Stage, 40);
    }

    public void InitializeYoung(int count, float hunger, float grown, float eaten, float pelletKcal)
    {
        State.Count = count;
        State.Hunger = hunger;
        State.Grown = grown;
        State.Eaten = eaten;
        State.PelletKcal = pelletKcal;
    }

    public virtual void Grow(AnimalEnclosure tank, IItemFactory factory, Action<IGameItem, float> reportGain) =>
        Species.GrowHandler.Value(new FishGrowContext(this, tank, factory, reportGain));

    internal void GrowCore(AnimalEnclosure tank, IItemFactory factory, Action<IGameItem, float> reportGain)
    {
        var item = Owner;
        var state = State;
        var species = Species;
        if (Form == FishForm.Roe)
        {
            if (!state.Fertilized)
            {
                foreach (var other in tank.Residents())
                    if (other.TryGet<IAquaticReproduction>(out var male) && male.CanFertilize(species.Fish)) { state.Fertilized = true; state.Age = 0; break; }
            }
            else if (++state.Age >= species.Days[1])
            {
                var fry = factory.Create(species.Fry.Value);
                try
                {
                    fry.Get<IAquaticYoung>().InitializeYoung(state.Count, Math.Min(species.MaxHunger, 300), 0, 0, 0);
                    item.Destroy();
                    if (!tank.TryPlace(fry)) fry.Destroy();
                }
                catch { if (!tank.Contains(fry)) fry.Destroy(); throw; }
            }
            return;
        }
        if (state.RecentKcal > 0)
        {
            state.IndustrialDiet = Math.Clamp(state.RecentIndustrial / state.RecentKcal, 0, 1);
            state.MeatDiet = Math.Clamp(state.RecentMeat / state.RecentKcal, 0, 1);
            state.RecentKcal = state.RecentIndustrial = state.RecentMeat = 0;
        }
        if (state.Hunger < species.MaxHunger * .375f) return;
        state.GrowthProgress += 1 - .25f * state.IndustrialDiet + species.MeatGrowthBonus * state.MeatDiet;
        int days = (int)Math.Floor(state.GrowthProgress + .001f);
        state.GrowthProgress = Math.Max(0, state.GrowthProgress - days);
        float gain = 0;
        for (int d = 0; d < days; d++)
        {
            state.Age++;
            if (Form == FishForm.Fry)
            {
                float perFish = (float)species.Weights[2] / Math.Max(1, species.Days[2] - species.Days[1]);
                if (state.Age >= species.Days[2])
                {
                    int count = Math.Max(1, state.Count);
                    item.Destroy();
                    for (int i = 0; i < count; i++)
                    {
                        var juvenile = factory.Create(species.Fish);
                        try
                        {
                            juvenile.Get<IAquaticYoung>().InitializeYoung(1, state.Hunger / count, state.Grown / count,
                                state.Eaten / count, state.PelletKcal / count);
                            if (tank.TryPlace(juvenile)) reportGain(juvenile, perFish); else juvenile.Destroy();
                        }
                        catch { if (!tank.Contains(juvenile)) juvenile.Destroy(); throw; }
                    }
                    return;
                }
                gain += perFish * state.Count;
            }
            else
            {
                if (state.Age >= species.OldAge && AnimalChance.Roll(50)) { Die(); return; }
                gain += species.WeightAt(state.Age) - species.WeightAt(state.Age - 1);
                if (Stage >= 4 && species.EggGramsPerNight > 0 && state.Health >= species.MaxHealth * .9f)
                {
                    float eggs = Math.Clamp(AnimalChance.Round(species.Weights[Stage] * .15f) - state.EggGrams, 0, species.EggGramsPerNight);
                    state.EggGrams += eggs;
                    gain += eggs * 2.5f / species.GrowthCost;
                }
            }
        }
        if (days > 0) reportGain(item, gain);
    }

    public virtual void Feed(AnimalEnclosure tank, IFeedDispenser dispenser, float? growth) =>
        Species.FeedHandler.Value(new FishFeedContext(this, tank, dispenser, growth));

    internal void FeedCore(AnimalEnclosure tank, IFeedDispenser dispenser, float? growth)
    {
        if (Form == FishForm.Roe) return;
        var species = Species;
        var state = State;
        float gain = growth.GetValueOrDefault();
        float drain = Form == FishForm.Fry ? Math.Max(0, gain) * species.GrowthCost : species.Drain(state.Age, gain);
        float spent = Math.Min(state.Hunger, Math.Max(5, drain));
        state.Hunger -= spent;
        if (growth.HasValue) state.Grown += spent;
        float threshold = species.MaxHunger * .75f;
        if (state.Hunger < threshold)
        {
            bool meat = species.Diet != FishDiet.Herbivore, plants = species.Diet != FishDiet.Carnivore;
            if (dispenser != null && species.AllowsFeedDispenser)
            {
                float cap = species.MaxHunger * dispenser.TargetRatio;
                int need = (int)Math.Ceiling(cap - state.Hunger);
                bool fishFeed = plants && (species.AllowsPelletFeed || species.AllowsIndustrialFeed);
                if (need > 0) Eat(state, cap, dispenser.Draw(need, meat, plants, fishFeed));
            }
            if (state.Hunger < threshold && species.AllowsTankForage) Forage(tank, meat, plants, threshold);
        }
        if (state.Hunger > 0) state.Starving = false;
        else if (state.Starving) Die();
        else state.Starving = true;
    }

    public static bool DefaultAcceptsFeedItem(FishForageFilterContext context)
    {
        var species = context.Stock.Species;
        if (!species.AllowsTankForage) return false;
        if (context.Candidate.TryGet<IPortionedFishFeed>(out var feed))
        {
            if (feed.IsIndustrial && !species.AllowsIndustrialFeed) return false;
            if (!feed.IsIndustrial && !species.AllowsPelletFeed) return false;
        }
        return true;
    }

    protected virtual void Forage(AnimalEnclosure tank, bool meat, bool plants, float threshold)
    {
        var items = tank.Residents();
        var state = State;
        float cap = Species.MaxHunger * .85f;
        if (meat)
            foreach (var item in items)
            {
                int requested = (int)Math.Ceiling(cap - state.Hunger);
                if (requested <= 0) break;
                if (item.TryGet<IAquaticPrey>(out var body) &&
                    Species.AcceptsFeedItemHandler.Value(new FishForageFilterContext(this, tank, item)))
                {
                    int drawn = body.DrawCarcass(requested);
                    Eat(state, cap, new FeedPortion(drawn, meat: drawn));
                }
            }
        if (state.Hunger >= threshold) return;
        foreach (var item in items)
        {
            if (item.TryGet<IAquaticStock>(out _) || !item.TryGet<IItemCalories>(out var food) ||
                food.Calories is not int calories) continue;
            item.TryGet<IAnimalFood>(out var kind);
            if (kind?.Canned == true || (kind?.Meat == true ? !meat : !plants)) continue;
            if (!Species.AcceptsFeedItemHandler.Value(new FishForageFilterContext(this, tank, item))) continue;
            if (item.TryGet<IPortionedFishFeed>(out var portions))
            {
                var drawn = portions.Draw((int)Math.Ceiling(cap - state.Hunger));
                if (!Species.AllowsIndustrialFeed && drawn.Industrial > 0) continue;
                Eat(state, cap, drawn);
                if (state.Hunger >= threshold) return;
            }
            else
            {
                item.Destroy();
                Eat(state, Species.MaxHunger, new FeedPortion(calories, meat: kind?.Meat == true ? calories : 0));
                return;
            }
        }
        if (!meat || Form != FishForm.Fish) return;
        IAquaticPrey prey = null;
        int smallest = int.MaxValue;
        float preyLimit = WeightGrams * .2f;
        foreach (var item in items)
        {
            if (item == Owner || !item.TryGet<IAquaticStock>(out var resident) || resident.Dead ||
                !item.TryGet<IAquaticPrey>(out var candidate) ||
                !Species.AcceptsFeedItemHandler.Value(new FishForageFilterContext(this, tank, item))) continue;
            int grams = candidate.WeightGrams;
            if (grams < smallest && grams <= preyLimit) { prey = candidate; smallest = grams; }
        }
        if (prey == null) return;
        Eat(state, Species.MaxHunger, prey.Consume());
    }

    public int DrawCarcass(int requested)
    {
        if (!Dead || State.CarcassKcal <= 0 || requested <= 0) return 0;
        int draw = Math.Min(State.CarcassKcal, requested);
        State.CarcassKcal -= draw;
        if (State.CarcassKcal == 0) Owner.Destroy();
        return draw;
    }

    public FeedPortion Consume()
    {
        bool roe = Form == FishForm.Roe;
        int kcal = roe ? (Owner.TryGet<IItemCalories>(out var eggs) ? eggs.Calories ?? 0 : 0) : MeatCalories;
        Owner.Destroy();
        return new FeedPortion(kcal, meat: roe ? 0 : kcal);
    }

    protected static void Eat(FishState state, float cap, FeedPortion food)
    {
        if (food.Calories <= 0) return;
        float absorbed = Math.Max(0, Math.Min(cap - state.Hunger, food.Calories));
        state.Hunger += absorbed;
        state.Eaten += absorbed; state.RecentKcal += absorbed;
        float share = absorbed / food.Calories;
        state.PelletKcal += food.Pellets * share;
        state.IndustrialKcal += food.Industrial * share;
        state.RecentIndustrial += food.Industrial * share;
        state.RecentMeat += food.Meat * share;
    }
}

public interface IAnimalFood : IItemComponent
{
    bool Canned { get; }
    bool Meat { get; }
}
public interface IPortionedFishFeed : IItemComponent
{
    bool IsIndustrial => false;
    FeedPortion Draw(int requested);
}
