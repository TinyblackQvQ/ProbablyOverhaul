using System;
using System.Collections.Generic;
using System.Globalization;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Settings;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Presentation;

/// <summary>Context passed to setting row renderers when generating an automatic settings page.</summary>
public class SettingControlContext
{
    public SettingsRegistry Registry { get; }
    public Setting Setting { get; }
    public RectTransform Row { get; }
    public RectTransform ControlHost { get; }
    public TMP_FontAsset Font { get; }
    public Action OnValueEdited { get; }
    public Func<string, string, string> Translate { get; }

    public SettingControlContext(
        SettingsRegistry registry,
        Setting setting,
        RectTransform row,
        RectTransform controlHost,
        TMP_FontAsset font,
        Action onValueEdited,
        Func<string, string, string> translate = null)
    {
        Registry = registry ?? throw new ArgumentNullException(nameof(registry));
        Setting = setting ?? throw new ArgumentNullException(nameof(setting));
        Row = row ?? throw new ArgumentNullException(nameof(row));
        ControlHost = controlHost ?? throw new ArgumentNullException(nameof(controlHost));
        Font = font;
        OnValueEdited = onValueEdited;
        Translate = translate;
    }

    public string Text(string key, string fallback) => Translate?.Invoke("UI", key) ?? fallback;

    /// <summary>Refresh this row while it is visible, including after a hidden page reopens.</summary>
    public void Watch(Setting setting, Action refresh)
    {
        if (setting == null) throw new ArgumentNullException(nameof(setting));
        if (refresh == null) throw new ArgumentNullException(nameof(refresh));
        Row.gameObject.AddComponent<SettingRowBinding>().Bind(setting, refresh);
    }
}

public delegate void SettingSlotRenderer(SettingControlContext context);
public delegate void SettingSlotRenderer<in TData>(SettingControlContext context, TData data);

/// <summary>Global type-indexed registry mapping <see cref="SettingSlot{TData}"/> descriptors and value types to UI controls.</summary>
public static class SettingControlRegistry
{
    private static readonly Dictionary<Type, SettingSlotRenderer> ByDescriptor = new();
    private static readonly Dictionary<Type, SettingSlotRenderer> ByValueType = new();
    private static readonly object Sync = new();

    public static void Register<TData>(SettingSlotRenderer<TData> render)
    {
        if (render == null) throw new ArgumentNullException(nameof(render));
        lock (Sync)
            ByDescriptor[typeof(TData)] = ctx =>
            {
                if (ctx.Setting.Slot is SettingSlot<TData> typed) render(ctx, typed.Data);
                else if (ctx.Setting.Slot?.BoxedData is TData data) render(ctx, data);
            };
    }

    public static void RegisterValueType<TValue>(SettingSlotRenderer render)
    {
        if (render == null) throw new ArgumentNullException(nameof(render));
        lock (Sync) ByValueType[typeof(TValue)] = render;
    }

    internal static bool TryGetDescriptorRenderer(Type dataType, out SettingSlotRenderer renderer)
    {
        if (dataType == null) { renderer = null; return false; }
        lock (Sync) return ByDescriptor.TryGetValue(dataType, out renderer);
    }

    internal static bool TryGetValueRenderer(Type valueType, out SettingSlotRenderer renderer)
    {
        if (valueType == null) { renderer = null; return false; }
        lock (Sync) return ByValueType.TryGetValue(valueType, out renderer);
    }
}

/// <summary>Auto-generated scrollable settings window backed by <see cref="SettingsRegistry"/> and <see cref="ISettingSlot"/>.</summary>
public class ModSettingsWindow : ProbablyOverhaul.Scenes.IWindow, ProbablyOverhaul.Scenes.IWindowFocus, IPositionedWindow
{
    private readonly SettingsRegistry registry;
    private readonly RectTransform parentLayer;
    private readonly Func<TMP_FontAsset> resolveFont;
    private readonly Action onApplied;
    private readonly Predicate<Setting> filter;
    private readonly Func<string, string, string> translate;
    private RectTransform root;
    private Newtonsoft.Json.Linq.JObject snapshot;
    private bool applied;

