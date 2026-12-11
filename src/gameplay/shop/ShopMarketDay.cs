using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Items;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Shop;

public readonly struct OpeningMarketDay
{
    public IMarketEventCalendar Events { get; }
    public WorldMarketCalendar Calendar => Events as WorldMarketCalendar;
    public bool FirstDay { get; }
    internal OpeningMarketDay(IMarketEventCalendar calendar, bool firstDay) { Events = calendar; FirstDay = firstDay; }
}

public readonly struct OpenedMarketDay
{
    public IMarketEventCalendar Events { get; }
    public WorldMarketCalendar Calendar => Events as WorldMarketCalendar;
    internal OpenedMarketDay(IMarketEventCalendar calendar) => Events = calendar;
}

/// <summary>Tracks delivery of a shared world's daily market to this particular shop.</summary>
public sealed class ShopMarketDay : IHostStateComponent
{
    private static readonly ResourceId SnapshotId = new("probablystolen", "component", "shop_market_day");
    ResourceId IHostStateComponent.StateId => SnapshotId;

    private readonly ShopSession owner;
    public int Day { get; private set; }
    internal ShopMarketDay(ShopSession owner) => this.owner = owner;
    JObject IHostStateComponent.SaveState(IItemFactory factory) => new JObject { ["day"] = Day };
    void IHostStateComponent.RestoreState(JObject data, IItemFactory factory) => Day = (int)data["day"];
    internal void Begin(IMarketEventCalendar calendar)
    {
        if (Day >= owner.Day) return;
        owner.Events.Publish(new OpeningMarketDay(calendar, Day == 0));
        Day = owner.Day;
        owner.Events.Publish(new OpenedMarketDay(calendar));
    }
}
