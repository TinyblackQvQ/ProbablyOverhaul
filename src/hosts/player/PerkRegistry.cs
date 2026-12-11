using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Perks;

/// <summary>Definitions are resolved during player creation or a perk change.</summary>
public sealed class PerkRegistry
{
    private readonly List<PerkDefinition> definitions = new List<PerkDefinition>();
    public IReadOnlyList<PerkDefinition> Definitions { get; }
    public bool IsReady { get; private set; }

    public HandlerSlot<Func<Player, PlayerPerks>> CreatePlayerPerks { get; internal set; }
    internal Players.PlayerPropertyRegistry OwnerProperties { get; }
    internal PerkRegistry(Players.PlayerPropertyRegistry ownerProperties)
    {
        OwnerProperties = ownerProperties;
        Definitions = definitions.AsReadOnly();
    }

    internal void Register(PerkDefinition definition)
    {
        if (IsReady) throw new InvalidOperationException("Perk registration has ended.");
        for (int i = 0; i < definitions.Count; i++)
            if (definitions[i].Id.Equals(definition.Id)) { definitions[i] = definition; return; }
        definitions.Add(definition);
    }

    public PerkDefinition Get(ResourceId id)
    {
        foreach (var definition in definitions)
            if (definition.Id.Equals(id)) return definition;
        throw new KeyNotFoundException("Perk not registered: " + id);
    }

    internal void Publish() => IsReady = true;
}