    public RectTransform Surface => root;

    public ModSettingsWindow(
        SettingsRegistry registry,
        RectTransform parentLayer,
        TMP_FontAsset font,
        Action onApplied = null,
        Predicate<Setting> filter = null,
        Func<string, string, string> translate = null)
        : this(registry, parentLayer, font != null ? () => font : null, onApplied, filter, translate) { }

    public ModSettingsWindow(
        SettingsRegistry registry,
        RectTransform parentLayer,
        Func<TMP_FontAsset> resolveFont,
        Action onApplied = null,
        Predicate<Setting> filter = null,
        Func<string, string, string> translate = null)
    {
        this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
        this.parentLayer = parentLayer ?? throw new ArgumentNullException(nameof(parentLayer));
        this.resolveFont = resolveFont;
        this.onApplied = onApplied;
        this.filter = filter;
        this.translate = translate;
    }

    public void Mount(ProbablyOverhaul.Scenes.WindowHost host)
    {
        var font = resolveFont?.Invoke() ?? TMP_Settings.defaultFontAsset;
        snapshot = registry.SaveData();
        applied = false;

        root = new GameObject("Mod Settings Window", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
        root.SetParent(parentLayer, false);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = new Vector2(680, 480);
        root.anchoredPosition = Vector2.zero;
        root.GetComponent<Image>().color = new Color(0.08f, 0.09f, 0.13f, 0.96f);

        var header = WindowUI.Box(root, "Header", 12, 10, 656, 34);
        var title = WindowUI.Label(header, font, 18, TextAlignmentOptions.MidlineLeft);
        title.color = new Color(0.95f, 0.94f, 0.88f, 1f);
        title.text = translate?.Invoke("UI", "mod_settings") ?? "Mod Settings";

        var viewGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
        viewGo.transform.SetParent(root, false);
        var view = viewGo.GetComponent<RectTransform>();
        view.anchorMin = Vector2.zero;
        view.anchorMax = Vector2.one;
        view.offsetMin = new Vector2(12, 54);
        view.offsetMax = new Vector2(-12, -52);
        viewGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.18f);

        var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter)).GetComponent<RectTransform>();
        content.SetParent(view, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = new Vector2(4, 0);
        content.offsetMax = new Vector2(-4, 0);
        var vlg = content.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 6;
        vlg.padding = new RectOffset(4, 4, 6, 6);
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = viewGo.AddComponent<ScrollRect>();
        scroll.viewport = view;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.scrollSensitivity = 24f;

        void Rebuild() => SettingsPageUI.BuildSettingsList(content, registry, font, null, filter, translate);
        Rebuild();

        var footer = new GameObject("Footer", typeof(RectTransform), typeof(HorizontalLayoutGroup)).GetComponent<RectTransform>();
        footer.SetParent(root, false);
        footer.anchorMin = new Vector2(0f, 0f);
        footer.anchorMax = new Vector2(1f, 0f);
        footer.pivot = new Vector2(0.5f, 0f);
        footer.anchoredPosition = new Vector2(0f, 10f);
        footer.sizeDelta = new Vector2(-24f, 34f);
        var flg = footer.GetComponent<HorizontalLayoutGroup>();
        flg.spacing = 10;
        flg.childAlignment = TextAnchor.MiddleRight;
        flg.childControlWidth = false;
        flg.childControlHeight = true;

        void AddFooterButton(string labelText, float width, Action click)
        {
            var go = new GameObject(labelText, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(footer, false);
            go.GetComponent<Image>().color = new Color(0.20f, 0.25f, 0.34f, 1f);
            var le = go.GetComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = 30;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            var lbl = WindowUI.Label(go.GetComponent<RectTransform>(), font, 14, TextAlignmentOptions.Center);
            lbl.color = new Color(0.95f, 0.94f, 0.88f, 1f);
            lbl.text = labelText;
            btn.onClick.AddListener(() => click());
        }

        AddFooterButton(translate?.Invoke("UI", "reset") ?? "Reset", 100, () =>
        {
            foreach (var s in registry.Settings)
            {
                if (filter != null && !filter(s)) continue;
                s.TryResetToDefault();
            }
            Rebuild();
        });
        AddFooterButton(translate?.Invoke("UI", "apply") ?? "Apply", 110, () =>
        {
            registry.ApplyChanges();
            applied = true;
            onApplied?.Invoke();
            host.Close(this);
        });
        AddFooterButton(translate?.Invoke("UI", "cancel") ?? "Cancel", 100, () => host.Close(this));
    }

    public void BringToFront() => root?.SetAsLastSibling();

    public void Unmount()
    {
        if (!applied && snapshot != null) registry.ReadData(snapshot);
        snapshot = null;
        if (root != null)
        {
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
            root = null;
        }
    }
}

