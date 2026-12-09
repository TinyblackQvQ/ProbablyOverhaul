using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal sealed class VanillaLoadRunWindow : VanillaRunPage
{
    private const float Pitch = NewGameStyle.LOAD_PLATE_H + NewGameStyle.LOAD_PLATE_GAP;
    private const int MaxListedMods = 5;
    private static readonly Color DangerColor = new(0.906f, 0.533f, 0.522f, 1f);
    private static readonly Color NoticeColor = new(0.859f, 0.659f, 0.451f, 1f);
    private sealed class Slot
    {
        internal RunSaveSlot Save;
        internal string DefaultName, Name;
        internal bool IconLoaded;
        internal Sprite Icon;
    }
    private sealed class Plate
    {
        internal int Index;
        internal RectTransform Root, History;
        internal Image Fill, Icon;
        internal TMP_Text Title, Info, Date, Version;
        internal Button Expand, Rename;
        internal TMP_InputField Editor;
        internal Button[] Actions;
        internal readonly List<Button> Older = new();
    }

    private readonly RunSaveLibrary saves;
    private readonly Action<Guid, Guid> load;
    private readonly Func<SaveEnvironment> readEnvironment;
    private SaveEnvironment currentEnvironment;
    private readonly Dictionary<int, Plate> visible = new();
    private readonly Stack<Plate> pool = new();
    private Slot[] slots = Array.Empty<Slot>();
    private LoadGameFrame frame;
    private CanvasGroup listInput;
    private TMP_Text empty;
    private Plate editing;
    private Selectable dialogOrigin;
    private Action confirm;
    private int expanded = -1, first, last = -1, canceledEditFrame = -1;
    private float extra;
    private bool layingOut;
    private readonly Vector3[] corners = new Vector3[4];

    internal VanillaLoadRunWindow(MainMenuScene scene, RunSaveLibrary saves, Action<Guid, Guid> load,
        Func<SaveEnvironment> readEnvironment = null) : base(scene)
    { this.saves = saves; this.load = load; this.readEnvironment = readEnvironment; }

    protected override void OpenPage()
    {
        frame = Frame<LoadGameFrame>(CustomUIManager.Instance.loadGamePrefab);
        frame.headerTitle.text = MenuText("load_game");
        if (frame.content.TryGetComponent<LayoutGroup>(out var layout)) layout.enabled = false;
        if (frame.content.TryGetComponent<ContentSizeFitter>(out var fit)) fit.enabled = false;
        listInput = frame.scroll.GetComponent<CanvasGroup>() ?? frame.scroll.gameObject.AddComponent<CanvasGroup>();
        frame.dialogRoot.SetActive(false);
        frame.dialogText.enableAutoSizing = true;
        frame.dialogText.fontSizeMax = frame.dialogText.fontSize > 13 ? frame.dialogText.fontSize : 20;
        frame.dialogText.fontSizeMin = 13;
        frame.dialogConfirm.label.text = MenuText("confirm");
        frame.dialogCancel.label.text = MenuText("load_cancel");
        frame.dialogConfirm.WireHover("confirm");
        frame.dialogCancel.WireHover("cancel");
        Bind(frame.dialogConfirm.button, () => { var accept = confirm; HideDialog(); accept?.Invoke(); });
        Bind(frame.dialogCancel.button, HideDialog);
        Bind(frame.discoverButton, () => Refresh(discover: true));
        NewGameUIElements.SetTooltip(frame.discoverButton.gameObject, LocHelper.GetLocalizedUI("ui_tooltip_discover_saves"));
        empty = Text(frame, frame.content, "Empty save list", 0, 0, NewGameStyle.LOAD_LIST_W, NewGameStyle.LOAD_PLATE_H,
            ModText("load_run_empty"), 20, NewGameStyle.LOAD_INFO_COLOR, TextAlignmentOptions.Center);
        frame.scroll.onValueChanged.AddListener(_ => Viewport());
        Refresh(opening: true);
    }

    private string ModText(string key) => Scene.UiText(key);
    private string ModFormat(string key, params object[] args) => string.Format(CultureInfo.CurrentCulture, ModText(key), args);
    private float ViewHeight => frame.scroll.viewport.rect.height > 0 ? frame.scroll.viewport.rect.height : NewGameStyle.LOAD_LIST_H;

    private Color VersionColor(RunSaveRevision revision) =>
        SaveCompatibility.Compare(revision.Environment, currentEnvironment).Severity switch
        {
            SaveCompatibilitySeverity.Danger => DangerColor,
            SaveCompatibilitySeverity.Notice => NoticeColor,
            _ => NewGameStyle.LOAD_VERSION_COLOR
        };

    private static string EscapeRichText(string value) =>
        string.IsNullOrEmpty(value) ? "" : value.Replace("<", "<noparse><</noparse>");

    private string FormatModSummary(string key, IReadOnlyList<string> items)
    {
        int shown = Math.Min(items.Count, MaxListedMods);
        var parts = new List<string>(shown + 1);
        for (int i = 0; i < shown; i++) parts.Add(EscapeRichText(items[i]));
        if (items.Count > shown) parts.Add(EscapeRichText(ModFormat("load_compat_more", items.Count - shown)));
        return ModFormat(key, string.Join(", ", parts));
    }

    private void Refresh(bool opening = false, bool discover = false)
    {
        currentEnvironment = readEnvironment?.Invoke();
        Guid? previous = expanded >= 0 ? slots[expanded].Save.Id : null;
        var old = slots;
        bool damaged = false;
        try
        {
            slots = saves.ListSlots(error => { Debug.LogException(error); damaged = true; }).Select(save =>
            {
                var id = save.Latest.Scenario;
                string defaultName = Scene.Content.NewGame.Scenarios.FirstOrDefault(s => s.Id.Equals(id))?.Title?.Value ?? id.FullId;
                return new Slot { Save = save, Name = save.Name ?? defaultName, DefaultName = defaultName };
            }).ToArray();
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            empty.gameObject.SetActive(false);
            Dialog(MenuText("load_game"), ModText("load_run_unreadable"));
            return;
        }

        int index = opening ? 0 : Array.FindIndex(slots, s => s.Save.Id == previous);
        expanded = index >= 0 && index < slots.Length && slots[index].Save.Revisions.Count > 1 ? index : -1;
        empty.gameObject.SetActive(slots.Length == 0 && !damaged);
        if (opening) frame.scroll.StopMovement();
        Relayout(opening ? 0 : frame.content.anchoredPosition.y);

        string notice = null;
        if (discover)
        {
            var known = old.Select(s => s.Save.Id).ToHashSet();
            int found = slots.Count(s => !known.Contains(s.Save.Id));
            notice = found == 0 ? MenuText("load_discover_none") : MenuText("load_discover_found", found);
        }
        if (damaged) notice = string.IsNullOrEmpty(notice) ? ModText("load_run_partial") : notice + "\n" + ModText("load_run_partial");
        if (notice != null) Dialog(MenuText("load_game"), notice);
    }

    private void Relayout(float offset)
    {
        layingOut = true;
        try
        {
            foreach (var row in visible.Values) Recycle(row);
            visible.Clear();
            first = 0; last = -1;
            int history = expanded < 0 ? 0 : slots[expanded].Save.Revisions.Count - 1;
            extra = history == 0 ? 0 : 24 + history * 74;
            float height = Mathf.Max(ViewHeight, slots.Length * Pitch - NewGameStyle.LOAD_PLATE_GAP + extra);
            frame.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            var pos = frame.content.anchoredPosition;
            pos.y = Mathf.Clamp(offset, 0, height - ViewHeight);
            frame.content.anchoredPosition = pos;
        }
        finally { layingOut = false; }
        if (slots.Length == 0) LinkNavigation();
        else Viewport();
    }

    private float Top(int index) => index * Pitch + (expanded >= 0 && index > expanded ? extra : 0);
    private int At(float y)
    {
        float end = (expanded + 1) * Pitch;
        if (expanded >= 0 && y >= end) y = y < end + extra ? expanded * Pitch : y - extra;
        return Mathf.FloorToInt(y / Pitch);
    }
    private void Viewport()
    {
        if (layingOut) return;
        float y = Mathf.Max(0, frame.content.anchoredPosition.y);
        int begin = Mathf.Clamp(At(y - 96), 0, slots.Length);
        int end = Mathf.Min(slots.Length - 1, At(y + ViewHeight + 96));
        if (first == begin && last == end) return;
        for (int i = first; i <= last; i++)
        {
            if (i >= begin && i <= end) continue;
            Recycle(visible[i]);
            visible.Remove(i);
        }
        first = begin; last = end;
        for (int i = begin; i <= end; i++)
        {
            if (visible.ContainsKey(i)) continue;
            var plate = pool.Count > 0 ? pool.Pop() : MakePlate();
            visible.Add(i, plate);
            Populate(plate, i);
        }
        LinkNavigation();
    }

    private void Recycle(Plate plate)
    {
        if (editing == plate) EndRename(plate, cancel: true);
        if (EventSystem.current?.currentSelectedGameObject is {} selected && selected.transform.IsChildOf(plate.Root))
            Focus(frame.backButton);
        if (plate.History != null)
        {
            plate.History.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(plate.History.gameObject);
            plate.History = null;
            plate.Older.Clear();
        }
        plate.Root.gameObject.SetActive(false);
        pool.Push(plate);
    }
    private Plate MakePlate()
    {
        var plate = new Plate();
        var row = plate.Root = NewGameUIElements.NewRect(frame.content, "Save slot", 0, 0, 900, 96);
        var body = NewGameUIElements.NewRect(row, "Body", 0, 0, 900, 96);
        plate.Fill = body.gameObject.AddComponent<Image>();
        plate.Expand = ButtonOn(body.gameObject, plate.Fill, () => Toggle(plate));
        Image Art(string name, float x, float y, float w, float h, Sprite sprite, Color tint) =>
            NewGameUIElements.NewImage(body, name, x, y, w, h, sprite, tint);
        Art("Border", 0, 0, 900, 96, frame.frame2Square, NewGameStyle.LOAD_PLATE_BORDER_COLOR);
        Art("Icon plate", 2, 2, 64, 92, null, NewGameStyle.LOAD_ICON_PLATE_COLOR);
        Art("Ring", 12, 27, 42, 42, frame.iconRing, Color.white);
        plate.Icon = Art("Icon", 12, 27, 38, 38, null, Color.white);
        plate.Title = Text(frame, body, "Title", 82, 13, 308, 38, "", 32, NewGameStyle.LOAD_TITLE_COLOR,
            TextAlignmentOptions.MidlineLeft, font: FontLoader.FontRole.Lubrifont);
        plate.Title.fontSizeMin = 18;
        plate.Title.raycastTarget = true;
        plate.Title.richText = false;
        plate.Rename = ButtonOn(plate.Title.gameObject, plate.Title, () => BeginRename(plate));
        plate.Title.gameObject.AddComponent<WildNetworkSlot>().onHover = (_, on) =>
            plate.Title.color = on ? NewGameStyle.BUTTON_HOVER : NewGameStyle.LOAD_TITLE_COLOR;
        plate.Info = Text(frame, body, "Info", 82, 56, 308, 27, "", 20, NewGameStyle.LOAD_INFO_COLOR, TextAlignmentOptions.MidlineLeft);
        plate.Date = Text(frame, body, "Date", 310, 21, 260, 25, "", 18, NewGameStyle.LOAD_DATE_COLOR, TextAlignmentOptions.MidlineRight);
        plate.Version = Text(frame, body, "Version", 310, 50, 260, 25, "", 18, NewGameStyle.LOAD_VERSION_COLOR, TextAlignmentOptions.MidlineRight);
        plate.Version.richText = false;
        Art("Separator", 586, 16, 2, 64, null, NewGameStyle.SEPARATOR);
        var latest = NewGameCommonButton.Build(frame, body, "Load latest", 604, 27, 192, 42, MenuText("load_latest"),
            () => { var slot = slots[plate.Index].Save; Load(slot, slot.Latest); });
        var duplicate = NewGameUIElements.NewIconButton(body, "Duplicate", 810, 32, 32, frame.duplicateNormal, frame.duplicateHover, null,
            () => Duplicate(slots[plate.Index]));
        var delete = NewGameUIElements.NewIconButton(body, "Delete", 854, 32, 32, frame.deleteNormal, frame.deleteHover, null,
            () => Delete(slots[plate.Index]));
        plate.Actions = new[] { plate.Expand, plate.Rename, latest.button, duplicate, delete };
        TrackFocus(plate.Expand, focused => plate.Fill.color = focused || plate.Index == expanded ? NewGameStyle.LOAD_EXPANDED_FILL : Color.clear);
        TrackFocus(plate.Rename, focused => plate.Title.color = focused ? NewGameStyle.BUTTON_HOVER : NewGameStyle.LOAD_TITLE_COLOR);
        TrackFocus(latest.button, focused => { latest.hovered = focused; latest.Refresh(); });
        TrackFocus(duplicate); TrackFocus(delete);
        return plate;
    }
    private void Populate(Plate plate, int index)
    {
        var slot = slots[index];
        var latest = slot.Save.Latest;
        plate.Index = index;
        WildNetworkUI.SetRect(plate.Root, 0, Top(index), 900, 96);
        plate.Fill.color = index == expanded ? NewGameStyle.LOAD_EXPANDED_FILL : Color.clear;
        plate.Title.text = slot.Name;
        plate.Info.text = Info(latest);
        plate.Date.text = Date(latest);
        plate.Version.text = MenuText("load_version", latest.Version);
        plate.Version.color = VersionColor(latest);
        if (!slot.IconLoaded)
        {
            slot.Icon = VanillaNewRunWindow.ScenarioIcon(Scene, latest.Scenario);
            slot.IconLoaded = true;
        }
        plate.Icon.sprite = slot.Icon;
        plate.Icon.enabled = plate.Icon.sprite != null;
        if (plate.Icon.enabled) NewGameUIElements.FitPixelArt(plate.Icon, 12, 27, 42, 38);
        plate.Root.gameObject.SetActive(true);
        if (index == expanded) History(plate, slot.Save);
    }
    private void Toggle(Plate plate)
    {
        if (editing != null || frame.dialogRoot.activeSelf) return;
        int index = plate.Index;
        expanded = expanded == index || slots[index].Save.Revisions.Count == 1 ? -1 : index;
        float y = frame.content.anchoredPosition.y;
        if (Top(index) < y || Top(index) >= y + ViewHeight) y = Top(index);
        Relayout(y);
        if (visible.TryGetValue(index, out var replacement)) Focus(replacement.Expand);
    }
    private void History(Plate plate, RunSaveSlot slot)
    {
        float height = extra + 2;
        var box = plate.History = NewGameUIElements.NewRect(plate.Root, "Earlier saves", 12, 94, 876, height);
        NewGameUIElements.NewImage(box, "Border", 0, 0, 876, height, frame.frame2Square, NewGameStyle.LOAD_PLATE_BORDER_COLOR);
        NewGameUIElements.NewImage(box, "Bottom edge", 0, height - 8, 876, 8, null, NewGameStyle.LOAD_PLATE_BORDER_COLOR);
        var rows = NewGameUIElements.NewRect(box, "Rows", 70, 18, 716, height - 36);
        for (int i = 1; i < slot.Revisions.Count; i++)
        {
            float y = (i - 1) * 74;
            var rev = slot.Revisions[i];
            Text(frame, rows, "Info", 0, y + 25, 308, 27, Info(rev), 20, NewGameStyle.LOAD_INFO_COLOR, TextAlignmentOptions.MidlineLeft);
            Text(frame, rows, "Date", 228, y + 9, 260, 24, Date(rev), 18, NewGameStyle.LOAD_DATE_COLOR, TextAlignmentOptions.MidlineRight);
            var historyVersion = Text(frame, rows, "Version", 228, y + 36, 260, 22, MenuText("load_version", rev.Version), 16, VersionColor(rev), TextAlignmentOptions.MidlineRight);
            historyVersion.richText = false;
            NewGameUIElements.NewImage(rows, "Rule", 504, y, 2, 64, null, NewGameStyle.SEPARATOR);
            var button = NewGameCommonButton.Build(frame, rows, "Load", 522, y + 12, 192, 42, MenuText("load_button"), () => Load(slot, rev));
            plate.Older.Add(button.button);
            TrackFocus(button.button, focused => { button.hovered = focused; button.Refresh(); });
            if (i < slot.Revisions.Count - 1) NewGameUIElements.NewImage(rows, "Separator", 0, y + 68, 716, 2, null, NewGameStyle.SEPARATOR);
        }
    }

    private static string Date(RunSaveRevision revision) => revision.SavedAt.LocalDateTime.ToString("dd/MM/yyyy - HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
    private static string Info(RunSaveRevision revision) => LocHelper.GetLocalizedMechanic("mech_day_label", revision.Day) +
        " | " + LocHelper.GetLocalizedUI("network_ui_cost", revision.Credits);

    // Explicit links keep gamepad focus in the menu. A selected off-screen margin row reveals the next one.
    private void LinkNavigation()
    {
        Plate start = first <= last ? visible[first] : null;
        Link(frame.backButton, frame.discoverButton, frame.discoverButton, null, start?.Expand);
        Link(frame.discoverButton, frame.backButton, frame.backButton, null, start?.Actions[2]);
        for (int i = first; i <= last; i++)
        {
            var plate = visible[i];
            var before = i > first ? visible[i - 1] : null;
            var after = i < last ? visible[i + 1] : null;
            for (int col = 0; col < plate.Actions.Length; col++)
            {
                Button up = before == null ? (col < 2 ? frame.backButton : frame.discoverButton) :
                    before.Older.Count == 0 ? before.Actions[col] : before.Older[before.Older.Count - 1];
                Button down = plate.Older.Count > 0 ? plate.Older[0] : after?.Actions[col];
                Link(plate.Actions[col], col > 0 ? plate.Actions[col - 1] : null,
                    col + 1 < plate.Actions.Length ? plate.Actions[col + 1] : null, up, down);
            }
            for (int j = 0; j < plate.Older.Count; j++)
                Link(plate.Older[j], null, null, j == 0 ? plate.Actions[2] : plate.Older[j - 1],
                    j + 1 < plate.Older.Count ? plate.Older[j + 1] : after?.Actions[2]);
        }
    }
    private static void Link(Selectable target, Selectable left, Selectable right, Selectable up, Selectable down) =>
        target.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = left, selectOnRight = right,
            selectOnUp = up, selectOnDown = down };

    private void TrackFocus(Selectable button, Action<bool> highlight = null)
    {
        var focus = button.gameObject.AddComponent<VanillaLoadRunFocus>();
        focus.Reveal = Reveal;
        focus.Highlight = highlight;
        if (button.transition == Selectable.Transition.SpriteSwap)
        {
            var sprites = button.spriteState;
            sprites.selectedSprite = sprites.highlightedSprite;
            button.spriteState = sprites;
        }
    }
    private void Reveal(RectTransform target)
    {
        var viewport = frame.scroll.viewport;
        target.GetWorldCorners(corners);
        float top = viewport.InverseTransformPoint(corners[1]).y;
        float bottom = viewport.InverseTransformPoint(corners[0]).y;
        float shift = top > viewport.rect.yMax ? viewport.rect.yMax - top :
            bottom < viewport.rect.yMin ? viewport.rect.yMin - bottom : 0;
        if (shift == 0) return;
        frame.scroll.StopMovement();
        float y = Mathf.Clamp(frame.content.anchoredPosition.y + shift, 0, Mathf.Max(0, frame.content.rect.height - ViewHeight));
        frame.content.anchoredPosition = new Vector2(frame.content.anchoredPosition.x, y);
        Viewport();
    }
    private void BeginRename(Plate plate)
    {
        if (editing != null || frame.dialogRoot.activeSelf) return;
        editing = plate;
        if (plate.Editor == null)
        {
            plate.Editor = NewGameUIElements.NewInputField(frame, plate.Root, "Rename", 82, 13, 308, 38,
                FontLoader.FontRole.Lubrifont, 32, NewGameStyle.LOAD_TITLE_COLOR, 40);
            plate.Editor.richText = false;
            plate.Editor.onEndEdit.AddListener(_ => EndRename(plate, plate.Editor.wasCanceled));
        }
        plate.Title.gameObject.SetActive(false);
        plate.Editor.gameObject.SetActive(true);
        plate.Editor.SetTextWithoutNotify(slots[plate.Index].Name);
        plate.Editor.Select();
        plate.Editor.ActivateInputField();
    }
    private void EndRename(Plate plate, bool cancel)
    {
        if (editing != plate) return;
        editing = null; // Deactivation also raises TMP's end-edit callback.
        if (cancel) canceledEditFrame = Time.frameCount;
        string value = plate.Editor.text.Trim();
        plate.Editor.gameObject.SetActive(false);
        plate.Title.gameObject.SetActive(true);
        if (cancel) return;
        var slot = slots[plate.Index];
        if (value == slot.Name) return;
        string custom = value.Length == 0 || value == slot.DefaultName ? null : value;
        Execute(() =>
        {
            saves.Rename(slot.Save.Id, custom);
            slot.Name = custom ?? slot.DefaultName;
            plate.Title.text = slot.Name;
        }, ModText("save_failed"));
    }

    private void Load(RunSaveSlot slot, RunSaveRevision revision)
    {
        if (editing != null || frame.dialogRoot.activeSelf) return;
        NewGameUIElements.PlayClick();
        void Accept() { Host.Close(this); load(slot.Id, revision.Id); }
        var active = readEnvironment?.Invoke() ?? currentEnvironment;
        var report = SaveCompatibility.Compare(revision.Environment, active);
        var lines = new List<string>();
        void AddVersionLine(VersionRelation relation, string saved, string current, string downgradeKey, string upgradeKey, string differentKey)
        {
            string s = EscapeRichText(saved);
            string c = EscapeRichText(current);
            if (relation == VersionRelation.Downgrade)
                lines.Add("<color=#e78885><b>" + ModFormat(downgradeKey, s, c) + "</b></color>");
            else if (relation == VersionRelation.Upgrade)
                lines.Add("<color=#dba873>" + ModFormat(upgradeKey, s, c) + "</color>");
            else if (relation == VersionRelation.Different)
                lines.Add("<color=#dba873>" + ModFormat(differentKey, s, c) + "</color>");
        }
        AddVersionLine(report.GameVersion, revision.Environment.GameVersion, active?.GameVersion,
            "load_compat_game_downgrade", "load_compat_game_upgrade", "load_compat_game_different");
        AddVersionLine(report.FrameworkVersion, revision.Environment.FrameworkVersion, active?.FrameworkVersion,
            "load_compat_po_downgrade", "load_compat_po_upgrade", "load_compat_po_different");
        if (report.MissingMods.Count > 0)
            lines.Add("<color=#dba873>" + FormatModSummary("load_compat_mods_missing", report.MissingMods.Select(m => m.DisplayName).ToList()) + "</color>");
        if (report.AddedMods.Count > 0)
            lines.Add(FormatModSummary("load_compat_mods_added", report.AddedMods.Select(m => m.DisplayName).ToList()));
        if (report.ChangedMods.Count > 0)
            lines.Add("<color=#dba873>" + FormatModSummary("load_compat_mods_changed",
                report.ChangedMods.Select(m => $"{m.DisplayName} ({m.SavedVersion} -> {m.CurrentVersion})").ToList()) + "</color>");
        string locale = LocHelper.GetCurrentLocaleCode();
        if (!string.IsNullOrEmpty(revision.Locale) && revision.Locale != locale)
            lines.Add(EscapeRichText(MenuText("load_locale_mismatch_warning", revision.Locale, locale)));
        if (lines.Count > 0)
        {
            string title = report.Severity == SaveCompatibilitySeverity.Danger
                ? ModText("load_compat_danger_title")
                : MenuText("load_game");
            Dialog(title, string.Join("\n", lines), Accept, richText: true);
        }
        else Accept();
    }
    private void Duplicate(Slot slot)
    {
        if (editing != null || frame.dialogRoot.activeSelf) return;
        NewGameUIElements.PlayClick();
        Execute(() => { saves.Duplicate(slot.Save.Id, MenuText("load_copy_name", slot.Name)); Refresh(); }, MenuText("load_duplicate_failed"));
    }
    private void Delete(Slot slot)
    {
        if (editing != null || frame.dialogRoot.activeSelf) return;
        NewGameUIElements.PlayClick();
        Dialog(MenuText("load_delete_title"), LocHelper.GetLocalizedUI("ui_delete_save"), () =>
            Execute(() => { saves.Delete(slot.Save.Id); Refresh(); }, ModText("save_failed")));
    }
    private void Execute(Action operation, string errorText)
    {
        try { operation(); }
        catch (Exception error) { Debug.LogException(error); Dialog(MenuText("load_game"), errorText); }
    }
    private void Dialog(string title, string body, Action accept = null, bool richText = false)
    {
        dialogOrigin = EventSystem.current?.currentSelectedGameObject?.GetComponent<Selectable>();
        confirm = accept;
        frame.dialogTitle.text = title;
        frame.dialogText.richText = richText;
        frame.dialogText.text = body;
        frame.dialogCancel.button.gameObject.SetActive(accept != null);
        frame.dialogRoot.SetActive(true);
        frame.dialogRoot.transform.SetAsLastSibling();
        frame.backButton.interactable = frame.discoverButton.interactable = false;
        listInput.interactable = listInput.blocksRaycasts = false;
        if (frame.scrollbar != null) frame.scrollbar.interactable = false;
        var ok = frame.dialogConfirm.button;
        var cancel = frame.dialogCancel.button;
        ok.navigation = NavTo(accept == null ? ok : cancel);
        cancel.navigation = NavTo(ok);
        Focus(accept != null ? cancel : ok);
    }
    private static Navigation NavTo(Selectable other) => new()
    {
        mode = Navigation.Mode.Explicit, selectOnLeft = other, selectOnRight = other,
        selectOnUp = other, selectOnDown = other
    };
    private void HideDialog()
    {
        confirm = null;
        frame.dialogRoot.SetActive(false);
        frame.backButton.interactable = frame.discoverButton.interactable = true;
        listInput.interactable = listInput.blocksRaycasts = true;
        if (frame.scrollbar != null) frame.scrollbar.interactable = true;
        Focus(dialogOrigin != null && dialogOrigin.IsActive() ? dialogOrigin : frame.backButton);
        dialogOrigin = null;
    }
    public override void Back()
    {
        if (frame.dialogRoot.activeSelf) HideDialog();
        else if (editing != null) { var plate = editing; EndRename(plate, true); Focus(plate.Rename); }
        else if (canceledEditFrame != Time.frameCount) base.Back();
    }
    protected override void OnClose()
    {
        if (editing != null) EndRename(editing, true);
        base.OnClose();
    }
}

internal sealed class VanillaLoadRunFocus : MonoBehaviour, ISelectHandler, IDeselectHandler
{
    internal Action<RectTransform> Reveal;
    internal Action<bool> Highlight;
    private bool keyboard;
    public void OnSelect(BaseEventData e)
    {
        keyboard = e is not PointerEventData;
        if (!keyboard) return;
        Reveal?.Invoke((RectTransform)transform);
        Highlight?.Invoke(true);
    }
    public void OnDeselect(BaseEventData e)
    {
        if (keyboard) Highlight?.Invoke(false);
        keyboard = false;
    }
}
