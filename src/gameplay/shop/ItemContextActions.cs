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

public delegate ItemContextAction ItemContextActionBuilder(IGameItem item, Player player);

/// <summary>Invoked on a right click. Multiple components can contribute actions for the same item.</summary>
public interface IItemContextActions : IItemComponent
{
    void GetActions(IGameItem item, Player player, ICollection<ItemContextAction> actions);
}

/// <summary>Extensible context-menu slot on an item so modules can register custom menu items or toggles without adding new menu interfaces.</summary>
public sealed class ItemContextActions : ItemComponent, IItemContextActions
{
    private readonly List<ItemContextActionBuilder> entries = new();

    public ItemContextActions Add(DialogueText title, Action execute, Func<bool> available = null)
    {
        if (title == null) throw new ArgumentNullException(nameof(title));
        if (execute == null) throw new ArgumentNullException(nameof(execute));
        return Add((_, _) => new ItemContextAction(title, execute, available));
    }

    public ItemContextActions Add(Func<IGameItem, Player, DialogueText> title, Action<IGameItem, Player> execute, Func<IGameItem, Player, bool> available = null)
    {
        if (title == null) throw new ArgumentNullException(nameof(title));
        if (execute == null) throw new ArgumentNullException(nameof(execute));
        return Add((item, player) =>
        {
            var label = title(item, player);
            if (label == null) return null;
            return new ItemContextAction(
                label,
                () => execute(item, player),
                available == null ? null : () => available(item, player));
        });
    }

    public ItemContextActions Add(ItemContextActionBuilder builder)
    {
        if (builder == null) throw new ArgumentNullException(nameof(builder));
        entries.Add(builder);
        return this;
    }

    public bool Remove(ItemContextActionBuilder builder) => entries.Remove(builder);

    public void GetActions(IGameItem item, Player player, ICollection<ItemContextAction> actions)
    {
        if (actions == null) throw new ArgumentNullException(nameof(actions));
        foreach (var entry in entries)
        {
            var built = entry(item, player);
            if (built != null) actions.Add(built);
        }
    }

    public static ItemContextActions For(ItemBuilder builder)
    {
        if (builder == null) throw new ArgumentNullException(nameof(builder));
        if (builder.TryGet<ItemContextActions>(out var existing)) return existing;
        var created = new ItemContextActions();
        builder.Add<ItemContextActions>(created);
        return created;
    }
}
