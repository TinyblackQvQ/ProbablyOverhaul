using ProbablyOverhaul.Shop;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Story.Content;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal abstract class ShopInformationSheet : IWindow, IWindowFocus, IPositionedWindow
{
    protected UnityShopScene Scene { get; private set; }
    protected ShopPanelArtwork Skin { get; private set; }
    private readonly Func<ShopViewResources,ShopPanelArtwork> artwork;
    protected RectTransform[] Parts;
    public RectTransform Surface => Parts?[0];

    protected ShopInformationSheet(UnityShopScene scene, ShopPanelArtwork skin) { Scene = scene; Skin = skin; }
    protected ShopInformationSheet(Func<ShopViewResources,ShopPanelArtwork> artwork) { this.artwork = artwork; }
    protected RectTransform Slot(string key) => Skin.Slot(Parts,key);
    public void Mount(WindowHost host)
    {
        Scene ??= (UnityShopScene)host.Scene;
        Skin ??= artwork(Scene.ViewResources);
        Parts = Skin.Build(Scene.WindowRoot);
        var paper = Surface.gameObject.AddComponent<PaperWindowLayout>();
        paper.Bind(Surface,Scene.WindowRoot,1920);
        WindowInput.BindSurface(Surface,this);
        Surface.gameObject.AddComponent<ShopPaperDrag>().Focus = () => host.Focus(this);
        var close = Skin.Slots.ContainsKey("close") ? Slot("close") : Surface.Find("CloseButton") as RectTransform;
        if (close != null) BindButton(close,() => host.Close(this));
        if (Surface.Find("WindowButton") is RectTransform resize)
        {
            int step = 0;
            BindButton(resize,() => paper.SetZoom((++step % 3) switch { 1 => .75f, 2 => .5f, _ => 1f }));
        }
        Populate();
    }
    private static void BindButton(RectTransform button, Action click)
    {
        var face = button.GetComponent<Image>() ?? WindowUI.Image(button,null,Color.clear);
        face.raycastTarget = true;
        WindowUI.Button(face,click);
    }
    protected abstract void Populate();
    public void BringToFront() => Surface.SetAsLastSibling();
    public virtual void Unmount()
    {
        if (Surface != null) { Surface.gameObject.SetActive(false); UnityEngine.Object.Destroy(Surface.gameObject); }
        Parts = null;
    }
}

internal sealed class SecurityRecordWindow : ShopInformationSheet
{
    internal static readonly Resources.ResourceId ToggleSound = new("ps","sound","security_record/toggle");
    internal SecurityRecordWindow() : base(art => art.SecurityRecord) { }
    protected override void Populate()
    {
        var ledger = Scene.Session.Get<ShopInvestigation>();
        foreach (var row in ledger.RecordFields(Scene.Session))
            Slot(row.Key).GetComponent<TMP_Text>().text = row.Value;
        Scene.Audio.Channel<Audio.EffectsChannel>().Play(ToggleSound);
    }
    public override void Unmount()
    {
        Scene.Audio.Channel<Audio.EffectsChannel>().Play(ToggleSound);
        base.Unmount();
    }
}

internal sealed class ExchangeDirectiveWindow : ShopInformationSheet
{
    internal ExchangeDirectiveWindow() : base(art => art.ExchangeDirective) { }
    protected override void Populate()
    {
        var exchange = Scene.Session.Get<Shop.UndergroundExchange>();
        foreach (var entry in Skin.Slots)
            if (entry.Key.Contains("::")) Parts[entry.Value].gameObject.SetActive(exchange.IsFeatured(Resources.ResourceId.Parse(entry.Key)));
        var extra = exchange.AdditionalLines().ToArray();
        if (extra.Length > 0) AddPages(extra);
        Scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopDocumentWindow.Pickup);
    }
    private void AddPages(string[] lines)
    {
        var art = Scene.ViewResources;
        var insert = WindowUI.Stretch(Surface,"Additional offers");
        insert.offsetMin = new Vector2(28,64);
        insert.offsetMax = new Vector2(-28,-72);
        var background = WindowUI.Image(insert,null,new Color32(197,185,154,255));
        background.raycastTarget = true;
        insert.gameObject.AddComponent<RectMask2D>();
        var label = WindowUI.Label(WindowUI.Stretch(insert,"Offers"),art.Font,24,TextAlignmentOptions.TopLeft);
        label.color = art.TextColor; label.raycastTarget = false;
        label.text = string.Join("\n\n",lines);
        var content = label.rectTransform;
        content.anchorMin = Vector2.up; content.anchorMax = Vector2.one; content.pivot = Vector2.up;
        content.sizeDelta = new Vector2(-24,label.GetPreferredValues(label.text,Math.Max(1,insert.rect.width-24),Mathf.Infinity).y + 16);
        content.anchoredPosition = new Vector2(12,-8);
        var scroll = insert.gameObject.AddComponent<ScrollRect>();
        scroll.content = content; scroll.viewport = insert; scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        insert.gameObject.SetActive(false);
        var page = WindowUI.Box(Surface,"Page",0,0,76,36);
        page.anchorMin = page.anchorMax = page.pivot = new Vector2(1,0);
        page.anchoredPosition = new Vector2(-16,12);
        var face = WindowUI.Image(page,art.ButtonNormal,Color.white);
        var counter = WindowUI.Label(WindowUI.Stretch(page,"Number"),art.Font,22,TextAlignmentOptions.Center);
        counter.text="1/2"; counter.color=art.ButtonTextColor; counter.raycastTarget=false;
        WindowUI.Button(face,() => {
            bool show = !insert.gameObject.activeSelf;
            insert.gameObject.SetActive(show);
            counter.text = show ? "2/2" : "1/2";
            Scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopDocumentWindow.Flip);
        });
    }
    public override void Unmount()
    {
        Scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopDocumentWindow.Drop);
        base.Unmount();
    }
}

