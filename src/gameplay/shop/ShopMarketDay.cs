using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Shop;

public readonly struct OpeningMarketDay
{
    public WorldMarketCalendar Calendar { get; }
    public bool FirstDay { get; }
    internal OpeningMarketDay(WorldMarketCalendar calendar, bool firstDay) { Calendar = calendar; FirstDay = firstDay; }
}

public readonly struct OpenedMarketDay
{
    public WorldMarketCalendar Calendar { get; }
    internal OpenedMarketDay(WorldMarketCalendar calendar) => Calendar = calendar;
}

/// <summary>Tracks delivery of a shared world's daily market to this particular shop.</summary>
public sealed class ShopMarketDay : IComponent
{
    private readonly ShopSession owner;
    public int Day { get; private set; }
    internal ShopMarketDay(ShopSession owner) => this.owner = owner;
    internal void Restore(int? day) => Day = day ?? owner.Day;
    internal void Begin(WorldMarketCalendar calendar)
    {
        if (Day >= owner.Day) return;
        owner.Events.Publish(new OpeningMarketDay(calendar, Day == 0));
        Day = owner.Day;
        owner.Events.Publish(new OpenedMarketDay(calendar));
    }
}
