using ProbablyOverhaul.Gameplay;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

public interface IAnimalBreedMachine : IItemComponent
{
    AnimalEnclosure Enclosure { get; }
}

public interface IAnimalRoamingArea : ProbablyOverhaul.Components.IComponent
{
    IReadOnlyList<AnimalEnclosure> RoamingAreas { get; }
    IReadOnlyList<AnimalEnclosure> OverflowAreas { get; }
}

public readonly struct AnimalEnclosureMoveContext
{
    public AnimalEnclosure Enclosure { get; }
    public IGameItem Item { get; }
    public int Stage { get; }
    public int WanderChance { get; }

    public AnimalEnclosureMoveContext(AnimalEnclosure enclosure, IGameItem item, int stage, int wanderChance)
    {
        Enclosure = enclosure;
        Item = item;
        Stage = stage;
        WanderChance = wanderChance;
    }
}

public readonly struct AnimalEnclosure
{
    internal SlotStorage Storage { get; }
    public SlotGrid Grid { get; }
    public AnimalEnclosure(SlotStorage storage, SlotGrid grid)
    {
        Storage = storage ?? throw new ArgumentNullException(nameof(storage));
        Grid = grid;
    }

    internal InventoryRegion Region => new(Storage, Grid);
    public List<IGameItem> Residents() => Region.Residents();
    public bool Contains(IGameItem item) => Region.Contains(item);

    public bool TryGetHost<T>(out T capability) where T : class, IItemComponent
    {
        capability = null;
        return Storage?.Holder is IItemOwnedComponent holder && holder.Owner != null && holder.Owner.TryGet(out capability);
    }

    public void GrowOrMove(IGameItem item, int stage, int wanderChance)
    {
        var content = item?.Components.Content;
        if (content != null && content.Contains(AgricultureFlows.EnclosureMovement))
        {
            content.Get(AgricultureFlows.EnclosureMovement).Value(new AnimalEnclosureMoveContext(this, item, stage, wanderChance));
            return;
        }
        GrowOrMoveCore(item, stage, wanderChance);
    }

    public void GrowOrMoveCore(IGameItem item, int stage, int wanderChance)
    {
        if (!Contains(item) || item.Shape is not IAnimalGrowthShape shape) return;
        if (shape.Stage != stage)
        {
            Storage.TryChangeFootprint(item, shape.PreviewStage(stage), shape.Rotation,
                () => shape.CommitStage(stage), allowRelocation: true);
            return;
        }
        if (wanderChance <= 0 || !AnimalChance.Roll(wanderChance)) return;
        int width = Grid.Width - shape.Grid.GetWidth(shape.Rotation) + 1;
        int height = Grid.Height - shape.Grid.GetHeight(shape.Rotation) + 1;
        if (width <= 0 || height <= 0 || !Storage.TryGetPlacement(item, out var current)) return;
        for (int i = 0; i < 8; i++)
        {
            int x = AnimalChance.Random.Next(width), y = AnimalChance.Random.Next(height);
            if (Grid.Index(x, y) != current.OriginIndex && TryPlaceAt(item, x, y, shape.Rotation)) return;
        }
    }
    public void Wander(IGameItem item)
    {
        var shape = item.Shape;
        int width = Grid.Width - shape.Grid.GetWidth(shape.Rotation) + 1;
        int height = Grid.Height - shape.Grid.GetHeight(shape.Rotation) + 1;
        if (width <= 0 || height <= 0) return;
        var remaining = new int[width * height];
        for (int i = 0; i < remaining.Length; i++) remaining[i] = i;
        for (int count = remaining.Length; count > 0; count--)
        {
            int choice = AnimalChance.Random.Next(count), cell = remaining[choice];
            remaining[choice] = remaining[count - 1];
            if (TryPlaceAt(item, cell % width, cell / width, shape.Rotation)) return;
        }
    }

    public bool TryPlace(IGameItem item) => Region.TryPlace(item);
    public bool TryPlaceAt(IGameItem item, int x, int y, int rotation) => Region.TryPlaceAt(item, x, y, rotation);
    public bool TryTransfer(IGameItem item, AnimalEnclosure destination) => Region.TryTransfer(item, destination.Region);

    public IAnimalRoamingArea RoamingWorld()
    {
        var holder = Storage?.Holder;
        if (holder is IItemOwnedComponent parent && parent.Owner != null) holder = Of(parent.Owner).Storage?.Holder;
        return ShopAnimalAreas.For(holder);
    }
    public bool PlaceWithOverflow(IGameItem item)
    {
        if (TryPlace(item)) return true;
        var alternatives = RoamingWorld()?.OverflowAreas;
        if (alternatives != null)
            foreach (var area in alternatives)
                if (area.Storage != Storage && area.TryPlace(item)) return true;
        return false;
    }

    public static AnimalEnclosure Of(IGameItem item)
    {
        var slots = item.Slots();
        return slots?.GridOf(item) is SlotGrid grid ? new AnimalEnclosure(slots, grid) : default;
    }
}

internal static class AnimalChance
{
    internal static Random Random => GameplayRandom.Current;
    internal static bool Roll(float percent) => Random.Next(100) < (int)percent;
    internal static int Round(float value) => (int)Math.Clamp(Math.Round(value), int.MinValue, int.MaxValue);
}

public interface IFeedDispenser : IItemComponent
{
    float TargetRatio { get; }
    int StoredCalories { get; }
    int CapacityCalories { get; }
    FeedPortion Draw(int requested, bool allowMeat, bool allowPlants, bool allowFishFeed, ResourceId? consumer = null);
}

public readonly struct FeedPortion
{
    public int Calories { get; }
    public int Meat { get; }
    public int Industrial { get; }
    public int Pellets { get; }
    public bool SameSpecies { get; }
    public bool CarriesPrions { get; }
    public FeedPortion(int calories, int meat = 0, int industrial = 0, int pellets = 0, bool sameSpecies = false, bool carriesPrions = false)
    {
        Calories = calories; Meat = meat; Industrial = industrial; Pellets = pellets;
        SameSpecies = sameSpecies; CarriesPrions = carriesPrions;
    }
}
