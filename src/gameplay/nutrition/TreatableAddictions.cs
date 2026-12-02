using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Nutrition;

/// <summary>The source removes its own effect from the treated player on success.</summary>
public interface ITreatableAddiction
{
    bool TryTreat(Player player);
}

/// <summary>Derived from the effects attached to this player. Each source registers on attachment
/// and unregisters on detachment, including when its treatment succeeds.</summary>
public sealed class TreatableAddictions : IComponent
{
    private readonly Player owner;
    private readonly List<ITreatableAddiction> sources = new();
    internal TreatableAddictions(Player owner) => this.owner = owner;
    public int Count => sources.Count;
    public void Register(ITreatableAddiction source)
    {
        owner.RequireAccess();
        if (source == null) throw new ArgumentNullException(nameof(source));
        foreach (var registered in sources) if (ReferenceEquals(registered, source)) return;
        sources.Add(source);
    }
    public void Unregister(ITreatableAddiction source)
    {
        owner.RequireAccess();
        for (int i = 0; i < sources.Count; i++)
            if (ReferenceEquals(sources[i], source)) { sources.RemoveAt(i); return; }
    }
    public bool TryTreat(Random random)
    {
        owner.RequireAccess();
        if (random == null) throw new ArgumentNullException(nameof(random));
        return sources.Count > 0 && sources[random.Next(sources.Count)].TryTreat(owner);
    }
}
