using ProbablyOverhaul.Content;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public static class MarketCalendars
{
    public static WorldMarketCalendar GetMarket(this ShopSession shop) => shop.WorldCalendar as WorldMarketCalendar;
}


public sealed class MarketEventDefinition : FunctionDefinition
{
    private bool drawRandomly = true;
    private bool closesTransit;
    private bool startsLockdown;
    private bool blockedDuringLockdown;
    private bool interruptsGridPower;
    private bool publishInNewspaper = true;
    private TextRef newsTitle;
    private TextRef newsBody;
    private int priceDirection;
    private IReadOnlyList<ResourceId> offeredOrders = Array.Empty<ResourceId>();
    private IReadOnlyList<(ItemCategoryDefinition Category,int Percent)> calendarPriceChanges = Array.Empty<(ItemCategoryDefinition Category,int Percent)>();
    public TextRef Title { get; }
    public TextRef Description { get; }
    public int Duration { get; }
    public int Cooldown { get; }
    public int Weight { get; }
    public bool Cosmetic { get; }
    /// <summary>Scripted events can be scheduled by content or assigned a fixed opening date.</summary>
    public bool DrawRandomly { get => drawRandomly; set { RequireEditable(); drawRandomly = value; } }
    public HandlerSlot<Func<int, bool, bool>> StartsOnDay { get; }
    public bool ClosesTransit { get => closesTransit; set { RequireEditable(); closesTransit = value; } }
    public HandlerSlot<Func<ShopSession, bool>> RetiresWhen { get; }
    public bool StartsLockdown { get => startsLockdown; set { RequireEditable(); startsLockdown = value; } }
    public bool BlockedDuringLockdown { get => blockedDuringLockdown; set { RequireEditable(); blockedDuringLockdown = value; } }
    public bool InterruptsGridPower { get => interruptsGridPower; set { RequireEditable(); interruptsGridPower = value; } }
    public FactionOperation Operation { get; private set; }
    public void DefineOperation(FunctionWriter writer, ResourceId faction, Func<FactionActivity, int, bool> eligible,
        Action<FactionActivity> apply, Func<Players.Player, bool> canDisclose)
    {
        writer.RequireFunction(StartsOnDay);
        if (Operation != null) throw new InvalidOperationException("An operation is already defined for " + Id);
        Operation = new FactionOperation(faction, DefineFunction(eligible, nameof(FactionOperation.Eligible)),
            DefineFunction(apply, nameof(FactionOperation.Apply)), DefineFunction(canDisclose, nameof(FactionOperation.CanDisclose)));
    }
    /// <summary>Orders offered to each store when this event starts.</summary>
    public IReadOnlyList<ResourceId> OfferedOrders
    {
        get => offeredOrders;
        set { RequireEditable(); offeredOrders = Array.AsReadOnly(value.ToArray()); }
    }
    /// <summary>Direction of the price movement indicated on the calendar.</summary>
    public int PriceDirection { get => priceDirection; set { RequireEditable(); priceDirection = value; } }
    public bool PublishInNewspaper { get => publishInNewspaper; set { RequireEditable(); publishInNewspaper = value; } }
    public TextRef NewsTitle { get => newsTitle; set { RequireEditable(); newsTitle = value; } }
    public TextRef NewsBody { get => newsBody; set { RequireEditable(); newsBody = value; } }
    public HandlerSlot<Func<ResourceId, int>> CategoryPricePercent { get; }
    /// <summary>Ordered category effects shown when the player selects this event on the calendar.</summary>
    public IReadOnlyList<(ItemCategoryDefinition Category,int Percent)> CalendarPriceChanges
    {
        get => calendarPriceChanges;
        set { RequireEditable(); calendarPriceChanges = Array.AsReadOnly(value.ToArray()); }
    }
    internal string CalendarDetail()
    {
        var changes = new System.Text.StringBuilder();
        foreach (var (category,percent) in CalendarPriceChanges)
        {
            if (category == null || percent == 0) continue;
            if (percent > 0) changes.Append('+');
            changes.Append(percent).Append("% ").Append(category.DisplayName).Append('\n');
        }
        return changes.ToString();
    }
    public HandlerSlot<Func<IGameItem,int>> PricePercent { get; }
    public HandlerSlot<Action<ShopSession,GenerateShopCustomers>> GenerateVisitors { get; }
    public MarketEventDefinition(ResourceId id, TextRef title, TextRef description, int duration, int weight, int cooldown = 3, bool cosmetic = false) : base(id)
    {
        if (id.Kind != "market_event" || duration <= 0 || weight <= 0 || cooldown < 0) throw new ArgumentException("Invalid market event.");
        Title = title ?? throw new ArgumentNullException(nameof(title)); Description = description;
        Duration = duration; Weight = weight; Cooldown = cooldown; Cosmetic = cosmetic;
        StartsOnDay = DefineFunction<Func<int, bool, bool>>(static (_, _) => false, nameof(StartsOnDay));
        RetiresWhen = DefineFunction<Func<ShopSession, bool>>(static _ => false, nameof(RetiresWhen));
        CategoryPricePercent = DefineFunction<Func<ResourceId, int>>(static _ => 0, nameof(CategoryPricePercent));
        PricePercent = DefineFunction<Func<IGameItem,int>>(static _ => 0, nameof(PricePercent));
        GenerateVisitors = DefineFunction<Action<ShopSession,GenerateShopCustomers>>(static (_, _) => { }, nameof(GenerateVisitors));
    }
}

