using System;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal sealed class MerchantCounterLayout : MonoBehaviour
{
    private MerchantStageLayout layout;
    private Action<ShopArea, Vector2> place;
    private RectTransform surface, tablet, controls;
    private GraphicRaycaster raycaster;
    private Vector2Int projectedScreen;
    private bool projectionDirty;

    internal void Bind(MerchantStageLayout layout, RectTransform tablet, RectTransform controls, Action<ShopArea, Vector2> place)
    {
        this.layout = layout;
        this.place = place;
        this.tablet = tablet;
        this.controls = controls;
        surface = (RectTransform)transform;
        raycaster = tablet.GetComponentInParent<GraphicRaycaster>();
        OnRectTransformDimensionsChange();
    }

    private void OnEnable() => projectionDirty = true;

    private void OnRectTransformDimensionsChange()
    {
        if (layout == null || !isActiveAndEnabled) return;
        var viewport = surface.rect.size;
        if (viewport.x <= 0 || viewport.y <= 0) return;
        layout.PositionCounters(viewport, place);
        if (layout.TabletProjectionCamera == null && layout.TabletViewport != null)
            SetTabletAnchors(layout.TabletViewport());
        projectionDirty = true;
        float scale = viewport.x / layout.ReferenceWidth;
        controls.sizeDelta = viewport / scale;
        controls.localScale = Vector3.one * scale;
    }

    private void LateUpdate()
    {
        var sourceCamera = layout?.TabletProjectionCamera;
        if (!sourceCamera) return;
        var screen = new Vector2Int(Screen.width, Screen.height);
        if (!projectionDirty && projectedScreen == screen) return;

        // The game's viewport settles in Update. The UI can keep the same logical size across a resize.
        var viewport = surface.rect;
        if (viewport.width <= 0 || viewport.height <= 0) return;
        var worldViewport = layout.TabletViewport();
        if (worldViewport.width <= 0 || worldViewport.height <= 0) return;
        var pixels = sourceCamera.pixelRect;
        var eventCamera = raycaster != null ? raycaster.eventCamera : null;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(surface, pixels.min + worldViewport.min * pixels.size, eventCamera, out var low) ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(surface, pixels.min + worldViewport.max * pixels.size, eventCamera, out var high)) return;

        low = (low - viewport.min) / viewport.size;
        high = (high - viewport.min) / viewport.size;
        SetTabletAnchors(Rect.MinMaxRect(low.x, low.y, high.x, high.y));
        projectedScreen = screen;
        projectionDirty = false;
    }

    private void SetTabletAnchors(Rect area)
    {
        tablet.anchorMin = area.min;
        tablet.anchorMax = area.max;
        tablet.offsetMin = tablet.offsetMax = Vector2.zero;
    }
}
