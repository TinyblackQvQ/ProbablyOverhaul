using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaWantedArtwork
{
    internal static WantedBulletinSkin Read(GameObject poster)
    {
        if (poster == null) return null;
        Sprite Art(Transform node) => node != null && node.TryGetComponent<Image>(out var image) ? image.sprite : null;
        var skin = new WantedBulletinSkin { Paper = Art(poster.transform), Seal = Art(poster.transform.Find("SecSeal (1)")),
            Close = Art(poster.transform.Find("CloseButton")), Resize = Art(poster.transform.Find("ScreenButton")) };
        if (poster.transform.Find("Grid") is RectTransform grid) skin.GridBounds = new TradeTabletArtwork.Bounds(grid);
        if (poster.transform.Find("Title") is RectTransform title) skin.TitleBounds = new TradeTabletArtwork.Bounds(title);
        if (poster.transform.Find("Title")?.GetComponent<TMP_Text>() is { } heading) skin.TitleText = VanillaTradeLayout.Caption(heading);
        foreach (var card in poster.GetComponentsInChildren<WantedElement>(true))
        {
            var t = card.transform;
            if (t.TryGetComponent<Image>(out var frame))
            {
                skin.Frame = frame.sprite;
                skin.FrameTint = frame.color;
                skin.FrameMode = frame.type;
            }
            if (t.Find("Portait") is RectTransform photo)
                skin.PortraitBounds = new TradeTabletArtwork.Bounds(photo);
            if (t.Find("Name") is RectTransform name) skin.NameBounds = new TradeTabletArtwork.Bounds(name);
            if (t.Find("Reward") is RectTransform reward) skin.RewardBounds = new TradeTabletArtwork.Bounds(reward);
            if (t.Find("Name")?.GetComponent<TMP_Text>() is { } caption) skin.NameText = VanillaTradeLayout.Caption(caption);
            if (t.Find("Reward")?.GetComponent<TMP_Text>() is { } amount) skin.RewardText = VanillaTradeLayout.Caption(amount);
            if (card.cross != null) skin.CrossBounds = new TradeTabletArtwork.Bounds((RectTransform)card.cross.transform);
            skin.Cross ??= Art(card.cross?.transform);
            if (t.Find("Portait") is { } portrait && portrait.gameObject.activeSelf)
                skin.Portraits[card.identifier] = Art(portrait);
            if (t.Find("Name")?.GetComponent<TMP_Text>() is { } label) skin.Ink = label.color;
        }
        return skin;
    }
}
