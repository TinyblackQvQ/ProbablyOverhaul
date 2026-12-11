using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Content;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed partial class WorldMarketCalendar : NewGame.IRunWorldCalendar, IMarketPrices, IMarketEventCalendar, IOutingEventCalendar
{
    private readonly List<MarketOccurrence> entries = new();
    private readonly List<MarketEventDefinition> activeDefinitions = new();
    private readonly HashSet<ResourceId> retired = new();
    private readonly IReadOnlyList<MarketOccurrence> occurrences;
    IReadOnlyList<MarketOccurrence> IMarketEventCalendar.Entries => occurrences;
    public bool TransitClosed { get; private set; }
    public bool GridPowerInterrupted { get; private set; }
    public int Day => day;
    internal FactionActivity Activity { get; } = new();
    private int day;
    private readonly ShopCatalog catalog;
    private WorldMarketCalendar(ShopCatalog catalog)
    {
        this.catalog = catalog;
        occurrences = entries.AsReadOnly();
        Entries = new EntryList(occurrences);
    }
    string NewGame.IRunWorldCalendar.SnapshotKey => "market";
    JObject NewGame.IRunWorldCalendar.Save() => Save();
    void NewGame.IRunWorldCalendar.Restore(JObject data, int day) => Restore(data, day, catalog);
    void NewGame.IRunWorldCalendar.BeginDay(NewGame.GameRun run) => BeginDay(run.Day, run.Get<RunOpening>().SkipIntro, run.Shop);

    internal static void RegisterWorld(Content.RegistrationPlan plan) =>
        plan.OnRegister(Content.BuiltInFlows.StartingScenarios, w =>
        {
            var catalog = w.Shop;
            w.OnShopCreated(static shop => shop.Set(new ShopMarketDay(shop)));
            NewGame.WorldCalendarRegistration.SetWorldCalendar(w, () => new WorldMarketCalendar(catalog));
            NewGame.RunComponentRegistration.OnRunCreated(w, run => run.DayReady += ready =>
            {
                ready.Shop.Get<ShopMarketDay>().Begin(ready.Shop.GetMarketEvents());
            });
        });

    internal void BeginDay(int today, bool skipIntro, ShopSession shop)
    {
        if (today <= day) return;
        day = today;
        var catalog = shop.Catalog;
        ScheduleOutings(catalog);
        foreach (var definition in catalog.Results.Get(BuiltInFlows.MarketEvents))
            if (definition.StartsOnDay.Value(today, skipIntro))
                Schedule(definition, today);
        foreach (var definition in catalog.Results.Get(BuiltInFlows.MarketEvents))
            if (definition.RetiresWhen.Value(shop)) retired.Add(definition.Id);
        ApplyLockdown();
        entries.RemoveAll(e => e.End + Math.Max(14,e.Definition.Cooldown) < day);
        foreach (var entry in entries)
            if (entry.Start == today) entry.Definition.Operation?.Apply.Value(Activity);
        Activity.Advance(today);
        bool normalMarket = today > 5 || skipIntro;
        ScheduleFactionOperations(today, catalog);
        int normal = 0, active = 0;
        foreach (var entry in entries)
            if (Active(entry)) { active++; if (!entry.Definition.Cosmetic) normal++; }
        if (normalMarket && normal < 3 && GameplayRandom.Current.Next(100) < (normal == 0 ? 50 : normal == 1 ? 35 : 25) && Draw(catalog, false)) active++;
        while (active < 2 && Draw(catalog, true)) active++;
        RefreshActive();
    }

    private void ScheduleFactionOperations(int today, ShopCatalog catalog)
    {
        foreach (var source in catalog.Factions)
        {
            var faction = source.Id;
            if (today > int.MaxValue - 4 || entries.Exists(e => e.End >= today && e.Definition.Operation?.Faction.Equals(faction) == true)) continue;
            var pool = new List<MarketEventDefinition>();
            foreach (var definition in catalog.Results.Get(BuiltInFlows.MarketEvents))
                if (definition.Operation is {} operation && operation.Faction.Equals(faction) && operation.Eligible.Value(Activity, today) &&
                    !entries.Exists(e => e.Definition == definition && e.End + definition.Cooldown >= today)) pool.Add(definition);
            if (pool.Count > 0) entries.Add(new MarketOccurrence(pool[GameplayRandom.Current.Next(pool.Count)], today + 4, announced: false));
        }
    }

    public bool Schedule(MarketEventDefinition definition, int start, bool announced = true, params string[] descriptionArguments)
    {
        return ScheduleFor(definition,start,definition?.Duration ?? 0,announced,descriptionArguments);
    }
    public bool OnCooldown(ResourceId id) => retired.Contains(id) || entries.Exists(e => e.Definition.Id.Equals(id) && e.End + e.Definition.Cooldown >= day);
    public bool ScheduleFor(MarketEventDefinition definition,int start,int duration,bool announced = true, params string[] descriptionArguments)
    {
        if (definition == null || start < 1 || start < day || duration < 1) throw new ArgumentException("Invalid market event start.");
        if (entries.Exists(e => e.Definition.Id.Equals(definition.Id) && e.End >= start && e.Start <= (long)start + duration - 1)) return false;
        if (start == day && definition.BlockedDuringLockdown && entries.Exists(e => Active(e) && e.Definition.StartsLockdown)) return false;
        entries.Add(new MarketOccurrence(definition, start, (long)start + duration - 1, announced, descriptionArguments));
        if (start == day) { ApplyLockdown(); RefreshActive(); }
        return true;
    }

    public bool ScheduleRumor(ShopCatalog catalog) => day < int.MaxValue - 3 && Draw(catalog, false, day + GameplayRandom.Current.Next(2, 4));

    private bool Draw(ShopCatalog catalog, bool cosmetic, int? start = null)
    {
        var pool = new List<MarketEventDefinition>();
        long total = 0;
        foreach (var definition in catalog.Results.Get(BuiltInFlows.MarketEvents))
        {
            if (retired.Contains(definition.Id) || !definition.DrawRandomly || definition.Operation != null || definition.Cosmetic != cosmetic || entries.Exists(e => e.Definition.Id.Equals(definition.Id) && e.End + definition.Cooldown >= day)) continue;
            pool.Add(definition); total += definition.Weight;
        }
        if (total == 0) return false;
        long roll = (long)(GameplayRandom.Current.NextDouble() * total);
        foreach (var definition in pool)
            if ((roll -= definition.Weight) < 0) { entries.Add(new MarketOccurrence(definition, start ?? day)); return true; }
        return false;
    }
    private void ApplyLockdown()
    {
        if (!entries.Exists(e => Active(e) && e.Definition.StartsLockdown)) return;
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            var entry = entries[i];
            if (!Active(entry) || !entry.Definition.BlockedDuringLockdown) continue;
            if (entry.Start == day) entries.RemoveAt(i);
            else entries[i] = new MarketOccurrence(entry.Definition, entry.Start, day - 1, entry.Announced, entry.Arguments);
        }
    }

    public bool IsActive(ResourceId id) => entries.Exists(e => Active(e) && e.Definition.Id.Equals(id));
    private bool Active(MarketOccurrence entry) => entry.Start <= day && entry.End >= day;
    private void RefreshActive()
    {
        activeDefinitions.Clear();
        TransitClosed = GridPowerInterrupted = false;
        foreach (var entry in entries)
        {
            if (!Active(entry) || entry.Definition.Cosmetic) continue;
            activeDefinitions.Add(entry.Definition);
            TransitClosed |= entry.Definition.ClosesTransit;
            GridPowerInterrupted |= entry.Definition.InterruptsGridPower;
        }
    }
    public decimal PricePercent(IGameItem item, Action<Trading.TradePriceLine> explain = null)
    {
        decimal sum = 0;
        foreach (var definition in activeDefinitions)
        {
            decimal adjustment = definition.PricePercent.Value(item);
            if (explain != null && adjustment != 0) explain(new Trading.TradePriceLine(definition.Title, adjustment, true));
            sum += adjustment;
        }
        return sum;
    }
    public int CategoryPricePercent(ResourceId category)
    {
        return CategoryPricePercent(category, null);
    }
    public int CategoryPricePercent(ResourceId category, Action<Trading.TradePriceLine> explain)
    {
        int total = 0;
        foreach (var definition in activeDefinitions)
        {
            int adjustment = definition.CategoryPricePercent.Value(category);
            total += adjustment;
            if (adjustment != 0 && explain != null) explain(new Trading.TradePriceLine(definition.Title, adjustment, true));
        }
        return total;
    }
    public void GenerateVisitors(ShopSession shop, GenerateShopCustomers queue)
    {
        foreach (var definition in activeDefinitions)
        {
            queue.Attraction = definition.Id;
            try { definition.GenerateVisitors.Value(shop, queue); }
            finally { queue.Attraction = null; }
        }
    }
    internal JObject Save()
    {
        var rows = new JArray();
        foreach (var entry in entries) rows.Add(new JObject { ["id"] = entry.Definition.Id.FullId, ["start"] = entry.Start, ["end"] = entry.End, ["announced"] = entry.Announced, ["args"] = entry.Arguments.Count > 0 ? JArray.FromObject(entry.Arguments) : null });
        return new JObject { ["day"] = day, ["entries"] = rows, ["retired"] = new JArray(retired.Select(id => id.FullId)), ["lottery"] = Lottery.Save(), ["activity"] = JObject.FromObject(Activity), ["outings"] = JObject.FromObject(outingDates.ToDictionary(e => e.Key.FullId, e => e.Value)) };
    }
    internal void Restore(JObject data, int currentDay, ShopCatalog catalog)
    {
        retired.Clear();
        if (data?["retired"] is JArray ended) foreach (string id in ended) retired.Add(ResourceId.Parse(id));
        entries.Clear(); activeDefinitions.Clear(); TransitClosed = GridPowerInterrupted = false; day = currentDay;
        Lottery.Restore(data?["lottery"] as JObject);
        outingDates.Clear();
        if (data == null) { NotifyOutingConditionsChanged(); return; }
        if (data["outings"] is JObject dates)
            foreach (var pair in dates.Properties())
            {
                var id = ResourceId.Parse(pair.Name);
                if (pair.Value.Type != JTokenType.Integer) throw new ArgumentException("Invalid outing event expiry.");
                if (catalog.Results.Get(BuiltInFlows.OutingEvents).ContainsKey(id)) outingDates.Add(id, (long)pair.Value);
            }
        if (data["activity"] is JObject saved) Activity.Read(saved);
        if (data["entries"] is not JArray rows) throw new ArgumentException("Invalid world market calendar.");
        foreach (var row in rows)
        {
            int start = row.Value<int>("start");
            long? end = row.Value<long?>("end");
            if (start < 1 || end < start || end > (long)int.MaxValue * 2) throw new ArgumentException("Invalid market event date.");
            if (catalog.Results.Get(BuiltInFlows.MarketEvents).TryGet(ResourceId.Parse(row.Value<string>("id")),out var found)) entries.Add(new MarketOccurrence(found,start,end,row.Value<bool>("announced"),row["args"] is JArray args ? args.ToObject<string[]>() : null));
        }
        RefreshActive();
        NotifyOutingConditionsChanged();
    }
}
