using System;
using System.Collections.Generic;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal sealed class WantedBulletinSkin
{
    internal Sprite Paper, Seal, Close, Resize, Frame, Cross;
    internal TradeTabletArtwork.Bounds GridBounds = new(49, 123, 630, 658);
    internal TradeTabletArtwork.Bounds TitleBounds = new(91.6f, 20.1f, 480, 110);
    internal TradeTabletArtwork.Bounds PortraitBounds = new(26.5f, 1.7f, 125, 125);
    internal TradeTabletArtwork.Bounds NameBounds = new(14, 193, 150, 30);
    internal TradeTabletArtwork.Bounds RewardBounds = new(113, 21, 72, 28);
    internal TradeTabletArtwork.Bounds CrossBounds = new(10, 28, 158, 160);
    internal TradeTabletArtwork.Caption? TitleText, NameText, RewardText;
    internal Color FrameTint;
    internal Image.Type FrameMode;
    internal Color Ink = new Color32(62, 56, 59, 255);
    internal readonly Dictionary<string, Sprite> Portraits = new();
}

internal sealed class WantedBulletinWindow : IWindow, IWindowFocus, IPositionedWindow
{
    private readonly string title;
    private readonly IWantedBulletin source;
    private IReadOnlyList<WantedNotice> notices;
    private IDisposable updates;
    private WindowHost host;
    private UnityShopScene scene;
    private WantedBulletinSkin skin;
    private RectTransform cards;
    private int page, zoom;
    public RectTransform Surface { get; private set; }
    internal WantedBulletinWindow(string title, IWantedBulletin source) { this.title = title; this.source = source; }
    public void Mount(WindowHost host)
    {
        this.host = host;
        scene = (UnityShopScene)host.Scene;
        skin = scene.ViewResources.WantedBulletin ?? new();
        Surface = WindowUI.Box(scene.WindowRoot, title, 0, 0, 666, 930);
        Surface.anchorMin = Surface.anchorMax = Surface.pivot = new Vector2(.5f, .5f);
        var paperSprite = (scene.ViewResources.Assets ?? scene.Session.Catalog.Results.Get(Content.BuiltInFlows.Assets))?.GetSprite(ShopArtwork.WantedBulletinPaper) ?? skin.Paper;
        WindowUI.Image(Surface, paperSprite, paperSprite == null ? new Color32(212,202,168,255) : Color.white).raycastTarget = true;
        WindowInput.Bind(Surface, this);
        Surface.gameObject.AddComponent<ShopPaperDrag>().Focus = () => host.Focus(this);
        var paper = Surface.gameObject.AddComponent<PaperWindowLayout>();
        paper.Bind(Surface, scene.WindowRoot, 1920);
        Caption(Surface, "Title", skin.TitleText, skin.TitleBounds, title, 44);
        if (skin.Resize != null)
        {
            var resize = WindowUI.Image(WindowUI.Box(Surface, "Resize", 577, 19, 28, 30), skin.Resize, Color.white);
            WindowUI.Button(resize, () => { zoom = (zoom + 1) % 3; paper.SetZoom(zoom == 0 ? 1 : zoom == 1 ? .5f : .75f); });
        }
        if (skin.Seal != null) Image(Surface, skin.Seal, 479, 817, 94, 96);
        var close = WindowUI.Box(Surface, "Close", 619, 19, 28, 30);
        var button = WindowUI.Image(close, skin.Close, Color.white);
        if (!skin.Close) Label(close, "×", 22);
        WindowUI.Button(button, () => host.Close(this));
        notices = source.Read(scene.Session);
        Draw();
        updates = scene.Session.Get<CounterSecuritySession>().CounterActions.Subscribe(c => { if (c.Outcome is SecurityOutcome.WantedCapture or SecurityOutcome.Innocent) Draw(); });
    }
    private void Draw()
    {
        if (cards != null) { cards.gameObject.SetActive(false); UnityEngine.Object.Destroy(cards.gameObject); }
        cards = skin.GridBounds.Create(Surface, "Notices");
        for (int slot = 0; slot < 9 && page * 9 + slot < notices.Count; slot++)
        {
            var notice = notices[page * 9 + slot];
            var card = WindowUI.Box(cards, notice.Id.FullId, 194 * (slot % 3), 224 * (slot / 3), 178, 216);
            if (skin.Frame != null && skin.FrameTint.a > 0)
                WindowUI.Image(card, skin.Frame, skin.FrameTint).type = skin.FrameMode;
            var art = notice.Portrait;
            var portrait = scene.ViewResources.Art(art);
            if (portrait == null && notice.Id.Source == Resources.ResourceId.VanillaSource) skin.Portraits.TryGetValue(notice.Id.Id, out portrait);
            if (portrait != null)
                WindowUI.Image(skin.PortraitBounds.Create(card, "Portrait"), portrait, Color.white).type = UnityEngine.UI.Image.Type.Simple;
            Caption(card, "Name", skin.NameText, skin.NameBounds, notice.Name.Resolve(scene.Session.Text), 19);
            if (notice.PrintedReward != null) Caption(card, "Reward", skin.RewardText, skin.RewardBounds, notice.PrintedReward, 18);
            if (skin.Cross != null && scene.Session.Player.Get<StoryFlags>().Get<bool>("arrested/" + notice.Id.FullId))
                WindowUI.Image(skin.CrossBounds.Create(card, "Cross"), skin.Cross, Color.white);
        }
        if (page > 0) Turn("◀", 50, -1);
        if ((page + 1) * 9 < notices.Count) Turn("▶", 125, 1);
    }
    private void Turn(string text, int x, int step)
    {
        var r = WindowUI.Box(cards, text, x, 680, 58, 38);
        var action = WindowUI.Image(r, null, skin.Ink);
        var label = WindowUI.Label(WindowUI.Stretch(r, "Label"), scene.ViewResources.Font, 22, TextAlignmentOptions.Center);
        label.text = text;
        WindowUI.Button(action, () => { page += step; Draw(); });
    }
    private void Caption(RectTransform parent, string name, TradeTabletArtwork.Caption? style, TradeTabletArtwork.Bounds bounds, string text, int size)
    {
        if (style.HasValue) style.Value.Build(parent, name).text = text;
        else Label(bounds.Create(parent, name), text, size);
    }
    private void Label(RectTransform slot, string text, int size)
    {
        var label = WindowUI.Label(slot, scene.ViewResources.Font, size, TextAlignmentOptions.Center);
        label.color = skin.Ink; label.text = text;
    }
    private static void Image(RectTransform parent, Sprite sprite, int x, int y, int w, int h)
    {
        if (sprite != null) WindowUI.Image(WindowUI.Box(parent, sprite.name, x,y,w,h), sprite, Color.white).raycastTarget = false;
    }
    public void BringToFront() => Surface.SetAsLastSibling();
    public void Unmount() { updates?.Dispose(); updates = null; notices = null; if (Surface != null) UnityEngine.Object.Destroy(Surface.gameObject); Surface = null; scene = null; host = null; }
}
