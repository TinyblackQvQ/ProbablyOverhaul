using System;
using System.Collections.Generic;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public interface IShopItemMenu : IWindow
{
    void Show(IGameItem item, Vector2 screenPosition, IReadOnlyList<ItemContextAction> actions);
}

public class ShopItemMenu : IShopItemMenu
{
    private static readonly Color32 NormalColor = new(131, 151, 187, 255);
    private static readonly Color32 HoverColor = new(168, 190, 207, 255);
    private static readonly Color32 DisabledColor = new(79, 83, 144, 255);
    private static readonly Color32 HoverDisabledColor = new(144, 68, 83, 255);

    private sealed class MenuRowHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal TMP_Text Label;
        internal bool Enabled { get; set; }
        public void OnPointerEnter(PointerEventData eventData) => Label.color = Enabled ? HoverColor : HoverDisabledColor;
        public void OnPointerExit(PointerEventData eventData) => Label.color = Enabled ? NormalColor : DisabledColor;
    }

    private readonly UnityShopScene scene;
    private WindowHost host;
    private RectTransform layer;
    internal ShopItemMenu(UnityShopScene scene) { this.scene = scene; }
    public void Mount(WindowHost host)
    {
        this.host = host;
        layer = WindowUI.Stretch(scene.WindowRoot, "Item menu");
        var outside = WindowUI.Image(layer, null, Color.clear);
        outside.raycastTarget = true;
        WindowUI.Button(outside, () => host.Close(this));
    }
    public void Show(IGameItem item, Vector2 screenPosition, IReadOnlyList<ItemContextAction> actions)
    {
        var canvas = layer.GetComponentInParent<Canvas>().rootCanvas;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screenPosition,
            canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, out var p);
        var visuals = scene.ViewResources;
        float fontSize = visuals.TooltipFontSize > 0 ? visuals.TooltipFontSize : 10f;
        var panel = WindowUI.Box(layer, "Actions", 0, 0, 0, 0);
        var panelFill = WindowUI.Image(panel, visuals.Fill, visuals.Fill != null ? Color.white : new Color32(40, 35, 48, 255));
        panelFill.type = Image.Type.Sliced;
        panelFill.raycastTarget = true;
        if (visuals.Border != null)
        {
            var outerBorder = WindowUI.Image(WindowUI.Stretch(panel, "Border"), visuals.Border, Color.white);
            outerBorder.type = Image.Type.Sliced;
            outerBorder.fillCenter = false;
            outerBorder.raycastTarget = false;
        }
        float width = 0, rowHeight = Mathf.Max(14f, Mathf.Ceil(fontSize + 4f));
        const float pad = 2f, rowGap = 1f;
        var rows = new List<RectTransform>(actions.Count);
        for (int i = 0; i < actions.Count; i++)
        {
            var action = actions[i];
            bool enabled = action.Available?.Invoke() != false;
            var row = WindowUI.Box(panel, "Action", pad, pad + (rowHeight + rowGap) * i, 1, rowHeight);
            var plateSprite = visuals.TooltipFill ?? visuals.Fill;
            var face = WindowUI.Image(row, plateSprite, plateSprite != null ? Color.white : new Color32(55, 48, 62, 255));
            face.type = Image.Type.Sliced;
            face.raycastTarget = true;
            if (visuals.Inside != null)
            {
                var inside = WindowUI.Image(WindowUI.Stretch(row, "Inside"), visuals.Inside, Color.white);
                inside.type = Image.Type.Sliced;
                inside.fillCenter = false;
                inside.raycastTarget = false;
            }
            var label = WindowUI.Label(WindowUI.Stretch(row, "Text"), visuals.Font, fontSize, TextAlignmentOptions.MidlineLeft);
            label.enableWordWrapping = false;
            label.margin = new Vector4(3, 1, 3, 1);
            label.color = enabled ? NormalColor : DisabledColor;
            label.text = action.Title.ResolveIn(scene.Session.Texts, scene.Session.Text);
            label.raycastTarget = false;
            var preferred = label.GetPreferredValues(label.text);
            width = Mathf.Max(width, Mathf.Ceil(preferred.x) + 8f);
            rowHeight = Mathf.Max(rowHeight, Mathf.Ceil(preferred.y) + 4f);
            rows.Add(row);
            var hover = row.gameObject.AddComponent<MenuRowHover>();
            hover.Label = label;
            hover.Enabled = enabled;
            var button = WindowUI.Button(row, face, () =>
            {
                host.Close(this);
                if ((item == null || item.Lifecycle == ItemLifecycle.Alive) && action.Available?.Invoke() != false) action.Execute();
            });
            button.transition = Selectable.Transition.None;
            button.interactable = enabled;
        }
        for (int i = 0; i < rows.Count; i++)
        {
            rows[i].anchoredPosition = new Vector2(pad, -(pad + (rowHeight + rowGap) * i));
            rows[i].sizeDelta = new Vector2(width, rowHeight);
        }
        float totalHeight = actions.Count == 0 ? 4f : pad * 2f + rowHeight * actions.Count + rowGap * (actions.Count - 1);
        panel.sizeDelta = new Vector2(width + pad * 2f, totalHeight);
        panel.anchoredPosition = new Vector2(Mathf.Clamp(p.x - layer.rect.xMin, 0, Mathf.Max(0, layer.rect.width - panel.rect.width)),
            -Mathf.Clamp(layer.rect.yMax - p.y, 0, Mathf.Max(0, layer.rect.height - panel.rect.height)));
    }
    public void Unmount() { layer.gameObject.SetActive(false); UnityEngine.Object.Destroy(layer.gameObject); }
}

