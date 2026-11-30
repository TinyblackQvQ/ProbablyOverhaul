using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

public interface ILivestockBreeder : IItemComponent
{
    ResourceId Species { get; }
    bool Female { get; }
    float Fertility { get; }
    bool CanMate { get; }
    int RemainingMatings { get; }
    void Conceive(IComponentHost sire);
    void RecordMating();
}

public interface INewbornLivestock : IItemComponent
{
    void InitializeOffspring(IAnimalGeneHost mother, IReadOnlyDictionary<string, AnimalAlleles> sire);
}

public static class LivestockMating
{
    /// <summary>Run one eligible animal's mating attempts against the residents of its nightly enclosure.</summary>
    public static void Pair(IGameItem owner, AnimalEnclosure area)
    {
        if (owner == null) throw new ArgumentNullException(nameof(owner));
        owner.Runtime?.RequireMainThread();
        if (!owner.TryGet<ILivestockBreeder>(out var animal) || !animal.CanMate) return;
        var candidates = new List<(IGameItem Item, ILivestockBreeder Breeder)>();
        foreach (var item in area.Residents())
            if (item.TryGet<ILivestockBreeder>(out var mate) && !ReferenceEquals(item, owner) &&
                mate.Species.Equals(animal.Species) && mate.Female != animal.Female && mate.CanMate) candidates.Add((item, mate));
        for (int i = candidates.Count - 1; i > 0; i--)
        {
            int j = AnimalChance.Random.Next(i + 1);
            (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
        }
        foreach (var (item, mate) in candidates)
        {
            if (animal.RemainingMatings <= 0) break;
            if (!area.Contains(item) || !mate.CanMate) continue;
            if (AnimalChance.Roll(Math.Min(animal.Fertility, mate.Fertility)))
            {
                if (animal.Female) animal.Conceive(item);
                else mate.Conceive(owner);
            }
            animal.RecordMating();
            mate.RecordMating();
        }
    }
}
