using System;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Agriculture;

/// <summary>Inventory activation splits an owned pellet. Targeting a second owned pellet combines their calories.</summary>
public class PelletPortionActions : ItemComponent, IPlayerItemUse, IItemTargetTool
{
    private readonly IItemFactory factory;
    private bool busy;

    public PelletPortionActions(IItemFactory factory) => this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
    public DialogueText ActionName => null;

    private static IPelletPortions Portions(IGameItem item) =>
        item?.Lifecycle == ItemLifecycle.Alive && item.TryGet<IPortionedFishFeed>(out var feed) ? feed as IPelletPortions : null;

    public bool CanUse(Player player) => !busy && player?.HeldItems.Contains(Owner) == true &&
        Portions(Owner) is { Calories: int amount } feed && amount > 1 && amount >= feed.MinimumSplitCalories;

    public bool TryUse(Player player)
    {
        if (!CanUse(player)) return false;
        busy = true;
        IGameItem piece = null;
        try
        {
            var original = Portions(Owner);
            int amount = original.Calories.Value;
            var holder = Owner.ImmediateHolder();
            var overflow = Owner.FindHolder<IItemOverflowDestination>();
            piece = factory.Create(Owner.Definition.Id);
            if (Portions(piece) is not { } split) return false;
            split.SetCalories(amount / 2);
            if (split.Calories != amount / 2 || original.Calories != amount || !player.HeldItems.Contains(Owner) || Owner.ImmediateHolder() != holder) return false;
            using var draw = original.TryReserveCalories(-(amount / 2));
            if (draw?.Amount != amount / 2) return false;
            var notifyOriginal = draw.Resolve(true);
            try
            {
                int slot = holder is IItemStorageAccess storage ? storage.FindInput(piece) : -1;
                if (slot < 0 || !InventorySurface.PutWithoutReplacement((IItemStorageAccess)holder, piece, slot))
                    overflow?.TryPlaceOverflow(piece);
            }
            finally
            {
                notifyOriginal?.Invoke();
            }
            return true;
        }
        finally
        {
            try { if (piece?.Lifecycle == ItemLifecycle.Alive && piece.ImmediateHolder() == null) piece.Destroy(); }
            finally { busy = false; }
        }
    }

    public bool CanUseOn(IGameItem target) => !busy && !ReferenceEquals(Owner, target) &&
        Owner?.Components.Possession is { Owner: Player } owner && owner.Contains(target) &&
        Portions(Owner)?.Calories is > 0 and int source && Portions(target) is { Calories: > 0 and int current } destination &&
        (long)current + source <= destination.MaxCalories;

    public bool TryUseOn(IGameItem target)
    {
        if (!CanUseOn(target)) return false;
        busy = true;
        try
        {
            var source = Portions(Owner);
            var destination = Portions(target);
            int amount = source.Calories.Value;
            using var deposit = destination.TryReserveCalories(amount);
            if (deposit?.Amount != amount) return false;
            using var draw = source.TryReserveCalories(-amount);
            if (draw?.Amount != amount) return false;
            var notifyTarget = deposit.Resolve(true);
            var consumeSource = draw.Resolve(true);
            try { consumeSource?.Invoke(); }
            finally { notifyTarget?.Invoke(); }
            return true;
        }
        finally { busy = false; }
    }
}
