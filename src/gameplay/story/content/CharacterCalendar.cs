using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

public readonly struct CharacterCalendarContext
{
    public CharacterCalendarEntry Entry { get; }
    public ShopSession Shop { get; }
    public StoryFlags Flags { get; }
    public int ComputedDay { get; }

    public CharacterCalendarContext(CharacterCalendarEntry entry, ShopSession shop, StoryFlags flags, int computedDay)
    {
        Entry = entry;
        Shop = shop;
        Flags = flags;
        ComputedDay = computedDay;
    }
}

public sealed class CharacterCalendarEntry : FunctionDefinition
{
    public string CharacterKey { get; }
    public int NominalDay { get; set; }
    public int MinimumSpacingDays { get; set; } = 4;
    public HandlerSlot<Func<CharacterCalendarContext, int>> ResolveDayHandler { get; }

    public CharacterCalendarEntry(ResourceId id, string characterKey, int nominalDay) : base(id)
    {
        CharacterKey = characterKey ?? throw new ArgumentNullException(nameof(characterKey));
        NominalDay = nominalDay;
        ResolveDayHandler = DefineFunction<Func<CharacterCalendarContext, int>>(
            static ctx => ctx.ComputedDay, "character_calendar/resolve_day");
    }
}

public static class CharacterCalendar
{
    internal static void RegisterVanilla(DefinitionWriter<CharacterCalendarEntry> writer)
    {
        void Add(string key, int nominal) =>
            writer.Register(new CharacterCalendarEntry(new ResourceId(writer.Source, "character_calendar", key), key, nominal));

        // Nellis has a saved anchor in REV13 even though the daily character scheduler never calls her visits.
        Add("georgio", 6);
        Add("lun", 11);
        Add("nellis", 21);
        Add("eleanor", 23);
        Add("serpico", 40);
    }

    public static void Mount(StoryEventScope scope)
    {
        var shop = scope.Scene<ShopSession>();
        var flags = shop.Player.Get<StoryFlags>();
        int today = shop.Day;
        bool seeded = flags.Get<bool>("character_calendar.seeded");
        var entries = shop.Catalog.Results.Get(BuiltInFlows.StoryCalendar);
        foreach (var entry in entries)
        {
            string id = "character_calendar." + entry.CharacterKey;
            if (flags.Get<int?>(id).HasValue) continue;
            int day = entry.NominalDay;
            if (seeded && today > entry.NominalDay)
            {
                day = checked(today + 2);
                int spacing = Math.Max(0, entry.MinimumSpacingDays);
                while (entries.Any(other => flags.Get<int?>("character_calendar." + other.CharacterKey) is int previous && Math.Abs((long)previous - day) < spacing))
                    day = checked(day + 1);
            }
            day = entry.ResolveDayHandler.Value(new CharacterCalendarContext(entry, shop, flags, day));
            flags.Set(id, day);
        }
        flags.Set("character_calendar.seeded", true);
    }

    public static int Start(StoryEventScope scope, string name) =>
        scope.Scene<ShopSession>().Player.Get<StoryFlags>().Get<int?>("character_calendar." + name)
        ?? throw new InvalidOperationException("Missing character story start: " + name);
}
