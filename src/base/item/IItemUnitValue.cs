using System;
using System.Collections.Generic;
using System.Threading;
using ProbablyOverhaul.Components;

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
        if (item == null) throw new ArgumentNullException(nameof(item));
        item.UnitPrice.SetModifier(source, percent);
    }
}

public sealed partial class ItemComponents
{
    private UnitPriceProperty valueModifiers;
    internal IModifiableProperty<long, int> GetUnitPrice(GameItem item)
    {
        var current = Volatile.Read(ref valueModifiers);
        if (current != null) return current;
        var created = new UnitPriceProperty(item);
        return Interlocked.CompareExchange(ref valueModifiers, created, null) ?? created;
    }
    internal IReadOnlyList<(object Source, int Percent)> ValueModifiers => valueModifiers?.Entries;
    internal bool HasPriceContributions => valueModifiers?.Entries != null;
    internal long ApplyValueModifiers(long basis) => valueModifiers?.Apply(basis) ?? basis;

    private sealed class UnitPriceProperty : IModifiableProperty<long, int>
    {
        private readonly GameItem item;
        internal List<(object Source, int Percent)> Entries { get; private set; }
        private long totalPercent, firstSaturatedValue;
        private decimal factor;
        internal UnitPriceProperty(GameItem item) { this.item = item; }
        public long Value => item.UnitValue;
        public void RemoveModifier(object source) => SetModifier(source, 0);
        public void SetModifier(object source, int percent)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            item.Runtime?.RequireMainThread();
            if (item.Lifecycle == ItemLifecycle.Destroyed) throw new ObjectDisposedException(nameof(GameItem));
            if (Entries == null && percent == 0) return;
            Entries ??= new();
            int index = 0;
            while (index < Entries.Count && !ReferenceEquals(Entries[index].Source, source)) index++;
            int previous = index < Entries.Count ? Entries[index].Percent : 0;
            if (previous == percent) return;
            if (percent == 0)
            {
                Entries.RemoveAt(index);
                if (Entries.Count == 0) Entries = null;
            }
            else if (index < Entries.Count) Entries[index] = (source, percent);
            else Entries.Add((source, percent));
            totalPercent += (long)percent - previous;
            factor = Math.Max(0, 100m + totalPercent) / 100m;
            if (factor > 1) firstSaturatedValue = (long)decimal.Ceiling(long.MaxValue / factor);
            item.Components.NotifyInformationChanged();
        }
        internal void Release() => Entries = null;
        internal long Apply(long basis)
        {
            if (totalPercent == 0) return basis;
            if (basis <= 0 || factor == 0) return 0;
            if (factor > 1 && basis >= firstSaturatedValue) return long.MaxValue;
            return (long)decimal.Round(basis * factor);
        }
    }
}
