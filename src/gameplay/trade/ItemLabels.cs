using System;
using System.Collections.Generic;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

/// <summary>A component exposes its own editable declaration. Choice IDs stay stable across locales and display orders.</summary>
public interface IEditableItemLabel : IItemComponent
{
    ResourceId LabelId { get; }
    DialogueText Title { get; }
    IReadOnlyList<ItemLabelChoice> Choices { get; }
    string SelectedId { get; }
    bool TrySelect(string choiceId);
}

public sealed class ItemLabelChoice
{
    public string Id { get; }
    public DialogueText Caption { get; }
    public int? ValueModifier { get; }
    public ItemLabelChoice(string id, DialogueText caption, int? valueModifier = null)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A label choice requires an ID.", nameof(id));
        Id = id; Caption = caption ?? throw new ArgumentNullException(nameof(caption)); ValueModifier = valueModifier;
    }
}

public interface ILabelWriterTool : IItemTargetTool { }
public interface INameWriterTool : IItemTargetTool { }
public interface IMeasuredLabelTool : IItemComponent
{
    bool CanCorrectLabel(IGameItem item, ShopSession shop);
    bool CorrectLabel(IGameItem item, ShopSession shop);
}

internal sealed class LabelPrinter : ItemComponent, ILabelWriterTool, ITargetToolWindow
{
    private WeakReference<IGameItem> target;
    internal static IEnumerable<IEditableItemLabel> Labels(IGameItem item)
    {
        foreach (var part in item.Components.Instances)
            if (part is IEditableItemLabel label && label.Choices.Count > 0) yield return label;
    }
    public bool CanUseOn(IGameItem item)
    {
        if (item?.Lifecycle != ItemLifecycle.Alive) return false;
        foreach (var part in item.Components.Instances)
            if (part is IEditableItemLabel label && label.Choices.Count > 0) return true;
        return false;
    }
    public bool TryUseOn(IGameItem item)
    {
        if (!CanUseOn(item)) return false;
        target = new WeakReference<IGameItem>(item);
        return true;
    }
    public bool HasResult(IGameItem tool) => target != null && target.TryGetTarget(out var item) && CanUseOn(item);
    public ItemWindowContent Build(IGameItem owner) =>
        target != null && target.TryGetTarget(out var item) && CanUseOn(item)
        ? new ItemHostedWindow(new Unity.LabelPrinterWindow(item)) : null;
}

/// <summary>The player's current labelling session can continue on another printer.</summary>
internal sealed class LabelSelection : IComponent
{
    private readonly Dictionary<ResourceId,string> previous;
    internal event Action<IGameItem> Changed;
    internal int Revision { get; private set; }
    internal static LabelSelection For(Player player)
    {
        if (player.TryGet<LabelSelection>(out var selection)) return selection;
        selection = new LabelSelection();
        player.Set(selection);
        return selection;
    }

    internal bool CanRepeat(IGameItem item)
    {
        foreach (var label in LabelPrinter.Labels(item))
            if (previous.TryGetValue(label.LabelId,out var id))
                foreach (var choice in label.Choices) if (choice.Id == id) return true;
        return false;
    }
    internal bool Matches(IGameItem item)
    {
        bool matched = false;
        foreach (var label in LabelPrinter.Labels(item))
        {
            if (!previous.TryGetValue(label.LabelId, out var id)) continue;
            matched = true;
            if (label.SelectedId != id) return false;
        }
        return matched;
    }
    internal bool Repeat(IGameItem item)
    {
        bool applied = false;
        foreach (var label in LabelPrinter.Labels(item))
            if (previous.TryGetValue(label.LabelId,out var id)) applied |= label.SelectedId == id || label.TrySelect(id);
        return applied;
    }
    internal LabelSelection Copy() => new(previous);
    private LabelSelection() => previous = new();
    private LabelSelection(Dictionary<ResourceId,string> choices) => previous = new(choices);
    internal void Remember(IGameItem item)
    {
        previous.Clear();
        foreach (var label in LabelPrinter.Labels(item))
            if (label.SelectedId is string id) previous[label.LabelId] = id;
        Revision = unchecked(Revision + 1);
        Changed?.Invoke(item);
    }
}

internal sealed class ItemNamePrinter : ItemComponent, INameWriterTool, ITargetToolWindow
{
    private WeakReference<IGameItem> target;
    private static readonly ResourceId dossier = StockItem.Item("dossier");
    public bool CanUseOn(IGameItem item) => item != null && !item.Definition.Id.Equals(dossier) &&
        Owner?.Components.Possession is { } owner && owner.Contains(item);
    public bool TryUseOn(IGameItem item)
    {
        if (!CanUseOn(item)) return false;
        target = new WeakReference<IGameItem>(item);
        return true;
    }
    public bool HasResult(IGameItem tool) => target != null && target.TryGetTarget(out var item) && CanUseOn(item);
    public ItemWindowContent Build(IGameItem _) => target != null && target.TryGetTarget(out var item) && CanUseOn(item) ?
        new ItemHostedWindow(new Unity.ItemNameWindow(item)) : null;
}
