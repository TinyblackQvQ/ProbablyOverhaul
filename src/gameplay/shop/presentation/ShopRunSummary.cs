using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static ProbablyOverhaul.Unity.RunSummaryWidgets;
using Object = UnityEngine.Object;

namespace ProbablyOverhaul.Unity;

/// <summary>Owns the ending and summary overlays for one shop and routes their buttons back to that shop.</summary>
internal sealed partial class ShopRunSummary : IWindow
{
    private readonly ShopSession shop;
    private readonly ShopViewResources visuals;
    private readonly Action menu;
    private readonly Func<bool> resume;
    private WindowHost host;
    private RectTransform root;
    private readonly List<GameObject> pages = new();
    private readonly List<(Button Button, Sprite Normal)> tabs = new();
    private ShopRunStatisticsSnapshot stats;
    private GameObject intro;
    private RectTransform worldShade;
    private bool isSummary, closed;

    internal ShopRunSummary(ShopViewResources visuals, ShopSession shop, Action menu, Func<bool> resume)
    {
        this.shop = shop; this.visuals = visuals; this.menu = menu; this.resume = resume;
    }

    public void Mount(WindowHost host)
    {
        this.host = host;
        root = (RectTransform)new GameObject("PO Ending",typeof(RectTransform),typeof(Canvas)).transform;
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32760;
        var scaler = root.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920,1080);
        scaler.matchWidthOrHeight = .5f;
        root.gameObject.AddComponent<GraphicRaycaster>();
        root.gameObject.AddComponent<Image>().color = Color.clear;
        // The reason card leaves the shop's HUD in view. The report then covers the entire scene.
        worldShade = WindowUI.Stretch(visuals.Canvas.transform,"Ending world shade");
        worldShade.SetAsFirstSibling();
        worldShade.gameObject.AddComponent<Image>().color = Color.black;
        try
        {
            ShowReason();
            if (visuals.EndingMusic)
            {
                var player = root.gameObject.AddComponent<AudioSource>();
                player.clip = visuals.EndingMusic;
                player.volume = visuals.GetMusicVolume?.Invoke() ?? 1;
                player.Play();
            }
        }
        catch { Unmount(); throw; }
    }

    private static RectTransform Center(Transform parent,string name,float x,float y,float width,float height)
    {
        var rect = Rect(parent,name);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f,.5f);
        rect.anchoredPosition = new Vector2(x,y);
        rect.sizeDelta = new Vector2(width,height);
        return rect;
    }

    private (string Reason, string Description) EndingText()
    {
        var id = shop.Ending.Contains("::") ? ResourceId.Parse(shop.Ending) : new ResourceId("ps","ending",shop.Ending);
        var text = shop.Texts.ForSource(id.Source);
        text.TryGet(id.LocalId + ":reason", out var reason);
        text.TryGet(id.LocalId + ":description", out var description);
        if (id.Source == ResourceId.VanillaSource)
        {
            string reasonId = id.Id switch { "buyout_mortgage" => "buyout", "lou_bombed" or "lou_bombed_debt" => "bombed", _ => id.Id };
            string key = "mech_end_" + reasonId + "_reason";
            if (string.IsNullOrEmpty(reason)) reason = M(key);
            if (reason == key) reason = null;
            key = "mech_end_" + (id.Id == "lou_bombed_debt" ? "lou_debt" : id.Id) + "_desc";
            if (string.IsNullOrEmpty(description)) description = M(key);
            if (description == key) description = null;
        }
        return (reason ?? T("ending_unknown", "Game Over"), description ?? "");
    }

    private void ShowReason()
    {
        var panel = Center(root,"reason",0,0,1520,880);
        intro = panel.gameObject;
        var b = new SummaryLayout(visuals,panel);
        SummaryLayout.Plate(panel,b.Art("confirmation_dialog_2x"));
        var picture = Center(panel,"illustration",9.25f,109,1202,554);
        SummaryLayout.Plate(picture,b.Art("wall")).preserveAspect = true;
        var ending = EndingText();
        var title = b.Text(Center(panel,"title",0,-199,1520,138.3f),ending.Reason,40,Teal);
        title.alignment = TextAlignmentOptions.Center;
        var body = b.Text(Center(panel,"description",0,-287.2f,1320,120.4f),"",29,Teal);
        body.alignment = TextAlignmentOptions.TopLeft;
        TextPlayback.Show(body,"  " + ending.Description,visuals.Typewriter ? visuals.RevealText : null);
        var action = Center(panel,"continue",13.4f,-386,300,49.75f);
        var face = SummaryLayout.Plate(action,b.Art("blue_button_2x"));
        var caption = Rect(action,"caption"); Stretch(caption);
        var text = b.Text(caption,shop.Text("MainMenu","new_continue"),24,Teal,true);
        text.alignment = TextAlignmentOptions.Center;
        var button = SummaryLayout.Click(action,face,ShowPages,null,null);
        EventSystem.current?.SetSelectedGameObject(button.gameObject);
    }

    private void ShowPages()
    {
        if (isSummary || closed) return;
        var book = shop.Get<IShopRunStatistics>();
        stats = book.Snapshot();
        isSummary = true;
        root.GetComponent<Image>().color = Color.black;
        intro.SetActive(false);
        root.name = "PO RunSummary";
        var rect = Center(root,"panel",0,0,1280,920);
        SummaryLayout.Plate(rect,new SummaryLayout(visuals,rect).Art("panel"));
        var content = Rect(rect, "content");
        Stretch(content);
        content.offsetMin = new Vector2(40,32);
        content.offsetMax = new Vector2(-40,-32);
        Vertical(content, 16);
        var b = new SummaryLayout(visuals,content);
        Header(b);
        b.AddSeparator();
        (string Name, Action<SummaryLayout> Draw)[] sections = {
            (T("tab_overview","Overview"), Overview), (M("mech_credits"), MoneyPage),
            (T("tab_expenses","Expenses"), Expenses), (T("tab_station","Station"), Station),
            (T("tab_nights","Nights Out"), Nights), (U("inte_security"), Crime)
        };
        b.BeginRow(12, TextAnchor.MiddleLeft);
        for (int i = 0; i < sections.Length; i++)
        {
            int index = i;
            var button = b.AddButton(sections[i].Name, () => Select(index));
            tabs.Add((button,button.image.sprite));
        }
        b.End();
        b.BeginColumn(0);
        var pageHost = b.CurrentContainer;
        b.End();
        Expand(pageHost);
        var layout = pageHost.gameObject.AddComponent<LayoutElement>();
        layout.flexibleHeight = layout.flexibleWidth = 1;
        foreach (var section in sections)
        {
            var page = Rect(pageHost, "page");
            Vertical(page, 18);
            pages.Add(page.gameObject);
            section.Draw(new SummaryLayout(visuals,page));
        }
        b.BeginRow(16, TextAnchor.MiddleLeft);
        long minutes = (long)Math.Floor(Math.Max(0, stats.PlayedSeconds) / 60);
        Label(b,T("play_time","{0} h {1} min played",minutes / 60,minutes % 60),18,Grey,wrap:false);
        b.AddFlexibleSpace();
        if (resume != null) b.AddButton(shop.Text("MainMenu","new_continue"), () => { if (resume()) host.Close(this); });
        b.AddButton(U("esc_main_menu"), () => Exit(menu));
        b.End();
        Select(0);
    }

    private void Select(int index)
    {
        for (int i = 0; i < pages.Count; i++)
        {
            pages[i].SetActive(i == index);
            var tab = tabs[i];
            bool selected = i == index;
            tab.Button.image.sprite = selected && tab.Button.spriteState.pressedSprite ? tab.Button.spriteState.pressedSprite : tab.Normal;
            tab.Button.GetComponentInChildren<TMP_Text>().color = selected ? DarkTeal : Teal;
            tab.Button.interactable = !selected;
        }
    }
    private void Exit(Action action)
    {
        if (closed) return;
        host.Close(this);
        action();
    }
    public void Unmount()
    {
        if (closed) return;
        closed = true;
        if (worldShade) { worldShade.gameObject.SetActive(false); Object.Destroy(worldShade.gameObject); }
        if (root) { root.gameObject.SetActive(false); Object.Destroy(root.gameObject); }
        pages.Clear();
        tabs.Clear();
    }

    private string T(string suffix, string english, params object[] args)
    {
        string key = "ui_run_summary_" + suffix;
        string value = shop.Text("UI",key);
        string template = string.IsNullOrEmpty(value) || value == key ? english : value;
        return args.Length == 0 ? template : string.Format(template,args);
    }
    private string M(string key) => shop.Text("Mechanic",key);
    private string U(string key) => shop.Text("UI",key);
    private string None => M("sec_data_none");

    private void Header(SummaryLayout b)
    {
        var scenario = shop.Catalog.Results.Get(BuiltInFlows.StartingScenarios).Scenarios.FirstOrDefault(s => s.Id.Equals(shop.StartingScenarioId));
        b.BeginRow(24,TextAnchor.MiddleLeft);
        Sprite icon = scenario?.Icon is ResourceId graphic ? visuals.Assets.GetSprite(graphic) :
            scenario?.Id.Source == ResourceId.VanillaSource ? b.Art("icons_" + scenario.Id.Id) : null;
        if (icon)
        {
            float scale = Mathf.Max(1,Mathf.Floor(76 / Mathf.Max(icon.rect.width,icon.rect.height)));
            var slot = Rect(b.CurrentContainer,"scenario_icon");
            float width = icon.rect.width * scale, height = icon.rect.height * scale;
            Width(slot,width); var size = Size(slot); size.minHeight = size.preferredHeight = height;
            SummaryIconBackdrop.Draw(slot,icon,Teal);
            var draw = Rect(slot,"icon"); Stretch(draw); SummaryLayout.Plate(draw,icon);
        }
        b.BeginColumn(8,TextAnchor.MiddleLeft);
        Flexible(b.CurrentContainer);
        Label(b,scenario?.Title?.Value ?? scenario?.Id.Id ?? "",52,White,heading:true,wrap:false);
        Label(b,EndingText().Reason,24,Cream,bold:true,wrap:false);
        b.End();
        if (shop.Difficulty is {} difficulty)
        {
            b.BeginPanel(300,96,TextAnchor.MiddleCenter,8,8);
            var title = Label(b,difficulty.Title?.Value ?? difficulty.Id.Id,32,White,heading:true,wrap:false);
            title.fontStyle |= FontStyles.UpperCase;
            title.alignment = TextAlignmentOptions.Center;
            Label(b,difficulty.Description?.Value ?? "",16,Subtitle,wrap:false).alignment = TextAlignmentOptions.Center;
            b.End();
        }
        b.End();
    }
}
