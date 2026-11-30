using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Presentation;

internal sealed class WindowDropdownControl : TMP_Dropdown
{
    private readonly List<DropdownItem> shown = new();
    private static WindowDropdownControl expanded;
    private static int closedFrame = -1, closedEventSystem;
    private EventSystem input;
    internal WindowMount Mount;

    internal void SetCaption(int index, string text)
    {
        options[index].text = text;
        if (index < shown.Count) shown[index].text.text = text;
        if (value == index) RefreshShownValue();
    }

    internal void Display(int index)
    {
        if ((uint)index >= (uint)options.Count) throw new ArgumentOutOfRangeException(nameof(index));
        SetValueWithoutNotify(index);
        for (int i = 0; i < shown.Count; i++) shown[i].toggle.SetIsOnWithoutNotify(i == index);
    }

    public override void OnPointerClick(PointerEventData data)
    {
        if (data.button == PointerEventData.InputButton.Left) Open();
    }

    public override void OnSubmit(BaseEventData data) => Open();

    private void Open()
    {
        if (!Mount.AcceptsInput || !IsInteractable()) return;
        Show();
        if ((uint)value < (uint)shown.Count)
        {
            var choice = shown[value];
            choice.GetComponentInParent<WindowScrollSurface>()?.Reveal(choice.rectTransform);
        }
    }

    protected override GameObject CreateBlocker(Canvas root)
    {
        input = EventSystem.current;
        expanded = this;
        return base.CreateBlocker(root);
    }

    protected override void OnDisable()
    {
        // TMP removes the blocker directly when a parent window is disabled.
        if (ReferenceEquals(expanded, this)) expanded = null;
        input = null;
        shown.Clear();
        base.OnDisable();
    }

    protected override void DestroyBlocker(GameObject blocker)
    {
        if (expanded == this)
        {
            expanded = null;
            closedFrame = Time.frameCount;
            closedEventSystem = input != null ? input.GetInstanceID() : 0;
        }
        input = null;
        base.DestroyBlocker(blocker);
    }

    protected override DropdownItem CreateItem(DropdownItem template)
    {
        var item = base.CreateItem(template);
        shown.Add(item);
        return item;
    }

    protected override void DestroyDropdownList(GameObject list)
    {
        shown.Clear();
        base.DestroyDropdownList(list);
    }

    internal static bool Dismiss()
    {
        var events = EventSystem.current;
        if (events == null) return false;
        if (expanded != null && expanded.input == events) { expanded.Hide(); return true; }
        // StandaloneInputModule can dispatch Cancel before the host reads the same Escape key.
        return closedFrame == Time.frameCount && closedEventSystem == events.GetInstanceID();
    }
}

public static partial class WindowUI
{
    /// <summary>Consume the host's cancel action when it dismisses an open dropdown in the active EventSystem.</summary>
    public static bool TryDismissDropdown() => WindowDropdownControl.Dismiss();

    /// <summary>One selected option. The popup uses the current canvas, captures outside clicks and scrolls longer menus.</summary>
    public static WindowElement Dropdown(WindowCaption[] choices, WindowValue<int> selected, Action<int> select,
        int width = 72, int maxVisible = 6, WindowValue<bool> enabled = null)
    {
        if (choices == null || choices.Length == 0 || Array.IndexOf(choices, null) >= 0)
            throw new ArgumentException("A dropdown needs a caption for every choice.", nameof(choices));
        if (selected == null) throw new ArgumentNullException(nameof(selected));
        if (select == null) throw new ArgumentNullException(nameof(select));
        if (width < 20 || maxVisible < 1) throw new ArgumentOutOfRangeException();
        var captions = (WindowCaption[])choices.Clone();
        return mount =>
        {
            const int line = 16;
            var skin = mount.Skin;
            mount.SetSize(new Vector2(width, line));
            var face = Image(mount.Root, skin.Button, skin.Button == null ? skin.FillColor : Color.white);
            face.raycastTarget = true;
            var menu = mount.Root.gameObject.AddComponent<WindowDropdownControl>();
            menu.Mount = mount;
            menu.targetGraphic = face;
            menu.alphaFadeSpeed = 0;
            SpriteStates(menu, skin.ButtonHover, skin.ButtonPressed);
            var caption = ControlLabel(mount, mount.Root, 7, skin.ButtonText, TextAlignmentOptions.Left);
            caption.rectTransform.offsetMin = new Vector2(4, 0);
            caption.rectTransform.offsetMax = new Vector2(-13, 0);
            caption.overflowMode = TextOverflowModes.Ellipsis;
            menu.captionText = caption;
            var arrow = Label(Box(mount.Root, "Arrow", width - 12, 0, 10, line), mount.Font, 6, TextAlignmentOptions.Center);
            arrow.text = "▼";
            arrow.color = skin.ButtonText;
            // TMP installs the popup's sorted canvas, graphic raycaster, outside-click blocker and option navigation.
            var popup = Box(mount.Root, "Options", 0, 0, width, line * Math.Min(maxVisible, captions.Length));
            popup.anchorMin = popup.anchorMax = Vector2.zero;
            var backing = Image(popup, null, skin.TrackColor);
            backing.raycastTarget = true;
            bool overflow = captions.Length > maxVisible;
            var scroll = MountScrollSurface(popup, skin, overflow, out var bar);
            ShowScrollBar(scroll, bar, overflow);
            scroll.content.sizeDelta = new Vector2(0, line);
            var row = Box(scroll.content, "Option", 0, 0, 0, line);
            row.anchorMax = Vector2.one;
            var toggleFace = Image(row, skin.Button, skin.Button == null ? skin.FillColor : Color.white);
            toggleFace.raycastTarget = true;
            var mark = Box(row, "Selection", 2, 3, 10, 10);
            Image(mark, skin.RadioOff, skin.RadioOff == null ? skin.TrackColor : Color.white);
            var checkedMark = Image(Stretch(mark, "Selected"), skin.RadioOn, skin.RadioOn == null ? skin.BodyText : Color.white);
            var toggle = row.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = toggleFace;
            toggle.graphic = checkedMark;
            SpriteStates(toggle, skin.ButtonHover, skin.ButtonPressed);
            row.gameObject.AddComponent<WindowScrollFocus>();
            var optionLabel = ControlLabel(mount, row, 7, skin.ButtonText, TextAlignmentOptions.Left);
            optionLabel.rectTransform.offsetMin = new Vector2(15, 0);
            optionLabel.rectTransform.offsetMax = new Vector2(-2, 0);
            optionLabel.overflowMode = TextOverflowModes.Ellipsis;
            menu.template = popup;
            menu.itemText = optionLabel;
            popup.gameObject.SetActive(false);
            // Prevent an inventory drag when the pointer starts on this closed selector.
            mount.Root.gameObject.AddComponent<WindowButtonDrag>();
            menu.options.Clear();
            for (int i = 0; i < captions.Length; i++)
            {
                int index = i;
                menu.options.Add(new TMP_Dropdown.OptionData());
                captions[i].Watch(mount, text => menu.SetCaption(index, text));
            }
            selected.Watch(mount, menu.Display);
            enabled?.Watch(mount, active =>
            {
                if (!active && menu.IsExpanded) menu.Hide();
                menu.interactable = active;
                caption.alpha = active ? 1 : .5f;
            });
            menu.onValueChanged.AddListener(index =>
            {
                if (mount.AcceptsInput && (enabled?.Read() ?? true)) select(index);
                if (menu != null && mount.Root != null && mount.Root.gameObject.activeInHierarchy)
                    menu.Display(selected.Read());
            });
            mount.OnClose(() => menu.enabled = false);
        };
    }
}
