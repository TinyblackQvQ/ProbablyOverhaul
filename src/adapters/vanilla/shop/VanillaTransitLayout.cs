using TMPro;
using UnityEngine.UI;
using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.Localization.Settings;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaTransitLayout
{
    internal static TransitLayout Read(MapUIManager source, StoreUIManager store)
    {
        var layout = new TransitLayout {
            Scavenging = ReadScavenging(source),
            Track = TransitStyle.TRACK, ImagePlate = TransitStyle.CARD_IMAGE_PLATE, Header = TransitStyle.CARD_HEADER_TEXT,
            Font = () => FontLoader.Instance?.GetFontByRole(FontLoader.FontRole.Noto_Sans, LocalizationSettings.SelectedLocale),
            ReturnButton = parent => Object.Instantiate(source.transitPrefab.GetComponent<TransitFrame>().travelButton, parent, false),
            Instantiate = parent => {
                var f = Object.Instantiate(source.transitPrefab, parent, false).GetComponent<TransitFrame>();
                f.enabled = false;
                return new TransitWidgets { transform = (RectTransform)f.transform, window = f.window, cardsHost = f.cardsHost, trackHost = f.trackHost,
                    title = f.title, travelLabel = f.travelLabel, closeButton = f.closeButton, travelButton = f.travelButton, prevButton = f.prevButton,
                    nextButton = f.nextButton, travelGroup = f.travelGroup, connector = f.connector, station = f.station, cardPlate = f.cardPlate,
                    cardHeaderPlate = f.cardHeaderPlate, cardOutlineNormal = f.cardOutlineNormal, cardOutlineSelected = f.cardOutlineSelected,
                    cardOutlineUnavailable = f.cardOutlineUnavailable, fontLubrifont = f.fontLubrifont, fontNotoRegular = f.fontNotoRegular, GetImage = f.GetImage };
            }
        };
        AddBackdrop("dumping_ground", source.scavengingScene);
        AddBackdrop("commissary", source.commissaryScene);
        var stage = source.upgradeStoreScene;
        var location = AfterhourLocation.Get("dr_jackson");
        if (stage && location != null)
        {
            var camera = store.mainCamera.GetComponent<Camera>();
            var leave = source.UIUpgradeMerchantPanel.GetComponentInChildren<Button>(true);
            var label = leave.GetComponentInChildren<TMP_Text>(true);
            var localized = label.GetComponent<UnityEngine.Localization.Components.LocalizeStringEvent>().StringReference;
            var layoutForMerchant = MerchantStage(location);
            layoutForMerchant.Scenery = stage;
            layoutForMerchant.SceneryRenderer = stage.GetComponentInChildren<SpriteRenderer>(true);
            layoutForMerchant.DefaultBackdrop = layoutForMerchant.SceneryRenderer != null ? layoutForMerchant.SceneryRenderer.sprite : null;
            // DrJacksonLocation creates only the tablet collider. The doctor and shelves are painted into the world sprite.
            var tabletParent = stage.transform;
            layoutForMerchant.BindTabletProjection(camera, () =>
            {
                if (!tabletParent || !camera) return default;
                Vector2 low = camera.WorldToViewportPoint(tabletParent.TransformPoint(new Vector3(-3.05f, .85f)));
                Vector2 high = camera.WorldToViewportPoint(tabletParent.TransformPoint(new Vector3(-2.15f, 1.85f)));
                return Rect.MinMaxRect(low.x,low.y,high.x,high.y);
            });
            layoutForMerchant.ReferenceWidth = leave.GetComponentInParent<CanvasScaler>(true).referenceResolution.x;
            layoutForMerchant.ReturnButton = new(leave);
            // ReturnButton uses ButtonTextColor for its independent caption state.
            layoutForMerchant.ReturnInk = new ColorBlock { normalColor = new Color32(138,191,187,255),
                highlightedColor = new Color32(224,208,155,255), pressedColor = new Color32(69,145,139,255) };
            layoutForMerchant.ReturnCaption = VanillaTradeLayout.Caption(label);
            layoutForMerchant.ReturnLabel = () => localized.GetLocalizedString();
            layoutForMerchant.Balance = VanillaTradeLayout.Caption(store.storeCreditDisplay.creditDisplayText);
            // MapUIManager.SetCreditDisplayPositionToDrJackson overrides only these two label properties.
            layoutForMerchant.BalancePosition = new Vector2(-525.9f, 215.9f);
            layoutForMerchant.BalanceInk = new Color32(0xcc, 0x77, 0x55, 0xff);
            layoutForMerchant.Currency = GeneralHelper.CreditIcon();
            layout.TradeAreas.Add("dr_jackson", layoutForMerchant);
        }
        return layout;

        void AddBackdrop(string id, GameObject scene)
        {
            var renderer = scene ? scene.GetComponentInChildren<SpriteRenderer>(true) : null;
            if (renderer && renderer.sprite) layout.Backdrops.Add(id, renderer.sprite);
        }
    }


    internal static MerchantStageLayout MerchantStage(AfterhourLocation location) =>
        new(location.GetFrontCounterPosition,location.GetBackCounterPosition);

    private static ShopPanelArtwork ReadScavenging(MapUIManager source)
    {
        if (!source.UIScavengingPanel || !source.scavTimeRemainingTMP) return null;
        var panel = source.scavTimeRemainingTMP.transform.parent as RectTransform;
        if (panel == null || !panel.IsChildOf(source.UIScavengingPanel.transform)) return null;
        UnityEngine.UI.Button search = null, leave = null;
        foreach (var button in panel.GetComponentsInChildren<UnityEngine.UI.Button>(true))
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                switch (button.onClick.GetPersistentMethodName(i))
                {
                    case nameof(MapUIManager.ScavengeButtonClick): search = button; break;
                    case nameof(MapUIManager.LeaveScavenging): leave = button; break;
                }
        if (!search || !leave || !source.minorWoundChanceTMP || !source.majorWoundChanceTMP) return null;
        return VanillaPanelArtwork.Read(panel, ("search",search), ("return",leave),
            ("attempts", source.scavTimeRemainingTMP), ("minor",source.minorWoundChanceTMP), ("major",source.majorWoundChanceTMP));
    }
}
