using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Agriculture;

public sealed partial class Rat
{
    public bool CanMate => !Dead && !State.Starving && !State.Neutered && State.PartnerAlleles == null && State.Age >= 3 && RemainingMatings > 0;
    public int RemainingMatings => Math.Max(0, 3 - State.Matings);
    bool ILivestockBreeder.Female => State.Female;
    float ILivestockBreeder.Fertility => State.Fertility;
    public void Conceive(IComponentHost sire)
    {
        sire.TryGet<IAnimalGeneHost>(out var donor);
        State.PartnerAlleles = genome.CopyPartnerAlleles(donor);
        State.PregnancyDays = 0;
    }
    public void RecordMating() => State.Matings++;
    public void InitializeOffspring(IAnimalGeneHost mother, IReadOnlyDictionary<string, AnimalAlleles> sire)
    {
        genome.Inherit(mother, sire);
        State.Hunger = 125;
    }

    private void AdvancePregnancy(AnimalEnclosure area)
    {
        var state = State;
        if (state.PartnerAlleles == null) return;
        if (state.Starving && AnimalChance.Roll(75))
        {
            state.PartnerAlleles = null;
            state.PregnancyDays = 0;
            state.Miscarried = true;
            return;
        }
        if (++state.PregnancyDays < 3) return;
        float size = genome[Rat.Litter].Value;
        int count = (int)Math.Floor(size);
        if (AnimalChance.Roll(AnimalChance.Round((size - count) * 100))) count++;
        count = Math.Max(1, count + AnimalChance.Random.Next(-1, 2));
        for (int i = 0; i < count; i++)
        {
            var child = factory.Create(Owner.Definition.Id);
            try
            {
                child.Get<INewbornLivestock>().InitializeOffspring(genome, state.PartnerAlleles);
                if (!area.PlaceWithOverflow(child)) child.Destroy();
            }
            catch
            {
                if (!child.IsHeld()) child.Destroy();
                throw;
            }
        }
        state.PartnerAlleles = null;
        state.PregnancyDays = 0;
    }
}
