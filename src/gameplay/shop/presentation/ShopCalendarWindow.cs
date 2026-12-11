using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public interface IShopCalendarWindow : IWindow
{
    void ShowStatus();
    void Refresh();
}

public interface IMorningReportWindow : IWindow { void ShowReport(); }

public class CalendarLayout
{
    public GameObject UIPanel, calendarSection, nightlyReportSection, statusSection, landlordNoticeBox, mentorNoticeBox, redeemedTokenTitle;
    public Button calendarButton, nightlyReportButton, statusButton;
    public Button[] Close;
    public Color selectedColor, normalColor;
    public Sprite startAndFinish, startAndFinishTop, first, last, middle, firstTop, lastTop, middleTop;
    public TMP_Text detailNameTMP, detailDescriptionTMP, storeAttractivenessTMP, landlordTMP, mentorTMP, currentCreditTMP, totalWealthTMP, redeemedTokenTMP;
    public Image baseMeter, projectorMeter, trashMeter;
    public RectTransform ReportRows, PerkRows;
    public TradeTabletArtwork.Caption? ReportText;
    public Color Positive, Negative, Neutral;
    public Sprite PerkBackground;
    public Vector2 PerkSize;
    public Func<Perks.PerkDefinition,Sprite> PerkIcon;
    public Func<CalendarDay> CreateDay;
    public Action<TMP_Text> ApplyFont;
}
public class CalendarDay
{
    public GameObject gameObject, todayBackground;
    public TMP_Text dayTMP;
    public Func<CalendarNote> CreateEvent;
    public readonly List<CalendarNote> eventElements = new();
}
public class CalendarNote
{
    public GameObject gameObject;
    public TMP_Text eventTMP;
    public Image backgroundImage, topImage;
}

