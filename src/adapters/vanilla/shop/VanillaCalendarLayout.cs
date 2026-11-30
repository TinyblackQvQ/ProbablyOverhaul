using System.Collections.Generic;
using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaCalendarLayout
{
    internal static CalendarLayout Read(AdvCalendarUIManager art)
    {
        var closes = new List<Button>();
        foreach (var b in art.UIPanel.GetComponentsInChildren<Button>(true))
            for (int i = 0; i < b.onClick.GetPersistentEventCount(); i++)
                if (b.onClick.GetPersistentMethodName(i) == "CloseUI") { closes.Add(b); break; }
        var perkStyle = PerkUIController.Instance;
        var report = StartOfDayUIManager.Instance?.startOfDayTMPPrefab.GetComponent<TMPro.TMP_Text>();
        var day = art.dayElementPrefab.GetComponent<CalendarDayElement>();
        var row = day.eventElementPrefab.GetComponent<CalendarEventElement>();
        var days = VanillaPanelArtwork.Read((RectTransform)day.transform,day.layoutGroup.transform,
            ("today",day.todayBackground.transform),("day",day.dayTMP),("rows",day.layoutGroup));
        var notes = VanillaPanelArtwork.Read((RectTransform)row.transform,("text",row.eventTMP),("background",row.backgroundImage),("top",row.topImage));
        var proto = day.layoutGroup;
        var pad = proto.padding;
        var inset = new RectOffset(pad.left,pad.right,pad.top,pad.bottom);
        float gap = proto.spacing;
        var align = proto.childAlignment;
        bool cw = proto.childControlWidth, ch = proto.childControlHeight, ew = proto.childForceExpandWidth, eh = proto.childForceExpandHeight;
        return new CalendarLayout {
            Positive = perkStyle ? perkStyle.green : NewGameStyle.PERK_POSITIVE, Negative = perkStyle ? perkStyle.red : NewGameStyle.PERK_NEGATIVE, Neutral = perkStyle ? perkStyle.orange : NewGameStyle.PERK_NEUTRAL,
            ReportRows = StartOfDayUIManager.Instance?.contentGroupObject.transform as RectTransform,
            ReportText = report ? VanillaTradeLayout.Caption(report) : null,
            PerkRows = art.activePerksContainer.transform as RectTransform, PerkSize = ((RectTransform)art.perkElementPrefab.transform).sizeDelta,
            PerkBackground = art.highlightPerkBackground, PerkIcon = id => StartingPerkIconLoader.perkIcons.TryGetValue(id,out var sprite) ? sprite : null,
            UIPanel = art.UIPanel, calendarSection = art.calendarSection, nightlyReportSection = art.nightlyReportSection,
            statusSection = art.statusSection, landlordNoticeBox = art.landlordNoticeBox, mentorNoticeBox = art.mentorNoticeBox,
            redeemedTokenTitle = art.redeemedTokenTitle, calendarButton = art.calendarButton, nightlyReportButton = art.nightlyReportButton,
            statusButton = art.statusButton, selectedColor = art.selectedColor, normalColor = art.normalColor,
            first = art.startOnly, last = art.finishOnly, middle = art.middle,
            firstTop = art.startOnlyTop, lastTop = art.finishOnlyTop, middleTop = art.middleTop,
            startAndFinish = art.startAndFinish, startAndFinishTop = art.startAndFinishTop, detailNameTMP = art.detailNameTMP,
            detailDescriptionTMP = art.detailDescriptionTMP, storeAttractivenessTMP = art.storeAttractivenessTMP, landlordTMP = art.landlordTMP,
            mentorTMP = art.mentorTMP, currentCreditTMP = art.currentCreditTMP, totalWealthTMP = art.totalWealthTMP,
            redeemedTokenTMP = art.redeemedTokenTMP, baseMeter = art.baseMeter, projectorMeter = art.projectorMeter,
            trashMeter = art.trashMeter,
            Close = closes.ToArray(), ApplyFont = label => {
                var role = label.GetComponent<TMPLocalizer>();
                if (FontLoader.Instance != null && LocalizationSettings.SelectedLocale != null)
                    label.font = FontLoader.Instance.GetFontByRole(role == null ? FontLoader.FontRole.Noto_Sans : role.fontRole, LocalizationSettings.SelectedLocale) ?? label.font;
            },
            CreateDay = () => {
                var parts = days.Build((RectTransform)art.gridLayoutGroup.transform);
                var rows = days.Slot(parts,"rows");
                var layout = rows.gameObject.AddComponent<VerticalLayoutGroup>();
                layout.padding = inset; layout.childAlignment = align; layout.spacing = gap;
                layout.childControlWidth = cw; layout.childControlHeight = ch; layout.childForceExpandWidth = ew; layout.childForceExpandHeight = eh;
                return new CalendarDay { gameObject = parts[0].gameObject, todayBackground = days.Slot(parts,"today").gameObject,
                    dayTMP = days.Slot(parts,"day").GetComponent<TMPro.TMP_Text>(), CreateEvent = () => {
                        var cells = notes.Build(rows);
                        return new CalendarNote { gameObject = cells[0].gameObject, eventTMP = notes.Slot(cells,"text").GetComponent<TMPro.TMP_Text>(),
                            backgroundImage = notes.Slot(cells,"background").GetComponent<Image>(), topImage = notes.Slot(cells,"top").GetComponent<Image>() };
                    }
                };
            }
        };
    }
}