/// <summary>Renders settings registered on <see cref="SettingsRegistry"/> using typed <see cref="ISettingSlot"/> descriptors.</summary>
public static class SettingsPageUI
{
    private static readonly Color RowBackground = new(0.13f, 0.16f, 0.22f, 0.92f);
    private static readonly Color ControlBackground = new(0.20f, 0.25f, 0.34f, 1f);
    private static readonly Color AccentFill = new(0.24f, 0.68f, 0.72f, 1f);
    private static readonly Color InkColor = new(0.92f, 0.91f, 0.85f, 1f);
    private static readonly Color SubInkColor = new(0.68f, 0.72f, 0.76f, 1f);

    public static void BuildSettingsList(
        RectTransform contentRoot,
        SettingsRegistry registry,
        TMP_FontAsset font,
        Action onEdited = null,
        Predicate<Setting> filter = null,
        Func<string, string, string> translate = null)
    {
        if (contentRoot == null) throw new ArgumentNullException(nameof(contentRoot));
        if (registry == null) throw new ArgumentNullException(nameof(registry));

        var resolvedFont = font ?? TMP_Settings.defaultFontAsset;
        for (int i = contentRoot.childCount - 1; i >= 0; i--)
        {
            var child = contentRoot.GetChild(i).gameObject;
            child.SetActive(false);
            UnityEngine.Object.Destroy(child);
        }

        SettingGroup currentGroup = null;
        string currentSource = null;

        var ordered = new List<Setting>();
        foreach (var setting in registry.Settings)
            if (filter == null || filter(setting))
                ordered.Add(setting);
        ordered.Sort((a, b) =>
        {
            int src = StringComparer.Ordinal.Compare(a.Id.Source, b.Id.Source);
            if (src != 0) return src;
            string ga = a.Group?.Id.FullId ?? "";
            string gb = b.Group?.Id.FullId ?? "";
            int grp = StringComparer.Ordinal.Compare(ga, gb);
            return grp != 0 ? grp : StringComparer.Ordinal.Compare(a.Id.Id, b.Id.Id);
        });

        foreach (var setting in ordered)
        {
            if (!StringComparer.Ordinal.Equals(currentSource, setting.Id.Source))
            {
                currentSource = setting.Id.Source;
                currentGroup = null;
                CreateHeader(contentRoot, resolvedFont, currentSource, 18);
            }
            if (setting.Group != null && !ReferenceEquals(currentGroup, setting.Group))
            {
                currentGroup = setting.Group;
                string gLabel = currentGroup.Label?.Value ?? currentGroup.Id.Id.Replace('_', ' ');
                CreateHeader(contentRoot, resolvedFont, gLabel, 14);
            }
            CreateSettingRow(contentRoot, registry, setting, resolvedFont, onEdited, translate);
        }
    }

