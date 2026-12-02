using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed class OutingEventDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public ResourceId Destination { get; }
    public DialogueText Title { get; }
    public DialogueText Description { get; set; }
    /// <summary>Each modifier's display text and direction from the traveller's perspective (-1, 0, +1).</summary>
    public IReadOnlyList<(DialogueText Text,int Polarity)> Details { get; set; } = Array.Empty<(DialogueText,int)>();
    public int Tone { get; set; }
    public int Duration { get; }
    public DayOfWeek? Weekday { get; }
    public double DailyChance { get; }
    // The world owns the dates. Each visiting shop evaluates its own access and upgrades.
    public Func<ShopSession, bool> Applies { get; set; }
    public bool ClosesDestination { get; set; }
    public IReadOnlyDictionary<ResourceId, double> Effects { get; set; }
    public OutingEventDefinition(ResourceId id, ResourceId destination, DialogueText title,
        int duration = 1, DayOfWeek? weekday = null, double dailyChance = 0)
    {
        if (id.Kind != "outing_event" || destination.Kind != "outside_destination" || duration < 1 ||
            !(dailyChance >= 0 && dailyChance <= 100)) throw new ArgumentException("Invalid outing event.");
        Id = id; Destination = destination; Title = title ?? throw new ArgumentNullException(nameof(title));
        Duration = duration; Weekday = weekday; DailyChance = dailyChance;
    }
}

public sealed partial class ShopCatalog
{
    public IReadOnlyDictionary<ResourceId, OutingEventDefinition> OutingEvents { get; internal set; } =
        new Dictionary<ResourceId, OutingEventDefinition>();
}

public sealed partial class WorldMarketCalendar
{
    private readonly Dictionary<ResourceId, long> outingDates = new();
    public void StartOutingEvent(OutingEventDefinition definition, int? duration = null)
    {
        if (definition == null || day < 1 || duration is < 1) throw new ArgumentException("Invalid outing event start.");
        long until = (long)day + (duration ?? definition.Duration) - 1;
        if (!outingDates.TryGetValue(definition.Id, out long existing) || until > existing) outingDates[definition.Id] = until;
    }
    private void ScheduleOutings(ShopCatalog catalog)
    {
        var expired = new List<ResourceId>();
        foreach (var e in outingDates) if (e.Value < day) expired.Add(e.Key);
        foreach (var id in expired) outingDates.Remove(id);
        var scheduled = new HashSet<ResourceId>();
        foreach (var e in catalog.OutingEvents.Values)
            if (e.Weekday == (DayOfWeek)(day % 7) && !outingDates.ContainsKey(e.Id))
            { StartOutingEvent(e); scheduled.Add(e.Destination); }
        foreach (var e in catalog.OutingEvents.Values)
            if (e.DailyChance > 0 && !scheduled.Contains(e.Destination) && !outingDates.ContainsKey(e.Id) &&
                GameplayRandom.Current.NextDouble() * 100 < e.DailyChance) StartOutingEvent(e);
    }
    public int RemainingOutingDays(ResourceId id) => outingDates.TryGetValue(id,out long until) ? (int)Math.Clamp(until - day + 1,0,int.MaxValue) : 0;
    public IEnumerable<OutingEventDefinition> ActiveOutings(ShopSession shop, ResourceId destination)
    {
        foreach (var entry in outingDates)
            if (shop.Catalog.OutingEvents.TryGetValue(entry.Key, out var e) && e.Destination.Equals(destination) &&
                e.Applies?.Invoke(shop) != false) yield return e;
    }
    public double OutingModifier(ShopSession shop, ResourceId destination, ResourceId effect)
    {
        double sum = 0;
        foreach (var e in ActiveOutings(shop, destination))
            if (e.Effects != null && e.Effects.TryGetValue(effect, out double n)) sum += n;
        return sum;
    }
}

internal static class OutingEvents
{
    internal static readonly ResourceId TransitText = new("ps","window","transit");
    internal static readonly ResourceId Dump = Route("dumping_ground"), Commissary = Route("commissary"), Jackson = Route("dr_jackson");
    internal static readonly ResourceId Junk = Effect("junk_chance"), Injury = Effect("injury_chance"), Immune = Effect("injury_immunity"),
        Attempts = Effect("scav_attempts"), Restock = Effect("commissary_restock_percent_of_max"), Price = Effect("inventor_sell_price");
    internal static readonly ResourceId SpecialAccess = new("ps", "network_upgrade", "jackson_special_stock");
    internal static ResourceId Key(string id) => new("ps", "outing_event", id);
    private static ResourceId Route(string id) => new("ps", "outside_destination", id);
    private static ResourceId Effect(string id) => new("ps", "outing_effect", id);
    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.OutingEvents, w =>
        {
            OutingEventDefinition Event(string id, ResourceId location, DayOfWeek? weekday = null,
                params (ResourceId Key, double Amount)[] effects)
            {
                var values = new Dictionary<ResourceId, double>();
                foreach (var effect in effects) values.Add(effect.Key, effect.Amount);
                var key = Key(id);
                var e = new OutingEventDefinition(key, location, w.Texts.Bind(key, "title"),
                    weekday: weekday) { Effects = values };
                var lines = new List<(DialogueText,int)>();
                if (id is "fresh_dump" or "georgio_assistance" or "jackson_closed" or "commissary_burglary") e.Description = w.Texts.Bind(key,"description");
                if (id == "special_stock") lines.Add((w.Texts.Bind(key,"rare_stock"),1));
                if (id == "commissary_burglary") lines.Add((w.Texts.Bind(key,"reduced_stock"),-1));
                foreach (var effect in effects)
                {
                    int good = effect.Key.Equals(Junk) || effect.Key.Equals(Injury) || effect.Key.Equals(Price) ? -Math.Sign(effect.Amount) : Math.Sign(effect.Amount);
                    lines.Add((new DialogueText(w.Texts.Bind(key, effect.Key.Id), null, Math.Abs(effect.Amount)), good));
                }
                e.Tone = id == "jackson_closed" || id == "commissary_burglary" ? -1 : lines.TrueForAll(line => line.Item2 > 0) ? 1 : 0;
                e.Details = lines.AsReadOnly();
                w.Register(e);
                return e;
            }
            Event("fresh_dump", Dump, DayOfWeek.Wednesday, (Junk, -50), (Injury, 25));
            Event("georgio_assistance", Dump, null, (Immune, 1), (Attempts, 5));
            var closed = Event("jackson_closed", Jackson, DayOfWeek.Monday);
            closed.ClosesDestination = true;
            closed.Applies = s => !s.HasNetworkUpgrade(SpecialAccess);
            Event("special_stock", Jackson, DayOfWeek.Monday, (Price, 150)).Applies = s => s.HasNetworkUpgrade(SpecialAccess);
            Event("jackson_discount", Jackson, DayOfWeek.Sunday, (Price, -10));
            Event("commissary_burglary", Commissary);
            Event("fresh_restock", Commissary, DayOfWeek.Friday, (Restock, 35));
        });
        plan.OnRegister(BuiltInFlows.NetworkUpgrades, w => w.Register(new NetworkUpgradeDefinition(SpecialAccess,
            w.Texts.Bind(SpecialAccess, "title"), 1250, null, Agriculture.FarmConnections.Jackson2)));
    }
    internal static double Modifier(ShopSession shop, ResourceId route, ResourceId key) => shop.Market?.OutingModifier(shop, route, key) ?? 0;
}
