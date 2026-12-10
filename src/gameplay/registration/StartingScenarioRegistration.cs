using System;

namespace ProbablyOverhaul.NewGame;

public static class StartingScenarioRegistration
{
    /// <summary>Initialize shared new-game content after starting perks prepare the player and before the chosen scenario runs.</summary>
    public static void OnStartingRun(this Content.DefinitionWriter<StartingScenarioDefinition> writer, Action<GameRun> initialize)
    {
        writer.RequireActive();
        writer.NewGame.OnStartingRun(initialize ?? throw new ArgumentNullException(nameof(initialize)));
    }

    /// <summary>Set the initial number of perk slots for new drafts in this catalog.</summary>
    public static void SetStartingPerkLimit(this Content.DefinitionWriter<StartingScenarioDefinition> writer, int slots)
    {
        writer.RequireActive();
        if (slots < 0) throw new ArgumentOutOfRangeException(nameof(slots));
        writer.NewGame.StartingPerkLimit = slots;
    }

    /// <summary>Set the point allowance for new drafts in this catalog, during scenario registration.</summary>
    public static void SetStartingPerkBudget(this Content.DefinitionWriter<StartingScenarioDefinition> writer, int points)
    {
        writer.RequireActive();
        if (points < 0) throw new ArgumentOutOfRangeException(nameof(points));
        writer.NewGame.StartingPerkBudget = points;
    }
}