public partial class UnityShopScene
{
    internal void ShowItemMenu(ShopInnerSlot slot, Vector2 position)
    {
        if (!openInventories.TryGetValue(slot.Target.Item, out var inventory)) return;
        if (slot.Item == null)
        {
            if (slot.Index >= 0 && InventoryOrganization.CanOrganize(inventory.Storage, inventory.Layout, slot.Section))
                ShowOrganization(inventory.Storage,inventory.Layout.Region(slot.Section),position,() => shop.Get<ShopItemActions>().CanOpenWindow(slot.Target),
                    inventory.Layout,slot.Section);
            return;
        }
        ShowItemMenu(new ShopWindowTarget(slot.Target, inventory.Storage, slot.MainIndex, slot.Item), position,
            slot.Icon?.rectTransform ?? (RectTransform)slot.transform);
    }

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IItemStorageAccess, SortUndo> sortHistory = new();
    private sealed class SortUndo { internal IReadOnlyList<GridMove> Moves; internal int Revision { get; set; }
    internal int Page { get; set; } }

    private void ShowOrganization(IItemStorageAccess grid, SlotGrid region, Vector2 position, Func<bool> allowed,
        IItemInventoryPanel layout = null, int section = 0)
    {
        if (!allowed()) return;
        Windows.Close(ShopWindows.ItemMenu);
        var undo = sortHistory.GetOrCreateValue(grid);
        int Revision() => layout?.Revision ?? ((IRearrangeableGrid)grid).Revision;
        var actions = new List<ItemContextAction>();
        foreach (InventoryOrder order in Enum.GetValues(typeof(InventoryOrder)))
            actions.Add(new ItemContextAction(shop.Texts.Bind(ItemActionText.Menu,"sort_" + order.ToString().ToLowerInvariant()), () =>
            {
                if (allowed() && (layout == null || InventoryOrganization.CanOrganize(grid,layout,section)) &&
                    InventoryOrganization.TrySort(grid,layout,region,layout?.VisibleWidth(section) ?? region.Width,order,true,out var moves))
                { undo.Moves=moves; undo.Revision=Revision(); undo.Page=region.Start; RefreshAfterInventoryAction(); }
            }, allowed));
        if (inventorySettings!=null)
            actions.Add(new ItemContextAction(shop.Texts.Bind(ItemActionText.Menu,shop.FollowStorageLayout?"follow_on":"follow_off"),()=>
            {
                inventorySettings.FollowStorageLayout.SetValue(!shop.FollowStorageLayout);
                inventorySettings.SaveSettings();
                shop.FollowStorageLayout=inventorySettings.FollowStorageLayout.AppliedValue;
            }));
        bool CanUndo() => allowed() && undo.Moves != null && undo.Page == region.Start && undo.Revision == Revision();
        actions.Add(new ItemContextAction(shop.Texts.Bind(ItemActionText.Menu,"sort_undo"), () =>
        {
            if (!CanUndo()) return;
            foreach (var move in undo.Moves)
                if (InventoryOrganization.IsPinned(move.Item)) return;
            if (InventoryOrganization.Rearrange(grid,region,undo.Moves)) { undo.Moves = null; RefreshAfterInventoryAction(); }
        }, CanUndo));
        if (Windows.Open(ShopWindows.ItemMenu) is IShopItemMenu menu) menu.Show(null, position, actions);
    }

    internal void RefreshAfterInventoryAction(ShopArea? edited = null)
    {
        foreach (var view in views)
            if (view != null && (view.Area == edited || view.DrawnPlacementVersion != view.Grid.PlacementVersion)) RefreshItems(view);
        UpdateInventories();
        RefreshSidearm();
    }

