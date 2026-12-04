using System;
using ProbablyOverhaul.Content;
using System.Collections.Generic;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Players;

public sealed class FactionDefinition : FunctionDefinition
{
    public sealed class Rank
    {
        public ResourceId Id { get; }
        public int Threshold { get; }
        public TextRef Name { get; }
        public TextRef Flavor { get; }
        private readonly TextRef description;
        private readonly object[] arguments;
        public string Description => arguments.Length == 0 ? description.Value : description.Format(arguments);
        private static readonly Action<PlayerEffectBinding> Empty = static _ => { };
        public HandlerSlot<Action<PlayerEffectBinding>> BindEffects { get; }
        internal bool HasEffects => !ReferenceEquals(Empty, BindEffects.Value);

        public Rank(FunctionWriter writer, ResourceId id, int threshold, TextRef name, TextRef description, TextRef flavor,
            Action<PlayerEffectBinding> bindEffects = null, params object[] descriptionArguments)
        {
            if (id.Kind != "faction_rank") throw new ArgumentException("Expected a faction rank id.", nameof(id));
            Id = id;
            Threshold = threshold;
            Name = name ?? throw new ArgumentNullException(nameof(name));
            this.description = description ?? throw new ArgumentNullException(nameof(description));
            Flavor = flavor ?? throw new ArgumentNullException(nameof(flavor));
            BindEffects = writer.DeclareFunction(bindEffects ?? Empty, id.FullId + "/bind");
            arguments = descriptionArguments ?? Array.Empty<object>();
        }
        public bool Active(double amount) => Threshold < 0 ? amount <= Threshold : amount >= Threshold;
    }
    private IReadOnlyList<Rank> ranks = Array.Empty<Rank>();
    public IReadOnlyList<Rank> Ranks
    {
        get => ranks;
        set
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            var entries = new Rank[value.Count];
            for (int i = 0; i < entries.Length; i++)
                entries[i] = value[i] ?? throw new ArgumentException("Missing faction rank.", nameof(value));
            ranks = Array.AsReadOnly(entries);
        }
    }
    public DialogueText Name { get; }
    public string TitleColor { get; }
    /// <summary>Installs the faction-wide effects once per mounted player. Ranks own their threshold effects.</summary>
    private static readonly Action<PlayerEffectBinding, ReputationStanding> Empty = static (_, _) => { };
    public HandlerSlot<Action<PlayerEffectBinding, ReputationStanding>> BindEffects { get; }
    internal bool HasEffects => !ReferenceEquals(Empty, BindEffects.Value) || Ranks.Count != 0;

    internal void Mount(PlayerEffectBinding binding, ReputationStanding standing)
    {
        BindEffects.Value(binding, standing);
        if (Ranks.Count == 0) return;
        var active = new ActiveRanks(binding.Player, standing, Ranks);
        binding.Own(active);
        active.Refresh(standing, standing.Amount, standing.Amount);
    }

    public HandlerSlot<Func<Shop.ShopSession, bool>> Visible { get; }

    public FactionDefinition(ResourceId id, DialogueText name, string titleColor = "ffffff",
        Action<PlayerEffectBinding, ReputationStanding> bindEffects = null) : base(id)
    {
        if (id.Kind != "faction") throw new ArgumentException("Expected a faction id.", nameof(id));
        Name = name ?? throw new ArgumentNullException(nameof(name));
        TitleColor = titleColor;
        BindEffects = DefineFunction(bindEffects ?? Empty, nameof(BindEffects));
        Visible = DefineFunction<Func<Shop.ShopSession, bool>>(static _ => true, nameof(Visible));
    }

    private sealed class ActiveRanks : IDisposable
    {
        private readonly Player player;
        private readonly ReputationStanding standing;
        private readonly IReadOnlyList<FactionDefinition.Rank> ranks;
        private readonly PlayerEffectBinding[] active;
        private bool refreshing, pending, disposed;

        internal ActiveRanks(Player player, ReputationStanding standing, IReadOnlyList<FactionDefinition.Rank> ranks)
        {
            this.player = player;
            this.standing = standing;
            this.ranks = ranks;
            active = new PlayerEffectBinding[ranks.Count];
            standing.Changed += Refresh;
        }

        internal void Refresh(ReputationStanding _, double before, double after)
        {
            if (disposed) return;
            pending = true;
            if (refreshing) return;
            refreshing = true;
            try
            {
                while (pending && !disposed)
                {
                    pending = false;
                    Apply(standing.Amount);
                }
            }
            finally { refreshing = false; }
        }

        private void Apply(double amount)
        {
            for (int i = 0; i < active.Length && !disposed; i++)
            {
                var rank = ranks[i];
                if (!rank.HasEffects) continue;
                if (!rank.Active(amount)) Release(i);
                else if (active[i] == null)
                {
                    var binding = active[i] = new PlayerEffectBinding(player, player.Runtime);
                    try { rank.BindEffects.Value(binding); }
                    catch { Release(i); throw; }
                    finally { binding.Seal(); }
                }
            }
        }

        private void Release(int index)
        {
            active[index]?.Release();
            active[index] = null;
        }

        public void Dispose()
        {
            disposed = true;
            standing.Changed -= Refresh;
            for (int i = active.Length - 1; i >= 0; i--) Release(i);
        }
    }
}
