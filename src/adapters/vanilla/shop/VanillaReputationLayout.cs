using System.Collections.Generic;
using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaReputationLayout
{
    internal static void BindNotification(ReputationUIManager source, ShopViewResources visuals)
    {
        var panel = source.reputationNotifier;
        var label = source.reputationNotifierTMP;
        var background = source.reputationNotifierImage;
        if (!panel || !label || !background) return;
        if (label.TryGetComponent<UnityEngine.Localization.Components.LocalizeStringEvent>(out var placeholder))
            placeholder.enabled = false;
        label.raycastTarget = background.raycastTarget = false;
        var skins = StoreUIManager.Instance.dialogBubbleList;
        var normal = skins.GetSprite("defaultp");
        var warning = skins.GetSprite("secp");
        visuals.NotificationDuration = () => EmporiumOption.Instance && !EmporiumOption.Instance.autoNextDialog ? 6f : 3f;
        visuals.DrawNotification = (message, alert) =>
        {
            if (!panel) return;
            if (message == null) { panel.SetActive(false); return; }
            background.sprite = alert ? warning : normal;
            label.text = message;
            VanillaShopSurface.Reveal(panel);
        };
    }

    internal static ReputationLayout Read(ReputationUIManager source)
    {
        // These five fields display the hovered rank. Prefab localization listeners otherwise
        // asynchronously restore the demonstration strings when the panel becomes visible.
        foreach (var field in new[] { source.perkTitle, source.perkStatus, source.perkProgress, source.perkdescription, source.perkFlavorText })
            if (field != null && field.TryGetComponent<UnityEngine.Localization.Components.LocalizeStringEvent>(out var localizer)) localizer.enabled = false;
        var samples = new List<GameObject>();
        foreach (Transform child in source.layout.transform)
            if (child.gameObject.activeSelf) samples.Add(child.gameObject);
        var close = new List<Button>();
        foreach (var b in source.uiPanel.GetComponentsInChildren<Button>(true))
            for (int i = 0; i < b.onClick.GetPersistentEventCount(); i++)
                if (b.onClick.GetPersistentMethodName(i) == "CloseUI") { close.Add(b); break; }
        var (scroll, container) = EnsureHorizontalScroll((RectTransform)source.layout.transform);
        return new ReputationLayout {
            uiPanel = source.uiPanel, SampleRows = samples.ToArray(), RowContainer = container, RowScroll = scroll, Close = close.ToArray(), Quote = LocHelper.WrapInLocalizedQuotes,
            perkTitle = source.perkTitle, perkdescription = source.perkdescription, perkFlavorText = source.perkFlavorText,
            perkStatus = source.perkStatus, perkProgress = source.perkProgress, spriteStar = source.spriteStar, spriteHappy = source.spriteHappy,
            spriteSmile = source.spriteSmile, spriteSad = source.spriteSad, spriteAngry = source.spriteAngry, spriteSkull = source.spriteSkull,
            Row = () => {
                var row = Object.Instantiate(source.reputationPrefab, container).GetComponent<ReputationElement>();
                row.enabled = false;
                return new ReputationRow { transform = row.transform, reputationTitle = row.reputationTitle, reputationNumber = row.reputationNumber,
                    reputationStatus = row.reputationStatus, Positive = row.greenImage, Negative = row.redImage };
            },
            Marker = parent => {
                var marker = Object.Instantiate(source.reputationPerkPrefab, parent).GetComponent<PerkElement>();
                marker.enabled = false; return ((RectTransform)marker.transform, marker.image);
            }
        };
    }

    private static (ScrollRect Scroll, RectTransform Container) EnsureHorizontalScroll(RectTransform layoutRect)
    {
        if (layoutRect == null) return (null, null);
        if (layoutRect.parent != null && layoutRect.parent.name == "PO_ReputationScroll" &&
            layoutRect.parent.TryGetComponent<ScrollRect>(out var existing))
            return (existing, layoutRect);

        var host = layoutRect.parent;
        int sibling = layoutRect.GetSiblingIndex();
        var viewportObj = new GameObject("PO_ReputationScroll", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        var viewport = (RectTransform)viewportObj.transform;
        viewport.SetParent(host, false);
        viewport.SetSiblingIndex(sibling);
        viewport.anchorMin = layoutRect.anchorMin;
        viewport.anchorMax = layoutRect.anchorMax;
        viewport.pivot = layoutRect.pivot;
        viewport.anchoredPosition = layoutRect.anchoredPosition;
        viewport.sizeDelta = layoutRect.sizeDelta;
        viewport.localScale = layoutRect.localScale;
        viewport.localRotation = layoutRect.localRotation;

        var hitSurface = viewportObj.GetComponent<Image>();
        hitSurface.color = Color.clear;
        hitSurface.raycastTarget = true;

        var mask = viewportObj.GetComponent<RectMask2D>();
        mask.padding = new Vector4(0f, -64f, 0f, -64f);

        layoutRect.SetParent(viewport, false);
        layoutRect.anchorMin = new Vector2(0f, 0f);
        layoutRect.anchorMax = new Vector2(0f, 1f);
        layoutRect.pivot = new Vector2(0f, 0.5f);
        layoutRect.anchoredPosition = Vector2.zero;
        layoutRect.sizeDelta = new Vector2(viewport.rect.width, 0f);
        layoutRect.localScale = Vector3.one;
        layoutRect.localRotation = Quaternion.identity;

        var scroll = viewportObj.GetComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = layoutRect;
        scroll.horizontal = true;
        scroll.vertical = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.inertia = true;
        scroll.decelerationRate = 0.135f;
        scroll.scrollSensitivity = 48f;

        var wheel = viewportObj.AddComponent<ReputationHorizontalWheel>();
        wheel.Scroll = scroll;
        return (scroll, layoutRect);
    }
}

internal sealed class ReputationHorizontalWheel : MonoBehaviour, UnityEngine.EventSystems.IScrollHandler
{
    internal ScrollRect Scroll;

    public void OnScroll(UnityEngine.EventSystems.PointerEventData eventData)
    {
        if (Scroll == null || !Scroll.horizontal || Scroll.vertical || Scroll.content == null || Scroll.viewport == null)
            return;
        float delta = Mathf.Abs(eventData.scrollDelta.x) > 0.001f ? eventData.scrollDelta.x : -eventData.scrollDelta.y;
        if (Mathf.Abs(delta) <= 0.001f) return;
        float overflow = Scroll.content.rect.width - Scroll.viewport.rect.width;
        if (overflow <= 0.5f) return;
        float step = delta * Scroll.scrollSensitivity / overflow;
        Scroll.horizontalNormalizedPosition = Mathf.Clamp01(Scroll.horizontalNormalizedPosition + step);
    }
}
