using System;
using System.Collections.Generic;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Shop;

public sealed class ItemContextAction
{
    public DialogueText Title { get; }
    public Func<bool> Available { get; }
    public Action Execute { get; }
    public ItemContextAction(DialogueText title, Action execute, Func<bool> available = null)
    {
        Title = title ?? throw new ArgumentNullException(nameof(title));
        Execute = execute ?? throw new ArgumentNullException(nameof(execute));
        Available = available;
    }
}

/// <summary>Invoked on a right click. Multiple components can contribute actions for the same item.</summary>
public interface IItemContextActions : IItemComponent
{
    void GetActions(IGameItem item, Player player, ICollection<ItemContextAction> actions);
}