    internal void ShowItemMenu(ShopWindowTarget target, Vector2 position, RectTransform anchor)
    {
        Windows.Close(ShopWindows.ItemMenu);
        if (!shop.Get<ShopItemActions>().CanInteractWith(target, readOnly: true)) return;
        var item = target.Item;
        if (shop.Get<ShopItemActions>().DispatchItemInteraction(target, new Gameplay.ItemInteractionEvent(
            item, Gameplay.ItemInteractionKind.RightClick, Gameplay.ToolTarget.ForItem(item, VisitTradeStock.Contains(shop.CurrentVisit, target.Root)),
            pointerButton: 1, clickCount: 1, screenX: position.x, screenY: position.y,
            isReadOnly: !shop.Get<ShopItemActions>().CanInteractWith(target))) != Gameplay.ItemInteractionResult.Pass) return;
        if (ShowBatchMenu(target,position)) return;
        var actions = new List<ItemContextAction>();
        bool Allowed() => shop.Get<ShopItemActions>().CanInteractWith(target);
        DialogueText Label(string action) => shop.Texts.Bind(ItemActionText.Menu, action);
        if (Allowed() && shop.Get<ShopItemActions>().CanUseHeldItem(item))
            actions.Add(new ItemContextAction(Label(InventoryOrganization.IsPinned(item) ? "unpin" : "pin"),
                () => InventoryOrganization.SetPinned(shop,item,!InventoryOrganization.IsPinned(item)),Allowed));
        if (item.Storage is IRearrangeableGrid contents && shop.Get<ShopItemActions>().CanOpenWindow(target))
            actions.Add(new ItemContextAction(Label("sort_container"), () => ShowOrganization(contents,
                item.TryGet<IItemInventoryPanel>(out var layout) ? layout.Region(0) : contents.Grid, position, () => shop.Get<ShopItemActions>().CanOpenWindow(target)),Allowed));
        bool isDocument = item.TryGet<ReadableDocument>(out _);
        bool hasWindow = item.Storage != null || ItemWindows.CanOpen(item);
        if (hasWindow && !isDocument && item.Storage == null && !Allowed())
            isDocument = ItemWindows.Build(item) is ItemHostedWindow { ReadOnly: true } or ItemDocumentWindow or ItemPageWindow;
        if (isDocument && item.Storage == null && hasWindow)
            actions.Add(new ItemContextAction(Label("read"), () => PresentItemWindow(target, anchor), () => shop.Get<ShopItemActions>().CanOpenWindow(target, readOnly: true)));
        else if (hasWindow)
            actions.Add(new ItemContextAction(Label("open"), () => PresentItemWindow(target, anchor), () => shop.Get<ShopItemActions>().CanOpenWindow(target, readOnly: item.Storage != null)));
        else if (item.TryGet<Gameplay.IItemCommands>(out var commands))
            for (int i = 0; i < commands.Count; i++)
            {
                int index = i;
                string key = commands.LabelKey(index);
                DialogueText title = key == null ? (DialogueText)commands.Label(index) :
                    new DialogueText("Mechanic", key) { Fallback = commands.Label(index) };
                actions.Add(new ItemContextAction(title, () => shop.Get<ShopItemActions>().TryExecutePanelCommand(target, commands, index),
                    () => Allowed() && index < commands.Count && commands.CanExecute(index)));
            }
        if (item.TryGet<Gameplay.IItemTargetTool>(out _) || item.TryGet<Gameplay.IEquippable>(out _) || item.TryGet<Gameplay.IItemInspectionTool>(out _))
        {
            actions.Add(new ItemContextAction(Label("use"), () => SetQuickTool(target, sticky: false), () => shop.Get<ShopItemActions>().CanSelectTool(target)));
            actions.Add(new ItemContextAction(Label("equip"), () => SetQuickTool(target, sticky: true), () => shop.Get<ShopItemActions>().CanSelectTool(target)));
        }
        if (item.TryGet<Gameplay.IPlayerItemUse>(out var use) || item.TryGet<Machines.IManualMachineAction>(out _))
            actions.Add(new ItemContextAction(use?.ActionName ?? Label("activate"), () => shop.Get<ShopItemActions>().TryActivate(target), () => Allowed() && use?.CanUse(shop.Player) != false));
        if (item.Storage != null || item.TryGet<Gameplay.IItemSocket>(out _) || item.TryGet<Gameplay.IItemSockets>(out _))
            actions.Add(new ItemContextAction(Label("unload"), () => shop.Get<ShopItemActions>().Unload(target), () => Allowed() && shop.Get<ShopItemActions>().HasExport(target)));
        if (Allowed())
        {
            int index = actions.Count;
            foreach (var component in item.Components.Instances)
                if (component is IItemContextActions provider) provider.GetActions(item, shop.Player, actions);
            for (; index < actions.Count; index++)
            {
                var action = actions[index];
                actions[index] = new ItemContextAction(action.Title,action.Execute,() => Allowed() && action.Available?.Invoke() != false);
            }
        }
        ShowItemActions(item,position,actions,() => shop.Get<ShopItemActions>().CanInteractWith(target,readOnly: true),target.Pocket.HasValue ? null : target.Area);
    }

    private void ShowItemActions(IGameItem item, Vector2 position, List<ItemContextAction> actions, Func<bool> allowed, ShopArea? edited)
    {
        if (actions.Count == 0) return;
        for (int i = 0; i < actions.Count; i++)
        {
            var action = actions[i];
            actions[i] = new ItemContextAction(action.Title, () =>
            {
                if (!allowed() || action.Available?.Invoke() == false) return;
                action.Execute();
                RefreshAfterInventoryAction(edited);
            }, () => allowed() && action.Available?.Invoke() != false);
        }
        if (Windows.Open(ShopWindows.ItemMenu) is IShopItemMenu menu) menu.Show(item, position, actions);
    }
}
