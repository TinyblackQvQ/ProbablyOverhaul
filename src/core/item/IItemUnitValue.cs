using System;
using System.Collections.Generic;

namespace ProbablyOverhaul.Items;

/// <summary>Optional component supplying a state-dependent base value to IGameItem.UnitValue.</summary>
public interface IItemUnitValue : IItemComponent
{
    long UnitValue { get; }
}

/// <summary>Replace one source's intrinsic percentage contribution on this instance. Zero withdraws it.
/// Durable effects store their own state and reapply it on restore. Access this item on its owning thread.</summary>
public static class ItemValueModifiers
{
    public static void SetValueModifier(this IGameItem item, object source, int percent)
    {
        if (item == null || source == null) throw new ArgumentNullException(item == null ? nameof(item) : nameof(source));
        item.Runtime?.RequireMainThread();
        if (item.Lifecycle == ItemLifecycle.Destroyed) throw new ObjectDisposedException(nameof(item));
        item.Components.SetValueModifier(source, percent);
    }
}

public sealed partial class ItemComponents
{
    private PriceContributions valueModifiers;

    internal void SetValueModifier(object source, int percent)
    {
        if (valueModifiers == null && percent == 0) return;
        var contributions = valueModifiers ??= new PriceContributions();
        if (!contributions.Set(source, percent)) return;
        if (contributions.Entries.Count == 0) valueModifiers = null;
        NotifyInformationChanged();
    }
    internal IReadOnlyList<(object Source, int Percent)> ValueModifiers => valueModifiers?.Entries;
    internal bool HasPriceContributions => valueModifiers != null;
    internal long ApplyValueModifiers(long basis) => valueModifiers?.Apply(basis) ?? basis;

    // Only items with active sources carry a list and the precomputed multiplier.
    private sealed class PriceContributions
    {
        internal readonly List<(object Source, int Percent)> Entries = new();
        private long totalPercent, firstSaturatedValue;
        private decimal factor;
        internal bool Set(object source, int percent)
        {
            int index = 0;
            while (index < Entries.Count && !ReferenceEquals(Entries[index].Source, source)) index++;
            int previous = index < Entries.Count ? Entries[index].Percent : 0;
            if (previous == percent) return false;
            if (percent == 0) Entries.RemoveAt(index);
            else if (index < Entries.Count) Entries[index] = (source, percent);
            else Entries.Add((source, percent));
            totalPercent += (long)percent - previous;
            factor = Math.Max(0, 100m + totalPercent) / 100m;
            if (factor > 1) firstSaturatedValue = (long)decimal.Ceiling(long.MaxValue / factor);
            return true;
        }
        internal long Apply(long basis)
        {
            if (totalPercent == 0) return basis;
            if (basis <= 0 || factor == 0) return 0;
            if (factor > 1 && basis >= firstSaturatedValue) return long.MaxValue;
            return (long)decimal.Round(basis * factor);
        }
    }
}