public class ShopCalendarWindow : IShopCalendarWindow, IMorningReportWindow, IWindowFocus
{
    private readonly ShopSession shop;
    private readonly CalendarLayout art;
    private readonly Action<string> showHint;
    private readonly RectTransform layer;
    private readonly WindowPanel panel;
    private Audio.EffectsChannel effects;
    private readonly List<CalendarDay> days = new();
    private static readonly ProbablyOverhaul.Resources.ResourceId CalendarId=new("ps","interface","calendar");
    private int currentTab;
    internal ShopCalendarWindow(ShopSession shop, CalendarLayout art, RectTransform layer, Action<string> showHint)
    { this.shop = shop; this.art = art; this.layer = layer; this.showHint = showHint; panel = new WindowPanel(art.UIPanel); }
    private string Text(string key, params object[] args) => string.Format(shop.Text("Mechanic", key), args);
    public void Mount(WindowHost host)
    {
        panel.Mount(layer, this);
        effects = ((UnityShopScene)host.Scene).Audio.Channel<Audio.EffectsChannel>();
        effects.Play(ShopWindows.CalendarOpen);
        SetText(art.detailNameTMP, "");
        SetText(art.detailDescriptionTMP, "");
        WindowControls.Bind(art.calendarButton, () => Select(0)); WindowControls.Bind(art.nightlyReportButton, () => Select(1)); WindowControls.Bind(art.statusButton, ShowStatus);
        foreach (var close in art.Close) WindowControls.Bind(close, () => host.Close(this));
        Refresh();
    }
    public void BringToFront() => panel.Focus();
    public void ShowStatus() => Select(2);
    public void ShowReport() => Select(1);
    private readonly List<GameObject> rows = new();
    private void ClearRows()
    {
        showHint(null);
        foreach (var row in rows) { row.SetActive(false); UnityEngine.Object.Destroy(row); }
        rows.Clear();
    }
    private void ShowLog()
    {
        if (art.ReportRows == null || art.ReportText == null) return;
        var labels = new List<TMP_Text>();
        foreach (var message in shop.Get<ShopNightServices>().NightReportLines())
        {
            var label = art.ReportText.Value.Build(art.ReportRows, "Night report entry");
            rows.Add(label.gameObject);
            label.fontSizeMin = 11;
            label.text = "-" + message;
            labels.Add(label);
        }
        if (labels.Count == 0) return;
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(art.ReportRows);
        float common = float.MaxValue;
        foreach (var label in labels)
        {
            label.ForceMeshUpdate();
            if (label.enableAutoSizing) common = Mathf.Min(common, label.fontSize);
        }
        if (common < float.MaxValue)
            foreach (var label in labels) { label.enableAutoSizing = false; label.fontSize = common; }
    }
    private void ShowPerks()
    {
        if (art.PerkRows == null) return;
        foreach (var perk in shop.Player.Get<PlayerPerks>().Owned)
        {
            var row = new GameObject(perk.Id.FullId, typeof(RectTransform));
            row.transform.SetParent(art.PerkRows,false); rows.Add(row);
            var rect = (RectTransform)row.transform; rect.sizeDelta = art.PerkSize;
            Presentation.WindowUI.Image(rect,art.PerkBackground,Color.white);
            var sprite = art.PerkIcon?.Invoke(perk);
            var inner = Presentation.WindowUI.Stretch(rect,"Perk");
            var tint = perk.Starting?.Disposition switch {
                Perks.PerkDisposition.Positive => art.Positive, Perks.PerkDisposition.Negative => art.Negative, _ => art.Neutral };
            if (sprite != null) Presentation.WindowUI.Image(inner,sprite,tint).preserveAspect = true;
            else
            {
                var label = Presentation.WindowUI.Label(inner,art.currentCreditTMP.font,12,TextAlignmentOptions.Center);
                SetText(label,perk.Starting?.Title?.Value ?? perk.Id.Id);
                label.color = tint;
            }
            void Describe() => showHint(PerkHint(perk,shop.Texts.Bind(CalendarId,"perk_points").Value));
            Presentation.WindowUI.Button(row.GetComponent<Image>(),Describe);
            var hover = row.AddComponent<ShopControlHover>();
            hover.Enter = Describe;
            hover.Exit = () => showHint(null);
        }
    }
    internal static string PerkHint(Perks.PerkDefinition perk,string points)
    {
        var option = perk.Starting;
        return option == null ? perk.Id.Id :
            (option.Title?.Value ?? perk.Id.Id) + "\n" + option.DisplayDescription + "\n" + option.Cost + " " + points;
    }
    internal static Color32 MarketColor(int direction) => direction switch
    {
        >0 => new Color32(156,55,56,255),
        <0 => new Color32(92,111,70,255),
        _ => new Color32(204,119,85,255)
    };
    public void Unmount()
    {
        effects?.Play(ShopWindows.CalendarOpen);
        effects = null;
        foreach (var close in art.Close) close.onClick.RemoveAllListeners();
        art.calendarButton.onClick.RemoveAllListeners(); art.nightlyReportButton.onClick.RemoveAllListeners(); art.statusButton.onClick.RemoveAllListeners();
        foreach (var day in days) { day.gameObject.SetActive(false); UnityEngine.Object.Destroy(day.gameObject); }
        ClearRows(); days.Clear(); panel.Unmount();
    }
    private void Select(int tab)
    {
        ClearRows(); currentTab = tab;
        art.calendarSection.SetActive(tab == 0);
        art.nightlyReportSection.SetActive(tab == 1);
        art.statusSection.SetActive(tab == 2);
        art.calendarButton.image.color = tab == 0 ? art.selectedColor : art.normalColor;
        art.nightlyReportButton.image.color = tab == 1 ? art.selectedColor : art.normalColor;
        art.statusButton.image.color = tab == 2 ? art.selectedColor : art.normalColor;
        if (tab == 1) { SetAttractiveness(shop.Get<ShopAttraction>().Attractiveness, shop.TryGet<Machines.ProjectorDisplay>(out var display) ? display.Bonus : 0, shop.Get<ShopAttraction>().TrashPenalty); ShowLog(); }
        if (tab == 2) { UpdateStatus(); ShowPerks(); }
    }

    private sealed class CalendarEntry
    {
        internal long Start { get; set; }
        internal long End { get; set; }
        internal string Title { get; set; }
        internal MarketEventDefinition Market;
        internal Color Color;
    }

