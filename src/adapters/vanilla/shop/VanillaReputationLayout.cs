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
        return new ReputationLayout {
            uiPanel = source.uiPanel, SampleRows = samples.ToArray(), Close = close.ToArray(), Quote = LocHelper.WrapInLocalizedQuotes,
            perkTitle = source.perkTitle, perkdescription = source.perkdescription, perkFlavorText = source.perkFlavorText,
            perkStatus = source.perkStatus, perkProgress = source.perkProgress, spriteStar = source.spriteStar, spriteHappy = source.spriteHappy,
            spriteSmile = source.spriteSmile, spriteSad = source.spriteSad, spriteAngry = source.spriteAngry, spriteSkull = source.spriteSkull,
            Row = () => {
                var row = Object.Instantiate(source.reputationPrefab, source.layout.transform).GetComponent<ReputationElement>();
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
}
