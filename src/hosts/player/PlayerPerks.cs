using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Players;

/// <summary>Selected perks, their ownership effects, and their subscriptions during a player mount.</summary>
public class PlayerPerks : IComponent
{
    public Player Owner { get; }
    private readonly PerkRegistry catalog;
    private readonly List<PerkDefinition> owned = new();
    private readonly List<PerkBinding> bindings = new();
    public IReadOnlyList<PerkDefinition> Owned { get; }
    internal bool IsPreparing { get; private set; } = true;

    public PlayerPerks(Player player, PerkRegistry catalog)
    {
        Owner = player ?? throw new ArgumentNullException(nameof(player));
        this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        Owned = owned.AsReadOnly();
    }

    private void RequireBound()
    {
        Owner.RequireChange();
        if (!ReferenceEquals(Owner.GetPermanent<PlayerPerks>(), this))
            throw new InvalidOperationException("Use this player's installed perk collection.");
    }

    internal void AttachPrepared()
    {
        IsPreparing = false;
        Owner.DuringTransition(() =>
        {
            int i = 0;
            try { for (; i < owned.Count; i++) owned[i].Attach.Value(Owner); }
            catch
            {
                owned.RemoveRange(i + 1, owned.Count - i - 1);
                throw;
            }
        });
    }

    internal void InitializeNew()
    {
        foreach (var perk in owned) perk.InitializeNew.Value(Owner);
    }

    public virtual bool TryAdd(ResourceId id)
    {
        RequireBound();
        var perk = catalog.Get(id);
        if (owned.Exists(entry => entry.Id.Equals(id))) return false;
        owned.Add(perk);
        if (IsPreparing) return true;
        Owner.DuringTransition(() =>
        {
            int first = bindings.Count;
            try { perk.Attach.Value(Owner); Bind(perk); }
            catch (Exception bindError)
            {
                try
                {
                    if (bindings.Count > first) ReleaseAt(first);
                    perk.Detach.Value(Owner);
                    owned.RemoveAt(owned.Count - 1);
                }
                catch (Exception cleanup) { Owner.MarkFaulted(); throw new AggregateException(bindError, cleanup); }
                throw;
            }
        });
        return true;
    }

    public virtual bool TryRemove(ResourceId id)
    {
        RequireBound();
        int index = owned.FindIndex(perk => perk.Id.Equals(id));
        if (index < 0) return false;
        var perk = owned[index];
        Owner.DuringTransition(() =>
        {
            try
            {
                int binding = bindings.FindIndex(entry => ReferenceEquals(entry.Definition, perk));
                if (binding >= 0) ReleaseAt(binding);
                if (!IsPreparing) perk.Detach.Value(Owner);
                owned.RemoveAt(index);
            }
            catch { Owner.MarkFaulted(); throw; }
        });
        return true;
    }

    internal void Mount()
    {
        foreach (var perk in owned) Bind(perk);
    }

    private void Bind(PerkDefinition perk)
    {
        if (Owner.Runtime == null || !perk.HasRuntimeEffects) return;
        var binding = new PerkBinding(perk, Owner, Owner.Runtime);
        bindings.Add(binding);
        try { perk.BindEffects.Value(binding); }
        finally { binding.Seal(); }
    }

    private void ReleaseAt(int index)
    {
        bindings[index].Release();
        bindings.RemoveAt(index);
    }

    internal void Unmount()
    {
        List<Exception> errors = null;
        for (int i = bindings.Count - 1; i >= 0; i--)
        {
            try { ReleaseAt(i); }
            catch (Exception error) { (errors ??= new()).Add(error); }
        }
        if (errors != null) throw new AggregateException("Some perk effects still require cleanup.", errors);
    }

    internal void DetachAll()
    {
        while (owned.Count > 0)
        {
            int i = owned.Count - 1;
            if (!IsPreparing) owned[i].Detach.Value(Owner);
            owned.RemoveAt(i);
        }
    }

    internal void WriteSelection(JObject data)
    {
        var ids = new JArray();
        foreach (var perk in owned) ids.Add(perk.Id.FullId);
        data["perks"] = ids;
    }

    internal static IEnumerable<ResourceId> ReadSelection(JObject data)
    {
        if (data["perks"] is not JArray ids) throw new ArgumentException("A player snapshot requires a perk list.");
        foreach (var id in ids)
        {
            if (id.Type != JTokenType.String) throw new ArgumentException("Expected a perk resource ID.");
            yield return ResourceId.Parse(id.Value<string>());
        }
    }
}