    private static void CreateHeader(RectTransform parent, TMP_FontAsset font, string text, float fontSize)
    {
        var go = new GameObject("Header " + text, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        var label = go.GetComponent<TextMeshProUGUI>();
        label.font = font;
        label.text = "<b>" + text + "</b>";
        label.fontSize = fontSize;
        label.color = InkColor;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.raycastTarget = false;
        go.GetComponent<LayoutElement>().preferredHeight = fontSize + 10;
    }

    private static void CreateSettingRow(
        RectTransform parent,
        SettingsRegistry registry,
        Setting setting,
        TMP_FontAsset font,
        Action onEdited,
        Func<string, string, string> translate)
    {
        var rowGo = new GameObject("Setting " + setting.Id.FullId, typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        rowGo.transform.SetParent(parent, false);
        rowGo.GetComponent<Image>().color = RowBackground;
        var layout = rowGo.GetComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(10, 10, 6, 6);
        layout.spacing = 12;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;
        rowGo.GetComponent<LayoutElement>().minHeight = 40;

        var labelBox = new GameObject("Label", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
        labelBox.transform.SetParent(rowGo.transform, false);
        var labelLayout = labelBox.GetComponent<VerticalLayoutGroup>();
        labelLayout.childControlWidth = true;
        labelLayout.childControlHeight = true;
        labelLayout.childForceExpandWidth = true;
        labelBox.GetComponent<LayoutElement>().flexibleWidth = 1f;

        var title = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        title.transform.SetParent(labelBox.transform, false);
        title.font = font;
        title.fontSize = 15;
        title.color = InkColor;
        title.text = setting.Label?.Value ?? setting.Id.Id.Replace('_', ' ');
        if (setting.NeedsRestart) title.text += " *";
        title.raycastTarget = false;

        if (!string.IsNullOrEmpty(setting.Description?.Value))
        {
            var desc = new GameObject("Description", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            desc.transform.SetParent(labelBox.transform, false);
            desc.font = font;
            desc.fontSize = 11;
            desc.color = SubInkColor;
            desc.text = setting.Description.Value;
            desc.raycastTarget = false;
        }

        var controlGo = new GameObject("Control", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        controlGo.transform.SetParent(rowGo.transform, false);
        var ch = controlGo.GetComponent<HorizontalLayoutGroup>();
        ch.spacing = 6;
        ch.childAlignment = TextAnchor.MiddleRight;
        ch.childControlWidth = false;
        ch.childControlHeight = true;
        ch.childForceExpandWidth = false;
        controlGo.GetComponent<LayoutElement>().preferredWidth = 280;

        var context = new SettingControlContext(registry, setting, rowGo.GetComponent<RectTransform>(),
            controlGo.GetComponent<RectTransform>(), font, onEdited, translate);
        RenderControl(context);
    }

    private static void RenderControl(SettingControlContext ctx)
    {
        var setting = ctx.Setting;
        if (setting.Slot != null && SettingControlRegistry.TryGetDescriptorRenderer(setting.Slot.DataType, out var custom))
        {
            custom(ctx);
            return;
        }
        if (SettingControlRegistry.TryGetValueRenderer(setting.ValueType, out var valueCustom))
        {
            valueCustom(ctx);
            return;
        }

        if (setting.Slot is SettingSlot<IntSetting> intSlot && setting is Setting<int> intSetting)
        {
            RenderIntSetting(ctx, intSetting, intSlot.Data);
            return;
        }
        if (setting.Slot is SettingSlot<FloatSetting> floatSlot)
        {
            if (setting is Setting<float> f) { RenderFloatSetting(ctx, f, floatSlot.Data); return; }
            if (setting is Setting<double> d) { RenderDoubleSetting(ctx, d, floatSlot.Data); return; }
            if (setting is Setting<decimal> m) { RenderDecimalSetting(ctx, m, floatSlot.Data); return; }
        }
        if (setting is Setting<bool> b) { RenderBoolSetting(ctx, b, (setting.Slot as SettingSlot<BoolSetting>)?.Data); return; }
        if (setting is Setting<int> plainInt) { RenderIntSetting(ctx, plainInt, new IntSetting { Min = 0, Max = 100, HasProgressBarSlider = false, HasTextInput = true }); return; }
        if (setting is Setting<float> plainFloat) { RenderFloatSetting(ctx, plainFloat, new FloatSetting { Min = 0f, Max = 1f, Step = 0.05f, HasProgressBarSlider = true, HasTextInput = true }); return; }
        if (setting is Setting<double> plainDouble) { RenderDoubleSetting(ctx, plainDouble, new FloatSetting { Min = 0f, Max = 10f, Step = 0.1f, HasProgressBarSlider = false, HasTextInput = true }); return; }
        if (setting is Setting<decimal> plainDecimal) { RenderDecimalSetting(ctx, plainDecimal, new FloatSetting { Min = 0f, Max = 10f, Step = 0.1f, HasProgressBarSlider = false, HasTextInput = true }); return; }
        if (setting is Setting<KeyCode> keySetting) { RenderKeySetting(ctx, keySetting, (setting.Slot as SettingSlot<KeySetting>)?.Data ?? new KeySetting()); return; }
        if (setting is Setting<string> strSetting) { RenderTextSetting(ctx, strSetting, (setting.Slot as SettingSlot<TextSetting>)?.Data ?? new TextSetting()); return; }

        if (TryRenderAllowedChoices(ctx, setting)) return;
        CreateReadoutLabel(ctx.ControlHost, ctx.Font, setting.ValueType.Name, 120);
    }

    private static void RenderBoolSetting(SettingControlContext ctx, Setting<bool> setting, BoolSetting data)
    {
        var btn = CreateActionButton(ctx.ControlHost, ctx.Font, "", 96, 28, () =>
        {
            setting.SetValue(!setting.ConfiguredValue);
            ctx.OnValueEdited?.Invoke();
        });
        var label = btn.GetComponentInChildren<TMP_Text>();
        var face = btn.GetComponent<Image>();
        void Sync()
        {
            bool on = setting.ConfiguredValue;
            label.text = on ? (data?.OnLabel ?? ctx.Text("on", "ON")) : (data?.OffLabel ?? ctx.Text("off", "OFF"));
            face.color = on ? AccentFill : ControlBackground;
        }
        ctx.Watch(setting, Sync);
    }

    private static void RenderIntSetting(SettingControlContext ctx, Setting<int> setting, IntSetting data)
    {
        int min = Math.Min(data.Min, data.Max);
        int max = Math.Max(min + 1, data.Max);
        int step = Math.Max(1, data.SliderStep);

        Slider slider = null;
        TMP_InputField input = null;
        TMP_Text readout = null;
        bool syncing = false;

        string FormatInt(int value) => data.Format != null ? data.Format(value) : value.ToString(CultureInfo.InvariantCulture) + (data.Suffix ?? "");

        void Sync(int v)
        {
            syncing = true;
            if (slider != null && Math.Abs(slider.value - v) > 0.01f) slider.SetValueWithoutNotify(v);
            if (input != null && input.text != v.ToString(CultureInfo.InvariantCulture))
                input.SetTextWithoutNotify(v.ToString(CultureInfo.InvariantCulture));
            if (readout != null) readout.text = FormatInt(v);
            syncing = false;
        }

        if (data.HasProgressBarSlider)
        {
            slider = CreateSlider(ctx.ControlHost, min, max, setting.ConfiguredValue, wholeNumbers: true, width: data.HasTextInput ? 130 : 180);
            slider.onValueChanged.AddListener(raw =>
            {
                if (syncing) return;
                int snapped = Mathf.Clamp(min + Mathf.RoundToInt((raw - min) / step) * step, min, max);
                setting.SetValue(snapped);
                Sync(snapped);
                ctx.OnValueEdited?.Invoke();
            });
        }

        if (data.HasTextInput)
        {
            input = CreateInputField(ctx.ControlHost, ctx.Font, 72, TMP_InputField.ContentType.IntegerNumber,
                setting.ConfiguredValue.ToString(CultureInfo.InvariantCulture));
            input.onEndEdit.AddListener(text =>
            {
                if (syncing) return;
                if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                {
                    int clamped = Mathf.Clamp(parsed, min, max);
                    setting.SetValue(clamped);
                    Sync(clamped);
                    ctx.OnValueEdited?.Invoke();
                }
                else Sync(setting.ConfiguredValue);
            });
        }

        if (!data.HasTextInput || data.Format != null || !string.IsNullOrEmpty(data.Suffix))
            readout = CreateReadoutLabel(ctx.ControlHost, ctx.Font, FormatInt(setting.ConfiguredValue), 58);

        ctx.Watch(setting, () => { if (!syncing) Sync(setting.ConfiguredValue); });
    }

    private static void RenderFloatSetting(SettingControlContext ctx, Setting<float> setting, FloatSetting data) =>
        RenderRealSetting(ctx, setting, data, v => v, v => (float)v, (a, b) => Math.Abs(a - b) > 0.0001f);

    private static void RenderDoubleSetting(SettingControlContext ctx, Setting<double> setting, FloatSetting data) =>
        RenderRealSetting(ctx, setting, data, v => (float)v, v => v, (a, b) => Math.Abs(a - b) > 0.0001d);

    private static void RenderDecimalSetting(SettingControlContext ctx, Setting<decimal> setting, FloatSetting data) =>
        RenderRealSetting(ctx, setting, data, v => (float)v, v => (decimal)Math.Round(v, 3), (a, b) => a != b);

    private static void RenderRealSetting<T>(
        SettingControlContext ctx,
        Setting<T> setting,
        FloatSetting data,
        Func<T, float> toFloat,
        Func<double, T> fromDouble,
        Func<T, T, bool> differs)
    {
        float min = Math.Min(data.Min, data.Max);
        float max = Math.Max(min + 0.01f, data.Max);
        double step = data.Step > 0 ? data.Step : 0.01;

        Setting<bool> inheritSetting = data.InheritToggle is { } inheritId
            ? ctx.Registry.Get(inheritId) as Setting<bool> : null;

        Slider slider = null;
        TMP_InputField input = null;
        TMP_Text readout = null;
        bool syncing = false;

        string FormatFloat(float v) => data.FormatValue != null ? data.FormatValue(v) :
            v.ToString(data.Format ?? "0.##", CultureInfo.InvariantCulture) + (data.Suffix ?? "");

        void UpdateInteractable()
        {
            bool active = inheritSetting == null || !inheritSetting.ConfiguredValue;
            if (slider != null) slider.interactable = active;
            if (input != null) input.interactable = active;
        }

        void Sync(T val)
        {
            syncing = true;
            float f = toFloat(val);
            if (slider != null && Math.Abs(slider.value - f) > 0.0001f) slider.SetValueWithoutNotify(f);
            if (input != null) input.SetTextWithoutNotify(f.ToString(data.Format ?? "0.##", CultureInfo.InvariantCulture));
            if (readout != null) readout.text = FormatFloat(f);
            syncing = false;
        }

        if (inheritSetting != null)
            RenderBoolSetting(ctx, inheritSetting, new BoolSetting { OnLabel = ctx.Text("inherit", "Inherit"), OffLabel = ctx.Text("custom", "Custom") });

        if (data.HasProgressBarSlider)
        {
            slider = CreateSlider(ctx.ControlHost, min, max, toFloat(setting.ConfiguredValue), wholeNumbers: false, width: data.HasTextInput ? 110 : 155);
            slider.onValueChanged.AddListener(raw =>
            {
                if (syncing) return;
                double snapped = Math.Clamp(min + Math.Round((raw - min) / step) * step, min, max);
                var converted = fromDouble(snapped);
                if (differs(converted, setting.ConfiguredValue))
                {
                    setting.SetValue(converted);
                    ctx.OnValueEdited?.Invoke();
                }
                Sync(setting.ConfiguredValue);
            });
        }

        if (data.HasTextInput)
        {
            input = CreateInputField(ctx.ControlHost, ctx.Font, 68, TMP_InputField.ContentType.DecimalNumber,
                toFloat(setting.ConfiguredValue).ToString(data.Format ?? "0.##", CultureInfo.InvariantCulture));
            input.onEndEdit.AddListener(text =>
            {
                if (syncing) return;
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
                {
                    double clamped = Math.Clamp(parsed, min, max);
                    setting.SetValue(fromDouble(clamped));
                    Sync(setting.ConfiguredValue);
                    ctx.OnValueEdited?.Invoke();
                }
                else Sync(setting.ConfiguredValue);
            });
        }

        if (!data.HasTextInput || data.FormatValue != null || !string.IsNullOrEmpty(data.Suffix))
            readout = CreateReadoutLabel(ctx.ControlHost, ctx.Font, FormatFloat(toFloat(setting.ConfiguredValue)), 56);

        if (inheritSetting != null)
            ctx.Watch(inheritSetting, UpdateInteractable);
        ctx.Watch(setting, () => { if (!syncing) Sync(setting.ConfiguredValue); });
    }

    private static void RenderTextSetting(SettingControlContext ctx, Setting<string> setting, TextSetting data)
    {
        var input = CreateInputField(ctx.ControlHost, ctx.Font, 180, TMP_InputField.ContentType.Standard, setting.ConfiguredValue ?? "");
        input.characterLimit = data.MaxLength;
        input.onEndEdit.AddListener(val =>
        {
            if (setting.SetValue(val ?? "")) ctx.OnValueEdited?.Invoke();
        });
        ctx.Watch(setting, () =>
        {
            if (input.text != setting.ConfiguredValue) input.SetTextWithoutNotify(setting.ConfiguredValue ?? "");
        });
    }

    private static void RenderKeySetting(SettingControlContext ctx, Setting<KeyCode> setting, KeySetting data)
    {
        Button button = null;
        TMP_Text label = null;
        KeyCaptureMonitor capture = null;

        button = CreateActionButton(ctx.ControlHost, ctx.Font, setting.ConfiguredValue.ToString(), 120, 28, () =>
        {
            if (capture == null) return;
            capture.Begin(code =>
            {
                setting.SetValue(code);
                ctx.OnValueEdited?.Invoke();
            }, () => label.text = setting.ConfiguredValue.ToString());
            label.text = ctx.Text("press_key", "Press key...");
        });
        label = button.GetComponentInChildren<TMP_Text>();
        capture = button.gameObject.AddComponent<KeyCaptureMonitor>();
        capture.AllowMouse = data.AllowMouse;
        capture.AllowJoystick = data.AllowJoystick;
        capture.ClearOnEscape = data.ClearOnEscape;
        ctx.Watch(setting, () => { if (!capture.Capturing) label.text = setting.ConfiguredValue.ToString(); });
    }

    private static bool TryRenderAllowedChoices(SettingControlContext ctx, Setting setting)
    {
        var list = setting.AllowedBoxedValues;
        if (list == null || list.Count == 0) return false;

        var choiceData = (setting.Slot as SettingSlot<ChoiceSetting>)?.Data;
        var btn = CreateActionButton(ctx.ControlHost, ctx.Font, "", 150, 28, () =>
        {
            var cur = setting.BoxedConfiguredValue;
            int idx = -1;
            for (int i = 0; i < list.Count; i++)
                if (Equals(list[i], cur)) { idx = i; break; }
            object next = list[(idx + 1) % list.Count];
            if (setting.TrySetBoxedValue(next)) ctx.OnValueEdited?.Invoke();
        });
        var label = btn.GetComponentInChildren<TMP_Text>();
        void Sync()
        {
            var cur = setting.BoxedConfiguredValue;
            label.text = choiceData?.FormatOption != null ? choiceData.FormatOption(cur) : cur?.ToString() ?? "";
        }
        ctx.Watch(setting, Sync);
        return true;
    }

    private static Slider CreateSlider(RectTransform parent, float min, float max, float value, bool wholeNumbers, float width)
    {
        var slider = new GameObject("Slider", typeof(RectTransform), typeof(Image), typeof(Slider), typeof(LayoutElement)).GetComponent<Slider>();
        slider.transform.SetParent(parent, false);
        slider.GetComponent<Image>().color = ControlBackground;
        var layout = slider.GetComponent<LayoutElement>();
        layout.preferredWidth = width;
        layout.preferredHeight = 24;
        var fill = WindowUI.Stretch(slider.transform, "Fill");
        fill.gameObject.AddComponent<Image>().color = AccentFill;
        slider.fillRect = fill;
        slider.targetGraphic = slider.GetComponent<Image>();
        slider.minValue = min;
        slider.maxValue = max;
        slider.wholeNumbers = wholeNumbers;
        slider.value = value;
        return slider;
    }

    private static TMP_InputField CreateInputField(RectTransform parent, TMP_FontAsset font, float width,
        TMP_InputField.ContentType contentType, string initial)
    {
        var go = new GameObject("Input", typeof(RectTransform), typeof(Image), typeof(TMP_InputField), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = ControlBackground;
        var layout = go.GetComponent<LayoutElement>();
        layout.preferredWidth = width;
        layout.preferredHeight = 28;

        var area = WindowUI.Stretch(go.transform, "Text Area");
        area.offsetMin = new Vector2(6, 2);
        area.offsetMax = new Vector2(-6, -2);
        area.gameObject.AddComponent<RectMask2D>();

        var text = WindowUI.Label(area, font, 14, TextAlignmentOptions.MidlineLeft);
        text.color = InkColor;

        var input = go.GetComponent<TMP_InputField>();
        input.textViewport = area;
        input.textComponent = text;
        input.contentType = contentType;
        input.text = initial;
        return input;
    }

    private static TMP_Text CreateReadoutLabel(RectTransform parent, TMP_FontAsset font, string text, float width)
    {
        var go = new GameObject("Readout", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        var label = go.GetComponent<TextMeshProUGUI>();
        label.font = font;
        label.fontSize = 13;
        label.color = InkColor;
        label.alignment = TextAlignmentOptions.MidlineRight;
        label.text = text;
        label.raycastTarget = false;
        go.GetComponent<LayoutElement>().preferredWidth = width;
        return label;
    }

    private static Button CreateActionButton(RectTransform parent, TMP_FontAsset font, string text, float width, float height, Action onClick)
    {
        var go = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = ControlBackground;
        var layout = go.GetComponent<LayoutElement>();
        layout.preferredWidth = width;
        layout.preferredHeight = height;
        var btn = go.GetComponent<Button>();
        btn.targetGraphic = go.GetComponent<Image>();
        var label = WindowUI.Label(go.GetComponent<RectTransform>(), font, 13, TextAlignmentOptions.Center);
        label.color = InkColor;
        label.text = text;
        btn.onClick.AddListener(() => onClick());
        return btn;
    }

    private class KeyCaptureMonitor : MonoBehaviour
    {
        private static KeyCode[] allKeys;
        internal bool AllowMouse = true;
        internal bool AllowJoystick = true;
        internal bool ClearOnEscape = true;
        internal bool Capturing { get; private set; }
        private Action<KeyCode> onCaptured;
        private Action onCancelled;

        internal void Begin(Action<KeyCode> captured, Action cancelled)
        {
            Capturing = true;
            onCaptured = captured;
            onCancelled = cancelled;
        }

        private void Update()
        {
            if (!Capturing || !Input.anyKeyDown) return;
            allKeys ??= (KeyCode[])Enum.GetValues(typeof(KeyCode));
            for (int i = 0; i < allKeys.Length; i++)
            {
                var k = allKeys[i];
                if (k == KeyCode.None || !Input.GetKeyDown(k)) continue;
                if (k == KeyCode.Escape)
                {
                    Capturing = false;
                    if (ClearOnEscape) onCaptured?.Invoke(KeyCode.None);
                    else onCancelled?.Invoke();
                    return;
                }
                bool isMouse = k >= KeyCode.Mouse0 && k <= KeyCode.Mouse6;
                bool isJoystick = k >= KeyCode.JoystickButton0;
                if (isMouse && !AllowMouse || isJoystick && !AllowJoystick) continue;
                Capturing = false;
                onCaptured?.Invoke(k);
                return;
            }
        }
    }
}
