using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;

namespace ProbablyOverhaul.NewGame;

/// <summary>The calendar shared by stores in one world. A restored second store never reloads the shared calendar.</summary>
public interface IRunWorldCalendar
{
    int Day { get; }
    string SnapshotKey { get; }
    JObject Save();
    void Restore(JObject data, int day);
    void BeginDay(GameRun run);
}

public static class WorldCalendarRegistration
{
    /// <summary>Provide the calendar created for a new world in this catalog.</summary>
    public static void SetWorldCalendar(this DefinitionWriter<StartingScenarioDefinition> writer, Func<IRunWorldCalendar> create)
    {
        writer.RequireActive();
        writer.NewGame.CreateCalendar = create ?? throw new ArgumentNullException(nameof(create));
    }
}
