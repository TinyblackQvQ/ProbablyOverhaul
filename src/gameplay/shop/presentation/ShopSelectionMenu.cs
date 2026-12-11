using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

public partial class UnityShopScene
{
    /// <summary>Captures the current selection on request. Mutating the result cannot change the UI.</summary>
    public IReadOnlyList<IGameItem> SelectedItems => Array.AsReadOnly((selectedInventory?.Selection ?? group).ToArray());
    public event Action SelectionChanged;
    public event Action<IReadOnlyList<IGameItem>, IList<ItemContextAction>> SelectionMenu;

    private bool ShowBatchMenu(ShopWindowTarget target, Vector2 position)
    {
        var window = selectedInventory;
        var selected = window?.Selection ?? group;
        if (selected.Count < 2 || !selected.Contains(target.Item) || window == null && target.Pocket.HasValue) return false;
        var items = selected.ToArray();
        var locations = new Dictionary<IGameItem,ShopWindowTarget>(items.Length,ItemReferenceComparer.Instance);
        foreach (var item in items)
        {
            if (window == null) locations.Add(item,new ShopWindowTarget(groupArea,item));
            else if (window.Layout.TryGetPlacement(item,out var positionInWindow))
                locations.Add(item,new ShopWindowTarget(window.Target,window.Storage,positionInWindow.MainIndex,item));
            else return false;
        }
        bool Present(IGameItem item) => shop.Get<ShopItemActions>().CanInteractWith(locations[item]);
        bool Allowed() => Array.TrueForAll(items,Present);
        if (!Allowed()) return false;
        var actions = new List<ItemContextAction>();
        DialogueText Label(string field) => shop.Texts.Bind(ItemActionText.Menu, field);
        var heldTools = shop.AccessibleHeldItems().Where(i => i.TryGet<INameWriterTool>(out _) ||
            i.TryGet<ILabelWriterTool>(out _) || i.TryGet<IMeasuredLabelTool>(out _)).ToArray();
        bool CanWrite<T>(IGameItem item) where T : class,IItemTargetTool => shop.Get<ShopItemActions>().UseHeldWriter<T>(heldTools,locations[item],false);
        bool Write<T>(IGameItem item) where T : class,IItemTargetTool => shop.Get<ShopItemActions>().UseHeldWriter<T>(heldTools,locations[item],true);
        if (Array.TrueForAll(items,CanWrite<INameWriterTool>))
            actions.Add(new ItemContextAction(Label("batch_rename"), () => Windows.Mount(new ItemNameWindow(items,CanWrite<INameWriterTool>,Write<INameWriterTool>)),
                () => Array.TrueForAll(items,CanWrite<INameWriterTool>)));
        if (Array.TrueForAll(items,CanWrite<ILabelWriterTool>) &&
            LabelPrinter.Labels(items[0]).Any(first => items.All(i => LabelPrinter.Labels(i).Any(l => l.LabelId.Equals(first.LabelId)))))
            actions.Add(new ItemContextAction(Label("batch_label"), () => Windows.Mount(new LabelPrinterWindow(items,CanWrite<ILabelWriterTool>,Write<ILabelWriterTool>)),
                () => Array.TrueForAll(items,CanWrite<ILabelWriterTool>)));
        bool Match(IGameItem item,bool apply)
        {
            if (!Present(item) || !shop.Get<ShopItemActions>().CanUseHeldItem(item)) return false;
            foreach (var held in heldTools)
                if (held.TryGet<IMeasuredLabelTool>(out var meter) && shop.Get<ShopItemActions>().CanUseHeldItem(held) && meter.CanCorrectLabel(item,shop))
                    return !apply || meter.CorrectLabel(item,shop);
            return false;
        }
        bool CanMatch() => Array.Exists(items,item => Match(item,false));
        if (CanMatch())
            actions.Add(new ItemContextAction(Label("batch_match"),() => { foreach (var item in items) Match(item,true); },CanMatch));
        SelectionMenu?.Invoke(Array.AsReadOnly(items),actions);
        if (actions.Count == 0) return false;
        ShowItemActions(target.Item,position,actions,Allowed,target.Pocket.HasValue ? null : target.Area);
        return true;
    }
}
