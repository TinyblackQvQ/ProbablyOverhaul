using System;
using System.Collections.Generic;

namespace ProbablyOverhaul.Chemistry;

/// <summary>Remove a proportional portion, resolving whole-microlitre ties in catalog order.</summary>
internal static class LiquidPortion
{
    internal static void Withdraw(GameLiquid sample, int amount, GameLiquid portion = null)
    {
        long total = sample.Volume;
        if (amount <= 0 || total == 0) return;
        long originalEnergy = sample.EnergyMillijoules;
        var remainders = amount < total ? new List<(int Index, int Part, long Remainder)>() : null;
        long left = Math.Min(total, amount);
        for (int i = 0; i < sample.Catalog.Count; i++)
        {
            var chemical = sample.Catalog.GetAt(i);
            int part = sample.GetAmount(chemical);
            if (part == 0) continue;
            long share = (long)part * amount;
            int removed = amount >= total ? part : (int)(share / total);
            if (amount < total && share % total != 0) remainders.Add((i, part, share % total));
            sample.SetAmount(chemical, part - removed);
            portion?.SetAmount(chemical, removed);
            left -= removed;
        }
        if (left != 0)
        {
            remainders.Sort(static (a, b) =>
            {
                int byRemainder = b.Remainder.CompareTo(a.Remainder);
                if (byRemainder != 0) return byRemainder;
                int byPart = b.Part.CompareTo(a.Part);
                return byPart != 0 ? byPart : a.Index.CompareTo(b.Index);
            });
            for (int i = 0; i < left; i++)
            {
                var chemical = sample.Catalog.GetAt(remainders[i].Index);
                sample.SetAmount(chemical, sample.GetAmount(chemical) - 1);
                if (portion != null) portion.SetAmount(chemical, portion.GetAmount(chemical) + 1);
            }
        }
        if (portion != null)
        {
            long transferred = checked(originalEnergy - sample.EnergyMillijoules);
            portion.AddEnergyMillijoules(checked(transferred - portion.EnergyMillijoules));
        }
    }
}
