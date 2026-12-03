using System;
using ProbablyOverhaul.Content;

namespace ProbablyOverhaul.NewGame;

public static class WorldCalendarRegistration
{
    /// <summary>Provide the calendar created for a new world in this catalog.</summary>
    public static void SetWorldCalendar(this DefinitionWriter<StartingScenarioDefinition> writer, Func<IRunWorldCalendar> create)
    {
        writer.RequireActive();
        writer.NewGame.CreateCalendar = create ?? throw new ArgumentNullException(nameof(create));
    }
}
