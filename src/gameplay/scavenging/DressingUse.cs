using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Medical;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Scavenging;

/// <summary>Registration-time hooks on this item's use. Both paths receive the actual item and player.</summary>
public sealed class DressingUseRules : ISharableComponent
{
    public HandlerSlot<Func<IGameItem, Player, bool>> CanUse { get; }
    public HandlerSlot<Func<IGameItem, Player, bool>> TryUse { get; }

    private DressingUseRules(ItemWriter writer)
    {
        CanUse = writer.DeclareFunction<Func<IGameItem, Player, bool>>(Available, nameof(CanUse));
        TryUse = writer.DeclareFunction<Func<IGameItem, Player, bool>>(Treat, nameof(TryUse));
    }

    /// <summary>Opt a definition into scavenging treatment, including per-instance materials and late registrations.</summary>
    public static DressingUseRules Attach(ItemWriter writer, ItemDefinition item)
    {
        writer.EnsureCurrent(item);
        if (!writer.Items.TryGetShared<DressingUseRules>(item.Id, out var rules))
        {
            rules = new DressingUseRules(writer);
            writer.SetSharedComponent(item, rules);
        }
        item.Extend(static b =>
        {
            if (b.TryGet<IDressingMaterial>(out _) && !b.TryGet<IPlayerItemUse>(out _))
                b.Add<IPlayerItemUse>(new DressingUse());
        });
        return rules;
    }

    private static bool Available(IGameItem item, Player player)
    {
        return player.TryGet<IScavengingInjuries>(out var injuries) && injuries.CanTreat && item.TryGet<IDressingMaterial>(out var material) && material.IsUsable(item);
    }

    private bool Treat(IGameItem item, Player player)
    {
        if (!CanUse.Value(item, player) || !item.TryGet<IDressingMaterial>(out var material) ||
            !player.TryGet<IScavengingInjuries>(out var injuries) || !injuries.TryTreat(material.Healing)) return false;
        item.Destroy();
        return true;
    }
}

internal sealed class DressingUse : ItemComponent, IPlayerItemUse
{
    public DialogueText ActionName => ItemActionText.Use;
    public bool CanUse(Player player) => Owner?.Lifecycle == ItemLifecycle.Alive &&
        Owner.TryGet<DressingUseRules>(out var rules) && rules.CanUse.Value(Owner, player);
    public bool TryUse(Player player) => Owner?.Lifecycle == ItemLifecycle.Alive &&
        Owner.TryGet<DressingUseRules>(out var rules) && rules.TryUse.Value(Owner, player);
}
