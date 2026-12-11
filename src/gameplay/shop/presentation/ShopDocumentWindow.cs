using ProbablyOverhaul.Dialogue;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public class DocumentLayout
{
    public GameObject Panel, Book;
    public IList<GameObject> Books;
    public Button Left, Right;
    public TMP_Text Page, Title, Body, Signature, Tested, Purity, Label;
    public Slider Opacity;
    public Image Logo;
    public Image Paper, Quality;
    public Sprite Background;
    public (Image Image, Sprite DefaultSprite)[] PageBackgrounds;
    public Button Match, Confront;
    public Button[] Close;
    public (GameObject Handle, bool IgnoreClamp)[] Drag;
}

public class ShopDocumentWindow : IWindow, IWindowFocus, Presentation.IPositionedWindow, Runtime.IUpdatable, I18n.ILanguageRoot
{
    public RectTransform Surface => (RectTransform)view.Panel.transform;
    private readonly DocumentLayout view;
    private readonly IGameItem item;
    private readonly RectTransform layer;
    private readonly ShopSession shop;
    private readonly EffectsChannel audio;
    private readonly Action closed;
    private readonly WindowPanel panel;
    private int page;
    internal static readonly ResourceId Pickup = new("ps", "sound", "paper/pickup"), Drop = new("ps", "sound", "paper/drop"), Flip = new("ps", "sound", "paper/flip");
    private IWaterTestStrip strip;
    private IGameItem bottle;
    private int bottleVersion;
    private bool owned, customerStock, mayDiscuss;
    private static readonly string[] Colors = { "#3d823f", "#7ab053", "#ccb987", "#ba8953", "#9b4a3d", "#74313b" };
    private readonly ItemDocumentWindow document;
    private IDisposable language;
    internal ShopDocumentWindow(DocumentLayout view, ItemDocumentWindow document, IGameItem item, RectTransform layer, ShopSession shop, EffectsChannel audio, Action closed)
    {
        this.document = document;
        this.view = view; this.item = item; this.layer = layer; this.shop = shop; this.audio = audio; this.closed = closed;
        panel = new WindowPanel(view.Panel);
    }
    public void Mount(WindowHost host)
    {
        panel.Mount(layer, this);
        foreach (var handle in view.Drag)
        {
            var drag = handle.Handle.GetComponent<ShopPaperDrag>() ?? handle.Handle.AddComponent<ShopPaperDrag>();
            drag.IgnoreClamp = handle.IgnoreClamp; drag.Focus = () => host.Focus(this);
        }
        foreach (var button in view.Close) WindowControls.Bind(button, () => host.Close(this));
        if (view.Opacity != null)
        {
            view.Opacity.onValueChanged.AddListener(ApplyOpacity);
            ApplyOpacity(view.Opacity.value);
        }
        if (view.Book != null)
        {
            foreach (var book in view.Books) book.SetActive(book == view.Book);
            WindowControls.Bind(view.Left, () => Turn(page - 1, true)); WindowControls.Bind(view.Right, () => Turn(page + 1, true)); Turn(0, false);
            language = shop.Texts.MountRoot(this);
        }
        else if (view.Tested != null && item.TryGet(out strip) && strip.PurityBasisPoints is int purity)
        {
            int band = WaterTestStrip.Band(purity);
            view.Tested.text = shop.Text("Mechanic", "mech_tooltip_tested") + "\n" + Grade(band);
            view.Purity.text = (purity / 100m).ToString("F2") + "%";
            WindowControls.Bind(view.Match, () =>
            {
                if (strip.Match(shop)) audio.Play(WaterScannerWindow.PrintSound);
                RefreshLabel();
            });
            WindowControls.Bind(view.Confront, () =>
            {
                if (strip.Confront(shop)) audio.Play(InspectionWindow.Exposed);
                RefreshLabel();
            });
            RefreshLabel();
            if (ColorUtility.TryParseHtmlString(Colors[band], out var color)) view.Quality.color = color;
        }
        else if (view.Title != null || view.Paper != null)
        {
            language = shop.Texts.MountRoot(this);
        }
        audio.Play(Pickup);
    }
    public void OnLanguageChanged(I18n.LanguageChange change)
    {
        if (view.Title != null)
        {
            var (body, signature) = document.ReadText?.Invoke(item) ?? (item.Description ?? "", "");
            view.Title.text = document.ReadTitle?.Invoke(item) ?? item.DisplayName;
            view.Body.text = body;
            if (view.Signature != null) view.Signature.text = signature;
        }
        ApplyBackgroundSprite(view.Book != null ? page : -1);
    }
    private void ApplyBackgroundSprite(int pageIndex)
    {
        string locale = shop.Texts.Locale;
        var catalogAssets = shop.Catalog.Results.Get(Content.BuiltInFlows.Assets);
        if (view.Book != null)
        {
            if (view.PageBackgrounds != null && (uint)pageIndex < (uint)view.PageBackgrounds.Length &&
                view.PageBackgrounds[pageIndex].Image is { } pageImage)
                pageImage.sprite = ShopArtwork.ResolveDocumentSprite(catalogAssets, document, pageIndex, locale)
                    ?? view.PageBackgrounds[pageIndex].DefaultSprite;
            return;
        }
        if (view.Paper != null)
            view.Paper.sprite = ShopArtwork.ResolveDocumentSprite(catalogAssets, document, -1, locale) ?? view.Background;
    }
    private void ApplyOpacity(float value)
    {
        var tint = view.Logo.color; tint.a = Mathf.Clamp01(value); view.Logo.color = tint;
    }
    private string Grade(int band) => shop.Text("Mechanic", "mech_condition_" + WaterQualityLabel.Grades[band]);
    public void OnUpdate(double elapsed)
    {
        if (strip == null) return;
        var target = strip.TestedContainer;
        if (target != bottle || (target?.Components.InformationVersion ?? 0) != bottleVersion ||
            owned != shop.Player.HeldItems.Contains(target) || customerStock != VisitTradeStock.Contains(shop.CurrentVisit, target) ||
            mayDiscuss != (shop.Get<ShopCounterTrade>().CanDiscussTrade && !shop.Get<DialogueSession>().IsActive)) RefreshLabel();
    }
    private void RefreshLabel()
    {
        bottle = strip.TestedContainer;
        owned = shop.Player.HeldItems.Contains(bottle);
        customerStock = VisitTradeStock.Contains(shop.CurrentVisit, bottle);
        mayDiscuss = shop.Get<ShopCounterTrade>().CanDiscussTrade && !shop.Get<DialogueSession>().IsActive;
        bottleVersion = bottle?.Components.InformationVersion ?? 0;
        view.Label.text = bottle?.TryGet<IWaterQualityLabel>(out var label) == true ?
            shop.Text("Mechanic", "mech_tooltip_labeled") + "\n" + Grade(WaterTestStrip.Band(label.DisplayPurity)) : "";
        view.Match.gameObject.SetActive(strip.CanMatch(shop));
        view.Confront.gameObject.SetActive(strip.CanConfront(shop));
    }
    private void Turn(int next, bool sound)
    {
        int count = view.Book.transform.childCount;
        page = Mathf.Clamp(next, 0, count - 1);
        for (int i = 0; i < count; i++) view.Book.transform.GetChild(i).gameObject.SetActive(i == page);
        view.Left.gameObject.SetActive(page > 0); view.Right.gameObject.SetActive(page + 1 < count);
        view.Page.text = string.Format(shop.Text("UI", "ui_page_indicator"), page + 1, count);
        ApplyBackgroundSprite(page);
        if (sound) audio.Play(Flip);
    }
    public void BringToFront() => panel.Focus();
    public void Unmount()
    {
        language?.Dispose();
        language = null;
        if (view.Paper != null) view.Paper.sprite = view.Background;
        if (view.PageBackgrounds != null)
            for (int i = 0; i < view.PageBackgrounds.Length; i++)
                if (view.PageBackgrounds[i].Image != null) view.PageBackgrounds[i].Image.sprite = view.PageBackgrounds[i].DefaultSprite;
        if (view.Opacity != null) view.Opacity.onValueChanged.RemoveListener(ApplyOpacity);
        panel.Unmount();
        foreach (var button in view.Close) button.onClick.RemoveAllListeners();
        if (strip != null)
        {
            view.Match.onClick.RemoveAllListeners();
            view.Confront.onClick.RemoveAllListeners();
            strip = null; bottle = null;
        }
        if (view.Book != null) { view.Left.onClick.RemoveAllListeners(); view.Right.onClick.RemoveAllListeners(); }
        foreach (var handle in view.Drag)
            if (handle.Handle.TryGetComponent<ShopPaperDrag>(out var drag)) drag.Focus = null;
        audio.Play(Drop); closed();
    }
}
