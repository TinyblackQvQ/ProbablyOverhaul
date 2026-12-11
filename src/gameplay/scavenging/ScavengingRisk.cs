using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Scavenging;

/// <summary>Per-player search rules. The personal limit is evaluated before destination bonuses and before spent attempts.</summary>
public sealed class ScavengingRisk : IHostComponentLifetime
{
    public static readonly PlayerPropertyKey<int> Attempts = new("ps::player_property/scavenging/attempts");
    public static readonly PlayerPropertyKey<int> Searches = new("ps::player_property/scavenging/searches");
    public static readonly PlayerPropertyKey<decimal> Multiplier = new("ps::player_property/scavenging/risk_multiplier");
    public IWritableBaseProperty<Func<int, int, int>> AdjustLimit { get; } =
        new ModifiableProperty<Func<int, int, int>>(static (_, count) => count,
            static (previous, next) => (day, count) => next(day, previous(day, count)));
    public IWritableBaseProperty<Predicate<int>> CanSearch { get; } =
        new ModifiableProperty<Predicate<int>>(static _ => true, static (previous, next) => count => previous(count) && next(count));
    public IWritableBaseProperty<decimal> RiskMultiplier { get; }
    public event Action Changed;
    public void NotifyChanged() => Changed?.Invoke();
    private void ChangedValue<T>(T before, T after) => NotifyChanged();
    private readonly Dictionary<ResourceId, ToolPresence> presence = new();
    private readonly List<ToolBinding> tools = new();
    private readonly IWritableBaseProperty<int> attempts, searches;
    private readonly IWritableBaseProperty<bool> canScavenge;
    private bool closed;

    internal ScavengingRisk(Player player)
    {
        RiskMultiplier = player.Get<PlayerProperties>().GetProperty(Multiplier);
        AdjustLimit.Changed += ChangedValue;
        CanSearch.Changed += ChangedValue;
        RiskMultiplier.Changed += ChangedValue;
        attempts = player.Get<PlayerProperties>().GetProperty(Attempts);
        searches = player.Get<PlayerProperties>().GetProperty(Searches);
        canScavenge = player.Get<PlayerProperties>().GetProperty(ShopPlayerProperties.CanScavenge);
        attempts.Changed += ChangedValue;
        searches.Changed += ChangedValue;
        canScavenge.Changed += ChangedValue;
    }

    /// <summary>Apply this multiplier once while any accessible tool of this kind is present.</summary>
    public IDisposable BindRiskTool(ResourceId kind, decimal multiplier)
    {
        if (closed) throw new ObjectDisposedException(nameof(ScavengingRisk));
        if (multiplier < 0) throw new ArgumentOutOfRangeException(nameof(multiplier));
        var available = Presence(kind);
        var binding = new ToolBinding(this, available, multiplier);
        tools.Add(binding);
        try { binding.Attach(); return binding; }
        catch { binding.Dispose(); throw; }
    }

    public bool HasTool(ResourceId kind) => presence.TryGetValue(kind, out var entry) && entry.Count > 0;

    private ToolPresence Presence(ResourceId kind)
    {
        if (!presence.TryGetValue(kind, out var entry))
        {
            if (kind.Kind != "outing_tool") throw new ArgumentException("Expected an outing tool ID.", nameof(kind));
            presence.Add(kind, entry = new ToolPresence(kind));
        }
        return entry;
    }

    internal void ChangeToolCount(ResourceId kind, int delta)
    {
        if (closed) return;
        var entry = Presence(kind);
        bool previous = entry.Count > 0;
        entry.Count = checked(entry.Count + delta);
        try { if (previous != (entry.Count > 0)) entry.Notify(); }
        finally { ForgetUnused(entry); }
    }

    private void ForgetUnused(ToolPresence entry)
    {
        if (entry.Count == 0 && !entry.Observed && presence.TryGetValue(entry.Kind, out var current) && ReferenceEquals(current, entry))
            presence.Remove(entry.Kind);
    }

    private sealed class ToolPresence
    {
        internal ResourceId Kind { get; }
        internal int Count { get; set; }
        internal bool Observed => Changed != null;
        internal event Action Changed;
        internal ToolPresence(ResourceId kind) => Kind = kind;
        internal void Notify() => Changed?.Invoke();
    }

    private sealed class ToolBinding : IDisposable
    {
        private ScavengingRisk rules;
        private readonly ToolPresence presence;
        private readonly decimal multiplier;
        internal ToolBinding(ScavengingRisk rules, ToolPresence presence, decimal multiplier)
        { this.rules = rules; this.presence = presence; this.multiplier = multiplier; }
        internal void Attach() { presence.Changed += Refresh; Refresh(); }
        private void Refresh()
        {
            if (rules == null) return;
            if (presence.Count > 0) rules.RiskMultiplier.SetModifier(this, multiplier);
            else rules.RiskMultiplier.RemoveModifier(this);
        }
        public void Dispose()
        {
            var holder = rules;
            if (holder == null) return;
            rules = null;
            holder.tools.Remove(this);
            presence.Changed -= Refresh;
            holder.ForgetUnused(presence);
            holder.RiskMultiplier.RemoveModifier(this);
        }
    }

    public void OnRemoved()
    {
        closed = true;
        AdjustLimit.Changed -= ChangedValue;
        CanSearch.Changed -= ChangedValue;
        RiskMultiplier.Changed -= ChangedValue;
        attempts.Changed -= ChangedValue;
        searches.Changed -= ChangedValue;
        canScavenge.Changed -= ChangedValue;
        Changed = null;
        List<Exception> errors = null;
        while (tools.Count != 0)
            try { tools[tools.Count - 1].Dispose(); }
            catch (Exception error) { (errors ??= new()).Add(error); }
        presence.Clear();
        if (errors != null) throw new AggregateException(errors);
    }
}
