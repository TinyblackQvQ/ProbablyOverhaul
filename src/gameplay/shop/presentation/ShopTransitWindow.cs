using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Items;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.I18n;

namespace ProbablyOverhaul.Unity;

public class TransitLayout
{
    public ShopPanelArtwork Scavenging;
    public Func<RectTransform, TransitWidgets> Instantiate;
    public Func<RectTransform, Button> ReturnButton;
    public readonly Dictionary<string, Sprite> Backdrops = new(StringComparer.Ordinal);
    public readonly Dictionary<string, MerchantStageLayout> TradeAreas = new(StringComparer.Ordinal);
    public Color Track, ImagePlate, Header;
    public Func<TMP_FontAsset> Font;
}
public class MerchantStageLayout
{
    public GameObject Scenery;
    public SpriteRenderer SceneryRenderer;
    public Sprite DefaultBackdrop;
    public Func<Rect> TabletViewport;
    public TradeTabletArtwork.Control ReturnButton;
    public TradeTabletArtwork.Caption ReturnCaption, Balance;
    public Func<string> ReturnLabel;
    public float ReferenceWidth { get; set; }
    public Color BalanceInk;
    public ColorBlock ReturnInk;
    public Vector2 BalancePosition;
    public string Currency { get; set; }
    private readonly Func<int,int,Vector2?> front, back;
    public MerchantStageLayout(Func<int,int,Vector2?> front, Func<int,int,Vector2?> back)
    { this.front = front; this.back = back; }

    public const int ExpandedCounterWidth = 14;
    public const int ExpandedCounterHeight = 21;
    public const int ExpandedCounterMinHeight = 10;
    public const int ExpandedCounterBagGap = 4;

    public void PositionCounters(Vector2 viewport, Action<ShopArea,Vector2> place)
    {
        int width = (int)viewport.x, height = (int)viewport.y;
        if (front(width,height) is { } stock) place(ShopArea.FrontCounter,stock);
        if (back(width,height) is { } counter) place(ShopArea.Counter,counter);
    }

    /// <summary>Clamps an expanded merchant counter's visible row count so it clears an overlapping carried-bag window by <paramref name="bagGap"/> canvas pixels (matching upstream EmporiumEntry.FitExpandedFrontCounterAboveBag).</summary>
    public static int ComputeFittedCounterHeight(
        float counterLeft, float counterTop, float counterWidth,
        float bagLeft, float bagTop, float bagWidth,
        float chromeHeight, float cellSize, int defaultHeight,
        int minHeight = ExpandedCounterMinHeight, float bagGap = ExpandedCounterBagGap)
    {
        if (cellSize <= 0f || defaultHeight <= minHeight) return defaultHeight;
        if (bagLeft + bagWidth <= counterLeft || counterLeft + counterWidth <= bagLeft) return defaultHeight;
        int fitted = Mathf.FloorToInt((bagTop - counterTop - bagGap - chromeHeight) / cellSize);
        return Math.Clamp(fitted, minHeight, defaultHeight);
    }
}
public class TransitWidgets
{
    public RectTransform transform, window, cardsHost, trackHost;
    public TMP_Text title, travelLabel;
    public Button closeButton, travelButton, prevButton, nextButton;
    public CanvasGroup travelGroup;
    public Sprite connector, station, cardPlate, cardHeaderPlate, cardOutlineNormal, cardOutlineSelected, cardOutlineUnavailable;
    public TMP_FontAsset fontLubrifont, fontNotoRegular;
    public Func<string, Sprite> GetImage;
}

/// <summary>Registered transit windows receive the chosen instance. Selection transfers no ownership.</summary>
public interface ITravelDestinationWindow : IWindow
{
    void SelectBackpack(IGameItem backpack);
}

