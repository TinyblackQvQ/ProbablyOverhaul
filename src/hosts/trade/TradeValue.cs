using System;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Trading;

/// <summary>Attach to an item whose sale includes its visible, transferable contents. Hidden or locked contents can be omitted.</summary>
public interface ITradeContents : IItemContents { }

/// <summary>The item's own value before its price modifiers, excluding transferable contents.</summary>
public interface IItemValueBasis : IItemComponent
{
    long BaseValue { get; }
    void ExplainValue(Action<TradePriceLine> record);
}

/// <summary>Optional display name supplied by the actual source passed to SetValueModifier.</summary>
public interface ITradePriceSource
{
    void DescribePrice(int percent, Action<TradePriceLine> record);
}

public static class TradeValue
{
    public static (long Value, long Basis) Estimate(IGameItem item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        long unit = item.UnitValue;
        long basis = item is not IItemValueOverride { CustomUnitValue: not null } && item.TryGet<IItemValueBasis>(out var intrinsic)
            ? intrinsic.BaseValue : item.Components.HasPriceContributions ? item.BaseUnitValue : unit;
        decimal contents = ContentsValue(item);
        return ((long)Math.Clamp(contents + unit, 0, long.MaxValue), (long)Math.Clamp(contents + basis, 0, long.MaxValue));
    }

    public static void ExplainIntrinsic(IGameItem item, Action<TradePriceLine> record)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        if (record == null) throw new ArgumentNullException(nameof(record));
        if (item is not IItemValueOverride { CustomUnitValue: not null } && item.TryGet<IItemValueBasis>(out var intrinsic))
            intrinsic.ExplainValue(record);
        var contributions = item.Components.ValueModifiers;
        if (contributions == null) return;
        for (int i = 0; i < contributions.Count; ++i)
        {
            var (source, amount) = contributions[i];
            if (source is ITradePriceSource named) named.DescribePrice(amount, record);
            else record(new TradePriceLine(TradeQuoteText.Intrinsic, amount, true));
        }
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
