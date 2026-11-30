using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.Localization.Settings;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaTransitLayout
{
    internal static TransitLayout Read(MapUIManager source)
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
        AddBackdrop("dr_jackson", source.upgradeStoreScene);
        return layout;

        void AddBackdrop(string id, GameObject scene)
        {
            var renderer = scene ? scene.GetComponentInChildren<SpriteRenderer>(true) : null;
            if (renderer && renderer.sprite) layout.Backdrops.Add(id, renderer.sprite);
        }
    }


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