public sealed partial class WorldMarketCalendar : NewGame.IRunWorldCalendar
{
    public readonly struct Entry
    {
        public MarketEventDefinition Definition { get; }
        public bool Announced { get; }
        public int Start { get; }
        public long End { get; }
        internal readonly string[] Arguments;
        public string Description(bool newspaper=false)
        {
            var text = newspaper ? Definition.NewsBody ?? Definition.Description : Definition.Description;
            return Arguments == null || Arguments.Length == 0 ? text?.Value : text?.Format(Arguments);
        }
        internal Entry(MarketEventDefinition definition, int start, long? savedEnd = null, bool announced = true,string[] arguments=null)
        {
            Definition = definition;
            Start = start; Announced = announced; Arguments = arguments == null ? null : (string[])arguments.Clone();
            End = savedEnd ?? (long)start + definition.Duration - 1;
        }
    }
    private readonly List<Entry> entries = new();
    private readonly List<MarketEventDefinition> activeDefinitions = new();
    private readonly HashSet<ResourceId> retired = new();
    public IReadOnlyList<Entry> Entries { get; }
    public bool TransitClosed { get; private set; }
    public bool GridPowerInterrupted { get; private set; }
    public int Day => day;
    internal FactionActivity Activity { get; } = new();
    private int day;
    private readonly ShopCatalog catalog;
    private WorldMarketCalendar(ShopCatalog catalog) { this.catalog = catalog; Entries = entries.AsReadOnly(); }
    string NewGame.IRunWorldCalendar.SnapshotKey => "market";
    JObject NewGame.IRunWorldCalendar.Save() => Save();
    void NewGame.IRunWorldCalendar.Restore(JObject data, int day) => Restore(data, day, catalog);
    void NewGame.IRunWorldCalendar.BeginDay(NewGame.GameRun run) => BeginDay(run.Day, run.SkipIntro, run.Shop);

    internal static void RegisterWorld(Content.RegistrationPlan plan) =>
        plan.OnRegister(Content.BuiltInFlows.StartingScenarios, w =>
        {
            var catalog = w.Shop;
            w.OnShopCreated(static shop => shop.Set(new ShopMarketDay(shop)));
            NewGame.WorldCalendarRegistration.SetWorldCalendar(w, () => new WorldMarketCalendar(catalog));
            NewGame.RunComponentRegistration.OnRunCreated(w, run => run.DayReady += ready =>
            {
                if (ready.Calendar is WorldMarketCalendar market) ready.Shop.Get<ShopMarketDay>().Begin(market);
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
            if (pool.Count > 0) entries.Add(new Entry(pool[GameplayRandom.Current.Next(pool.Count)], today + 4, announced: false));
        }
    }

    public bool Schedule(MarketEventDefinition definition, int start, bool announced = true, params string[] descriptionArguments)
    {
        return ScheduleFor(definition,start,definition?.Duration ?? 0,announced,descriptionArguments);
    }
    internal bool OnCooldown(ResourceId id) => retired.Contains(id) || entries.Exists(e => e.Definition.Id.Equals(id) && e.End + e.Definition.Cooldown >= day);
    public bool ScheduleFor(MarketEventDefinition definition,int start,int duration,bool announced = true, params string[] descriptionArguments)
    {
        if (definition == null || start < 1 || start < day || duration < 1) throw new ArgumentException("Invalid market event start.");
        if (entries.Exists(e => e.Definition.Id.Equals(definition.Id) && e.End >= start && e.Start <= (long)start + duration - 1)) return false;
        if (start == day && definition.BlockedDuringLockdown && entries.Exists(e => Active(e) && e.Definition.StartsLockdown)) return false;
        entries.Add(new Entry(definition, start, (long)start + duration - 1, announced, descriptionArguments));
        if (start == day) { ApplyLockdown(); RefreshActive(); }
        return true;
    }

    internal bool ScheduleRumor(ShopCatalog catalog) => day < int.MaxValue - 3 && Draw(catalog, false, day + GameplayRandom.Current.Next(2, 4));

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
            if ((roll -= definition.Weight) < 0) { entries.Add(new Entry(definition, start ?? day)); return true; }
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
            else entries[i] = new Entry(entry.Definition, entry.Start, day - 1, entry.Announced, entry.Arguments);
        }
    }

    public bool IsActive(ResourceId id) => entries.Exists(e => Active(e) && e.Definition.Id.Equals(id));
    private bool Active(Entry entry) => entry.Start <= day && entry.End >= day;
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
        int total = 0;
        foreach (var definition in activeDefinitions) total += definition.CategoryPricePercent.Value(category);
        return total;
    }
    internal IReadOnlyList<MarketEventDefinition> ActivePriceEvents => activeDefinitions;
    internal long Value(IGameItem item, long value) => (long)Math.Clamp(decimal.Round(value * Math.Max(0,100m + PricePercent(item)) / 100m),0,long.MaxValue);
    internal void GenerateVisitors(ShopSession shop, GenerateShopCustomers queue)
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
        foreach (var entry in entries) rows.Add(new JObject { ["id"] = entry.Definition.Id.FullId, ["start"] = entry.Start, ["end"] = entry.End, ["announced"] = entry.Announced, ["args"] = entry.Arguments?.Length > 0 ? JArray.FromObject(entry.Arguments) : null });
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
            if (catalog.Results.Get(BuiltInFlows.MarketEvents).TryGet(ResourceId.Parse(row.Value<string>("id")),out var found)) entries.Add(new Entry(found,start,end,row.Value<bool>("announced"),row["args"] is JArray args ? args.ToObject<string[]>() : null));
        }
        RefreshActive();
        NotifyOutingConditionsChanged();
    }
}
