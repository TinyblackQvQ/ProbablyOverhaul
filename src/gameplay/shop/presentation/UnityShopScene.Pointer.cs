using ProbablyOverhaul.Presentation;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public partial class UnityShopScene
{
    private readonly HashSet<IGameItem> group = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
    private readonly List<Image> ghostImages = new List<Image>();
    private RectTransform dragGhost, selectionBand;
    private RectTransform pointerLayer;
    private Canvas pointerCanvas;
    private ShopItemTooltip tooltip;
    private ShopFixtureHint fixtureHint;
    private (string Table, string Value, int Count) lastHint;
    private string hintText;
    private readonly List<ShopFixtureHint> customHints = new();

    internal void BindControlTooltip(GameObject target, Resources.ResourceId controlId, Func<ShopSession, string> defaultText)
    {
        var hint = target.GetComponent<ShopFixtureHint>() ?? target.AddComponent<ShopFixtureHint>();
        hint.Prompt = FixturePrompt.Caption;
        hint.CustomControlId = controlId;
        hint.ReadText = defaultText;
        hint.Hover = HoverFixture;
        if (!customHints.Contains(hint)) customHints.Add(hint);
    }

    private void HoverFixture(ShopFixtureHint source, bool entering)
    {
        if (!entering && fixtureHint != source) return;
        fixtureHint = entering ? source : null;
        lastHint = default;
        hintText = null;
        HideItemHover();
    }

    private void PresentTooltip(ShopTooltipRequest request)
    {
        var list = visuals?.TooltipPresenters ?? shop?.Catalog.Results.Get(Content.BuiltInFlows.TooltipPresenters);
        if (list != null)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i] != null)
                {
                    list[i].Assemble.Value(request);
                    return;
                }
            }
        }
        request.RenderDefault();
    }

    private void DrawFixtureHint()
    {
        var value = fixtureHint.Read(shop);
        if (value != lastHint || hintText == null)
        {
            lastHint = value;
            hintText = value.Value == null ? "" : fixtureHint.Prompt == FixturePrompt.Waiting && visuals.WaitingHint != null
                ? visuals.WaitingHint(value.Count) : value.Table == null ? value.Value : shop.Text(value.Table, value.Value);
        }
        var controlId = fixtureHint.ResolveControlId();
        float scrollDelta = scrollConsumedFrame == Time.frameCount ? 0f : Input.mouseScrollDelta.y;
        var modifiers = ShopItemTooltip.ReadModifiers(false);
        var built = ControlTooltipBlocks.Build(shop, controlId, hintText, visuals.ControlTooltipBlocks,
            modifiers, scrollDelta, tooltip.CurrentMaxWidth, tooltip.MeasureTextWidth, visuals.ItemTooltipOffset);
        if (built.Info.IsEmpty)
        {
            tooltip.Hide();
            return;
        }
        int version = HashCode.Combine(controlId, hintText, built.Version);
        var point = PointerPoint(Input.mousePosition);
        var request = new ShopTooltipRequest(
            ShopTooltipTargetKind.Control, shop, tooltip,
            () =>
            {
                if (built.FollowPointer)
                    tooltip.ShowInfo(built.Info, point, built.PointerOffset, version, scrollDelta);
                else
                    tooltip.ShowControlInfo(built.Info, built.PlainHint, version, scrollDelta);
                if (!built.ScrollConsumed && scrollDelta != 0)
                    tooltip.Scroll(scrollDelta);
            },
            controlId: controlId, plainHint: built.PlainHint, modifiers: modifiers, scrollDelta: scrollDelta,
            screenPoint: point, pointerOffset: built.PointerOffset, followPointer: built.FollowPointer,
            extra: built.Info, extraVersion: version);
        PresentTooltip(request);
    }
    private ShopGridPointer hoverSurface;
    private ShopInnerSlot hoverInnerSlot;
    private string hoverControlHint;
    private PointerEventData hoverPointer;
    private Image hoveredIcon;
    private IGameItem lastClickedItem;
    private bool hoverInteractionBlocked;

    internal void SetControlHint(string text)
    {
        hoverControlHint = text;
        if (text == null && hoverInnerSlot == null && hoverSurface == null && fixtureHint == null) tooltip?.Hide();
    }

    internal void EnterGrid(ShopGridPointer surface, PointerEventData pointer)
    {
        hoverSurface = surface;
        hoverPointer = pointer;
    }

    internal void LeaveGrid(ShopGridPointer surface)
    {
        if (!ReferenceEquals(surface, hoverSurface)) return;
        hoverSurface = null;
        hoverPointer = null;
        HideItemHover();
    }

    internal void HoverSlot(ShopInnerSlot slot, PointerEventData pointer)
    {
        if (pointer == null && hoverInnerSlot != slot) return;
        hoverInnerSlot = pointer != null ? slot : null;
        hoverPointer = pointer;
        if (pointer == null) HideItemHover();
    }

    private void SetCurrentHoveredItem(IGameItem item)
    {
        if (item != null && item.Lifecycle != ItemLifecycle.Alive) item = null;
        if (ReferenceEquals(CurrentHoveredItem, item)) return;
        CurrentHoveredItem = item;
        HoveredItemChanged?.Invoke(item);
    }

    private void HideItemHover()
    {
        SetCurrentHoveredItem(null);
        if (hoveredIcon != null) spriteHighlight.Hide(hoveredIcon);
        hoveredIcon = null;
        lastHoverInteractionItem = null;
        hoverInteractionBlocked = false;
        tooltip?.Hide();
    }

    private void ShowItemHover(IGameItem item, Image icon, Vector2 screenPoint, bool unpaid, ShopWindowTarget hoveredTarget = null)
    {
        SetCurrentHoveredItem(item);
        if (!ReferenceEquals(lastHoverInteractionItem, item))
        {
            lastHoverInteractionItem = item;
            var target = hoveredTarget ?? (hoverSurface != null ? new ShopWindowTarget(hoverSurface.Area, item) : null);
            hoverInteractionBlocked = target != null && DispatchPointerInteraction(
                target, Gameplay.ItemInteractionKind.Hover, Gameplay.ToolTarget.ForItem(item, unpaid),
                -1, 0, screenPoint, unpaid) != Gameplay.ItemInteractionResult.Pass;
        }
        if (hoverInteractionBlocked)
        {
            if (hoveredIcon != null) { spriteHighlight.Hide(hoveredIcon); hoveredIcon = null; }
            tooltip?.Hide();
            return;
        }
        if (icon != hoveredIcon)
        {
            if (hoveredIcon != null) spriteHighlight.Hide(hoveredIcon);
            hoveredIcon = icon;
            if (icon != null) spriteHighlight.Show(icon);
        }
        var extra = ResolveQuickToolPreview(Gameplay.ToolTarget.ForItem(item, unpaid), hoveredTarget);
        float scrollDelta = scrollConsumedFrame == Time.frameCount ? 0f : Input.mouseScrollDelta.y;
        var point = PointerPoint(screenPoint);
        var request = new ShopTooltipRequest(
            ShopTooltipTargetKind.Item, shop, tooltip,
            () => tooltip.Show(item, ItemInfoView.Details, point, unpaid, extra.Tooltip, extra.Version, scrollDelta),
            item: item, view: ItemInfoView.Details, unpaid: unpaid, modifiers: ShopItemTooltip.ReadModifiers(false),
            scrollDelta: scrollDelta, screenPoint: point, pointerOffset: visuals.ItemTooltipOffset, followPointer: true,
            extra: extra.Tooltip, extraVersion: extra.Version);
        PresentTooltip(request);
    }

    private IGameItem HoveredItem()
    {
        if (hoverInnerSlot != null && IsCurrentRaycastOwner(hoverPointer, hoverInnerSlot)) return hoverInnerSlot.Item;
        if (hoverSurface == null || hoverPointer == null || !IsCurrentRaycastOwner(hoverPointer, hoverSurface)) return null;
        var view = GetView(hoverSurface.Area);
        var cell = CellAt(view, hoverPointer.position, hoverPointer.enterEventCamera);
        return view.Grid.GetItem(cell.x, cell.y);
    }

    private static bool IsCurrentRaycastOwner<T>(PointerEventData pointer, T owner) where T : Component
    {
        if (owner == null || pointer == null) return false;
        var hit = pointer.pointerCurrentRaycast.gameObject;
        return hit != null && ReferenceEquals(hit.GetComponentInParent<T>(), owner);
    }

    private void DrawItemHover()
    {
        UpdateLongPress();
        DrawQuickToolCursor();
        if (CoordinatorEditor?.IsPicking == true)
        {
            var candidate = hoverTravel && travelPointer != null && IsCurrentRaycastOwner(travelPointer, hoverTravel) &&
                hoverTravel.Owner.TryHoveredIcon(hoverTravel,travelPointer,out var outside,out _)
                ? outside : HoveredItem();
            if (CoordinatorEditor.TryPickHint(candidate,out var hint))
            {
                if (hoveredIcon) { spriteHighlight.Hide(hoveredIcon); hoveredIcon = null; }
                tooltip.ShowHint(hint,PointerPoint(Input.mousePosition),visuals.ItemTooltipOffset);
                return;
            }
        }
        if (hoverTravel && travelPointer != null && !travelPointer.dragging && !Windows.IsOpen(ShopWindows.ItemMenu) &&
            IsCurrentRaycastOwner(travelPointer, hoverTravel))
        {
            if (hoverTravel.Owner.TryHoveredIcon(hoverTravel, travelPointer, out var travelItem, out var travelIcon))
                ShowItemHover(travelItem, travelIcon, travelPointer.position, false);
            else ShowEmptyQuickToolHover(travelPointer.position);
            return;
        }
        if (slotPutHint != null && (moving || dragInventory != null))
        {
            if (hoveredIcon != null) { spriteHighlight.Hide(hoveredIcon); hoveredIcon = null; }
            var offset = visuals.DragTooltipOffset + Vector2.right * (singleSpan.x * visuals.CellSize / 2);
            tooltip.ShowHint(slotPutHint, PointerPoint(Input.mousePosition), offset);
            return;
        }
        if (moving || dragInventory != null)
        {
            if (TryGetDragPreviewTooltip(out var dragInfo, out int dragVersion))
            {
                if (hoveredIcon != null) { spriteHighlight.Hide(hoveredIcon); hoveredIcon = null; }
                var offset = visuals.DragTooltipOffset + Vector2.right * (singleSpan.x * visuals.CellSize / 2);
                tooltip.ShowInfo(dragInfo, PointerPoint(Input.mousePosition), offset, dragVersion);
                return;
            }
            if (dragInventory != null) { HideItemHover(); return; }
        }
        if (fixtureHint != null && hoverInnerSlot == null && hoverSurface == null && !moving && !banding)
        {
            SetCurrentHoveredItem(null);
            var controlId = fixtureHint.ResolveControlId();
            var control = ResolveQuickToolPreview(Gameplay.ToolTarget.ForControl(fixtureHint.ControlKey));
            if (!control.Tooltip.IsEmpty)
            {
                if (hoveredIcon != null) { spriteHighlight.Hide(hoveredIcon); hoveredIcon = null; }
                var point = PointerPoint(Input.mousePosition);
                float scrollDelta = scrollConsumedFrame == Time.frameCount ? 0f : Input.mouseScrollDelta.y;
                var request = new ShopTooltipRequest(
                    ShopTooltipTargetKind.Control, shop, tooltip,
                    () => tooltip.ShowInfo(control.Tooltip, point, visuals.ItemTooltipOffset, control.Version, scrollDelta),
                    controlId: controlId, modifiers: ShopItemTooltip.ReadModifiers(false), scrollDelta: scrollDelta,
                    screenPoint: point, pointerOffset: visuals.ItemTooltipOffset, followPointer: true,
                    extra: control.Tooltip, extraVersion: control.Version);
                PresentTooltip(request);
                return;
            }
            DrawFixtureHint();
            return;
        }
        if (!string.IsNullOrEmpty(hoverControlHint) && hoverInnerSlot == null && hoverSurface == null && !moving && !banding)
        {
            SetCurrentHoveredItem(null);
            if (hoveredIcon != null) { spriteHighlight.Hide(hoveredIcon); hoveredIcon = null; }
            var point = PointerPoint(Input.mousePosition);
            float scrollDelta = scrollConsumedFrame == Time.frameCount ? 0f : Input.mouseScrollDelta.y;
            string hint = hoverControlHint;
            var request = new ShopTooltipRequest(
                ShopTooltipTargetKind.Control, shop, tooltip,
                () => tooltip.ShowControlHint(hint),
                plainHint: hint, modifiers: ShopItemTooltip.ReadModifiers(false), scrollDelta: scrollDelta,
                screenPoint: point, pointerOffset: visuals.ItemTooltipOffset, followPointer: false);
            PresentTooltip(request);
            return;
        }
        if (hoverInnerSlot != null && hoverPointer != null && !hoverPointer.dragging && !moving && !banding &&
            IsCurrentRaycastOwner(hoverPointer, hoverInnerSlot))
        {
            if (hoverInnerSlot.Item?.Lifecycle == ItemLifecycle.Alive)
            {
                var innerTarget = openInventories.TryGetValue(hoverInnerSlot.Target.Item, out var inv)
                    ? new ShopWindowTarget(hoverInnerSlot.Target, inv.Storage, hoverInnerSlot.MainIndex, hoverInnerSlot.Item)
                    : hoverInnerSlot.Target;
                ShowItemHover(hoverInnerSlot.Item, hoverInnerSlot.Icon, hoverPointer.position,
                    shop.IsCustomerStock(hoverInnerSlot.Target.Root), innerTarget);
                return;
            }
            ShowEmptyQuickToolHover(hoverPointer.position);
            return;
        }
        if (hoverSurface != null && !moving && !banding && hoverPointer != null && !hoverPointer.dragging &&
            IsCurrentRaycastOwner(hoverPointer, hoverSurface))
        {
            var view = GetView(hoverSurface.Area);
            var point = hoverPointer.position;
            var cell = CellAt(view, point, hoverPointer.enterEventCamera);
            var item = view.Grid.GetItem(cell.x, cell.y);
            if (item?.Lifecycle == ItemLifecycle.Alive && view.ItemImages.TryGetValue(item, out var icon))
            {
                ShowItemHover(item, icon, point, shop.IsCustomerStock(item), new ShopWindowTarget(hoverSurface.Area, item));
                return;
            }
            ShowEmptyQuickToolHover(point);
            return;
        }
        if (counterConversation?.CustomerHovered == true && shop.CurrentVisit is { } hoveredVisit && !moving && !banding)
        {
            var modifiers = ShopItemTooltip.ReadModifiers(false);
            var customerInfo = CustomerTooltipBlocks.Build(shop, hoveredVisit, visuals.CustomerTooltipBlocks, modifiers);
            if (!customerInfo.IsEmpty)
            {
                if (hoveredIcon != null) { spriteHighlight.Hide(hoveredIcon); hoveredIcon = null; }
                var point = PointerPoint(Input.mousePosition);
                int version = Time.frameCount;
                float scrollDelta = scrollConsumedFrame == Time.frameCount ? 0f : Input.mouseScrollDelta.y;
                var request = new ShopTooltipRequest(
                    ShopTooltipTargetKind.Customer, shop, tooltip,
                    () => tooltip.ShowInfo(customerInfo, point, visuals.ItemTooltipOffset, version, scrollDelta),
                    visit: hoveredVisit, modifiers: modifiers, scrollDelta: scrollDelta, screenPoint: point,
                    pointerOffset: visuals.ItemTooltipOffset, followPointer: true, extra: customerInfo, extraVersion: version);
                PresentTooltip(request);
                return;
            }
        }
        if (!moving && !banding && !IsPointerOccludedByUi(Input.mousePosition))
        {
            ShowEmptyQuickToolHover(Input.mousePosition);
            return;
        }
        HideItemHover();
    }

    private void ShowEmptyQuickToolHover(Vector2 screenPoint)
    {
        SetCurrentHoveredItem(null);
        var empty = ResolveQuickToolPreview(Gameplay.ToolTarget.Empty);
        if (empty.Tooltip.IsEmpty) { HideItemHover(); return; }
        if (hoveredIcon != null) { spriteHighlight.Hide(hoveredIcon); hoveredIcon = null; }
        lastHoverInteractionItem = null;
        hoverInteractionBlocked = false;
        var point = PointerPoint(screenPoint);
        float scrollDelta = scrollConsumedFrame == Time.frameCount ? 0f : Input.mouseScrollDelta.y;
        var request = new ShopTooltipRequest(
            ShopTooltipTargetKind.Control, shop, tooltip,
            () => tooltip.ShowInfo(empty.Tooltip, point, visuals.ItemTooltipOffset, empty.Version, scrollDelta),
            modifiers: ShopItemTooltip.ReadModifiers(false), scrollDelta: scrollDelta,
            screenPoint: point, pointerOffset: visuals.ItemTooltipOffset, followPointer: true,
            extra: empty.Tooltip, extraVersion: empty.Version);
        PresentTooltip(request);
    }

    public void ScrollItemHover(float delta)
    {
        if (scrollConsumedFrame != Time.frameCount) tooltip?.Scroll(delta);
    }
    internal RectTransform SelectionOutline => selectionBand;
    private ShopArea groupArea;
    private Vector2Int grab;
    private bool moving, banding;
    private ShopFormation formation;
    private Vector2 dragCellOffset;
    private (ShopArea Area, Vector2Int Cell)? preview;
    private RectInt lastBand;
    private ShopFixtureDrop previewFixture;
    private bool previewPrecise;
    private PointerEventData dragPointer;
    private int previewSourceVersion, previewDestinationVersion;
    private ItemComponents previewTarget;
    private int targetVersion;
    private ItemPossession targetOwner;
    private bool TargetChanged => previewTarget != null &&
        (previewTarget.InformationVersion != targetVersion || previewTarget.Possession != targetOwner);
    private void WatchDropTarget(IGameItem item)
    {
        previewTarget = item.Components;
        targetVersion = previewTarget.InformationVersion;
        targetOwner = previewTarget.Possession;
    }
    private static bool PreciseModifier() => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
    private readonly List<Image> placementCells = new();

    private void PreparePointerViews()
    {
        pointerCanvas = visuals.OverlayCanvas != null ? visuals.OverlayCanvas : visuals.Canvas;
        pointerLayer = WindowUI.Stretch(pointerCanvas.transform, "Shop pointer effects");
        tooltip = new ShopItemTooltip(pointerLayer, visuals, shop.Player.HeldItems, shop);
        foreach (var hint in visuals.Hints) hint.Hover = HoverFixture;
        selectionBand = CreateSelectionBand(pointerLayer);
        selectionBand.gameObject.SetActive(false);
        dragGhost = new GameObject("Dragged shop items", typeof(RectTransform)).GetComponent<RectTransform>();
        dragGhost.SetParent(pointerLayer, false);
        dragGhost.sizeDelta = Vector2.zero;
        var ghostGroup = dragGhost.gameObject.AddComponent<CanvasGroup>();
        ghostGroup.alpha = visuals.DragOpacity; ghostGroup.blocksRaycasts = false;
        dragGhost.gameObject.SetActive(false);
        quickToolCursor = CreateGraphic(pointerLayer, "Quick tool cursor");
        quickToolCursor.preserveAspect = true;
        quickToolCursor.rectTransform.pivot = new Vector2(0, 1);
        quickToolCursor.rectTransform.sizeDelta = new Vector2(24, 24);
        quickToolCursor.gameObject.SetActive(false);
    }

    private Image quickToolCursor;

    internal bool SetQuickTool(ShopWindowTarget target, bool sticky)
    {
        ClearQuickTool();
        if (!shop.CanSelectTool(target)) return false;
        quickTool = target;
        quickToolSticky = sticky;
        var selectionSound = target.Item.TryGet<Gameplay.IItemInteractionSounds>(out var sounds) ? sounds.Select : null;
        if (selectionSound is { } clip) Audio.Channel<Audio.EffectsChannel>().Play(clip);
        else PlayHandling(target.Item, true);
        target.WatchPath(InvalidateToolTargets, true);
        InvalidateToolTargets();
        if (quickToolCursor != null)
        {
            if (sticky)
            {
                quickToolCursor.sprite = visuals.SpriteFor(target.Item);
                var grid = target.Item.Shape.Grid;
                quickToolCursor.rectTransform.sizeDelta = new Vector2(Mathf.Clamp(grid.Width * 12, 16, 36), Mathf.Clamp(grid.Height * 12, 16, 36));
                itemLayers?.Show(quickToolCursor, target.Item);
            }
            else
            {
                itemLayers?.Show(quickToolCursor, null);
                quickToolCursor.gameObject.SetActive(false);
            }
        }
        return true;
    }

    internal bool ClearQuickTool()
    {
        if (quickTool == null) return false;
        quickTool.WatchPath(InvalidateToolTargets, false);
        ReleaseToolTargets();
        quickTool = null;
        quickToolSticky = false;
        if (quickToolCursor != null)
        {
            itemLayers?.Show(quickToolCursor, null);
            quickToolCursor.gameObject.SetActive(false);
        }
        return true;
    }

    private void DrawQuickToolCursor()
    {
        if (quickTool == null) return;
        UpdateToolTargets();
        if (quickTool == null) return;
        if (quickToolCursor == null) return;
        bool visible = quickToolSticky && !moving && dragInventory == null && !banding && !Windows.IsOpen(ShopWindows.ItemMenu);
        quickToolCursor.gameObject.SetActive(visible);
        if (!visible) return;
        quickToolCursor.rectTransform.anchoredPosition = PointerPoint(Input.mousePosition) + new Vector2(12, -12);
        quickToolCursor.transform.SetAsLastSibling();
    }

    internal static RectTransform CreateSelectionBand(RectTransform parent)
    {
        var band = new GameObject("Item selection box", typeof(RectTransform)).GetComponent<RectTransform>();
        band.SetParent(parent, false);
        Edge("Top", Vector2.up, Vector2.one, Vector2.up, Vector2.up);
        Edge("Bottom", Vector2.zero, Vector2.right, Vector2.zero, Vector2.up);
        Edge("Left", Vector2.zero, Vector2.up, Vector2.zero, Vector2.right);
        Edge("Right", Vector2.right, Vector2.one, Vector2.right, Vector2.right);
        return band;
        void Edge(string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 size)
        {
            var edge = CreateGraphic(band, name);
            edge.color = new Color32(213, 210, 184, 255);
            var rect = edge.rectTransform;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.sizeDelta = size;
            rect.anchoredPosition = Vector2.zero;
        }
    }

    private IGameItem handledItem;
    private void BeginHandling(IGameItem item)
    {
        handledItem = item;
        PlayHandling(item, true);
    }
    private void EndHandling()
    {
        var item = handledItem;
        handledItem = null;
        PlayHandling(item, false);
    }
    internal void PlayHandling(IGameItem item, bool pickup)
    {
        if (item?.Lifecycle != ItemLifecycle.Alive || !item.TryGet<Gameplay.IItemHandlingSound>(out var sound)) return;
        var playback = Audio.Channel<Audio.EffectsChannel>().Play(pickup ? sound.PickUp : sound.PutDown);
        if (playback != null) playback.Gain = visuals.GetEffectsVolume?.Invoke() ?? 1;
    }

    internal void BeginGridPointerDown(ShopArea area, PointerEventData pointer)
    {
        if (pointer.button != PointerEventData.InputButton.Left || moving || dragInventory != null || quickTool != null) return;
        var view = GetView(area);
        var cell = CellAt(view, pointer.pressPosition, pointer.pressEventCamera);
        if ((uint)cell.x >= (uint)view.Grid.Width || (uint)cell.y >= (uint)view.Grid.Height) return;
        var item = view.Grid.GetItem(cell.x, cell.y);
        if (item == null) { ClearLongPress(); return; }
        var target = new ShopWindowTarget(area, item);
        if (shop.DispatchItemInput(target, new Gameplay.ItemInputEvent(item, Gameplay.ItemInputKind.PointerDown,
            pointerButton: 0, screenX: pointer.pressPosition.x, screenY: pointer.pressPosition.y,
            shift: ModifierShift, control: ModifierCtrl, alt: ModifierAlt,
            target: Gameplay.ToolTarget.ForItem(item, shop.IsCustomerStock(item)))) == Gameplay.ItemInputResult.Block)
        {
            longPressConsumed = true;
            return;
        }
        BeginLongPress(target, pointer.pressPosition);
    }

    internal void BeginPointerDrag(ShopArea area, PointerEventData pointer)
    {
        if (pointer.button != PointerEventData.InputButton.Left) return;
        if (visuals.QuickMove?.Invoke() != null) return;
        ClearLongPress();
        ReleaseLayoutPreview();
        ClearInventorySelection();
        pointer.eligibleForClick = false;
        var view = GetView(area);
        grab = CellAt(view, pointer.pressPosition, pointer.pressEventCamera);
        var item = view.Grid.GetItem(grab.x, grab.y);
        if (item == null)
        {
            ClearGroup();
            groupArea = area;
            banding = true;
            lastBand = default;
            selectionBand.gameObject.SetActive(true);
            selectionBand.SetAsLastSibling();
        }
        else
        {
            var target = new ShopWindowTarget(area, item);
            if (DispatchPointerInteraction(target, Gameplay.ItemInteractionKind.DragBegin,
                Gameplay.ToolTarget.ForItem(item, shop.IsCustomerStock(item)), 0, 1, pointer.pressPosition,
                !shop.CanInteractWith(target)) != Gameplay.ItemInteractionResult.Pass) return;
            if (area != groupArea || !group.Contains(item))
            {
                ClearGroup();
                groupArea = area;
                group.Add(item); SelectionChanged?.Invoke();
            }
            BeginMove(view, PointerPoint(pointer.pressPosition), pointer.pressEventCamera);
            if (moving) BeginHandling(item);
        }
        dragPointer = moving ? pointer : null;
        UpdatePointerDrag(pointer);
    }

    internal bool PickShopItem(ShopWindowTarget hit)
    {
        if (hit != null && shop.PickClicked(hit)) return true;
        var toolTarget = quickTool;
        if (toolTarget == null) return false;
        bool sticky = quickToolSticky;
        bool self = ReferenceEquals(toolTarget.Item, hit?.Item);
        var targetInfo = hit == null ? Gameplay.ToolTarget.Empty : Gameplay.ToolTarget.ForItem(hit.Item, shop.IsCustomerStock(hit.Item));
        var dispatch = DispatchPointerInteraction(toolTarget, Gameplay.ItemInteractionKind.EquipUse, targetInfo, 0, 1, Input.mousePosition);
        if (dispatch != Gameplay.ItemInteractionResult.Pass)
        {
            bool handled = dispatch == Gameplay.ItemInteractionResult.Handled;
            FinishQuickToolUse(toolTarget, sticky, handled, !self && handled && OpensToolView(toolTarget.Item));
            return true;
        }
        if (self && !toolTarget.Item.TryGet<Gameplay.IPlayerItemUse>(out _) &&
            !toolTarget.Item.TryGet<Machines.IManualMachineAction>(out _)) return true;
        bool opensWindow = false;
        bool used = self ? shop.TryActivate(toolTarget)
            : hit != null ? shop.TryUseOn(toolTarget, hit, out opensWindow)
            : shop.TryUseTool(toolTarget, Gameplay.ToolTarget.Empty, out opensWindow);
        FinishQuickToolUse(toolTarget, sticky, used, !self && (opensWindow || OpensToolView(toolTarget.Item)));
        return true;
    }

    internal bool TryUseQuickToolControl(string controlKey, ShopWindowTarget fallbackItem = null)
    {
        var toolTarget = quickTool;
        if (toolTarget == null) return false;
        bool sticky = quickToolSticky;
        var controlTarget = Gameplay.ToolTarget.ForControl(controlKey);
        var dispatch = DispatchPointerInteraction(toolTarget, Gameplay.ItemInteractionKind.EquipUse, controlTarget, 0, 1, Input.mousePosition);
        if (dispatch != Gameplay.ItemInteractionResult.Pass)
        {
            bool handled = dispatch == Gameplay.ItemInteractionResult.Handled;
            FinishQuickToolUse(toolTarget, sticky, handled, handled && OpensToolView(toolTarget.Item));
            return true;
        }
        bool used = shop.TryUseTool(toolTarget, controlTarget, out bool opensWindow);
        if (!used && !toolTarget.Item.TryGet<Gameplay.IEquippable>(out _) && fallbackItem != null)
            return PickShopItem(fallbackItem);
        FinishQuickToolUse(toolTarget, sticky, used, opensWindow || OpensToolView(toolTarget.Item));
        return true;
    }

    internal bool PickEmptyBackground(Vector2 screenPoint)
    {
        if (quickTool == null || IsPointerOccludedByUi(screenPoint)) return false;
        return PickShopItem(null);
    }

    private void FinishQuickToolUse(ShopWindowTarget toolTarget, bool sticky, bool used, bool openToolWindow)
    {
        if (!sticky || !shop.CanSelectTool(toolTarget)) ClearQuickTool();
        else if (used) InvalidateToolTargets();
        if (used)
        {
            RefreshAfterInventoryAction();
            if (openToolWindow && toolTarget.Item.Lifecycle == ItemLifecycle.Alive)
                PresentInspection(toolTarget);
        }
    }

    internal ShopWindowTarget ResolveInnerTarget(ShopInnerSlot slot) =>
        slot.Item != null && openInventories.TryGetValue(slot.Target.Item, out var window)
            ? new ShopWindowTarget(slot.Target, window.Storage, slot.MainIndex, slot.Item) : null;

    internal bool PickInner(ShopInnerSlot cell) => PickShopItem(ResolveInnerTarget(cell));

    internal void DoubleClickItem(ShopWindowTarget target, RectTransform anchor, Vector2? screenPoint = null)
    {
        var item = target.Item;
        if (DispatchPointerInteraction(target, Gameplay.ItemInteractionKind.DoubleClick,
            Gameplay.ToolTarget.ForItem(item, shop.IsCustomerStock(target.Root)),
            0, 2, screenPoint ?? Input.mousePosition, !shop.CanInteractWith(target)) != Gameplay.ItemInteractionResult.Pass) return;
        if (item.TryGet<IItemWindow>(out var window) && window is ITargetToolWindow && SetQuickTool(target, sticky: false)) return;
        if (ToggleItemWindow(target, anchor, screenPoint)) return;
        if ((item.TryGet<Gameplay.IItemTargetTool>(out _) || item.TryGet<Gameplay.IEquippable>(out _)) &&
            !item.TryGet<Gameplay.IPlayerItemUse>(out _) && !item.TryGet<Machines.IManualMachineAction>(out _))
        {
            SetQuickTool(target, sticky: false);
            return;
        }
        if (shop.TryActivate(target))
        {
            RefreshItems(GetView(target.Area));
            UpdateInventories();
            RefreshSidearm();
        }
    }

    internal void ClickGrid(ShopArea area, PointerEventData pointer)
    {
        if (moving || dragInventory != null) return;
        var view = GetView(area);
        var cell = CellAt(view, pointer.position, pointer.pressEventCamera);
        if ((uint)cell.x >= (uint)view.Grid.Width || (uint)cell.y >= (uint)view.Grid.Height) return;
        if (pointer.button == PointerEventData.InputButton.Right)
        {
            if (CancelSecondaryAction()) return;
            var target = view.Grid.GetItem(cell.x, cell.y);
            if (target != null) ShowItemMenu(new ShopWindowTarget(area,target), pointer.position,
                view.ItemImages.TryGetValue(target,out var image) ? image.rectTransform : null);
            else ShowOrganization(view.Grid,view.Grid.Grid,pointer.position,() => shop.CanOrganize(area));
            return;
        }
        if (pointer.button != PointerEventData.InputButton.Left) return;
        if (ConsumeLongPressTrigger()) return;
        var clicked = view.Grid.GetItem(cell.x, cell.y);
        if (PickShopItem(clicked != null ? new ShopWindowTarget(area, clicked) : null)) return;
        if (clicked != null && QuickTransfer(new InventorySurface(shop,area), clicked)) return;
        bool activate = pointer.clickCount >= 2 && clicked != null && ReferenceEquals(clicked,lastClickedItem);
        lastClickedItem = activate ? null : clicked;
        if (activate)
        {
            DoubleClickItem(new ShopWindowTarget(area, clicked), view.ItemImages.TryGetValue(clicked, out var icon) ? icon.rectTransform : null, pointer.position);
            return;
        }
        if (clicked != null && DispatchPointerInteraction(new ShopWindowTarget(area, clicked),
            Gameplay.ItemInteractionKind.Click, Gameplay.ToolTarget.ForItem(clicked, shop.IsCustomerStock(clicked)),
            0, pointer.clickCount, pointer.position, !shop.CanInteractWith(new ShopWindowTarget(area, clicked))) != Gameplay.ItemInteractionResult.Pass)
            return;
        EventSystem.current.SetSelectedGameObject(view.Cells[cell.x, cell.y].gameObject, pointer);
        ClearGroup();
    }

    internal void UpdatePointerDrag(PointerEventData pointer)
    {
        if (pointer.button != PointerEventData.InputButton.Left) return;
        if (banding) UpdateBand(pointer);
        if (!moving) return;
        dragGhost.anchoredPosition = PointerPoint(pointer.position);
        if (pointer.pointerCurrentRaycast.gameObject?.GetComponentInParent<ShopInnerSlot>() != null)
        {
            PreviewInventoryDrag(pointer);
            return;
        }
        if (lastInnerPreview != null) ClearPlacementPreview();
        var next = DropCell(pointer);
        var fixture = pointer.pointerCurrentRaycast.gameObject?.GetComponentInParent<ShopFixtureDrop>();
        bool precise = next.HasValue && (formation.Changed || group.Count == 1 || groupArea == next.Value.Area || PreciseModifier());
        int sourceVersion = GetView(groupArea).Grid.PlacementVersion;
        int destinationVersion = next.HasValue ? GetView(next.Value.Area).Grid.PlacementVersion : -1;
        var offset = next.HasValue ? PlacementOffset(GetView(next.Value.Area), next.Value.Cell, grab, pointer) : default;
        if (previewDelta == offset && preview == next && previewFixture == fixture && precise == previewPrecise &&
            previewSourceVersion == sourceVersion && previewDestinationVersion == destinationVersion &&
            previewPolicyVersion == shop.PlacementPolicyVersion && !TargetChanged) return;
        previewPolicyVersion = shop.PlacementPolicyVersion;
        previewSourceVersion = sourceVersion;
        previewDestinationVersion = destinationVersion;
        ClearPlacementPreview();
        previewDelta = offset;
        preview = next;
        previewFixture = fixture;
        previewPrecise = precise;
        if (!next.HasValue) return;
        var destination = next.Value.Area;
        var view = GetView(destination);
        var target = view.Grid.GetItem(next.Value.Cell.x, next.Value.Cell.y);
        if (target != null && !group.Contains(target))
        {
            WatchDropTarget(target);
            int origin = view.Grid.Position(target).OriginIndex;
            PaintShape(view, target, origin % view.Grid.Width, origin / view.Grid.Width,
                shop.MayInteract(groupArea, group, destination, target));
        }
        else if (!formation.Changed && !PreciseModifier() && shop.UsesLayout(new InventorySurface(shop,groupArea),new InventorySurface(shop,destination)))
        {
            var to=new InventorySurface(shop,destination);
            PaintSuggested(to,LayoutPreview(new InventorySurface(shop,groupArea),to,group));
        }
        else if (precise)
        {
            PaintDestination(view, offset, destination);
        }
        else
        {
            bool accepts = false;
            var source = GetView(groupArea).Grid;
            foreach (var item in group)
            {
                if (!source.Contains(item)) continue;
                int cell = source.Position(item).MainIndex;
                if (shop.CanStow(groupArea, cell % source.Width, cell / source.Width, destination)) { accepts = true; break; }
            }
            for (int y = 0; y < view.Grid.Height; y++)
                for (int x = 0; x < view.Grid.Width; x++) PaintCell(view, x, y, accepts && view.Grid.GetItem(x,y) == null);
        }
    }

    internal void EndPointerDrag(PointerEventData pointer)
    {
        if (pointer.button != PointerEventData.InputButton.Left) return;
        if (banding)
        {
            UpdateBand(pointer);
            banding = false;
            selectionBand.gameObject.SetActive(false);
            return;
        }
        if (!moving) return;
        dragGhost.gameObject.SetActive(false);
        foreach (var ghost in ghostImages) itemLayers.Show(ghost, null);
        moving = false;
        dragPointer = null;
        var old = GetView(groupArea);
        ClearPlacementPreview();
        SetSelectionCells(old, false);
        ShowOriginals(old, true);
        var travelTarget = pointer.pointerCurrentRaycast.gameObject?.GetComponentInParent<OutingGridInput>();
        if (travelTarget != null)
        {
            try { travelTarget.Owner.DropFrom(new InventorySurface(shop,groupArea),group,formation,grab,travelTarget,pointer); }
            finally { EndHandling(); ClearGroup(); RefreshAfterInventoryAction(); }
            return;
        }
        var drop = DropCell(pointer);
        var dropSlot = pointer.pointerCurrentRaycast.gameObject?.GetComponentInParent<ShopInnerSlot>();
        var dropFixture = pointer.pointerCurrentRaycast.gameObject?.GetComponentInParent<ShopFixtureDrop>();
        if (group.Count == 1 && old.Grid.GetItem(grab.x, grab.y) is IGameItem draggedSingle && group.Contains(draggedSingle))
        {
            var draggedSource = new ShopWindowTarget(groupArea, draggedSingle);
            var endTarget = Gameplay.ToolTarget.Empty;
            if (drop.HasValue && GetView(drop.Value.Area).Grid.GetItem(drop.Value.Cell.x, drop.Value.Cell.y) is { } cellOcc && !ReferenceEquals(cellOcc, draggedSingle))
                endTarget = Gameplay.ToolTarget.ForItem(cellOcc, shop.IsCustomerStock(cellOcc));
            else if (dropSlot?.Item != null && !ReferenceEquals(dropSlot.Item, draggedSingle))
                endTarget = Gameplay.ToolTarget.ForItem(dropSlot.Item, shop.IsCustomerStock(dropSlot.Target.Root));
            else if (dropFixture != null)
                endTarget = Gameplay.ToolTarget.ForControl(dropFixture.ControlKey);

            if (DispatchPointerInteraction(draggedSource, Gameplay.ItemInteractionKind.DragEnd, endTarget,
                0, 1, pointer.position, endTarget.IsReadOnly) != Gameplay.ItemInteractionResult.Pass)
            {
                RefreshItems(old);
                UpdateInventories();
                EndHandling();
                ClearGroup();
                return;
            }
        }
        if (drop.HasValue)
        {
            var destination = drop.Value.Area;
            var delta = PlacementOffset(GetView(destination), drop.Value.Cell, grab, pointer);
            var next = GetView(destination);
            try
            {
                bool placed;
                var from=new InventorySurface(shop,groupArea);
                var to=new InventorySurface(shop,destination);
                if (next.Grid.GetItem(drop.Value.Cell.x,drop.Value.Cell.y)==null && !formation.Changed && !PreciseModifier() && shop.UsesLayout(from,to))
                    placed=shop.PlaceSuggested(from, to, group, LayoutPreview(from, to, group))>0;
                else if (group.Count == 1 && old.Grid.GetItem(grab.x, grab.y) is IGameItem item && group.Contains(item))
                {
                    int origin = old.Grid.Position(item).OriginIndex;
                    var interaction = shop.DropOn(groupArea, grab.x, grab.y, destination, drop.Value.Cell.x, drop.Value.Cell.y);
                    bool used = interaction == Gameplay.ItemDropResult.Accept;
                    placed = used;
                    if (interaction == Gameplay.ItemDropResult.Pass)
                    {
                        var projection = formation.Project(item.Shape, origin % old.Grid.Width, origin / old.Grid.Width, delta.x, delta.y);
                        placed = formation.Changed ? shop.TryMoveGroup(groupArea, destination, group, delta.x, delta.y, formation)
                            : shop.TryMove(groupArea, grab.x, grab.y, destination, projection.X, projection.Y);
                    }
                    if (used && OpensToolView(item))
                        PresentInspection(new ShopWindowTarget(groupArea, item));
                }
                else
                {
                    var target = next.Grid.GetItem(drop.Value.Cell.x, drop.Value.Cell.y);
                    placed = false;
                    if (target != null && !group.Contains(target))
                        shop.DropSelection(groupArea, group, destination, drop.Value.Cell.y * next.Grid.Width + drop.Value.Cell.x);
                    else if (groupArea == destination || formation.Changed || PreciseModifier())
                        placed = shop.TryMoveGroup(groupArea, destination, group, delta.x, delta.y, formation);
                    else shop.DropSelection(groupArea, group, destination);
                }
                if (placed) groupArea = destination;
            }
            catch (Exception error) { Debug.LogException(error); }
            RefreshItems(old);
            if (old != next) RefreshItems(next);
            UpdateInventories();
        }
        else if (dropSlot is { } slot &&
            slot.Index >= 0 && shop.CanOpenWindow(slot.Target))
        {
            if (slot.Item == null) PlaceInventorySelection(pointer);
            else if (!TryExchangeAtPointer(pointer))
            {
                var target = new ShopWindowTarget(slot.Target, openInventories[slot.Target.Item].Storage, slot.MainIndex, slot.Item);
                foreach (var item in group)
                {
                    var source = new ShopWindowTarget(groupArea, item);
                    if (shop.DropOn(source, target) == Gameplay.ItemDropResult.Accept && item.Lifecycle == ItemLifecycle.Alive && OpensToolView(item)) PresentInspection(source);
                }
            }
            RefreshItems(old);
            if (groupArea != slot.Area) RefreshItems(GetView(slot.Area));
            UpdateInventories();
        }
        else if (dropFixture is ShopFixtureDrop fixture)
        {
            try
            {
                if (group.Count == 1 && old.Grid.GetItem(grab.x, grab.y) is IGameItem singleItem &&
                    singleItem.TryGet<Gameplay.IEquippable>(out _) &&
                    shop.TryUseTool(new ShopWindowTarget(groupArea, singleItem), Gameplay.ToolTarget.ForControl(fixture.ControlKey), out bool opensWindow))
                {
                    if (opensWindow && singleItem.Lifecycle == ItemLifecycle.Alive)
                        PresentInspection(new ShopWindowTarget(groupArea, singleItem));
                }
                else if (fixture.Facility.FullId == null) shop.DropSelection(groupArea, group, fixture.Area);
                else shop.DropIntoFacility(new InventorySurface(shop, groupArea), group, fixture.Facility);
            }
            finally
            {
                RefreshItems(old);
                if (fixture.Facility.FullId == null) RefreshItems(GetView(fixture.Area));
                else UpdateInventories();
            }
        }
        EndHandling();
        ClearGroup();
    }

    private void UpdateBand(PointerEventData pointer)
    {
        var a = PointerPoint(pointer.pressPosition);
        var b = PointerPoint(pointer.position);
        selectionBand.anchoredPosition = (a + b) * .5f;
        selectionBand.sizeDelta = Vector2.Max(a, b) - Vector2.Min(a, b);

        UpdateBandForArea(groupArea, pointer.pressPosition, pointer.position, pointer.pressEventCamera);
    }

    private void UpdateBandForArea(ShopArea area, Vector2 pressScreen, Vector2 currentScreen, Camera camera)
    {
        var view = GetView(area);
        var start = GridPoint(view, pressScreen, camera);
        var end = GridPoint(view, currentScreen, camera);
        var min = Vector2.Max(Vector2.zero, Vector2.Min(start, end));
        var max = Vector2.Min(new Vector2(view.Grid.Width, view.Grid.Height), Vector2.Max(start, end));
        var low = Vector2Int.FloorToInt(min);
        var bounds = max.x > min.x && max.y > min.y ? new RectInt(low, Vector2Int.CeilToInt(max) - low) : default;
        bool checkOcclusion = openInventories.Count > 0 && EventSystem.current != null;
        if (!checkOcclusion && bounds.Equals(lastBand)) return;
        lastBand = bounds;
        var screenBand = checkOcclusion ? Rect.MinMaxRect(
            Mathf.Min(pressScreen.x, currentScreen.x), Mathf.Min(pressScreen.y, currentScreen.y),
            Mathf.Max(pressScreen.x, currentScreen.x), Mathf.Max(pressScreen.y, currentScreen.y)) : default;
        SetSelectionCells(view, false);
        group.Clear();
        foreach (var cell in bounds.allPositionsWithin)
        {
            var item = view.Grid.GetItem(cell.x, cell.y);
            if (item == null || InventoryOrganization.IsPinned(item)) continue;
            if (checkOcclusion)
            {
                float x0 = view.Root.rect.xMin + cell.x * visuals.CellSize;
                float y1 = view.Root.rect.yMax - cell.y * visuals.CellSize;
                var c0 = RectTransformUtility.WorldToScreenPoint(camera, view.Root.TransformPoint(new Vector3(x0, y1 - visuals.CellSize)));
                var c1 = RectTransformUtility.WorldToScreenPoint(camera, view.Root.TransformPoint(new Vector3(x0 + visuals.CellSize, y1)));
                var cellScreen = Rect.MinMaxRect(Mathf.Min(c0.x, c1.x), Mathf.Min(c0.y, c1.y), Mathf.Max(c0.x, c1.x), Mathf.Max(c0.y, c1.y));
                if (!TryIntersectBand(screenBand, cellScreen, out var swept) || !IsTopGridAt(area, swept.center)) continue;
            }
            group.Add(item);
        }
        SetSelectionCells(view, true); SelectionChanged?.Invoke();
    }

    private void BeginMove(GridView view, Vector2 press, Camera sourceCamera)
    {
        formation = new ShopFormation(grab.x, grab.y, 0, false, group.Count == 1);
        var corner = view.Root.TransformPoint(new Vector3(view.Root.rect.xMin + grab.x * visuals.CellSize, view.Root.rect.yMax - grab.y * visuals.CellSize));
        dragCellOffset = PointerPoint(RectTransformUtility.WorldToScreenPoint(sourceCamera, corner)) - press;
        SetSelectionCells(view, group.Count > 1);
        int index = 0;
        foreach (var item in group)
        {
            if (!view.ItemImages.TryGetValue(item, out var original)) continue;
            ShowDragImage(index++, original, item, press, sourceCamera);
        }
        for (; index < ghostImages.Count; index++) ghostImages[index].gameObject.SetActive(false);
        ShowOriginals(view, false);
        dragGhost.gameObject.SetActive(true);
        dragGhost.SetAsLastSibling();
        moving = true;
        preview = null;
        previewFixture = null;

    }

    private void ShowDragImage(int index, Image original, IGameItem item, Vector2 press, Camera camera)
    {
        if (formation.Centered) SetSingleSpan(item.Shape);
        if (index == ghostImages.Count) ghostImages.Add(CreateGraphic(dragGhost, "Dragged item"));
        var ghost = ghostImages[index];
        var source = original.rectTransform;
        var rect = ghost.rectTransform;
        Vector2 Project(Vector3 world) => PointerPoint(RectTransformUtility.WorldToScreenPoint(camera,world));
        var center = Project(source.position);
        var width = (Project(source.TransformPoint(Vector3.right * source.rect.width)) - center).magnitude;
        var height = (Project(source.TransformPoint(Vector3.up * source.rect.height)) - center).magnitude;
        rect.anchorMin = rect.anchorMax = new Vector2(.5f,.5f);
        rect.pivot = source.pivot;
        rect.sizeDelta = new Vector2(width,height);
        rect.localRotation = source.localRotation;
        rect.localScale = new Vector3(Mathf.Sign(source.localScale.x),1,1);
        rect.anchoredPosition = center - press;
        ghost.sprite = original.sprite;
        ghost.preserveAspect = original.preserveAspect;
        itemLayers.Show(ghost,item);
        ghost.gameObject.SetActive(true);
    }

    private bool ReadDragOrientation(ISet<IGameItem> items, int x, int y)
    {
        if (!RotateSelection(visuals,items,x,y,ref formation)) return false;
        if (formation.Centered) foreach (var item in items) SetSingleSpan(item.Shape);
        return true;
    }

    internal static bool RotateSelection(ShopViewResources visuals, ISet<IGameItem> items, int x, int y, ref ShopFormation formation)
    {
        if (visuals.ReadDragKeys == null) return false;
        var keys = visuals.ReadDragKeys();
        if (items.Count > 1 && visuals.ReadGroupScrollDelta != null)
        {
            int wheel = visuals.ReadGroupScrollDelta();
            if (wheel != 0)
                keys = (keys.CW || wheel < 0, keys.CCW || wheel > 0, false, keys.Reset);
        }
        if (!keys.CW && !keys.CCW && !keys.Flip && !keys.Reset) return false;
        int turns = formation.Turns + (keys.CW ? 1 : 0) - (keys.CCW ? 1 : 0);
        bool flip = formation.Flip;
        if (keys.Flip)
        {
            foreach (var item in items) if (item.Shape.Flip == null) return false;
            turns = -turns; flip = !flip;
        }
        if (keys.Reset)
        {
            turns = 0; flip = false;
            if (items.Count == 1)
                foreach (var item in items)
                {
                    var s = item.Shape;
                    flip = s.Flip?.Flipped == true;
                    turns = flip ? s.Rotation : -s.Rotation;
                }
        }
        formation = new ShopFormation(x, y, turns, flip, items.Count == 1);
        return true;
    }

    private Vector2Int previewDelta, singleSpan;

    private void SetSingleSpan(IItemShape shape)
    {
        int rotation = (formation.Turns + (formation.Flip ? -shape.Rotation : shape.Rotation)) & 3;
        singleSpan = new Vector2Int(shape.Grid.GetWidth(rotation), shape.Grid.GetHeight(rotation));
    }

    private Vector2 GhostCenterScreen()
    {
        var rect = ghostImages[0].rectTransform;
        return RectTransformUtility.WorldToScreenPoint(pointerCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : pointerCanvas.worldCamera,
            rect.TransformPoint(rect.rect.center));
    }

    internal static Vector2Int CenteredOffset(Vector2 center, Vector2Int span, Vector2Int pivot) =>
        Vector2Int.RoundToInt(center - (Vector2)span * .5f) + new Vector2Int(span.x / 2, span.y / 2) - pivot;

    private Vector2Int PlacementOffset(GridView view, Vector2Int cell, Vector2Int pivot, PointerEventData pointer) =>
        formation.Centered && ghostImages.Count > 0
            ? CenteredOffset(GridPoint(view, GhostCenterScreen(), pointer.enterEventCamera), singleSpan, pivot) : cell - pivot;

    internal static Vector2 CenterDragOffset(Vector2 offset, float speed) =>
        Vector2.Lerp(offset, Vector2.zero, float.IsPositiveInfinity(speed) ? 1f : speed * Time.deltaTime);

    private bool CenterSingleGhost()
    {
        if (formation.Centered && ghostImages.Count != 0)
        {
            var rect = ghostImages[0].rectTransform;
            var previous = rect.anchoredPosition;
            rect.anchoredPosition = CenterDragOffset(previous, visuals.DragSnapSpeed);
            return previous != rect.anchoredPosition;
        }
        return false;
    }
    private void OrientGhost(RectTransform rect, int x, int y, ShapeGrid grid, int rotation, bool flipped)
    {
        if (!formation.Centered)
        {
            // Ghosts are in overlay-canvas units; keep the scale measured from the source canvas.
            float cell = rect.sizeDelta.x / grid.Width;
            rect.anchoredPosition = dragCellOffset + new Vector2(x + grid.GetWidth(rotation) * .5f, -y - grid.GetHeight(rotation) * .5f) * cell;
        }
        rect.localRotation = Quaternion.Euler(0, 0, -90 * rotation);
        rect.localScale = new Vector3(flipped ? -1 : 1, 1, 1);
    }
    private void UpdateDragOrientation()
    {
        bool slid = CenterSingleGhost();
        if (!ReadDragOrientation(group, grab.x, grab.y))
        {
            if (slid) UpdatePointerDrag(dragPointer);
            return;
        }

        var view = GetView(groupArea);
        int i = 0;
        foreach (var item in group)
        {
            if (!view.ItemImages.ContainsKey(item) || !view.Grid.Contains(item)) continue;
            int origin = view.Grid.Position(item).OriginIndex;
            var p = formation.Project(item.Shape, origin % view.Grid.Width, origin / view.Grid.Width);
            var rect = ghostImages[i++].rectTransform;
            OrientGhost(rect, p.X - grab.x, p.Y - grab.y, p.Grid, p.Rotation, p.Flipped);
        }
        ClearPlacementPreview();
        UpdatePointerDrag(dragPointer);
    }

    private void PaintDestination(GridView view, Vector2Int offset, ShopArea destination)
    {
        var source = GetView(groupArea).Grid;
        foreach (var item in group)
        {
            int origin = source.Position(item).OriginIndex;
            var target = formation.Project(item.Shape, origin % source.Width, origin / source.Width, offset.x, offset.y);
            var from = new InventorySurface(shop, groupArea);
            var to = new InventorySurface(shop, destination);
            PaintFootprint(view, target.Grid, target.Rotation, target.X, target.Y, shop.MayTransfer(from, to, item), checkOccupancy: true);
        }
    }

    private void PaintShape(GridView view, IGameItem item, int left, int top, bool valid)
    {
        var shape = item.Shape;
        PaintFootprint(view, shape.Grid, shape.Rotation, left, top, valid);
    }

    private void PaintFootprint(GridView view, ShapeGrid grid, int rotation, int left, int top, bool valid, bool checkOccupancy = false)
    {
        for (int y = 0; y < grid.GetHeight(rotation); y++)
            for (int x = 0; x < grid.GetWidth(rotation); x++)
                if (grid.Contains(x, y, rotation) && (uint)(left+x) < view.Grid.Width && (uint)(top+y) < view.Grid.Height)
                    {
                    var occupant = checkOccupancy ? view.Grid.GetItem(left+x,top+y) : null;
                    PaintCell(view, left+x, top+y, valid && (occupant == null || group.Contains(occupant)));
                }
    }

    private void PaintCell(GridView view, int x, int y, bool valid)
    {
        var image = view.Cells[x, y].image;
        image.enabled = true;
        image.sprite = valid ? visuals.Highlight : visuals.BlockedCell;
        image.color = visuals.CellInk;
        image.SetNativeSize();
        placementCells.Add(image);
    }

    internal void ClearPlacementPreview()
    {
        toolPreviewCache.Invalidate();
        slotPutHint = null;
        watchingPut = false;
        lastPut = default;
        lastInnerPreview = null;
        previewTarget = null;
        targetOwner = null;
        nestedPreviewValid = false;
        foreach (var cell in placementCells) { if (cell == null) continue; cell.color = Color.white; cell.enabled = false; }
        if (placementCells.Count != 0 && moving && group.Count > 1) SetSelectionCells(GetView(groupArea), true);
        placementCells.Clear();
        preview = null;
        previewFixture = null;
    }

    private void ShowOriginals(GridView view, bool visible)
    {
        foreach (var item in group)
            if (view.ItemImages.TryGetValue(item, out var image)) image.gameObject.SetActive(visible);
    }

    private readonly List<Vector2Int> highlightedCells = new();
    private GridView highlightedView;

    private void ClearHighlightedCells()
    {
        if (highlightedView == null) { highlightedCells.Clear(); return; }
        int width = highlightedView.Cells.GetLength(0), height = highlightedView.Cells.GetLength(1);
        for (int i = 0; i < highlightedCells.Count; i++)
        {
            var cell = highlightedCells[i];
            if ((uint)cell.x >= (uint)width || (uint)cell.y >= (uint)height) continue;
            var image = highlightedView.Cells[cell.x, cell.y].image;
            if (image == null || placementCells.Contains(image)) continue;
            image.sprite = visuals.Highlight;
            image.color = visuals.CellInk;
            image.enabled = false;
        }
        highlightedCells.Clear();
        highlightedView = null;
    }

    private void SetSelectionCells(GridView view, bool highlighted)
    {
        ClearHighlightedCells();
        if (!highlighted) return;
        highlightedView = view;
        foreach (var item in group)
        {
            if (!view.Grid.Contains(item)) continue;
            int origin = view.Grid.Position(item).OriginIndex;
            var shape = item.Shape;
            int width = shape.Grid.GetWidth(shape.Rotation), height = shape.Grid.GetHeight(shape.Rotation);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    if (!shape.Grid.Contains(x, y, shape.Rotation)) continue;
                    int cx = origin % view.Grid.Width + x, cy = origin / view.Grid.Width + y;
                    var image = view.Cells[cx, cy].image;
                    image.sprite = visuals.SelectionCell;
                    image.color = visuals.CellInk;
                    image.enabled = true;
                    highlightedCells.Add(new Vector2Int(cx, cy));
                }
        }
    }

    private void ClearGroup()
    {
        ReleaseLayoutPreview();
        ClearPlacementPreview();
        ClearHighlightedCells();
        if (group.Count != 0)
        {
            var view = GetView(groupArea);
            ShowOriginals(view, true);
            group.Clear(); SelectionChanged?.Invoke();
        }
        moving = banding = false;
        ClearOutsideBand();
        dragPointer = null;
        if (dragGhost != null)
        {
            foreach (var ghost in ghostImages) itemLayers.Show(ghost, null);
            dragGhost.gameObject.SetActive(false);
        }
        if (selectionBand != null) selectionBand.gameObject.SetActive(false);
    }

    private (ShopArea Area, Vector2Int Cell)? DropCell(PointerEventData pointer)
    {
        var hit = pointer.pointerCurrentRaycast.gameObject;
        var surface = hit != null ? hit.GetComponentInParent<ShopGridPointer>() : null;
        if (surface == null) return null;
        var view = GetView(surface.Area);
        var cell = CellAt(view, pointer.position, pointer.enterEventCamera);
        if ((uint)cell.x >= view.Grid.Width || (uint)cell.y >= view.Grid.Height) return null;
        return (surface.Area, cell);
    }

    private Vector2Int CellAt(GridView view, Vector2 position, Camera camera)
        => Vector2Int.FloorToInt(GridPoint(view, position, camera));

    private Vector2 GridPoint(GridView view, Vector2 position, Camera camera)
    {
        var local = LocalPoint(view.Root, position, camera);
        return new Vector2(local.x - view.Root.rect.xMin, view.Root.rect.yMax - local.y) / visuals.CellSize;
    }

    private Vector2 PointerPoint(Vector2 screenPoint) => LocalPoint(pointerLayer, screenPoint,
        pointerCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : pointerCanvas.worldCamera);

    private static Vector2 LocalPoint(RectTransform rect, Vector2 screenPoint, Camera camera)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screenPoint, camera, out var local);
        return local;
    }

    private static Image CreateGraphic(RectTransform parent, string name)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.rectTransform.SetParent(parent, false);
        image.raycastTarget = false;
        return image;
    }
}

internal sealed class ShopGridPointer : MonoBehaviour, IPointerDownHandler, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler,
    IPointerEnterHandler, IPointerExitHandler, IScrollHandler
{
    private UnityShopScene owner;
    internal ShopArea Area { get; private set; }

    internal void Bind(UnityShopScene scene, ShopArea area) { owner = scene; Area = area; }
    public void OnPointerDown(PointerEventData data) => owner.BeginGridPointerDown(Area, data);
    public void OnPointerEnter(PointerEventData data) => owner.EnterGrid(this, data);
    public void OnPointerExit(PointerEventData data) => owner.LeaveGrid(this);
    public void OnScroll(PointerEventData data) => owner.ScrollItemHover(data.scrollDelta.y);
    private void OnDisable() => owner?.LeaveGrid(this);
    public void OnPointerClick(PointerEventData eventData) => owner.ClickGrid(Area, eventData);
    public void OnBeginDrag(PointerEventData eventData) => owner.BeginPointerDrag(Area, eventData);
    public void OnDrag(PointerEventData eventData) => owner.UpdatePointerDrag(eventData);
    public void OnEndDrag(PointerEventData eventData) => owner.EndPointerDrag(eventData);
}