public class ShopTransitWindow : ITravelDestinationWindow, IWindowFocus, ILanguageRoot
{
    private readonly TransitLayout assets;
    private readonly RectTransform parent;
    private readonly ShopSession shop;
    private readonly Action<OutsideDestinationDefinition, IGameItem> go;
    private TransitWidgets frame;
    private readonly List<OutsideDestinationDefinition> routes = new();
    private readonly List<GameObject> built = new();
    private readonly List<(Image Image, OutsideDestinationDefinition Route)> outlines = new();
    private OutsideDestinationDefinition selected;
    private Audio.EffectsChannel effects;
    private IDisposable language;
    private int page;
    private IGameItem backpack;
    public void SelectBackpack(IGameItem item) => backpack = item;
    internal ShopTransitWindow(TransitLayout assets, RectTransform parent, ShopSession shop, Action<OutsideDestinationDefinition, IGameItem> go)
    { this.assets = assets; this.parent = parent; this.shop = shop; this.go = go; }
    public void Mount(WindowHost host)
    {
        if (!shop.CanOpenTransit) { host.Close(this); return; }
        effects = ((UnityShopScene)host.Scene).Audio.Channel<Audio.EffectsChannel>();
        frame = assets.Instantiate(parent);
        WindowInput.Bind(frame.transform, this);
        WindowControls.Bind(frame.closeButton, () => { effects.Play(ShopSounds.PanelBack); host.Close(this); });
        WindowControls.Bind(frame.travelButton, () =>
        {
            if (selected == null || !shop.CanTravelTo(selected)) return;
            effects.Play(ShopSounds.PanelBack);
            var destination = selected;
            var chosen = backpack;
            host.Close(this);
            go(destination, chosen);
        });
        WindowControls.Bind(frame.prevButton, () => Page(page - 1));
        WindowControls.Bind(frame.nextButton, () => Page(page + 1));
        frame.transform.gameObject.SetActive(true);
        BringToFront();
        routes.Clear();
        foreach (var route in shop.Catalog.OutsideDestinations)
            if (route.Discovered.Value(shop)) routes.Add(route);
        var size = frame.window.rect.size;
        if (size.x > 0 && size.y > 0) frame.transform.localScale = Vector3.one * Mathf.Min(parent.rect.width / size.x, parent.rect.height / size.y, 1f);
        page = 0;
        language = shop.Texts.MountRoot(this);
    }
    public void OnLanguageChanged(LanguageChange change)
    {
        frame.title.text = shop.Text("UI", "ui_transit_title");
        frame.travelLabel.text = shop.Text("UI", "ui_transit_travel");
        Page(page);
    }
    private void Page(int value)
    {
        ClearCards();
        if (page != value) selected = null;
        page = value;
        int start = page * 5, count = Mathf.Min(5, routes.Count - start);
        ImageAt(frame.trackHost, "Track", 0, 175, 1728, 16, null, assets.Track);
        for (int i = 0; i < count; i++)
        {
            var route = routes[start + i];
            float x = (5 - count) * 176 + i * 352;
            ImageAt(frame.trackHost, "Connector", 65 + x, 10, 133, 174, frame.connector, Color.white);
            ImageAt(frame.trackHost, "Station", 44 + x, 161, 42, 42, frame.station, Color.white);
            ImageAt(frame.cardsHost, "Shadow", x - 8, 8, 320, 448, frame.cardPlate, new Color(0, 0, 0, .25f));
            var card = ImageAt(frame.cardsHost, route.Id.Id, x, 0, 320, 448, frame.cardPlate, Color.white);
            ImageAt(card.transform, "Header", 0, 0, 320, 42, frame.cardHeaderPlate, new Color(1,1,1,.05f));
            var header = Label(card.transform, 2, 0, 316, 42, 24, frame.fontLubrifont);
            header.fontStyle = FontStyles.UpperCase; header.text = route.Title?.ResolveIn(shop.Texts, shop.Text) ?? route.Name;
            var plate = ImageAt(card.transform, "Background", 12, 54, 296, 168, null, assets.ImagePlate);
            var catalogAssets = shop.Catalog.Results.Get(Content.BuiltInFlows.Assets);
            var art = catalogAssets?.GetSprite(route.PreviewSprite ?? ShopArtwork.DestinationPreview(route.Id))
                ?? frame.GetImage(route.ImageKey ?? route.Id.Id);
            plate.gameObject.AddComponent<RectMask2D>();
            if (art != null && art.rect.width > 0 && art.rect.height > 0)
            {
                float scale = Mathf.Max(296 / art.rect.width, 168 / art.rect.height);
                int w = Mathf.CeilToInt(art.rect.width * scale), h = Mathf.CeilToInt(art.rect.height * scale);
                ImageAt(plate.transform, "Destination", (296 - w) / 2f, (168 - h) / 2f, w, h, art, Color.white).type = Image.Type.Simple;
            }
            bool enabled = shop.CanTravelTo(route);
            if (!enabled) Label(card.transform, 12, 240, 296, 25, 18, frame.fontNotoRegular).text = shop.Text("UI", "ui_transit_unavailable");
            if (shop.GetOutingEvents() != null)
            {
                DrawEventDetails(card.rectTransform,route, enabled ? 234 : 270);
            }
            outlines.Add((ImageAt(card.transform, "Outline", 0, 0, 320, 448, frame.cardOutlineNormal, Color.white), route));
            var choose = WindowUI.Button(card, () => { selected = route; effects.Play(ShopSounds.PanelButton); Select(); });
            choose.transition = Selectable.Transition.None;
        }
        frame.prevButton.gameObject.SetActive(routes.Count > 5);
        frame.nextButton.gameObject.SetActive(routes.Count > 5);
        frame.prevButton.interactable = page > 0; frame.nextButton.interactable = start + count < routes.Count;
        Select();
    }
    private void DrawEventDetails(RectTransform card, OutsideDestinationDefinition route, int y)
    {
        RectTransform body = null;
        float offset = 0;
        foreach (var e in shop.GetOutingEvents().ActiveOutings(shop,route.Id))
        {
            if (body == null)
            {
                var box = At(card,"Events",12,y,296,432-y);
                var scroll = WindowUI.MountScrollSurface(box,null,false,out _);
                body = scroll.content; body.anchorMin = body.anchorMax = body.pivot = new Vector2(0,1);
            }
            Line(e.Title.ResolveIn(shop.Texts, shop.Text),22,e.Tone);
            int days = shop.GetOutingEvents().RemainingOutingDays(e.Id);
            Line(shop.Texts.Bind(OutingEvents.TransitText,days == 1 ? "today" : "days_left").Format(days),16,0);
            if (e.Description != null) Line(e.Description.ResolveIn(shop.Texts, shop.Text),17,0);
            foreach (var effect in e.Details) Line(effect.Text.ResolveIn(shop.Texts, shop.Text),17,effect.Polarity);
            offset += 8;
        }
        if (body != null) body.sizeDelta = new Vector2(296,offset);
        void Line(string value,int size,int polarity)
        {
            var line = Label(body,0,offset,292,24,size,frame.fontNotoRegular);
            line.alignment = TextAlignmentOptions.Left; line.text = value; line.raycastTarget = false;
            if (polarity != 0) line.color = polarity > 0 ? new Color(.55f,.82f,.54f) : new Color(.94f,.55f,.50f);
            float height = Mathf.Max(24,line.GetPreferredValues(value,292,0).y);
            line.rectTransform.sizeDelta = new Vector2(292,height);
            offset += height + 2;
        }
    }
    private void Select()
    {
        foreach (var entry in outlines)
            entry.Image.sprite = !shop.CanTravelTo(entry.Route) ? frame.cardOutlineUnavailable :
                entry.Route == selected ? frame.cardOutlineSelected : frame.cardOutlineNormal;
        frame.travelButton.interactable = selected != null && shop.CanTravelTo(selected);
        frame.travelGroup.alpha = frame.travelButton.interactable ? 1 : .4f;
    }
    private RectTransform At(Transform parent, string name, float x, float y, float w, float h)
    {
        var rect = WindowUI.Box(parent, name, x, y, w, h);
        if (parent == frame.cardsHost || parent == frame.trackHost) built.Add(rect.gameObject);
        return rect;
    }
    private Image ImageAt(Transform parent, string name, float x, float y, float w, float h, Sprite sprite, Color color)
    {
        return WindowUI.Image(At(parent, name, x, y, w, h), sprite, color);
    }
    private TMP_Text Label(Transform parent, float x, float y, float w, float h, int pixels, TMP_FontAsset font)
    {
        var label = WindowUI.Label(At(parent, "Label", x, y, w, h), assets.Font?.Invoke() ?? font, pixels, TextAlignmentOptions.Center);
        label.color = assets.Header;
        return label;
    }
    private void ClearCards()
    {
        foreach (var obj in built) { obj.SetActive(false); UnityEngine.Object.Destroy(obj); }
        built.Clear(); outlines.Clear();
    }
    public void BringToFront() => frame.transform.SetAsLastSibling();
    public void Unmount()
    {
        language?.Dispose(); language = null;
        if (frame != null)
        {
            frame.transform.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(frame.transform.gameObject);
        }
        frame = null; routes.Clear(); built.Clear(); outlines.Clear(); selected = null; backpack = null;
    }
}
