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

    internal DressingUseRules(ItemWriter writer)
    {
        CanUse = writer.DeclareFunction<Func<IGameItem, Player, bool>>(Available, nameof(CanUse));
        TryUse = writer.DeclareFunction<Func<IGameItem, Player, bool>>(Treat, nameof(TryUse));
    }

    private static bool Available(IGameItem item, Player player)
    {
        var wound = ScavengingInjuries.Read(player);
        return !wound.Stable && item.TryGet<IDressingMaterial>(out var material) && material.IsUsable(item);
    }

    private bool Treat(IGameItem item, Player player)
    {
        if (!CanUse.Value(item, player) || !item.TryGet<IDressingMaterial>(out var material)) return false;
        var cell = player.Properties.GetProperty(ScavengingInjuries.Condition);
        cell.SetBase(new WoundCondition(Math.Max(0, cell.BaseValue.Severity - Math.Max(0, material.Healing)), true));
        if (player.TryGet<PlayerOuting>(out var outing)) outing.VisitData.Remove("hurt");
        item.Destroy();
        return true;
    }
}

internal sealed class DressingUse : ItemComponent, IPlayerItemUse
{
    public DialogueText ActionName => PlayerConsumable.UseLabel;
    public bool CanUse(Player player) => Owner.Get<DressingUseRules>().CanUse.Value(Owner, player);
    public bool TryUse(Player player) => Owner.Get<DressingUseRules>().TryUse.Value(Owner, player);
}
