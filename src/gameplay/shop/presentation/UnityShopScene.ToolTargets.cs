using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public sealed partial class UnityShopScene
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
        if (quickTool != null) Volatile.Write(ref toolTargetsDirty, 1);
    }

    private void UpdateToolTargets()
    {
        var scope = (shop.CurrentVisit, shop.IsShutterOpen, shop.IsPosterRaised, shop.IsOutside, shop.Ending != null);
        if (!shop.Player.HeldItems.Contains(quickTool.Item)) { ClearQuickTool(); return; }
        if (Interlocked.Exchange(ref toolTargetsDirty, 0) != 0 || scope != toolScope)
        {
            if (!shop.CanSelectTool(quickTool)) { ClearQuickTool(); return; }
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
        if (!shop.CanSelectTool(quickTool)) { ClearQuickTool(); return; }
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
        candidate.Allowed = shop.CanUseOn(quickTool, candidate.Target);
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
        foreach (var candidate in toolCandidates.Values) candidate.Release();
        toolCandidates.Clear();
        visibleCandidates.Clear();
        while (changedCandidates.TryDequeue(out _)) { }
        hoverCandidate = null;
        Volatile.Write(ref toolTargetsDirty, 0);
    }
}
