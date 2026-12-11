using ProbablyOverhaul.NewGame;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public partial class UnityShopScene
{
    private sealed class ToolCandidate
    {
        internal readonly Image Icon;
        internal readonly ShopWindowTarget Target;
        internal readonly ShopWindowTarget Parent;
        internal int Slot { get; }
        internal Image Mark;
        internal bool Allowed { get; set; }
        internal int Seen { get; set; }
        private readonly UnityShopScene scene;
        private readonly System.IDisposable ownership;
        private bool held;
        private int queued;

        internal ToolCandidate(UnityShopScene scene, Image icon, ShopWindowTarget target, ShopWindowTarget parent, int slot)
        {
            this.scene = scene;
            Icon = icon; Target = target; Parent = parent; Slot = slot;
            Target.Item.Components.InformationChanged += Changed;
            held = scene.shop.Player.HeldItems.Contains(target.Item);
            ownership = scene.shop.Player.HeldItems.Observe(target.Item, OnOwnership);
        }

        private void OnOwnership(bool nowHeld)
        {
            if (held == nowHeld) return;
            held = nowHeld;
            Changed();
        }

        private void Changed()
        {
            if (Interlocked.Exchange(ref queued, 1) == 0) scene.changedCandidates.Enqueue(this);
        }

        internal void Dequeued() => Volatile.Write(ref queued, 0);

        internal void Release()
        {
            Seen = -1;
            ownership.Dispose();
            Target.Item.Components.InformationChanged -= Changed;
            if (Mark != null)
            {
                Mark.gameObject.SetActive(false);
                Object.Destroy(Mark.gameObject);
            }
        }
    }

    private readonly Dictionary<Image, ToolCandidate> toolCandidates = new();
    private readonly ConcurrentQueue<ToolCandidate> changedCandidates = new();
    private readonly List<ToolCandidate> removedCandidates = new();
    private readonly List<ToolCandidate> visibleCandidates = new();
    private const double PreviewInterval = 2, HoverInterval = .25;
    private int nextCandidate;
    private double nextPreview, nextHover;
    private ToolCandidate hoverCandidate;
    private int toolTargetsDirty;
    private int toolLayoutVersion;
    private (ShopVisit Visit, bool Shutter, bool Poster, bool Outside, bool Ended) toolScope;

    private void InvalidateToolTargets()
    {
        toolPreviewCache.Invalidate();
        if (quickTool != null) Volatile.Write(ref toolTargetsDirty, 1);
    }

    private void UpdateToolTargets()
    {
        var scope = (shop.CurrentVisit, shop.Get<ShopStorefront>().IsShutterOpen, shop.Get<ShopStorefront>().IsPosterRaised, shop.Get<ShopTravel>().IsOutside, shop.Get<RunOutcome>().Ending != null);
        if (!shop.Player.HeldItems.Contains(quickTool.Item)) { ClearQuickTool(); return; }
        if (Interlocked.Exchange(ref toolTargetsDirty, 0) != 0 || scope != toolScope)
        {
            if (!shop.Get<ShopItemActions>().CanSelectTool(quickTool)) { ClearQuickTool(); return; }
            toolScope = scope;
            RefreshToolTargets();
        }
        while (changedCandidates.TryDequeue(out var candidate))
        {
            candidate.Dequeued();
            if (candidate.Seen == toolLayoutVersion) CheckCandidate(candidate);
        }
        double now = Time.unscaledTimeAsDouble;
        if (visibleCandidates.Count > 0 && now >= nextPreview)
        {
            // External predicates can depend on unannounced state. Spread one pass over two
            // seconds; after a pause validate at most one pass and skip missed intervals.
            double step = PreviewInterval / visibleCandidates.Count;
            int count = (int)System.Math.Min(visibleCandidates.Count, 1 + (now - nextPreview) / step);
            for (int i = 0; i < count; i++)
            {
                CheckCandidate(visibleCandidates[nextCandidate]);
                if (++nextCandidate == visibleCandidates.Count) nextCandidate = 0;
            }
            nextPreview = count == visibleCandidates.Count ? now + step : nextPreview + count * step;
        }
        Image icon = null;
        if (!moving && dragInventory == null && !banding)
        {
            if (hoverInnerSlot != null) icon = hoverInnerSlot.Icon;
            else if (hoverSurface != null && HoveredItem() is { } item)
                GetView(hoverSurface.Area).ItemImages.TryGetValue(item, out icon);
        }
        ToolCandidate hovered = null;
        if (icon != null) toolCandidates.TryGetValue(icon, out hovered);
        bool moved = !ReferenceEquals(hovered, hoverCandidate);
        if (!moved && now < nextHover) return;
        nextHover = now + HoverInterval;
        if (!shop.Get<ShopItemActions>().CanSelectTool(quickTool)) { ClearQuickTool(); return; }
        var last = hoverCandidate;
        hoverCandidate = hovered;
        if (moved && last != null) DrawCandidate(last);
        if (hovered != null) CheckCandidate(hovered);
    }

    // Only selection, ownership, layout and tool state changes revisit the visible inventories.
    private void RefreshToolTargets()
    {
        toolLayoutVersion++;
        visibleCandidates.Clear();
        foreach (var view in views)
        {
            if (view == null || !view.Root.gameObject.activeInHierarchy) continue;
            foreach (var pair in view.ItemImages)
                BindToolCandidate(pair.Value, pair.Key, view.Area, null, null, -1);
        }
        foreach (var view in openInventories.Values)
        {
            foreach (var pair in view.ContentsIcons)
                if (view.Layout.TryGetPlacement(pair.Key, out var place))
                    BindToolCandidate(pair.Value, pair.Key, view.Area, view.Target, view.Storage, place.MainIndex);
        }
        foreach (var candidate in toolCandidates.Values)
            if (candidate.Seen != toolLayoutVersion) removedCandidates.Add(candidate);
        foreach (var candidate in removedCandidates)
        {
            if (hoverCandidate == candidate) hoverCandidate = null;
            toolCandidates.Remove(candidate.Icon);
            candidate.Release();
        }
        removedCandidates.Clear();
        nextCandidate = 0;
        nextPreview = Time.unscaledTimeAsDouble + PreviewInterval / System.Math.Max(1, visibleCandidates.Count);
    }

    private void BindToolCandidate(Image icon, IGameItem item, ShopArea area, ShopWindowTarget parent, IItemStorageAccess storage, int slot)
    {
        if (!toolCandidates.TryGetValue(icon, out var candidate) || !ReferenceEquals(candidate.Target.Item, item) ||
            !ReferenceEquals(candidate.Parent, parent) || candidate.Slot != slot)
        {
            if (candidate != null)
            {
                if (hoverCandidate == candidate) hoverCandidate = null;
                candidate.Release();
            }
            var target = parent == null ? new ShopWindowTarget(area, item) : new ShopWindowTarget(parent, storage, slot, item);
            candidate = new ToolCandidate(this, icon, target, parent, slot);
            toolCandidates[icon] = candidate;
        }
        candidate.Seen = toolLayoutVersion;
        visibleCandidates.Add(candidate);
        CheckCandidate(candidate);
    }

    private void CheckCandidate(ToolCandidate candidate)
    {
        candidate.Allowed = shop.Get<ShopItemActions>().CanUseOn(quickTool, candidate.Target);
        DrawCandidate(candidate);
    }

    private void DrawCandidate(ToolCandidate candidate)
    {
        bool source = ReferenceEquals(quickTool.Item, candidate.Target.Item);
        bool hovered = ReferenceEquals(hoverCandidate, candidate);
        if (!source && !candidate.Allowed && !hovered)
        {
            if (candidate.Mark != null) candidate.Mark.enabled = false;
            return;
        }
        if (candidate.Mark == null)
        {
            var rect = WindowUI.Stretch(candidate.Icon.rectTransform, "Tool target");
            candidate.Mark = WindowUI.Image(rect, visuals.Highlight, Color.white);
            candidate.Mark.type = Image.Type.Sliced;
            candidate.Mark.raycastTarget = false;
        }
        candidate.Mark.color = source || hovered && candidate.Allowed ? new Color32(108, 218, 146, 180)
            : hovered ? new Color32(222, 102, 104, 180) : new Color32(125, 167, 226, 170);
        candidate.Mark.enabled = true;
    }

    private void ReleaseToolTargets()
    {
        toolPreviewCache.Invalidate();
        foreach (var candidate in toolCandidates.Values) candidate.Release();
        toolCandidates.Clear();
        visibleCandidates.Clear();
        while (changedCandidates.TryDequeue(out _)) { }
        hoverCandidate = null;
        Volatile.Write(ref toolTargetsDirty, 0);
    }

    private readonly ShopItemActions.ToolPreviewCache toolPreviewCache = new();
    private readonly List<RaycastResult> occlusionHits = new();
    private IGameItem lastHoverInteractionItem;
    private ShopWindowTarget longPressTarget;
    private Vector2 longPressScreenPoint;
    private float longPressStarted;
    private bool longPressConsumed;
    private const float LongPressSeconds = 0.45f;

    private static bool ModifierShift => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
    private static bool ModifierCtrl => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
    private static bool ModifierAlt => Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

    internal bool IsPointerOccludedByUi(Vector2 screenPoint)
    {
        if (console?.Visible == true || shop.Get<ShopConfirmations>().PendingConfirmation != null ||
            Windows.IsOpen(ShopWindows.Pause) || Windows.IsOpen(ShopWindows.ItemMenu) || Windows.IsOpen(ShopWindows.RunSummary))
            return true;
        if (EventSystem.current == null) return false;
        occlusionHits.Clear();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = screenPoint }, occlusionHits);
        foreach (var hit in occlusionHits)
        {
            var go = hit.gameObject;
            if (go == null) continue;
            var t = go.transform;
            if (windowLayer != null && t.IsChildOf(windowLayer) || actions != null && t.IsChildOf(actions)) return true;
            if (go.GetComponentInParent<ShopGridPointer>() != null || go.GetComponentInParent<ShopInnerSlot>() != null ||
                go.GetComponentInParent<ShopFixtureDrop>() != null || go.GetComponentInParent<ShopFixtureHint>() != null ||
                go.GetComponentInParent<OutingGridInput>() != null || go.GetComponentInParent<Selectable>() != null)
                return true;
        }
        return false;
    }

    internal ItemInputResult DispatchEquippedInput(
        ItemInputKind kind,
        int keyCode = 0,
        string keyName = null,
        float scrollDelta = 0)
    {
        if (quickTool == null) return ItemInputResult.Pass;
        return shop.Get<ShopItemActions>().DispatchItemInput(quickTool, new ItemInputEvent(
            quickTool.Item, kind, keyCode, keyName, '\0', -1, scrollDelta,
            Input.mousePosition.x, Input.mousePosition.y,
            ModifierShift, ModifierCtrl, ModifierAlt,
            ResolveHoveredTargetSimple()));
    }

    private ToolTarget ResolveHoveredTargetSimple()
    {
        if (fixtureHint != null && hoverInnerSlot == null && hoverSurface == null)
            return ToolTarget.ForControl(fixtureHint.ControlKey);
        if (hoverInnerSlot?.Item?.Lifecycle == ItemLifecycle.Alive)
            return ToolTarget.ForItem(hoverInnerSlot.Item, VisitTradeStock.Contains(shop.CurrentVisit, hoverInnerSlot.Target.Root));
        if (hoverSurface != null && HoveredItem() is { Lifecycle: ItemLifecycle.Alive } item)
            return ToolTarget.ForItem(item, VisitTradeStock.Contains(shop.CurrentVisit, item));
        return ToolTarget.Empty;
    }

    internal ItemInteractionResult DispatchPointerInteraction(
        ShopWindowTarget itemTarget,
        ItemInteractionKind kind,
        ToolTarget target,
        int button,
        int clickCount,
        Vector2 screenPoint,
        bool readOnly = false)
    {
        if (itemTarget?.Item?.Lifecycle != ItemLifecycle.Alive) return ItemInteractionResult.Pass;
        return shop.Get<ShopItemActions>().DispatchItemInteraction(itemTarget, new ItemInteractionEvent(
            itemTarget.Item, kind, target, button, clickCount, screenPoint.x, screenPoint.y,
            readOnly, ModifierShift, ModifierCtrl, ModifierAlt));
    }

    internal void BeginLongPress(ShopWindowTarget target, Vector2 screenPoint)
    {
        longPressTarget = target;
        longPressScreenPoint = screenPoint;
        longPressStarted = Time.unscaledTime;
        longPressConsumed = false;
    }

    private void ClearLongPress()
    {
        longPressTarget = null;
        longPressConsumed = false;
    }

    private void UpdateLongPress()
    {
        if (longPressTarget == null || longPressConsumed || moving || banding || dragInventory != null) return;
        if (!Input.GetMouseButton(0)) { ClearLongPress(); return; }
        if ((PointerPoint(Input.mousePosition) - PointerPoint(longPressScreenPoint)).sqrMagnitude > 64f)
        {
            ClearLongPress();
            return;
        }
        if (Time.unscaledTime - longPressStarted < LongPressSeconds) return;
        var readOnly = !shop.Get<ShopItemActions>().CanInteractWith(longPressTarget);
        var res = DispatchPointerInteraction(longPressTarget, ItemInteractionKind.LongPress,
            ToolTarget.ForItem(longPressTarget.Item, readOnly), 0, 1, Input.mousePosition, readOnly);
        longPressConsumed = res != ItemInteractionResult.Pass;
        if (longPressConsumed) longPressTarget = null;
    }

    internal bool ConsumeLongPressTrigger()
    {
        if (!longPressConsumed) return false;
        longPressConsumed = false;
        return true;
    }

    private (ItemInfo Tooltip, int Version) ResolveQuickToolPreview(ToolTarget target, ShopWindowTarget itemTarget = null)
    {
        if (quickTool == null) return default;
        var preview = shop.Get<ShopItemActions>().ReadToolPreview(toolPreviewCache, quickTool, target, itemTarget);
        return (preview.Tooltip, preview.Tooltip.IsEmpty ? 0 : toolPreviewCache.Revision);
    }

    private bool TryGetDragPreviewTooltip(out ItemInfo dragTooltip, out int extraVersion)
    {
        dragTooltip = default;
        extraVersion = 0;
        PointerEventData pointer = moving ? dragPointer : innerPointer;
        if (pointer == null) return false;
        var items = dragInventory?.Selection ?? group;
        if (items == null || items.Count != 1) return false;
        IGameItem draggedItem = null;
        foreach (var entry in items) { draggedItem = entry; break; }
        if (draggedItem?.Lifecycle != ItemLifecycle.Alive || !draggedItem.TryGet<IEquippable>(out _)) return false;

        ShopWindowTarget sourceTarget = dragInventory != null
            ? dragInventory.ContentsIcons.ContainsKey(draggedItem) && dragInventory.Layout.TryGetPlacement(draggedItem, out var p)
                ? new ShopWindowTarget(dragInventory.Target, dragInventory.Storage, p.MainIndex, draggedItem) : null
            : new ShopWindowTarget(groupArea, draggedItem);
        if (sourceTarget == null) return false;

        ToolTarget target = ToolTarget.Empty;
        ShopWindowTarget itemTarget = null;
        var hitGo = pointer.pointerCurrentRaycast.gameObject;
        if (hitGo?.GetComponentInParent<ShopInnerSlot>() is { } inner)
        {
            if (inner.Item?.Lifecycle == ItemLifecycle.Alive && !ReferenceEquals(inner.Item, draggedItem) &&
                openInventories.TryGetValue(inner.Target.Item, out var inv))
            {
                itemTarget = new ShopWindowTarget(inner.Target, inv.Storage, inner.MainIndex, inner.Item);
                target = ToolTarget.ForItem(inner.Item, VisitTradeStock.Contains(shop.CurrentVisit, inner.Target.Root));
            }
        }
        else if (DropCell(pointer) is { } cellDrop)
        {
            var hitItem = GetView(cellDrop.Area).Grid.GetItem(cellDrop.Cell.x, cellDrop.Cell.y);
            if (hitItem?.Lifecycle == ItemLifecycle.Alive && !ReferenceEquals(hitItem, draggedItem))
            {
                itemTarget = new ShopWindowTarget(cellDrop.Area, hitItem);
                target = ToolTarget.ForItem(hitItem, VisitTradeStock.Contains(shop.CurrentVisit, hitItem));
            }
        }
        else if (hitGo?.GetComponentInParent<ShopFixtureDrop>() is { } fixture)
        {
            target = ToolTarget.ForControl(fixture.ControlKey);
        }
        else if (hitGo?.GetComponentInParent<ShopFixtureHint>() is { } hint)
        {
            target = ToolTarget.ForControl(hint.ControlKey);
        }

        var preview = shop.Get<ShopItemActions>().ReadToolPreview(toolPreviewCache, sourceTarget, target, itemTarget);
        dragTooltip = preview.Tooltip;
        extraVersion = toolPreviewCache.Revision;
        return !dragTooltip.IsEmpty;
    }
}