    private void SetDay(int index, long date, CalendarEntry[,] entries)
    {
        if (index == days.Count) days.Add(art.CreateDay());
        var day = days[index];
        bool today = date == shop.Day;
        SetText(day.dayTMP, Text("mech_day_label",date));
        day.todayBackground.SetActive(today);
        day.dayTMP.color = today ? new Color32(156,55,56,255) : new Color32(68,70,76,255);
        for (int i = 0; i < entries.GetLength(1); i++)
        {
            var entry = entries[index,i];
            // Keep gaps above a continuing event so its row remains aligned on adjacent days.
            bool needed = entry != null;
            for (int k = i + 1; !needed && k < entries.GetLength(1); ++k) needed = entries[index,k] != null;
            if (day.eventElements.Count <= i)
            {
                if (!needed) break;
                day.eventElements.Add(day.CreateEvent());
            }
            var row = day.eventElements[i];
            row.gameObject.SetActive(needed);
            if (!needed) continue;
            var button = row.gameObject.GetComponent<Button>() ?? row.gameObject.AddComponent<Button>();
            button.targetGraphic = row.backgroundImage;
            row.backgroundImage.raycastTarget = entry != null;
            button.interactable = entry != null;
            row.backgroundImage.color = entry == null ? Color.clear : Color.white;
            row.topImage.color = entry?.Color ?? Color.clear;
            bool first = entry?.Start == date, last = entry?.End == date;
            bool single = first && last;
            row.backgroundImage.sprite = single ? art.startAndFinish : first ? art.first : last ? art.last : art.middle;
            row.topImage.sprite = single ? art.startAndFinishTop : first ? art.firstTop : last ? art.lastTop : art.middleTop;
            row.backgroundImage.rectTransform.sizeDelta = new Vector2(single ? 152 : 164,38);
            SetText(row.eventTMP, entry != null && (first || index == 0) ? entry.Title : "");
            WindowControls.Bind(button, () =>
            {
                if (entry == null) return;
                SetText(art.detailNameTMP, entry.Title);
                SetText(art.detailDescriptionTMP, entry.Market?.CalendarDetail() ?? "");
            });
        }
        day.gameObject.SetActive(true);
    }
    private void SetText(TMP_Text view, string value)
    {
        art.ApplyFont(view); view.text = value;
    }
    public void SetAttractiveness(int amount, int bonus, int penalty)
    {
        int total = Mathf.Clamp(amount, 0, 1000);
        int projected = Mathf.Clamp(bonus, 0, total);
        void Meter(Image meter, int width, bool always = false)
        {
            meter.gameObject.SetActive(always || width > 0);
            meter.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        }
        Meter(art.baseMeter, total - projected, true);
        Meter(art.projectorMeter, projected);
        Meter(art.trashMeter, Mathf.Clamp(penalty, 0, 1000 - total));
        SetText(art.storeAttractivenessTMP, shop.Text("Mechanic", "mech_store_attractiveness") + ": " + amount +
            " <link=\"ui_info_store_attractiveness\"><sprite name=\"info\" tint=1></link>");
    }