internal sealed class ShopRecorderWindow : ShopInformationSheet
{
    internal static readonly Resources.ResourceId OpenSound = new("ps","sound","recorder/open");
    internal static readonly Resources.ResourceId CloseSound = new("ps","sound","recorder/close");
    private readonly List<TMP_Text> lines = new();
    private readonly List<RectTransform> separators = new();
    private ScrollRect scroll;

    internal ShopRecorderWindow(UnityShopScene scene) : base(scene,scene.ViewResources.Recorder) { }
    protected override void Populate()
    {
        scroll = Skin.BindScroll(Parts,Slot("content"));
        Scene.Session.DialogueHistory.Changed += UpdateEntries;
        Render(true);
        Scene.Audio.Channel<Audio.EffectsChannel>().Play(OpenSound);
    }
    private void UpdateEntries() => Render(scroll.verticalNormalizedPosition <= .05f);
    private void Render(bool follow)
    {
        var content = scroll.content;
        content.ForceUpdateRectTransforms();
        int line = 0, separator = 0;
        var padding = Scene.ViewResources.RecorderPadding;
        float left = padding?.left ?? 0, right = padding?.right ?? 0;
        float y = padding?.top ?? 0, spacing = Scene.ViewResources.RecorderRowSpacing;
        foreach (string entry in Scene.Session.DialogueHistory.Entries)
        {
            RectTransform row;
            float height;
            if (entry == "---")
            {
                if (separator == separators.Count) separators.Add(Scene.ViewResources.RecorderSeparator.Build(content,"Separator").rectTransform);
                row = separators[separator++];
                height = Mathf.Max(1,row.sizeDelta.y);
            }
            else
            {
                if (line == lines.Count) lines.Add(Scene.ViewResources.RecorderLine.Build(content,"Line"));
                var text = lines[line++];
                text.text = " " + entry;
                height = text.GetPreferredValues(text.text,Mathf.Max(1,content.rect.width - left - right),Mathf.Infinity).y;
                row = text.rectTransform;
            }
            row.anchorMin = new Vector2(0,1); row.anchorMax = Vector2.one; row.pivot = new Vector2(.5f,1);
            row.anchoredPosition = new Vector2((left-right)*.5f,-y); row.sizeDelta = new Vector2(-left-right,height);
            row.gameObject.SetActive(true);
            y += height + spacing;
        }
        if (line + separator > 0) y -= spacing;
        for (;line < lines.Count;line++) lines[line].gameObject.SetActive(false);
        for (;separator < separators.Count;separator++) separators[separator].gameObject.SetActive(false);
        content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,y + (padding?.bottom ?? 0));
        if (follow) { Canvas.ForceUpdateCanvases(); scroll.verticalNormalizedPosition = 0; }
    }
    public override void Unmount()
    {
        Scene.Session.DialogueHistory.Changed -= UpdateEntries;
        Scene.Audio.Channel<Audio.EffectsChannel>().Play(CloseSound);
        base.Unmount();
    }
}

public interface IShopClienteleWindow : IWindow
{
    void Refresh();
}

