using System.Collections.Generic;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public partial class UnityShopScene
{
    private bool outsideBandPending, outsideBanding;
    private Vector2 outsideBandPress;
    private ShopArea? outsideBandArea;
    private InventoryWindow outsideBandInner;
    private readonly List<RaycastResult> outsideBandHits = new();
    private readonly Vector3[] outsideBandCorners = new Vector3[4];

    private Camera PointerCamera => pointerCanvas != null && pointerCanvas.renderMode != RenderMode.ScreenSpaceOverlay
        ? pointerCanvas.worldCamera : null;

    private void ClearOutsideBand()
    {
        outsideBandPending = false;
        outsideBanding = false;
        outsideBandArea = null;
        outsideBandInner = null;
    }

    private void StepOutsideBand(bool keyboardConsumed)
    {
        if (outsideBanding)
        {
            if (keyboardConsumed || moving || dragInventory != null || quickTool != null ||
                visuals.QuickMove?.Invoke() != null || !Input.GetMouseButton(0))
            {
                if (outsideBanding && Input.GetMouseButtonUp(0))
                {
                    UpdateOutsideBand(Input.mousePosition);
                    if (outsideBandInner != null)
                    {
                        bandCompletedFrame = Time.frameCount;
                        SelectionChanged?.Invoke();
                    }
                }
                banding = false;
                if (selectionBand != null) selectionBand.gameObject.SetActive(false);
                ClearOutsideBand();
                return;
            }
            UpdateOutsideBand(Input.mousePosition);
            return;
        }

        if (outsideBandPending)
        {
            if (keyboardConsumed || moving || banding || dragInventory != null || quickTool != null ||
                visuals.QuickMove?.Invoke() != null || !Input.GetMouseButton(0))
            {
                outsideBandPending = false;
                return;
            }
            float threshold = EventSystem.current != null ? EventSystem.current.pixelDragThreshold : 8f;
            Vector2 current = Input.mousePosition;
            if ((current - outsideBandPress).sqrMagnitude < threshold * threshold) return;
            outsideBandPending = false;
            ClearLongPress();
            ReleaseLayoutPreview();
            ClearInventorySelection();
            ClearGroup();
            outsideBanding = true;
            outsideBandArea = null;
            outsideBandInner = null;
            banding = true;
            lastBand = default;
            selectionBand.gameObject.SetActive(true);
            selectionBand.SetAsLastSibling();
            UpdateOutsideBand(current);
            return;
        }

        if (!keyboardConsumed && !moving && !banding && dragInventory == null && quickTool == null &&
            visuals.QuickMove?.Invoke() == null && !IsTextInputFocused() && Input.GetMouseButtonDown(0))
        {
            Vector2 press = Input.mousePosition;
            if (CanStartOutsideBand(press))
            {
                outsideBandPending = true;
                outsideBandPress = press;
            }
        }
    }

    private bool CanStartOutsideBand(Vector2 screenPoint)
    {
        if (console?.Visible == true || shop.PendingConfirmation != null ||
            Windows.IsOpen(ShopWindows.Pause) || Windows.IsOpen(ShopWindows.ItemMenu) || Windows.IsOpen(ShopWindows.RunSummary))
            return false;
        if (EventSystem.current == null) return false;
        outsideBandHits.Clear();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = screenPoint }, outsideBandHits);
        foreach (var hit in outsideBandHits)
        {
            var go = hit.gameObject;
            if (go == null) continue;
            if (actions != null && go.transform.IsChildOf(actions)) return false;
            if (go.GetComponentInParent<ShopGridPointer>() != null ||
                go.GetComponentInParent<ShopInnerSlot>() != null ||
                go.GetComponentInParent<ShopFixtureDrop>() != null ||
                go.GetComponentInParent<ShopFixtureHint>() != null ||
                go.GetComponentInParent<OutingGridInput>() != null ||
                go.GetComponentInParent<Selectable>() != null ||
                go.GetComponentInParent<IBeginDragHandler>() != null ||
                go.GetComponentInParent<IDragHandler>() != null ||
                go.GetComponentInParent<IPointerClickHandler>() != null)
                return false;
        }
        return true;
    }

    private void UpdateOutsideBand(Vector2 currentScreen)
    {
        var a = PointerPoint(outsideBandPress);
        var b = PointerPoint(currentScreen);
        var bandLocal = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        selectionBand.anchoredPosition = bandLocal.center;
        selectionBand.sizeDelta = bandLocal.size;

        var screenBand = Rect.MinMaxRect(
            Mathf.Min(outsideBandPress.x, currentScreen.x), Mathf.Min(outsideBandPress.y, currentScreen.y),
            Mathf.Max(outsideBandPress.x, currentScreen.x), Mathf.Max(outsideBandPress.y, currentScreen.y));
        if (!outsideBandArea.HasValue && outsideBandInner == null)
            TryLockOutsideBand(screenBand, currentScreen);

        if (outsideBandArea.HasValue)
        {
            UpdateBandForArea(outsideBandArea.Value, outsideBandPress, currentScreen, PointerCamera);
        }
        else if (outsideBandInner is { } inner)
        {
            if (inner.Frame?.Root == null || !inner.Frame.Root.gameObject.activeInHierarchy) return;
            var cam = PointerCamera;
            inner.Selection.Clear();
            foreach (var cell in inner.Cells)
            {
                if (cell.Item == null || !cell.gameObject.activeInHierarchy || !CanExportFromInventory(inner, cell.Item) ||
                    InventoryOrganization.IsPinned(cell.Item)) continue;
                var rect = (RectTransform)cell.transform;
                Vector2 Corner(Vector2 local) => PointerPoint(RectTransformUtility.WorldToScreenPoint(cam, rect.TransformPoint(local)));
                var min = Corner(rect.rect.min);
                var max = Corner(rect.rect.max);
                if (!bandLocal.Overlaps(Rect.MinMaxRect(min.x, min.y, max.x, max.y))) continue;
                var cellScreen = ScreenRectOf(rect, cam);
                if (EventSystem.current != null && (!TryIntersectBand(screenBand, cellScreen, out var swept) || !IsTopInnerAt(inner, swept.center))) continue;
                inner.Selection.Add(cell.Item);
            }
            PaintInnerSelection(inner);
        }
    }

    private void TryLockOutsideBand(Rect screenBand, Vector2 currentScreen)
    {
        if (screenBand.width <= 0f || screenBand.height <= 0f) return;
        float bestDist = float.MaxValue;
        ShopArea? bestArea = null;
        InventoryWindow bestInner = null;
        var cam = PointerCamera;

        for (int i = 0; i < views.Length; i++)
        {
            var view = views[i];
            if (view?.Root == null || !view.Root.gameObject.activeInHierarchy) continue;
            var area = (ShopArea)i;
            var rect = ScreenRectOf(view.Root, cam);
            if (!TryIntersectBand(screenBand, rect, out var probe)) continue;
            if (!IsTopGridAt(area, ClampPoint(outsideBandPress, probe)) &&
                !IsTopGridAt(area, ClampPoint(currentScreen, probe)) &&
                !IsTopGridAt(area, probe.center)) continue;
            float dist = (ClampPoint(outsideBandPress, rect) - outsideBandPress).sqrMagnitude;
            if (dist < bestDist) { bestDist = dist; bestArea = area; bestInner = null; }
        }

        foreach (var inner in openInventories.Values)
        {
            if (inner?.Frame?.Root == null || !inner.Frame.Root.gameObject.activeInHierarchy || inner.Cells.Count == 0) continue;
            if (!TryGetInnerGridScreenRect(inner, cam, out var rect)) continue;
            if (!TryIntersectBand(screenBand, rect, out var probe)) continue;
            if (!IsTopInnerAt(inner, ClampPoint(outsideBandPress, probe)) &&
                !IsTopInnerAt(inner, ClampPoint(currentScreen, probe)) &&
                !IsTopInnerAt(inner, probe.center)) continue;
            float dist = (ClampPoint(outsideBandPress, rect) - outsideBandPress).sqrMagnitude;
            if (dist < bestDist) { bestDist = dist; bestArea = null; bestInner = inner; }
        }

        if (bestArea.HasValue)
        {
            outsideBandArea = bestArea;
            groupArea = bestArea.Value;
            lastBand = default;
        }
        else if (bestInner != null)
        {
            outsideBandInner = bestInner;
        }
    }

    private Rect ScreenRectOf(RectTransform rect, Camera cam)
    {
        rect.GetWorldCorners(outsideBandCorners);
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            var p = RectTransformUtility.WorldToScreenPoint(cam, outsideBandCorners[i]);
            if (p.x < minX) minX = p.x;
            if (p.y < minY) minY = p.y;
            if (p.x > maxX) maxX = p.x;
            if (p.y > maxY) maxY = p.y;
        }
        return Rect.MinMaxRect(minX, minY, maxX, maxY);
    }

    private bool TryGetInnerGridScreenRect(InventoryWindow inner, Camera cam, out Rect bounds)
    {
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        bool any = false;
        foreach (var cell in inner.Cells)
        {
            if (cell == null || !cell.gameObject.activeInHierarchy) continue;
            var r = ScreenRectOf((RectTransform)cell.transform, cam);
            if (r.xMin < minX) minX = r.xMin;
            if (r.yMin < minY) minY = r.yMin;
            if (r.xMax > maxX) maxX = r.xMax;
            if (r.yMax > maxY) maxY = r.yMax;
            any = true;
        }
        bounds = any ? Rect.MinMaxRect(minX, minY, maxX, maxY) : default;
        return any && bounds.width > 0f && bounds.height > 0f;
    }

    private static bool TryIntersectBand(Rect band, Rect target, out Rect probe)
    {
        float xMin = Mathf.Max(band.xMin, target.xMin);
        float yMin = Mathf.Max(band.yMin, target.yMin);
        float xMax = Mathf.Min(band.xMax, target.xMax);
        float yMax = Mathf.Min(band.yMax, target.yMax);
        if (xMax <= xMin || yMax <= yMin) { probe = default; return false; }
        float insetX = Mathf.Min(1f, (xMax - xMin) * 0.5f);
        float insetY = Mathf.Min(1f, (yMax - yMin) * 0.5f);
        probe = Rect.MinMaxRect(xMin + insetX, yMin + insetY, xMax - insetX, yMax - insetY);
        return true;
    }

    private static Vector2 ClampPoint(Vector2 p, Rect r) =>
        new(Mathf.Clamp(p.x, r.xMin, r.xMax), Mathf.Clamp(p.y, r.yMin, r.yMax));

    private GameObject TopRaycastObject(Vector2 screenPoint)
    {
        if (EventSystem.current == null) return null;
        outsideBandHits.Clear();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = screenPoint }, outsideBandHits);
        return outsideBandHits.Count > 0 ? outsideBandHits[0].gameObject : null;
    }

    private bool IsTopGridAt(ShopArea area, Vector2 screenPoint)
    {
        var top = TopRaycastObject(screenPoint);
        return top != null && top.GetComponentInParent<ShopGridPointer>() is { } pointer && pointer.Area == area;
    }

    private bool IsTopInnerAt(InventoryWindow inner, Vector2 screenPoint)
    {
        var top = TopRaycastObject(screenPoint);
        return top != null && top.GetComponentInParent<ShopInnerSlot>() is { } slot && inner.Cells.Contains(slot);
    }
}
