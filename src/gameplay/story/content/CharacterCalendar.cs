using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class CharacterCalendar
{
    // Nellis has a saved anchor in REV13 even though the daily character scheduler never calls her visits.
    private static readonly (string Key, int Day)[] starts =
        { ("georgio", 6), ("lun", 11), ("nellis", 21), ("eleanor", 23), ("serpico", 40) };

    internal static void Mount(StoryEventScope scope)
    {
        var flags = scope.Scene<ShopSession>().Player.Get<StoryFlags>();
        int today = scope.Scene<ShopSession>().Day;
        bool seeded = flags.Get<bool>("character_calendar.seeded");
        foreach (var (key, nominal) in starts)
        {
            string id = "character_calendar." + key;
            if (flags.Get<int?>(id).HasValue) continue;
            int day = nominal;
            if (seeded && today > nominal)
            {
                day = checked(today + 2);
                while (starts.Any(other => flags.Get<int?>("character_calendar." + other.Key) is int previous && Math.Abs((long)previous - day) < 4)) day = checked(day + 1);
            }
            flags.Set(id, day);
        }
        flags.Set("character_calendar.seeded", true);
    }

    internal static int Start(StoryEventScope scope, string name)
    {
        return scope.Scene<ShopSession>().Player.Get<StoryFlags>().Get<int?>("character_calendar." + name) ?? throw new InvalidOperationException("Missing character story start: " + name);
    }
}
