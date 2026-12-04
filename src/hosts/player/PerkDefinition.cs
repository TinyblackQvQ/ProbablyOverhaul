using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Perks;

public class PerkDefinition : FunctionDefinition
{
    private static readonly Action<PerkBinding> EmptyEffects = static _ => { };
    public StartingPerkOption Starting { get; }
    public HandlerSlot<Action<Player>> Attach { get; }
    public HandlerSlot<Action<Player>> Detach { get; }
    public HandlerSlot<Action<Player>> InitializeNew { get; }
    public HandlerSlot<Action<PerkBinding>> BindEffects { get; }
    public HandlerSlot<Action<GameRun>> BeforeStartingItems { get; }
    public HandlerSlot<Action<GameRun>> AfterStartingItems { get; }
    internal bool HasRuntimeEffects => !ReferenceEquals(BindEffects.Value, EmptyEffects);

    public PerkDefinition(ResourceId id, Action<PerkBinding> bindEffects = null, Action<Player> initializeNew = null)
        : this(id, bindEffects, initializeNew, null) { }

    public PerkDefinition(ResourceId id, Action<PerkBinding> bindEffects, Action<Player> initializeNew, StartingPerkOption starting,
        Action<GameRun> beforeStartingItems = null, Action<GameRun> afterStartingItems = null) : base(id)
    {
        if (id.Kind != "perk" || string.IsNullOrEmpty(id.Id)) throw new ArgumentException("A perk resource ID is required.", nameof(id));
        Attach = DefineFunction<Action<Player>>(OnAttach, nameof(Attach));
        Detach = DefineFunction<Action<Player>>(OnDetach, nameof(Detach));
        BindEffects = DefineFunction(bindEffects ?? EmptyEffects, nameof(BindEffects));
        InitializeNew = DefineFunction(initializeNew ?? (static _ => { }), nameof(InitializeNew));
        Starting = starting;
        BeforeStartingItems = DefineFunction(beforeStartingItems ?? (static _ => { }), nameof(BeforeStartingItems));
        AfterStartingItems = DefineFunction(afterStartingItems ?? (static _ => { }), nameof(AfterStartingItems));
    }

    /// <summary>Install this perk on its owner, including after loading the owner's saved state.</summary>
    protected virtual void OnAttach(Player owner) { }

    /// <summary>Release this owner's effect, including any partial installation if Attach failed.</summary>
    protected virtual void OnDetach(Player owner) { }

}

public enum PerkDisposition { Positive, Negative, Neutral }

public sealed class StartingPerkOption
{
    private readonly ResourceId[] incompatible;
    public int Cost { get; }
    public ResourceId? Icon { get; set; }
    public PerkDisposition Disposition { get; set; }
    public int ExtraSlots { get; }
    public bool MindEditable { get; set; }
    public TextRef Title { get; }
    public TextRef Description { get; }
    private object[] arguments;
    public string DisplayDescription => arguments == null || arguments.Length == 0 ? Description?.Value : Description?.Format(arguments);
    public StartingPerkOption WithDescriptionArguments(params object[] values)
    {
        arguments = (object[])(values ?? throw new ArgumentNullException(nameof(values))).Clone();
        return this;
    }

    public StartingPerkOption(int cost, int extraSlots = 0, TextRef title = null, TextRef description = null,
        params ResourceId[] incompatible)
    {
        if (incompatible == null) throw new ArgumentNullException(nameof(incompatible));
        Cost = cost;
        Disposition = cost > 0 ? PerkDisposition.Positive : cost < 0 ? PerkDisposition.Negative : PerkDisposition.Neutral;
        ExtraSlots = extraSlots;
        Title = title;
        Description = description;
        this.incompatible = (ResourceId[])incompatible.Clone();
    }

    internal bool Excludes(ResourceId id)
    {
        foreach (var entry in incompatible) if (entry.Equals(id)) return true;
        return false;
    }
}

public sealed class PerkBinding : PlayerEffectBinding
{
    internal PerkDefinition Definition { get; }

    internal PerkBinding(PerkDefinition definition, Player player, ItemRuntimeContext runtime) : base(player, runtime)
        => Definition = definition;
}
