using System;
using ProbablyOverhaul.Content;

namespace ProbablyOverhaul.NewGame;

public static class RunComponentRegistration
{
    /// <summary>Assemble each new or restored run once, after its player exists and before its shop is constructed.
    /// Permanent IHostStateComponent bindings participate in the same snapshot as player and shop items.</summary>
    public static void OnRunCreated(this DefinitionWriter<StartingScenarioDefinition> writer, Action<GameRun> assemble)
    {
        writer.RequireActive();
        writer.NewGame.OnRunCreated(assemble ?? throw new ArgumentNullException(nameof(assemble)));
    }
}