    public void SetNotice(string landlord, string mentor)
    {
        art.detailNameTMP.text = art.detailDescriptionTMP.text = "";
        art.landlordNoticeBox.SetActive(landlord.Length != 0);
        SetText(art.landlordTMP, landlord);
        art.mentorNoticeBox.SetActive(mentor.Length != 0);
        SetText(art.mentorTMP, mentor);
    }
    public void SetStatus(string funds, string wealth)
    {
        SetText(art.currentCreditTMP, funds);
        SetText(art.totalWealthTMP, wealth);
        bool showCredit = shop.Player.Get<Story.StoryFlags>().Get<bool>(Story.Content.ShopStoryContent.StampsIntroduced) &&
            shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.CommissaryAccess);
        art.redeemedTokenTMP.gameObject.SetActive(showCredit);
        art.redeemedTokenTitle.SetActive(showCredit);
        if (showCredit) SetText(art.redeemedTokenTMP, shop.Texts.Bind(CalendarId,"tokens").Format(shop.Player.Get<PlayerProperties>().Get(CommissaryStock.Credit)));
    }

    public void Refresh()
    {
        long start = shop.Day - (shop.Day - 1) % 7;
        var lease = shop.GetLease();
        var entries = new CalendarEntry[14,5];
        void Place(CalendarEntry entry)
        {
            int from = (int)Math.Max(0, entry.Start-start);
            int to = (int)Math.Min(13, entry.End-start);
            if (from > to) return;
            for (int lane=0; lane<5; lane++)
            {
                int i=from;
                while (i<=to && entries[i,lane]==null) i++;
                if (i<=to) continue;
                for (i=from; i<=to; i++) entries[i,lane]=entry;
                return;
            }
        }
        var ordinary = MarketColor(0);
        var innate = new Color32(68,70,76,255);
        if (shop.GetMarketEvents() != null)
            foreach (var active in shop.GetMarketEvents().Entries)
            {
                if (!shop.Get<ShopCalendar>().ShowsMarketEvent(active) || active.Definition.Cosmetic || active.End < start || active.Start >= start+14) continue;
                var def = active.Definition;
                Place(new CalendarEntry { Start=active.Start, End=active.End, Title=def.Title.Value,
                    Market=def, Color=MarketColor(def.PriceDirection) });
            }
        for (int index = 0; index < 14; index++)
        {
            long day = start+index;
            if (lease is { Purchased:false } && day >= lease.DueDay && (day-lease.DueDay)%7 == 0)
                Place(new CalendarEntry { Start=day, End=day, Title=(lease.IsMortgaged ? shop.Texts.Bind(CalendarId,"mortgage").Value : Text("event_rent_due")), Color=innate });
            if (day % 7 == 1 && shop.Player.Get<PlayerProperties>().GetOrDefault(ShopPlayerProperties.CartelAccess))
                Place(new CalendarEntry { Start=day, End=day, Title=shop.Texts.Bind(CalendarId,"cartel").Value, Color=innate });
            foreach (var note in shop.Get<ShopCalendar>().LocalNotes((int)day))
                Place(new CalendarEntry { Start=day, End=day, Title=note, Color=ordinary });
            SetDay(index,day,entries);
        }
        string notice = "";
        if (lease is { Purchased: false })
        {
            int days = Math.Max(0, lease.DueDay - shop.Day);
            string when = days == 0 ? Text("mech_rent_day_today") : days == 1 ? Text("mech_rent_day_tomorrow") : Text("mech_rent_day_in_days", days);
            notice = lease.IsMortgaged ? shop.Texts.Bind(CalendarId,"installment").Format(lease.MortgagePayment,when) : lease.Arrears == 0 ? Text("mech_rent_landlord", lease.WeeklyRent, when) :
                Text("mech_rent_landlord_missed", lease.WeeklyRent, lease.Arrears, when);
        }
        SetNotice(notice, lease is { Purchased: false } ? Text("mech_rent_property_value", shop.Get<ShopTenancy>().PropertyPrice) : "");
        Select(currentTab);
    }
    private void UpdateStatus()
    {
        decimal estimate = shop.Player.Get<IPlayerWallet>().Balance;
        foreach (var area in new[] { ShopArea.Storage, ShopArea.Counter, ShopArea.FrontCounter, ShopArea.DisplayCase, ShopArea.Dossier, ShopArea.Trash })
            foreach (var placed in shop.GetGrid(area).Placed)
                if (!VisitTradeStock.Contains(shop.CurrentVisit, placed.Item)) estimate += Trading.TradeValue.Of(placed.Item);
        string unit = " " + Text("mech_credits");
        SetStatus(shop.Player.Get<IPlayerWallet>().Balance + unit, estimate + unit);
    }
}

public partial class UnityShopScene
{
    private static readonly string[] week = { "sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday" };
    private void DrawWall(long credits)
    {
        if (shop.Get<ShopTravel>().IsOutside) return;
        if (powerShade != null) powerShade.SetActive(!shop.Get<ShopNightServices>().PowerOn);
        string Text(string key, params object[] args) => string.Format(shop.Text("Mechanic", key), args);
        int until = Math.Max(0, (shop.GetLease()?.DueDay ?? 0) - shop.Day);
        string name = Text(shop.GetLease()?.IsMortgaged == true ? "event_mortgage_payment" : "mech_calendar_keyword_rent");
        string due = shop.GetLease() is not { Purchased: false } ? "" : until switch
        {
            0 => Text("mech_calendar_due_today", name), 1 => Text("mech_calendar_due_tomorrow", name),
            _ => Text("mech_calendar_due_in_days", name, until)
        };
        visuals.DrawWall?.Invoke(credits, Text("mech_calendar_day", shop.Day, Text("mech_calendar_" + week[shop.Day % 7])) + "\n" + due);
    }
    private void OpenCalendar(bool status)
    {
        if (!Windows.IsRegistered(ShopWindows.Calendar)) return;
        if (!status && Windows.Close(ShopWindows.Calendar)) return;
        var window = Windows.Open(ShopWindows.Calendar);
        if (status && window is IShopCalendarWindow calendar) calendar.ShowStatus();
    }
    private void RefreshCalendar()
    {
        if (Windows.TryGetOpen(ShopWindows.Calendar, out var window) && window is IShopCalendarWindow calendar) calendar.Refresh();
    }
}
