using Newtonsoft.Json.Linq;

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
