using System;
using System.Collections.Generic;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.NewGame;

public sealed class NewGameSetup
{
    public const int PointBudget = 3;
    public const int BasePerkLimit = 4;

    private readonly NewGameCatalog catalog;
    private readonly PerkRegistry perks;
    private readonly List<PerkDefinition> selected = new List<PerkDefinition>();
    private bool skipIntroChoice;
    public bool FirstRun { get; }
    public StartingScenarioDefinition Scenario { get; private set; }
    public DifficultyDefinition Difficulty { get; private set; }
    public string CustomDifficultyCode { get; private set; }
    public IReadOnlyList<PerkDefinition> SelectedPerks { get; }
    public long UsedPoints { get; private set; }
    public long PerkLimit { get; private set; }
    public long RemainingPoints => (long)catalog.StartingPerkBudget - UsedPoints;
    public bool CanContinueFromPerks => Scenario != null && RemainingPoints >= 0 && selected.Count <= PerkLimit;
    public bool SkipIntro => Scenario?.ForceSkipIntro == true || skipIntroChoice;
    public bool Endless { get; set; }

    public NewGameSetup(NewGameCatalog catalog, PerkRegistry perks, bool firstRun)
    {
        this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        this.perks = perks ?? throw new ArgumentNullException(nameof(perks));
        if (!catalog.IsReady || !perks.IsReady) throw new InvalidOperationException("Publish content before starting new game setup.");
        FirstRun = firstRun;
        PerkLimit = catalog.StartingPerkLimit;
        SelectedPerks = selected.AsReadOnly();
    }

    public bool TrySelectScenario(ResourceId id, bool firstRunConfirmed = false)
    {
        var candidate = catalog.GetScenario(id);
        if (!candidate.IsAvailable || FirstRun && candidate.ConfirmOnFirstRun && !firstRunConfirmed) return false;
        Scenario = candidate;
        return true;
    }

    public bool IsSelected(ResourceId id)
    {
        foreach (var definition in selected) if (definition.Id.Equals(id)) return true;
        return false;
    }

    public bool CanTogglePerk(PerkDefinition definition)
    {
        if (Scenario == null || FirstRun || definition?.Starting == null) return false;
        if (IsSelected(definition.Id)) return true;
        foreach (var current in selected)
            if (current.Starting.Excludes(definition.Id) || definition.Starting.Excludes(current.Id)) return false;
        return true;
    }

    public bool TryTogglePerk(ResourceId id)
    {
        var definition = perks.Get(id);
        if (!CanTogglePerk(definition)) return false;
        if (selected.Remove(definition))
        {
            UsedPoints -= definition.Starting.Cost;
            PerkLimit -= definition.Starting.ExtraSlots;
        }
        else
        {
            selected.Add(definition);
            UsedPoints += definition.Starting.Cost;
            PerkLimit += definition.Starting.ExtraSlots;
        }
        return true;
    }

    public bool TrySetSkipIntro(bool skip, bool firstRunConfirmed = false)
    {
        if (Scenario == null || Scenario.ForceSkipIntro || skip && FirstRun && !firstRunConfirmed) return false;
        skipIntroChoice = skip;
        return true;
    }

    public void SelectDifficulty(ResourceId id)
    {
        Difficulty = catalog.GetDifficulty(id);
        CustomDifficultyCode = null;
    }

    public void SelectCustomDifficulty(ResourceId id, string code)
    {
        Difficulty = catalog.GetDifficulty(id);
        CustomDifficultyCode = code;
    }

    public NewGameRequest CreateRequest()
    {
        if (!CanContinueFromPerks || Difficulty == null) throw new InvalidOperationException("Complete new game choices first.");
        var ids = new ResourceId[selected.Count];
        for (int i = 0; i < ids.Length; i++) ids[i] = selected[i].Id;
        return new NewGameRequest(Scenario, Difficulty, Array.AsReadOnly(ids), SkipIntro, Endless, CustomDifficultyCode);
    }
}

public sealed class NewGameRequest
{
    public StartingScenarioDefinition Scenario { get; }
    public DifficultyDefinition Difficulty { get; }
    public string CustomDifficultyCode { get; }
    public IReadOnlyList<ResourceId> Perks { get; }
    public bool SkipIntro { get; }
    public bool Endless { get; }

    internal NewGameRequest(StartingScenarioDefinition scenario, DifficultyDefinition difficulty,
        IReadOnlyList<ResourceId> perks, bool skipIntro, bool endless, string customDifficultyCode = null)
    {
        Scenario = scenario;
        Difficulty = difficulty;
        CustomDifficultyCode = customDifficultyCode;
        Perks = perks;
        SkipIntro = skipIntro;
        Endless = endless;
    }
}
