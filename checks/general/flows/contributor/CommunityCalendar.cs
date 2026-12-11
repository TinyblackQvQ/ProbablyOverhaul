using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

namespace Orchard;

// Ordinary external assembly. This calendar can be installed with prices alone.
public class PriceCalendar : IRunWorldCalendar, IMarketPrices
{
    public int Day { get; private set; }
    public int Rate { get; set; }
    public string SnapshotKey => "orchard_calendar";
    public virtual JObject Save() => new() { ["rate"] = Rate };
    public virtual void Restore(JObject data, int day) { Rate = data?.Value<int>("rate") ?? 0; Day = day; }
    public virtual void BeginDay(GameRun run) => Day = run.Day;
    public decimal PricePercent(IGameItem item, Action<TradePriceLine> explain = null) => Rate;
    public int CategoryPricePercent(ResourceId category, Action<TradePriceLine> explain = null) => Rate;
}

public sealed class CommunityCalendar : PriceCalendar, IMarketEventCalendar, IOutingEventCalendar
{
    private readonly MarketEventDefinition bulletin;
    private readonly OutingEventDefinition closure;
    private readonly List<MarketOccurrence> occurrences = new();
    private int routeUntil;
    public CommunityCalendar(MarketEventDefinition bulletin, OutingEventDefinition closure)
    { this.bulletin = bulletin; this.closure = closure; }
    public IReadOnlyList<MarketOccurrence> Entries => occurrences;
    public bool TransitClosed => false;
    public bool GridPowerInterrupted => false;
    public bool IsActive(ResourceId id) => Entries.Any(e => e.Definition.Id.Equals(id) && e.Start <= Day && Day <= e.End);
    public bool OnCooldown(ResourceId id) => IsActive(id);
    public bool ScheduleFor(MarketEventDefinition definition, int start, int duration, bool announced = true, params string[] descriptionArguments)
    {
        occurrences.Add(new MarketOccurrence(definition, start, (long)start + duration - 1, announced, descriptionArguments));
        return true;
    }
    public bool ScheduleRumor(ShopCatalog catalog) => false;
    public void GenerateVisitors(ShopSession shop, GenerateShopCustomers queue) { }
    public event Action OutingConditionsChanged;
    public void NotifyOutingConditionsChanged() => OutingConditionsChanged?.Invoke();
    public void StartOutingEvent(OutingEventDefinition definition, int? duration = null)
    {
        if (!ReferenceEquals(closure, definition)) throw new ArgumentException(nameof(definition));
        routeUntil = Day + (duration ?? closure.Duration) - 1;
        NotifyOutingConditionsChanged();
    }
    public int RemainingOutingDays(ResourceId id) => id.Equals(closure.Id) ? Math.Max(0, routeUntil - Day + 1) : 0;
    public IEnumerable<OutingEventDefinition> ActiveOutings(ShopSession shop, ResourceId destination)
    {
        if (destination.Equals(closure.Destination) && RemainingOutingDays(closure.Id) > 0) yield return closure;
    }
    public override void BeginDay(GameRun run)
    {
        if (run.Day == Day) return;
        base.BeginDay(run);
        ScheduleFor(bulletin, Day, 1);
        NotifyOutingConditionsChanged();
    }
    public override JObject Save()
    {
        var snapshot = base.Save();
        snapshot["route_until"] = routeUntil;
        snapshot["bulletins"] = new JArray(Entries.Select(entry => entry.Start));
        return snapshot;
    }
    public override void Restore(JObject data, int day)
    {
        base.Restore(data, day);
        routeUntil = data?.Value<int>("route_until") ?? 0;
        occurrences.Clear();
        if (data?["bulletins"] is JArray days)
            foreach (int start in days) ScheduleFor(bulletin, start, 1);
    }
}

public sealed class CommunityAppraiser : IAppraisalClient
{
    public bool TryPreview(ShopSession shop, IGameItem item, int estimate, out AppraisalEstimatePreview result)
    {
        result = new AppraisalEstimatePreview(0, estimate, estimate, 1, true, 0, 13, 0, estimate, estimate, estimate, estimate, 1);
        return true;
    }
    public bool Submit(ShopSession shop, IGameItem item, int estimate) => estimate >= 0;
    public void ResumeReply(ShopSession shop) { }
}