internal sealed class ShopClienteleWindow : ShopInformationSheet, IShopClienteleWindow
{
    private readonly ShowcaseVisitors showcase;
    internal ShopClienteleWindow(UnityShopScene scene, CategoryRegistry categories) : base(scene,scene.ViewResources.Clientele)
    { showcase = new ShowcaseVisitors(categories); }
    protected override void Populate()
    {
        var title = Slot("title").GetComponent<TMP_Text>();
        if (Scene.ViewResources.LinkTooltip != null)
            TextLinkHint.Bind(title,Scene.WindowRoot,key => Scene.Session.Text("UI",key),BuildHint,Scene.ViewResources.ControlTooltipPosition);
        else TextLinkHint.Bind(title,Surface,key => Scene.Session.Text("UI",key),null,Scene.ViewResources.ControlTooltipPosition);
        Refresh();
        Scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopWindows.CalendarOpen);
    }
    public override void Unmount()
    {
        Scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopWindows.CalendarOpen);
        base.Unmount();
    }
    private RectTransform BuildHint(string value)
    {
        var skin = Scene.ViewResources.LinkTooltip;
        var view = skin.Build(Scene.WindowRoot);
        var rect = view[0];
        var text = skin.Slot(view,"text").GetComponent<TMP_Text>();
        var pad = Scene.ViewResources.LinkTooltipPadding;
        float width = text.GetPreferredValues(value).x > 240 ? 400 : 240;
        float height = Mathf.Ceil(text.GetPreferredValues(value,width-pad.horizontal,Mathf.Infinity).y);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.sizeDelta = new Vector2(width,height + pad.vertical);
        rect.localScale = Vector3.one * (Scene.WindowRoot.rect.width / 1920f);
        text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(pad.left,pad.bottom);
        text.rectTransform.offsetMax = new Vector2(-pad.right,-pad.top);
        text.text = value;
        return rect;
    }
    public void Refresh()
    {
        var shop = Scene.Session;
        string T(string key) => shop.Text("UI",key);
        var visitors = shop.Get<RegularVisitors>();
        int count = visitors.Count();
        var merch = showcase.LeadingCategory(shop,out _);
        Slot("merchandise").GetComponent<TMP_Text>().text = merch == null ? T("ui_clientele_no_merch_detected") :
            "- " + T("ui_clientele_buyer") + " (" + merch.DisplayName + ")";
        Slot("title").GetComponent<TMP_Text>().text = string.Format(T("ui_clientele_random"),count) +
            " <link=\"ui_clientele_normal_tooltip\"><sprite name=\"info\" tint=1></link>";
        int chance = visitors.TokenChance();
        var arrivals = new StringBuilder();
        if (chance > 0 && shop.Catalog.TryGetCustomer(OpeningSchedule.Customer("scavGeneral"),out var scavenger))
        {
            var definition = shop.GetGrid(Shop.ShopArea.DisplayCase);
            foreach (var entry in definition.Placed)
                if (entry.Item.Definition.Id.Equals(ShopStoryContent.Token))
                {
                    arrivals.Append("- ").Append(entry.Item.DisplayName).Append(": ")
                        .Append(scavenger.LocalizedName?.ResolveIn(shop.Texts, shop.Text) ?? scavenger.Name).Append(" (").Append(chance).Append("%)");
                    break;
                }
        }
        if (WaterMerchants.Sign(shop) is { } sign && shop.Catalog.TryGetCustomer(OpeningSchedule.Customer(WaterMerchants.Supplier(shop)),out var supplier))
        {
            if (arrivals.Length > 0) arrivals.AppendLine();
            arrivals.Append("- ").Append(sign.DisplayName).Append(": ")
                .Append(supplier.LocalizedName?.ResolveIn(shop.Texts, shop.Text) ?? supplier.Name).Append(" (75%)");
        }
        foreach (var display in visitors.DisplayVisitors())
        {
            if (!shop.Catalog.TryGetCustomer(display.Customer,out var guest)) continue;
            if (arrivals.Length > 0) arrivals.AppendLine();
            arrivals.Append("- ").Append(display.Item.DisplayName).Append(": ").Append(guest.LocalizedName?.ResolveIn(shop.Texts, shop.Text) ?? guest.Name)
                .Append(" (").Append(display.Rule.Chance(shop)).Append('%').Append(display.Rule.ChanceSuffix(shop)).Append(')');
        }
        if (arrivals.Length == 0) for (int i = 0; i < count; i++) arrivals.Append("- ").AppendLine(T("ui_clientele_random_customer"));
        Slot("arrivals").GetComponent<TMP_Text>().text = arrivals.ToString();
    }
}
