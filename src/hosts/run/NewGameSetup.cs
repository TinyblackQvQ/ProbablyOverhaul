using System.Linq;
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
    private readonly Dictionary<ResourceId, bool> choices = new();
    public bool FirstRun { get; }
    public StartingScenarioDefinition Scenario { get; private set; }
    public DifficultyDefinition Difficulty { get; private set; }
    public IReadOnlyList<PerkDefinition> SelectedPerks { get; }
    public long UsedPoints { get; private set; }
    public long PerkLimit { get; private set; }
    public long RemainingPoints => (long)catalog.StartingPerkBudget - UsedPoints;
    public bool CanContinueFromPerks => Scenario != null && RemainingPoints >= 0 && selected.Count <= PerkLimit;
    public bool IsEnabled(ResourceId id)
    {
        var mode = catalog.GetMode(id);
        return mode.ForcedValue.Value(this) ?? (choices.TryGetValue(id, out bool value) ? value : mode.DefaultValue);
    }

    public bool TrySetMode(ResourceId id, bool value, bool firstRunConfirmed = false)
    {
        var mode = catalog.GetMode(id);
        if (Scenario == null || mode.ForcedValue.Value(this).HasValue ||
            value && FirstRun && mode.FirstRunConfirmation != null && !firstRunConfirmed) return false;
        choices[id] = value;
        return true;
    }
    public bool SkipIntro => IsEnabled(RunOpening.SkipIntroId);
    public bool Endless { get => IsEnabled(RunOpening.EndlessId); set => TrySetMode(RunOpening.EndlessId, value); }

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
        => TrySetMode(RunOpening.SkipIntroId, skip, firstRunConfirmed);

    public void SelectDifficulty(ResourceId id) => Difficulty = catalog.GetDifficulty(id);

    public NewGameRequest CreateRequest()
    {
        if (!CanContinueFromPerks || Difficulty == null) throw new InvalidOperationException("Complete new game choices first.");
        var ids = new ResourceId[selected.Count];
        for (int i = 0; i < ids.Length; i++) ids[i] = selected[i].Id;
        return new NewGameRequest(Scenario, Difficulty, Array.AsReadOnly(ids), catalog.Modes.Where(mode => IsEnabled(mode.Id)).Select(mode => mode.Id));
    }
}

public sealed class NewGameRequest
{
    public StartingScenarioDefinition Scenario => Opening.Scenario;
    public DifficultyDefinition Difficulty => Opening.Difficulty;
    public IReadOnlyList<ResourceId> Perks => Opening.StartingPerks;
    public RunOpening Opening { get; }
    public bool SkipIntro => Opening.SkipIntro;
    public bool Endless => Opening.Endless;

    internal NewGameRequest(StartingScenarioDefinition scenario, DifficultyDefinition difficulty,
        IReadOnlyList<ResourceId> perks, IEnumerable<ResourceId> modes)
    {
        Opening = new RunOpening(scenario, difficulty, perks, modes);
    }
}
