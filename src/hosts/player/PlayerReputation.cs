using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Players;

public sealed class PlayerReputation : Components.IComponent
{
    private readonly List<ReputationStanding> standings = new List<ReputationStanding>();
    private DifficultyMultipliers difficulty;
    private IReadOnlyList<FactionDefinition> Definitions { get; }
    private readonly List<PlayerEffectBinding> effects = new();
    internal static void Register(Content.RegistrationPlan plan) =>
        plan.OnRegister(PlayerPropertyRegistry.Flow, w =>
        {
            var catalog = w.Shop;
            w.OnPlayerCreated(p => p.Set(new PlayerReputation(p, catalog.Factions)));
            w.OnPlayerMounted(binding =>
            {
                if (!binding.Player.TryGet<PlayerReputation>(out var reputation)) return;
                binding.OnRelease(reputation.Unmount);
                reputation.Mount();
            });
        });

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

    internal JObject SaveData()
    {
        var data = new JObject();
        foreach (var standing in standings)
            if (standing.Amount != 0) data.Add(standing.Faction.FullId, standing.Amount);
        return data;
    }

    internal void ReadData(JObject data)
    {
        foreach (var entry in data.Properties())
        {
            if (entry.Value.Type != JTokenType.Integer && entry.Value.Type != JTokenType.Float)
                throw new ArgumentException("Expected a numeric faction standing.", nameof(data));
            ForFaction(ResourceId.Parse(entry.Name)).ChangeRaw(entry.Value.Value<double>());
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
        double before = Amount;
        Amount = Math.Clamp(before + delta, -200, 200);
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
