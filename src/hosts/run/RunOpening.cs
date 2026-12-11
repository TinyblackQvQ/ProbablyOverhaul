using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.NewGame;

/// <summary>A boolean choice offered when creating a run. A forced value takes priority over the draft.</summary>
public sealed class RunModeDefinition : FunctionDefinition
{
    public TextRef Title { get; }
    public TextRef Description { get; }
    public bool DefaultValue { get; }
    public TextRef FirstRunConfirmation { get; }
    public HandlerSlot<Func<NewGameSetup, bool?>> ForcedValue { get; }
    public RunModeDefinition(ResourceId id, TextRef title, TextRef description = null, bool defaultValue = false,
        Func<NewGameSetup, bool?> forcedValue = null, TextRef firstRunConfirmation = null) : base(id)
    {
        if (id.Kind != "run_mode") throw new ArgumentException("Expected a run mode ID.", nameof(id));
        Title = title ?? throw new ArgumentNullException(nameof(title));
        Description = description;
        DefaultValue = defaultValue;
        ForcedValue = DefineFunction(forcedValue ?? (static _ => null), nameof(ForcedValue));
        FirstRunConfirmation = firstRunConfirmation;
    }
}

public sealed class RunOpening : IComponent
{
    public static ResourceId SkipIntroId { get; } = ResourceId.Parse("ps::run_mode/skip_intro");
    public static ResourceId EndlessId { get; } = ResourceId.Parse("ps::run_mode/endless");
    private readonly HashSet<ResourceId> enabled;
    public StartingScenarioDefinition Scenario { get; }
    public DifficultyDefinition Difficulty { get; }
    public int RetailMarkupPercent => Difficulty?.RetailMarkupPercent ?? 0;
    public ResourceId? StartingScenarioId => Scenario?.Id;
    public bool IsEnabled(ResourceId mode) => enabled.Contains(mode);
    public bool SkipIntro => IsEnabled(SkipIntroId);
    public bool Endless => IsEnabled(EndlessId);
    public IReadOnlyList<ResourceId> StartingPerks { get; }

    internal RunOpening(StartingScenarioDefinition scenario, DifficultyDefinition difficulty,
        IEnumerable<ResourceId> perks, IEnumerable<ResourceId> modes)
    {
        Scenario = scenario;
        Difficulty = difficulty;
        StartingPerks = Array.AsReadOnly(perks.ToArray());
        enabled = new HashSet<ResourceId>(modes);
    }

    internal void Write(JObject data)
    {
        data["startingPerks"] = new JArray(StartingPerks.Select(id => id.FullId));
        data["runModes"] = new JArray(enabled.Select(id => id.FullId));
        data["skipIntro"] = SkipIntro;
        data["endless"] = Endless;
    }

    internal static RunOpening Read(StartingScenarioDefinition scenario, DifficultyDefinition difficulty, JObject data)
    {
        static List<ResourceId> ReadIds(JToken value, string kind)
        {
            var ids = new List<ResourceId>();
            if (value == null) return ids;
            if (value is not JArray entries) throw new ArgumentException("Invalid run " + kind + " list.");
            var distinct = new HashSet<ResourceId>();
            foreach (var token in entries)
            {
                if (token.Type != JTokenType.String) throw new ArgumentException("Invalid run " + kind + " ID.");
                var id = ResourceId.Parse((string)token);
                if (id.Kind != kind || !distinct.Add(id)) throw new ArgumentException("Invalid run " + kind + " ID.");
                ids.Add(id);
            }
            return ids;
        }
        var modes = ReadIds(data["runModes"], "run_mode");
        if (data["runModes"] == null)
        {
            if (data.Value<bool>("skipIntro")) modes.Add(SkipIntroId);
            if (data.Value<bool>("endless")) modes.Add(EndlessId);
        }
        return new RunOpening(scenario, difficulty, ReadIds(data["startingPerks"], "perk"), modes);
    }
}
