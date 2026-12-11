using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

/// <summary>World prices used by trade, orders and their displayed breakdowns.</summary>
public interface IMarketPrices
{
    decimal PricePercent(IGameItem item, Action<TradePriceLine> explain = null);
    int CategoryPricePercent(ResourceId category, Action<TradePriceLine> explain = null);
}

/// <summary>The world's scheduled occurrences. Dates and persistence belong to the calendar.</summary>
public interface IMarketEventCalendar
{
    IReadOnlyList<MarketOccurrence> Entries { get; }
    bool TransitClosed { get; }
    bool GridPowerInterrupted { get; }
    bool IsActive(ResourceId id);
    bool OnCooldown(ResourceId id);
    bool ScheduleFor(MarketEventDefinition definition, int start, int duration, bool announced = true, params string[] descriptionArguments);
    bool Schedule(MarketEventDefinition definition, int start, bool announced = true, params string[] descriptionArguments) =>
        ScheduleFor(definition, start, definition?.Duration ?? 0, announced, descriptionArguments);
    bool ScheduleRumor(ShopCatalog catalog);
    void GenerateVisitors(ShopSession shop, GenerateShopCustomers queue);
}

/// <summary>World outing dates with conditions evaluated for the visiting store.</summary>
public interface IOutingEventCalendar
{
    event Action OutingConditionsChanged;
    /// <summary>Call after changing an input used to decide which outings apply.</summary>
    void NotifyOutingConditionsChanged();
    void StartOutingEvent(OutingEventDefinition definition, int? duration = null);
    int RemainingOutingDays(ResourceId id);
    IEnumerable<OutingEventDefinition> ActiveOutings(ShopSession shop, ResourceId destination);
}

public static class MarketCalendars
{
    /// <summary>Access to the built-in calendar for callers that specifically require its implementation.</summary>
    public static WorldMarketCalendar GetMarket(this ShopSession shop) => shop.WorldCalendar as WorldMarketCalendar;
    public static IMarketPrices GetMarketPrices(this ShopSession shop) => shop.WorldCalendar as IMarketPrices;
    public static IMarketEventCalendar GetMarketEvents(this ShopSession shop) => shop.WorldCalendar as IMarketEventCalendar;
    public static IOutingEventCalendar GetOutingEvents(this ShopSession shop) => shop.WorldCalendar as IOutingEventCalendar;

    internal static long Value(this IMarketPrices prices, IGameItem item, long value)
    {
        decimal percent = prices.PricePercent(item);
        long shell = percent != 0 && item.TryGet<Chemistry.IBottledLiquidValuation>(out var bottle) && bottle.IsFilled
            ? Math.Clamp(bottle.ContainerSaleValue, 0, value) : 0;
        return (long)Math.Clamp(decimal.Round((value - shell) * Math.Max(0, 100m + percent) / 100m + shell), 0, long.MaxValue);
    }

    public static double OutingModifier(this IOutingEventCalendar calendar, ShopSession shop, ResourceId destination, ResourceId effect)
    {
        double sum = 0;
        foreach (var entry in calendar.ActiveOutings(shop, destination))
            if (entry.Effects != null && entry.Effects.TryGetValue(effect, out double amount)) sum += amount;
        return sum;
    }
}
