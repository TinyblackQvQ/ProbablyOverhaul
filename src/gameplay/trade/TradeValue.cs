using System;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Trading;

/// <summary>Attach to an item whose sale includes its visible, transferable contents. Hidden or locked contents can be omitted.</summary>
public interface ITradeContents : IItemContents { }

/// <summary>The item's own value before its price modifiers, excluding transferable contents.</summary>
public interface IItemValueBasis : IItemComponent
{
    long BaseValue { get; }
}

public static class TradeValue
{
    internal static (long Value, long Basis) Estimate(IGameItem item)
    {
        long unit = item.UnitValue;
        long basis = item is not IItemValueOverride { CustomUnitValue: not null } && item.TryGet<IItemValueBasis>(out var intrinsic)
            ? intrinsic.BaseValue : item.Components.HasPriceContributions ? item.BaseUnitValue : unit;
        decimal contents = ContentsValue(item);
        return ((long)Math.Clamp(contents + unit, 0, long.MaxValue), (long)Math.Clamp(contents + basis, 0, long.MaxValue));
    }

    public static long Of(IGameItem item) => (long)Math.Clamp(item.UnitValue + ContentsValue(item), 0, long.MaxValue);

    private static decimal ContentsValue(IGameItem item)
    {
        decimal total = 0;
        if (item.TryGet<ITradeContents>(out var stock))
            foreach (var child in stock.ContainedItems) total += Of(child);
        return total;
    }
}
