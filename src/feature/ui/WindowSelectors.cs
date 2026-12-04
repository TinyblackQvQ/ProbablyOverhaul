using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Presentation;

// A button inside a scrolling list delegates drags to that list. Elsewhere it reserves the gesture.
internal sealed class WindowButtonDrag : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    private WindowScrollSurface surface;
    public void OnInitializePotentialDrag(PointerEventData data)
    {
        surface = GetComponentInParent<WindowScrollSurface>();
        surface?.OnInitializePotentialDrag(data);
    }
    public void OnBeginDrag(PointerEventData data)
    {
        if (surface == null || data.button != PointerEventData.InputButton.Left) return;
        data.eligibleForClick = false;
        surface.OnBeginDrag(data);
    }
    public void OnDrag(PointerEventData data) => surface?.OnDrag(data);
    public void OnEndDrag(PointerEventData data) { surface?.OnEndDrag(data); surface = null; }
}

public static partial class WindowUI
{
    public static Button BindInput(WindowMount mount, Image face, Action action, WindowValue<bool> enabled = null)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));
        var button = Button(face, () =>
        {
            if (mount.Lifetime.TryClick(enabled)) action();
        });
        button.gameObject.AddComponent<WindowButtonDrag>();
        enabled?.Watch(mount, active => button.interactable = active);
        return button;
    }

    private static void SpriteStates(Selectable control, Sprite hover, Sprite pressed)
    {
        if (hover == null) return;
        control.transition = Selectable.Transition.SpriteSwap;
        control.spriteState = new SpriteState { highlightedSprite = hover, selectedSprite = hover, pressedSprite = pressed };
    }

    private static TMP_Text ControlLabel(WindowMount mount, RectTransform parent, float size, Color color, TextAlignmentOptions alignment)
    {
        var label = Label(Stretch(parent, "Caption"), mount.Font, size, alignment);
        label.color = color;
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Overflow;
        return label;
    }

    /// <summary>A standard skinned button with centered artwork and a fixed hit area.</summary>
    public static WindowElement IconButton(WindowElement artwork, Action onClick, int width, int height) => mount =>
    {
        var skin = mount.Skin;
        var face = Image(mount.Root, skin.Button, Color.white);
        var button = BindInput(mount, face, onClick);
        SpriteStates(button, skin.ButtonHover, skin.ButtonPressed);
        var icon = mount.Child("Icon");
        artwork(icon);
        icon.Place((width - icon.Size.x)/2, (height - icon.Size.y)/2);
        mount.SetSize(new Vector2(width,height));
    };

    public static WindowElement Button(WindowCaption caption, Action onClick, WindowValue<bool> enabled = null, int minWidth = 16, float fontSize = 7) => mount =>
    {
        var skin = mount.Skin;
        var face = Image(mount.Root, skin.Button, Color.white);
        var control = BindInput(mount, face, onClick, enabled);
        SpriteStates(control, skin.ButtonHover, skin.ButtonPressed);
        var label = ControlLabel(mount, mount.Root, fontSize, skin.ButtonText, TextAlignmentOptions.Center);
        caption.Watch(mount, text =>
        {
            label.text = text;
            mount.SetSize(new Vector2(Math.Max(minWidth, Mathf.CeilToInt(label.preferredWidth + 12)), 16));
        });
        enabled?.Watch(mount, active => label.alpha = active ? 1f : .5f);
    };

    public static WindowElement Toggle(WindowCaption caption, WindowValue<bool> value, Action<bool> change,
        WindowValue<bool> enabled = null, Color? captionColor = null) => mount =>
    {
        var skin = mount.Skin;
        var hit = Image(mount.Root, null, Color.clear);
        var symbol = Image(Box(mount.Root, "Indicator", 0, 0, 16, 16), skin.RadioOff, Color.white);
        var control = BindInput(mount, hit, () => change(!value.Read()), enabled);
        control.targetGraphic = symbol;
        var label = ControlLabel(mount, mount.Root, 6, captionColor ?? skin.BodyText, TextAlignmentOptions.Left);
        label.rectTransform.offsetMin = new Vector2(22, 0);
        caption.Watch(mount, text =>
        {
            label.text = text;
            mount.SetSize(new Vector2(22 + Mathf.CeilToInt(label.preferredWidth), 16));
        });
        value.Watch(mount, on =>
        {
            symbol.sprite = on ? skin.RadioOn : skin.RadioOff;
            symbol.color = symbol.sprite != null || on ? Color.white : skin.FillColor;
            SpriteStates(control, on ? skin.RadioOnHover : skin.RadioOffHover, skin.RadioPressed);
        });
        enabled?.Watch(mount, active => label.alpha = active ? 1f : .5f);
    };

    public static WindowElement RadioGroup(WindowCaption[] captions, WindowValue<int> selected, Action<int> select,
        Color?[] captionColors = null)
    {
        if (captions == null || captions.Length == 0 || Array.IndexOf(captions, null) >= 0)
            throw new ArgumentException("A group needs a caption for each option.", nameof(captions));
        if (captionColors != null && captionColors.Length != captions.Length) throw new ArgumentException(nameof(captionColors));
        var choices = new WindowElement[captions.Length];
        for (int i = 0; i < choices.Length; i++)
        {
            int choice = i;
            choices[i] = Toggle(captions[i], new WindowValue<bool>(() => selected.Read() == choice, selected.Changes),
                on => { if (on) select(choice); }, captionColor: captionColors?[i]);
        }
        return Column(6, choices);
    }

    public static WindowElement ReactiveText<T>(WindowValue<T> value, Func<WindowMount,T,string> format,
        float size = 6, Color? color = null, WindowValue<bool> enabled = null) => mount =>
    {
        void Draw(T next) => mount.SetSize(mount.DrawText(format(mount, next), size, color ?? mount.Skin.BodyText));
        value.Watch(mount, Draw);
        if (enabled != null)
        {
            var label = mount.Root.GetComponent<TMP_Text>();
            enabled.Watch(mount, active => label.alpha = active ? 1f : .5f);
        }
        mount.Lifetime.LanguageChanged?.Invoke(mount, () => Draw(value.Read()));
    };

    /// <summary>The native information glyph opens a localized hint on hover.</summary>
    public static WindowElement InfoLink(WindowCaption tooltip) => mount =>
    {
        var label = Label(mount.Root, mount.Font, 6, TextAlignmentOptions.Center);
        label.text = "<link=\"info\"><sprite name=\"info\" tint=1></link>";
        label.color = mount.Skin.BodyText;
        string message = null;
        tooltip.Watch(mount, text => message = text);
        TextLinkHint.Bind(label, null, _ => message);
        mount.SetSize(new Vector2(Math.Max(8, Mathf.Ceil(label.preferredWidth)), 16));
    };

    public static WindowElement ProgressBar(WindowValue<float> fraction, int width = 70, Color? color = null) => mount =>
    {
        if (width <= 4) throw new ArgumentOutOfRangeException(nameof(width));
        var skin = mount.Skin;
        Image(mount.Root, skin.ProgressFrame, skin.ProgressFrame == null ? skin.TrackColor : Color.white);
        var fill = Box(mount.Root, "Progress", 2, 2, 0, 4);
        Image(fill, null, color ?? skin.ProgressColor);
        mount.SetSize(new Vector2(width, 8));
        fraction.Watch(mount, amount => fill.sizeDelta = new Vector2((width - 4) * Mathf.Clamp01(amount), 4));
    };

    public static WindowElement ShowWhen(WindowValue<bool> visible, WindowElement element) => mount =>
    {
        bool shown = visible.Read();
        var body = mount.Child("Conditional content", size => { if (shown) mount.SetSize(size); });
        element(body);
        visible.Watch(mount, active =>
        {
            shown = active;
            body.Root.gameObject.SetActive(active);
            mount.SetSize(active ? body.Size : Vector2.zero);
        });
    };

    /// <summary>Build each page once per opening. Inactive pages retain their controls and are excluded from input.</summary>
    public static WindowElement Tabs(int initial, params (WindowCaption Caption, WindowElement Page)[] pages)
    {
        if (pages == null || (uint)initial >= (uint)pages.Length) throw new ArgumentOutOfRangeException(nameof(initial));
        var definitions = ((WindowCaption Caption, WindowElement Page)[])pages.Clone();
        foreach (var page in definitions)
            if (page.Caption == null || page.Page == null) throw new ArgumentException("Every tab needs a caption and a page.");
        return mount =>
        {
            var headers = new WindowMount[definitions.Length];
            var bodies = new WindowMount[definitions.Length];
            var faces = new Image[definitions.Length];
            int selected = initial;
            var state = mount.Root.gameObject.AddComponent<WindowTabSelection>();
            state.Initialize(initial, definitions.Length, Select);
            bool ready = false;
            void Select(int index)
            {
                if (index == selected) return;
                faces[selected].color = new Color(.84f,.82f,.72f,.15f);
                bodies[selected].Root.gameObject.SetActive(false);
                selected = state.Selected = index;
                faces[index].color = new Color(.84f,.82f,.72f,.30f);
                bodies[index].Root.gameObject.SetActive(true);
            }
            void Arrange(Vector2 _)
            {
                if (!ready) return;
                float offset = 0, width = 0, height = 0;
                for (int i = 0; i < headers.Length; i++)
                {
                    headers[i].Place(offset, 0);
                    offset += headers[i].Size.x + 2;
                    width = Math.Max(width, bodies[i].Size.x);
                    height = Math.Max(height, bodies[i].Size.y);
                }
                width = Math.Max(offset - 2, width);
                for (int i = 0; i < bodies.Length; i++)
                    bodies[i].Place((width - bodies[i].Size.x) / 2, 14);
                mount.SetSize(new Vector2(width, height + 14));
            }
            for (int i = 0; i < definitions.Length; i++)
            {
                int index = i;
                var header = headers[i] = mount.Child("Tab", Arrange);
                var face = faces[i] = Image(header.Root, mount.Skin.Tab, new Color(.84f,.82f,.72f,i == initial ? .30f : .15f));
                BindInput(header, face, () => Select(index));
                var label = ControlLabel(header, header.Root, 6, mount.Skin.BodyText, TextAlignmentOptions.Center);
                definitions[i].Caption.Watch(header, text =>
                {
                    label.text = text;
                    header.SetSize(new Vector2(Math.Max(32, Mathf.CeilToInt(label.preferredWidth) + 8), 10));
                });
                var body = bodies[i] = mount.Child("Tab page", Arrange);
                definitions[i].Page(body);
                body.Root.gameObject.SetActive(i == initial);
            }
            ready = true;
            Arrange(default);
        };
    }
}
