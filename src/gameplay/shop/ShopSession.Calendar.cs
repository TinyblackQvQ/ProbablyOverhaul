using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed partial class ShopSession
{
    private readonly SortedDictionary<int, List<string>> calendarNotes = new();
    private readonly Dictionary<ResourceId, int> disclosedOperations = new();
    internal bool ShowsMarketEvent(WorldMarketCalendar.Entry entry) => entry.Announced || entry.Start <= Day ||
        disclosedOperations.TryGetValue(entry.Definition.Id, out int start) && start == entry.Start;
    internal void LearnMarketDates(WorldMarketCalendar market)
    {
        foreach (var entry in market.Entries)
            if (!entry.Announced && entry.Start > Day && entry.Definition.Operation?.CanDisclose(Player) == true)
                disclosedOperations[entry.Definition.Id] = entry.Start;
        int rumorChance = Player.Properties.GetOrDefault(ShopReputationProperties.MarketRumorChance);
        if ((Day > 5 || SkipIntro) && rumorChance > 0 && Gameplay.GameplayRandom.Current.Next(100) < rumorChance)
            market.ScheduleRumor(Catalog);
    }
    public WorldMarketCalendar Market => run?.Calendar as WorldMarketCalendar;
    internal IReadOnlyList<string> LocalNotes(int day) =>
        calendarNotes.TryGetValue(day, out var notes) ? notes : Array.Empty<string>();
    public IReadOnlyList<string> CalendarNotes(int day)
    {
        var notes = calendarNotes.TryGetValue(day, out var local) ? new List<string>(local) : new List<string>();
        if (Market != null)
            foreach (var entry in Market.Entries)
                if (ShowsMarketEvent(entry) && !entry.Definition.Cosmetic && entry.Start <= day && day <= entry.End)
                    notes.Add(entry.Definition.Title.Value);
        return notes;
    }
    public void AddCalendarNote(int day, string title)
    {
        RequireAccess();
        AppendCalendarNote(day, title);
    }
    private void AppendCalendarNote(int day, string title)
    {
        if (day < 1 || string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Expected a positive day and event title.");
        if (!calendarNotes.TryGetValue(day, out var notes)) calendarNotes.Add(day, notes = new());
        notes.Add(title);
    }
    private void WriteCalendar(JObject data)
    {
        var dates = new JObject();
        foreach (var pair in disclosedOperations) if (pair.Value > Day) dates[pair.Key.FullId] = pair.Value;
        data["disclosedOperations"] = dates;
        if (calendarNotes.Count != 0) data["calendarNotes"] = JObject.FromObject(calendarNotes);
    }
    private void ReadCalendar(JObject data)
    {
        disclosedOperations.Clear();
        if (data["disclosedOperations"] is JObject dates)
            foreach (var prop in dates.Properties()) disclosedOperations[ResourceId.Parse(prop.Name)] = (int)prop.Value;
        calendarNotes.Clear();
        if (data["calendarNotes"] is not JObject entries) return;
        foreach (var entry in entries.Properties())
            foreach (var title in (JArray)entry.Value) AppendCalendarNote(int.Parse(entry.Name), (string)title);
    }

    
    internal void SetConsoleDay(int day)
    {
        RequireAccess();
        if (run == null || CurrentVisit != null || endingDay || processingNight) throw new InvalidOperationException("Close the current visit before setting the day.");
        if (day == Day) return;
        run.SetDay(day);
        ResetMorning();
    }
    internal void GiveConsoleItems(ResourceId id, int count, Action<IGameItem> prepare)
    {
        RequireAccess();
        var created = new List<IGameItem>(count);
        try
        {
            for (int i = 0; i < count; i++)
            {
                var item = factory.Create(id);
                created.Add(item);
                prepare(item);
            }
            foreach (var item in created)
            {
                bool placed = false;
                for (int y = 0; !placed && y < Storage.Height; y++)
                    for (int x = 0; !placed && x < Storage.Width; x++) placed = Storage.Place(item, x, y);
                if (!placed) throw new InvalidOperationException("Player inventory is full.");
            }
        }
        catch
        {
            foreach (var item in created)
            {
                if (Storage.Contains(item)) Storage.Export(item);
                item.Destroy();
            }
            throw;
        }
    }
}
