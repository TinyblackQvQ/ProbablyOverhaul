using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Players;

public sealed class PlayerReputation : Components.IHostStateComponent
{
    private readonly List<ReputationStanding> standings = new List<ReputationStanding>();
    private DifficultyMultipliers difficulty;
    private IReadOnlyList<FactionDefinition> Definitions { get; }
    private readonly List<PlayerEffectBinding> effects = new();

    internal void Mount()
    {
        foreach (var faction in Definitions)
        {
            if (!faction.HasEffects) continue;
            var binding = new PlayerEffectBinding(Owner, Owner.Runtime);
            effects.Add(binding);
            try { faction.Mount(binding, ForFaction(faction.Id)); }
            finally { binding.Seal(); }
        }
    }
    internal void Unmount()
    {
        while (effects.Count != 0)
        {
            int last = effects.Count - 1;
            effects[last].Release();
            effects.RemoveAt(last);
        }
    }
    internal Player Owner { get; }
    internal double DifficultyGain => difficulty?.Gain ?? 1;
    internal double DifficultyLoss => difficulty?.Loss ?? 1;

    public IReadOnlyList<ReputationStanding> Standings { get; }

    internal PlayerReputation(Player player, IReadOnlyList<FactionDefinition> definitions)
    {
        Definitions = definitions;
        Owner = player;
        Standings = standings.AsReadOnly();
    }

    /// <summary>Resolve once at binding or setup. Retain the standing for gameplay reads and writes.</summary>
    public ReputationStanding ForFaction(ResourceId faction)
    {
        Owner.RequireAccess();
        if (faction.Kind != "faction" || string.IsNullOrEmpty(faction.Id)) throw new ArgumentException("A faction ID is required.", nameof(faction));
        foreach (var standing in standings)
            if (standing.Faction.Equals(faction)) return standing;
        var created = new ReputationStanding(this, faction);
        standings.Add(created);
        return created;
    }

    public IDisposable BindDifficultyMultipliers(double gain, double loss)
    {
        Owner.RequireAccess();
        if (difficulty != null) throw new InvalidOperationException("Reputation difficulty is already bound.");
        ReputationStanding.RequireMultiplier(gain, nameof(gain));
        ReputationStanding.RequireMultiplier(loss, nameof(loss));
        difficulty = new DifficultyMultipliers(this, gain, loss);
        return difficulty;
    }

    private sealed class DifficultyMultipliers : IDisposable
    {
        private PlayerReputation reputation;
        internal double Gain { get; }
        internal double Loss { get; }

        internal DifficultyMultipliers(PlayerReputation reputation, double gain, double loss)
        {
            this.reputation = reputation;
            Gain = gain;
            Loss = loss;
        }

        public void Dispose()
        {
            if (reputation == null) return;
            reputation.Owner.RequireAccess();
            reputation.difficulty = null;
            reputation = null;
        }
    }

    private static readonly ResourceId SnapshotId = new("ps", "component", "reputation");
    ResourceId Components.IHostStateComponent.StateId => SnapshotId;
    JObject Components.IHostStateComponent.SaveState(Items.IItemFactory factory)
    {
        var data = new JObject();
        foreach (var standing in standings)
            if (standing.Amount != 0) data.Add(standing.Faction.FullId, standing.Amount);
        return data;
    }

    void Components.IHostStateComponent.RestoreState(JObject data, Items.IItemFactory factory)
    {
        Owner.RequireAccess();
        var saved = new Dictionary<ResourceId, double>();
        foreach (var entry in data.Properties())
        {
            var id = ResourceId.Parse(entry.Name);
            if (id.Kind != "faction" || entry.Value.Type != JTokenType.Integer && entry.Value.Type != JTokenType.Float)
                throw new ArgumentException("Expected a faction and a numeric standing.", nameof(data));
            double amount = entry.Value.Value<double>();
            if (!double.IsFinite(amount) || amount < -200 || amount > 200 || !saved.TryAdd(id, amount))
                throw new ArgumentException("Invalid saved standing for " + id, nameof(data));
        }
        foreach (var id in saved.Keys) ForFaction(id);
        for (int i = 0, count = standings.Count; i < count; ++i)
        {
            var standing = standings[i];
            saved.TryGetValue(standing.Faction, out double amount);
            standing.SetAmount(amount);
        }
    }
}

public sealed class ReputationStanding
{
    private readonly PlayerReputation reputation;
    private List<StandingModifier> modifiers;
    private double gainMultiplier = 1;
    private double lossMultiplier = 1;
    public ResourceId Faction { get; }
    public double Amount { get; private set; }

    internal ReputationStanding(PlayerReputation reputation, ResourceId faction)
    {
        this.reputation = reputation;
        Faction = faction;
    }

    /// <summary>Applies faction effects before the corresponding difficulty multiplier.</summary>
    public void Change(double delta)
    {
        reputation.Owner.RequireMounted();
        ApplyChange(delta > 0 ? delta * gainMultiplier * reputation.DifficultyGain : delta * lossMultiplier * reputation.DifficultyLoss);
    }

    /// <summary>Applies an already settled change, including a new-game bonus.</summary>
    public void ChangeRaw(double delta)
    {
        reputation.Owner.RequireAccess();
        ApplyChange(delta);
    }

    public event Action<ReputationStanding, double, double> Changed;

    private void ApplyChange(double delta)
    {
        if (!double.IsFinite(delta)) throw new ArgumentOutOfRangeException(nameof(delta));
        SetAmount(Math.Clamp(Amount + delta, -200, 200));
    }

    internal void SetAmount(double value)
    {
        double before = Amount;
        Amount = value;
        if (Amount != before) Changed?.Invoke(this, before, Amount);
    }

    public IDisposable AddGainMultiplier(double multiplier) => AddMultiplier(multiplier, 1);

    public IDisposable AddLossMultiplier(double multiplier) => AddMultiplier(1, multiplier);

    private IDisposable AddMultiplier(double gain, double loss)
    {
        reputation.Owner.RequireAccess();
        RequireMultiplier(gain, nameof(gain));
        RequireMultiplier(loss, nameof(loss));
        var modifier = new StandingModifier(this, gain, loss);
        (modifiers ??= new List<StandingModifier>()).Add(modifier);
        gainMultiplier *= gain;
        lossMultiplier *= loss;
        return modifier;
    }

    internal static void RequireMultiplier(double multiplier, string name)
    {
        if (!double.IsFinite(multiplier) || multiplier < 0) throw new ArgumentOutOfRangeException(name);
    }

    private sealed class StandingModifier : IDisposable
    {
        private ReputationStanding standing;
        private readonly double gain, loss;

        internal StandingModifier(ReputationStanding standing, double gain, double loss)
        {
            this.standing = standing;
            this.gain = gain;
            this.loss = loss;
        }

        public void Dispose()
        {
            if (standing == null) return;
            standing.reputation.Owner.RequireAccess();
            standing.modifiers.Remove(this);
            standing.gainMultiplier = 1;
            standing.lossMultiplier = 1;
            foreach (var remaining in standing.modifiers)
            {
                standing.gainMultiplier *= remaining.gain;
                standing.lossMultiplier *= remaining.loss;
            }
            standing = null;
        }
    }
}
