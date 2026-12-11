using System.Collections.Generic;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;

namespace ChemistryGuide;

public sealed class SimpleDissolver : ItemComponent, IItemTargetTool
{
    public bool CanUseOn(IGameItem target)
    {
        if (Owner == null || target == null || ReferenceEquals(Owner, target)) return false;
        if (!Owner.TryGet<IBlendableIngredient>(out var ingredient)) return false;
        if (!target.TryGet<ILiquidContainer>(out var receiver)) return false;
        long limit = target.TryGet<ILiquidCapacity>(out var cap) ? cap.Microlitres : long.MaxValue;
        var sample = ingredient.Composition;
        return sample.Volume > 0
            && sample.Volume <= limit
            && ReferenceEquals(sample.Catalog, receiver.Contents.Catalog);
    }

    public bool TryUseOn(IGameItem target)
    {
        if (!CanUseOn(target)) return false;
        var sample = Owner.Get<IBlendableIngredient>().Composition;
        var receiver = target.Get<ILiquidContainer>();
        long limit = target.TryGet<ILiquidCapacity>(out var cap) ? cap.Microlitres : long.MaxValue;

        var kept = LiquidThermodynamics.Mix(new GameLiquid(receiver.Contents.Catalog, receiver.Contents.Temperature), receiver.Contents);
        long overflow = receiver.Contents.Volume + sample.Volume - limit;
        if (overflow > 0)
            LiquidPortion.Withdraw(kept, checked((int)overflow));

        var addition = new List<ChemicalAmount>();
        for (int i = 0; i < sample.Catalog.Count; i++)
        {
            var chem = sample.Catalog.GetAt(i);
            int amount = sample.GetAmount(chem);
            if (amount > 0) addition.Add(new ChemicalAmount(chem, amount));
        }

        var mixed = LiquidThermodynamics.Mix(kept, new GameLiquid(sample.Catalog, sample.Temperature, addition));
        return receiver.SetContents(mixed, () => { Owner.Destroy(); return true; });
    }
}
