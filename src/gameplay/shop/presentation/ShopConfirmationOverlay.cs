using ProbablyOverhaul.Shop;
using System;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal static class ShopConfirmationOverlay
{
    internal static RectTransform Open(RectTransform parent, ShopViewResources visuals, string body, string yes, string no,
        Action accept, Action cancel)
    {
        var overlay = WindowUI.Stretch(parent, "Confirmation");
        var shade = visuals.ConfirmationShade?.Build(overlay, "Shade") ?? WindowUI.Image(WindowUI.Stretch(overlay, "Shade"), null, new Color(0, 0, 0, .5f));
        shade.rectTransform.anchorMin = Vector2.zero;
        shade.rectTransform.anchorMax = Vector2.one;
        shade.rectTransform.offsetMin = shade.rectTransform.offsetMax = Vector2.zero;
        shade.raycastTarget = true;
        var skin = visuals.ConfirmationPanel;
        var parts = skin.Build(overlay);
        parts[0].gameObject.AddComponent<PaperWindowLayout>().Bind(parts[0], overlay, 1920);
        skin.Slot(parts, "body").GetComponent<TMP_Text>().text = body;
        skin.Slot(parts, "acceptText").GetComponent<TMP_Text>().text = yes;
        skin.Slot(parts, "cancelText").GetComponent<TMP_Text>().text = no;
        var yesButton = WindowUI.Button(skin.Slot(parts, "accept").GetComponent<Image>(), accept);
        var noButton = WindowUI.Button(skin.Slot(parts, "cancel").GetComponent<Image>(), cancel);
        yesButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = noButton, selectOnRight = noButton };
        noButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = yesButton, selectOnRight = yesButton };
        noButton.Select();
        return overlay;
    }
}

public partial class UnityShopScene
{
    private static readonly ResourceId ConfirmationLabels = new("ps", "interface", "confirmation");
    private RectTransform actionConfirmation;

    private void RefreshActionConfirmation()
    {
        if (actionConfirmation)
        {
            actionConfirmation.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(actionConfirmation.gameObject);
            actionConfirmation = null;
        }
        if (shop.Get<ShopConfirmations>().PendingConfirmation is not { } request) return;
        if (visuals.ConfirmationPanel == null)
        {
            shop.Get<ShopConfirmations>().AnswerConfirmation(request, false);
            return;
        }
        actionConfirmation = ShopConfirmationOverlay.Open(root, visuals, request.Message.Resolve(shop.Text),
            shop.Texts.Bind(ConfirmationLabels, "yes").Value, shop.Texts.Bind(ConfirmationLabels, "no").Value,
            () =>
            {
                if (!shop.Get<ShopConfirmations>().AnswerConfirmation(request, true)) return;
                foreach (var view in views)
                    if (view != null && view.DrawnPlacementVersion != view.Grid.PlacementVersion) RefreshItems(view);
                RefreshSidearm();
                UpdateInventories();
            },
            () => shop.Get<ShopConfirmations>().AnswerConfirmation(request, false));
    }
}
