using System;
using System.Collections.Generic;
using System.Globalization;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Settings;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>
/// Projects PO <see cref="SettingsRegistry"/> settings into vanilla <see cref="ModConfig"/> entries
/// (the Modding panel gear button), and optionally into vanilla <see cref="GameOptionRegistry"/>
/// when a setting explicitly sets <see cref="Setting.ShowInGameOptions"/>.
/// </summary>
internal sealed class VanillaSettingsBridge : IDisposable
{
    private const string BridgeSource = "probablyoverhaul";

    internal sealed class BoundModEntry
    {
        internal Setting Setting;
        internal ConfigEntry Entry;
        internal string SectionKey;
        internal Func<string> ResolveSection;
        internal Func<float, string> FormatSliderValue;
        internal Func<float, float> SnapSliderValue;
        internal Func<bool> PullFromConfig;
        internal Action PushToConfig;
    }

    private readonly InstalledGameContent installed;
    private readonly ContentRegistration content;
    private readonly Action saveSettings;
    private readonly List<Setting> textInputSettings = new();
    private readonly Dictionary<string, string> groupSections = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<BoundModEntry>> modConfigs = new(StringComparer.Ordinal);
    private readonly List<string> bridgedModIds = new();
    private bool registered, syncing;
    private readonly Dictionary<string, WindowBinding> openWindows = new(StringComparer.Ordinal);

    private sealed class WindowBinding
    {
        internal readonly CustomUIWindow Window;
        internal Action Unbind;
        internal WindowBinding(CustomUIWindow window) => Window = window;
    }

    internal IReadOnlyList<string> BridgedModIds => bridgedModIds;

    internal VanillaSettingsBridge(InstalledGameContent installed, Action saveSettings)
    {
        this.installed = installed ?? throw new ArgumentNullException(nameof(installed));
        content = installed.Framework;
        this.saveSettings = saveSettings ?? throw new ArgumentNullException(nameof(saveSettings));
    }

    internal void Register()
    {
        if (registered) return;
        registered = true;
        textInputSettings.Clear();
        groupSections.Clear();
        modConfigs.Clear();
        bridgedModIds.Clear();

        var ordered = new List<Setting>();
        foreach (var setting in content.Settings.Settings)
        {
            if (IsBuiltInSkip(setting)) continue;
            ordered.Add(setting);
        }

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
            RegisterModConfigEntry(setting);

            if (!setting.ShowInGameOptions) continue;

            string sectionId = EnsureSectionKey(setting);
            string optId = OptionKey(setting.Id);
            Func<string> label = () => SettingLabel(setting);
            Func<string> tip = setting.Description != null ? () => setting.Description.Value : null;

            if (TryRegisterNative(setting, sectionId, optId, label, tip))
                continue;

            if (SupportsCustomInput(setting))
                textInputSettings.Add(setting);
        }

        ModHook.OnModConfigApplied += OnModConfigApplied;
        content.Settings.ChangesCommitted += PushCommittedValues;
    }

    private void RegisterModConfigEntry(Setting setting)
    {
        string modId = ResolveModId(setting);
        if (string.IsNullOrEmpty(modId)) return;

        var config = ModConfig.For(modId);
        if (config == null) return;

        string key = setting.Id.FullId;
        string section = ModConfigSectionTitle(setting);
        Func<string> label = () => SettingLabel(setting);
        Func<string> tip = setting.Description != null ? () => setting.Description.Value : null;

        if (!modConfigs.TryGetValue(modId, out var list))
        {
            list = new List<BoundModEntry>();
            modConfigs[modId] = list;
            bridgedModIds.Add(modId);
        }

        ConfigEntry entry = null;
        Func<string> resolveSection = () => ModConfigSectionTitle(setting);
        Func<float, string> formatSliderValue = null;
        Func<float, float> snapSliderValue = null;
        Func<bool> pull = null;
        Action push = null;

        if (setting is Setting<bool> b)
        {
            var typed = config.Define(key, b.DefaultValue, section, label, tip, setting.RequiresRestart);
            entry = typed;
            typed.Set(b.ConfiguredValue);
            pull = () => b.SetValue(typed.Value);
            push = () => typed.Set(b.ConfiguredValue);
        }
        else if (setting.AllowedBoxedValues is { Count: > 0 } choices)
        {
            var choiceData = setting.Slot?.BoxedData as ChoiceSetting;
            string FormatOption(object v) => choiceData?.FormatOption != null
                ? choiceData.FormatOption(v)
                : v?.ToString() ?? "";
            var labels = new string[choices.Count];
            for (int i = 0; i < choices.Count; i++) labels[i] = FormatOption(choices[i]);
            string CurrentChoice()
            {
                var cur = setting.BoxedConfiguredValue;
                for (int i = 0; i < choices.Count; i++)
                    if (Equals(choices[i], cur)) return labels[i];
                return labels.Length > 0 ? labels[0] : "";
            }
            string defLabel = labels.Length > 0 ? labels[0] : "";
            var typed = config.Define(key, defLabel, section, label, labels, tip, setting.RequiresRestart);
            entry = typed;
            typed.Set(CurrentChoice());
            pull = () =>
            {
                string selected = typed.Value;
                for (int i = 0; i < choices.Count; i++)
                {
                    string lbl = FormatOption(choices[i]);
                    if (string.Equals(lbl, selected, StringComparison.Ordinal) ||
                        string.Equals(labels[i], selected, StringComparison.Ordinal))
                    {
                        return setting.TrySetBoxedValue(choices[i]);
                    }
                }
                throw new FormatException($"Unknown choice '{selected}' for {setting.Id}.");
            };
            push = () => typed.Set(CurrentChoice());
        }
        else if (setting is Setting<int> intSetting)
        {
            var data = setting.Slot?.BoxedData as IntSetting;
            bool isSlider = data is { HasProgressBarSlider: true };
            int? min = isSlider ? data.Min : null;
            int? max = isSlider ? Math.Max(data.Min + 1, data.Max) : null;
            Func<string> entryLabel = label;
            if (isSlider)
            {
                snapSliderValue = raw => SnapInt(data, Mathf.RoundToInt(raw));
                formatSliderValue = raw => FormatIntValue(data, SnapInt(data, Mathf.RoundToInt(raw)));
                entryLabel = () => FormatSliderLabel(SettingLabel(setting), FormatIntValue(data, intSetting.ConfiguredValue));
            }
            var typed = config.Define(key, intSetting.DefaultValue, section, entryLabel, min, max, tip, setting.RequiresRestart);
            entry = typed;
            typed.Set(intSetting.ConfiguredValue);
            pull = () =>
            {
                int v = data != null ? (isSlider ? SnapInt(data, typed.Value) : Mathf.Clamp(typed.Value, Math.Min(data.Min, data.Max), Math.Max(data.Min, data.Max))) : typed.Value;
                bool changed = intSetting.SetValue(v);
                if (typed.Value != v) typed.Set(v);
                return changed;
            };
            push = () => typed.Set(intSetting.ConfiguredValue);
        }
        else if (setting is Setting<float> floatSetting)
        {
            var data = setting.Slot?.BoxedData as FloatSetting;
            bool isSlider = data is { HasProgressBarSlider: true };
            float? min = isSlider ? data.Min : null;
            float? max = isSlider ? Math.Max(data.Min + 0.01f, data.Max) : null;
            Func<string> entryLabel = label;
            if (isSlider)
            {
                snapSliderValue = raw => (float)SnapReal(data, raw);
                formatSliderValue = raw => FormatFloatValue(data, (float)SnapReal(data, raw));
                entryLabel = () => FormatSliderLabel(SettingLabel(setting), FormatFloatValue(data, floatSetting.ConfiguredValue));
            }
            var typed = config.Define(key, floatSetting.DefaultValue, section, entryLabel, min, max, tip, setting.RequiresRestart);
            entry = typed;
            typed.Set(floatSetting.ConfiguredValue);
            pull = () =>
            {
                float v = data != null ? (isSlider ? (float)SnapReal(data, typed.Value) : Mathf.Clamp(typed.Value, Math.Min(data.Min, data.Max), Math.Max(data.Min, data.Max))) : typed.Value;
                bool changed = floatSetting.SetValue(v);
                if (Math.Abs(typed.Value - v) > 0.0001f) typed.Set(v);
                return changed;
            };
            push = () => typed.Set(floatSetting.ConfiguredValue);
        }
        else if (setting is Setting<double> or Setting<decimal> or Setting<string>)
        {
            string initial = ReadInputValue(setting);
            var typed = config.Define(key, initial, section, label, null, tip, setting.RequiresRestart);
            entry = typed;
            typed.Set(initial);
            pull = () => ApplyInputValue(setting, typed.Value, rejectMalformed: true);
            push = () => typed.Set(ReadInputValue(setting));
        }

        if (entry == null) return;

        var bound = new BoundModEntry
        {
            Setting = setting, Entry = entry, SectionKey = entry.Section,
            ResolveSection = resolveSection, FormatSliderValue = formatSliderValue, SnapSliderValue = snapSliderValue,
            PullFromConfig = pull, PushToConfig = push
        };
        list.Add(bound);
    }

    private void PushCommittedValues()
    {
        if (syncing) return;
        syncing = true;
        try
        {
            foreach (var entries in modConfigs.Values)
                foreach (var item in entries)
                    item.PushToConfig();
        }
        finally { syncing = false; }
    }

    private void OnModConfigApplied(string modId)
    {
        if (syncing || string.IsNullOrEmpty(modId) || !modConfigs.TryGetValue(modId, out var entries)) return;
        syncing = true;
        try { ApplyModConfigEntries(entries, saveSettings); }
        finally { syncing = false; }
    }

    internal static void ApplyModConfigEntries(IReadOnlyList<BoundModEntry> entries, Action save)
    {
        bool changed = false;
        List<Exception> errors = null;
        foreach (var item in entries)
        {
            try { changed |= item.PullFromConfig(); }
            catch (Exception error)
            {
                (errors ??= new()).Add(new InvalidOperationException($"Cannot apply native setting {item.Setting.Id}.", error));
                // The native window has already saved the rejected value to disk.
                try { item.PushToConfig(); }
                catch (Exception repair) { errors.Add(new InvalidOperationException($"Cannot restore native setting {item.Setting.Id}.", repair)); }
            }
        }
        // A change handler can throw after assigning the new configured value.
        if (changed || errors != null)
        {
            try { save(); }
            catch (Exception error) { (errors ??= new()).Add(error); }
        }
        if (errors != null) throw new AggregateException("Applying native mod settings failed.", errors);
    }

    internal bool BindWindow(string modId, CustomUIWindow window)
    {
        if (!modConfigs.TryGetValue(modId, out var entries)) return false;
        if (openWindows.TryGetValue(modId, out var previous))
        {
            if (window != null && window.IsAlive && ReferenceEquals(previous.Window, window)) return false;
            openWindows.Remove(modId);
            previous.Unbind?.Invoke();
        }
        if (window == null || !window.IsAlive) return false;
        var binding = new WindowBinding(window);
        try { EnhanceModConfigWindow(modId, entries, binding); }
        catch { binding.Unbind?.Invoke(); throw; }
        openWindows.Add(modId, binding);
        return true;
    }

    private static void EnhanceModConfigWindow(string modId, List<BoundModEntry> entries, WindowBinding binding)
    {
        var window = binding.Window;

        var updatedSections = new HashSet<string>(StringComparer.Ordinal);
        List<Action> refreshSliders = null;
        for (int i = 0; i < entries.Count; i++)
        {
            var item = entries[i];
            if (!string.IsNullOrEmpty(item.SectionKey) && updatedSections.Add(item.SectionKey))
            {
                var header = window.Get("section_" + item.SectionKey);
                string localized = item.ResolveSection?.Invoke();
                if (header?.text != null && !string.IsNullOrEmpty(localized))
                    header.text.text = localized;
            }

            if (item.FormatSliderValue == null || item.Entry == null) continue;
            var sliderElement = window.Get(item.Entry.Key);
            var labelElement = window.Get("label_" + item.Entry.Key);
            if (sliderElement?.slider == null || labelElement?.text == null) continue;

            var capturedItem = item;
            var slider = sliderElement.slider;
            var labelText = labelElement.text;
            string linkSuffix = capturedItem.Entry.Tooltip != null
                ? $" <link=\"modcfg:{modId}:{capturedItem.Entry.Key}\"><sprite name=\"info\" tint=1></link>"
                : "";
            void UpdateLabel(float raw)
            {
                if (labelText == null) return;
                labelText.text = FormatSliderLabel(SettingLabel(capturedItem.Setting), capturedItem.FormatSliderValue(raw)) + linkSuffix;
            }
            UpdateLabel(slider.value);
            slider.onValueChanged.AddListener(UpdateLabel);
            binding.Unbind += () => { if (slider != null) slider.onValueChanged.RemoveListener(UpdateLabel); };
            (refreshSliders ??= new List<Action>()).Add(() =>
            {
                if (slider == null) return;
                if (capturedItem.SnapSliderValue != null)
                {
                    float snapped = capturedItem.SnapSliderValue(slider.value);
                    if (Math.Abs(slider.value - snapped) > 0.0001f)
                        slider.SetValueWithoutNotify(snapped);
                }
                UpdateLabel(slider.value);
            });
        }

        if (refreshSliders != null)
        {
            void Refresh()
            {
                for (int i = 0; i < refreshSliders.Count; i++) refreshSliders[i]();
            }
            foreach (var id in new[] { "reset", "apply" })
            {
                var button = window.Get(id)?.button;
                if (button == null) continue;
                button.onClick.AddListener(Refresh);
                binding.Unbind += () => { if (button != null) button.onClick.RemoveListener(Refresh); };
            }
        }
    }

    internal static string FormatSliderLabel(string baseLabel, string formattedValue) =>
        string.IsNullOrEmpty(formattedValue) ? baseLabel : $"{baseLabel} ({formattedValue})";

    private static int SnapInt(IntSetting data, int raw)
    {
        int min = Math.Min(data.Min, data.Max);
        int max = Math.Max(data.Min, data.Max);
        int step = Math.Max(1, data.SliderStep);
        return step <= 1
            ? Mathf.Clamp(raw, min, max)
            : Mathf.Clamp(min + Mathf.RoundToInt((raw - min) / (float)step) * step, min, max);
    }

    private static string FormatIntValue(IntSetting data, int value) =>
        data?.Format != null
            ? data.Format(value)
            : value.ToString(CultureInfo.InvariantCulture) + (data?.Suffix ?? "");

    private static double SnapReal(FloatSetting data, float raw)
    {
        float min = Math.Min(data.Min, data.Max);
        float max = Math.Max(min + 0.01f, Math.Max(data.Min, data.Max));
        double step = data != null && data.Step > 0 ? data.Step : 0.1;
        return Math.Clamp(min + Math.Round((raw - min) / step) * step, min, max);
    }

    private static string FormatFloatValue(FloatSetting data, float value) =>
        data?.FormatValue != null
            ? data.FormatValue(value)
            : value.ToString(data?.Format ?? "0.##", CultureInfo.InvariantCulture) + (data?.Suffix ?? "");

    private string ResolveModId(Setting setting)
    {
        if (installed.TryGetModId(setting.OwnerModule as ContentMod, setting.Id.Source, out var id))
            return id;
        return InstalledGameContent.ModId;
    }

    private static string ModConfigSectionTitle(Setting setting)
    {
        string groupTitle = setting.Group?.Label?.Value;
        if (!string.IsNullOrEmpty(groupTitle)) return groupTitle;
        return FormatSourceName(setting.Id.Source);
    }

    private static bool IsBuiltInSkip(Setting setting) =>
        (setting.Id.Source == ResourceId.VanillaSource &&
         (setting.Id.Id.StartsWith("scene_prototype/", StringComparison.Ordinal) ||
          setting.Id.Id == "inventory/follow_layout")) ||
        (setting.Label == null && setting.Slot == null && setting.Group == null);

    private string EnsureSectionKey(Setting setting) => setting.Group != null
        ? "po_" + SanitizeId(setting.Group.Id.FullId)
        : "po_src_" + SanitizeId(setting.Id.Source);

    private void EnsureNativeSection(Setting setting, string sectionId)
    {
        if (groupSections.ContainsKey(sectionId)) return;
        groupSections[sectionId] = sectionId;
        ModHelper.AddGameOptionSection(BridgeSource, sectionId, () => SectionTitle(setting));
    }

    private static string SectionTitle(Setting setting)
    {
        string sourceTitle = FormatSourceName(setting.Id.Source);
        string groupTitle = setting.Group?.Label?.Value;
        if (!string.IsNullOrEmpty(groupTitle))
        {
            if (!string.IsNullOrEmpty(sourceTitle) &&
                !groupTitle.Contains(sourceTitle, StringComparison.OrdinalIgnoreCase))
                return $"{sourceTitle} · {groupTitle}";
            return groupTitle;
        }
        return !string.IsNullOrEmpty(sourceTitle) ? sourceTitle : "Mod Settings";
    }

    private static string FormatSourceName(string source)
    {
        if (string.IsNullOrEmpty(source)) return "Mod";
        return source switch
        {
            "workshop.advancedui" => "AdvancedUI",
            "workshop.presentation.appraisal" => "Appraisal Assistant",
            "workshop.presentation.details" => "Item Details",
            "workshop.presentation.luck" => "Lucky Perk Plus",
            "workshop.presentation.machine_animations" => "Vanilla Machine Animations",
            "pelican_workshop_port" => "Pelican Workshop",
            "neon_workshop_port" => "Neon Undertow",
            "ps" => "ProbablyOverhaul",
            _ => source
        };
    }

    private static string SettingLabel(Setting setting) =>
        setting.Label?.Value ?? setting.Id.Id.Replace('_', ' ');

    private static string OptionKey(ResourceId id) => SanitizeId(id.FullId);

    private static string SanitizeId(string raw) =>
        raw.Replace("::", "__").Replace('/', '_').Replace('.', '_');

    private bool TryRegisterNative(Setting setting, string sectionId, string optId, Func<string> label, Func<string> tip)
    {
        if (setting is Setting<bool> b)
        {
            EnsureNativeSection(setting, sectionId);
            ModHelper.AddGameOptionToggle(BridgeSource, sectionId, optId, label,
                () => b.ConfiguredValue,
                value => { b.SetValue(value); saveSettings(); },
                tip);
            return true;
        }

        if (setting is Setting<KeyCode> keySetting)
        {
            EnsureNativeSection(setting, sectionId);
            ModHelper.AddGameOptionKeyBind(BridgeSource, sectionId, optId, label,
                () => keySetting.ConfiguredValue,
                value => { keySetting.SetValue(value); saveSettings(); },
                tip);
            return true;
        }

        if (setting.AllowedBoxedValues is { Count: > 0 } choices)
        {
            var choiceData = setting.Slot?.BoxedData as ChoiceSetting;
            EnsureNativeSection(setting, sectionId);
            ModHelper.AddGameOptionDropdown(BridgeSource, sectionId, optId, label,
                () =>
                {
                    var items = new string[choices.Count];
                    for (int i = 0; i < choices.Count; i++)
                        items[i] = choiceData?.FormatOption != null
                            ? choiceData.FormatOption(choices[i])
                            : choices[i]?.ToString() ?? "";
                    return items;
                },
                () =>
                {
                    var current = setting.BoxedConfiguredValue;
                    for (int i = 0; i < choices.Count; i++)
                        if (Equals(choices[i], current)) return i;
                    return 0;
                },
                idx =>
                {
                    if ((uint)idx < (uint)choices.Count && setting.TrySetBoxedValue(choices[idx]))
                        saveSettings();
                },
                tip);
            return true;
        }

        if (setting is Setting<int> intSetting)
        {
            var data = setting.Slot?.BoxedData as IntSetting;
            if (data != null && !data.HasProgressBarSlider && data.HasTextInput) return false;
            int min = data?.Min ?? 0;
            int max = Math.Max(min + 1, data?.Max ?? 100);
            int step = Math.Max(1, data?.SliderStep ?? 1);
            EnsureNativeSection(setting, sectionId);
            ModHelper.AddGameOptionSlider(BridgeSource, sectionId, optId, label,
                () => intSetting.ConfiguredValue,
                raw =>
                {
                    int snapped = Mathf.Clamp(min + Mathf.RoundToInt((raw - min) / step) * step, min, max);
                    intSetting.SetValue(snapped);
                    saveSettings();
                },
                min, max, true, tip,
                raw =>
                {
                    int snapped = Mathf.Clamp(min + Mathf.RoundToInt((raw - min) / step) * step, min, max);
                    return data?.Format != null
                        ? data.Format(snapped)
                        : snapped.ToString(CultureInfo.InvariantCulture) + (data?.Suffix ?? "");
                });
            return true;
        }

        if (setting is Setting<float> f)
            return RegisterRealSlider(setting, sectionId, optId, label, tip, () => f.ConfiguredValue, v => f.SetValue((float)v));
        if (setting is Setting<double> d)
            return RegisterRealSlider(setting, sectionId, optId, label, tip, () => (float)d.ConfiguredValue, v => d.SetValue(v));
        if (setting is Setting<decimal> m)
            return RegisterRealSlider(setting, sectionId, optId, label, tip, () => (float)m.ConfiguredValue, v => m.SetValue((decimal)Math.Round(v, 3)));

        return false;
    }

    private bool RegisterRealSlider(Setting setting, string sectionId, string optId, Func<string> label, Func<string> tip,
        Func<float> read, Func<double, bool> write)
    {
        var data = setting.Slot?.BoxedData as FloatSetting;
        if (data != null && !data.HasProgressBarSlider && data.HasTextInput) return false;
        float min = data?.Min ?? 0f;
        float max = Math.Max(min + 0.01f, data?.Max ?? 10f);
        double step = data != null && data.Step > 0 ? data.Step : 0.1;
        EnsureNativeSection(setting, sectionId);
        ModHelper.AddGameOptionSlider(BridgeSource, sectionId, optId, label,
            read,
            raw =>
            {
                double snapped = Math.Clamp(min + Math.Round((raw - min) / step) * step, min, max);
                write(snapped);
                saveSettings();
            },
            min, max, false, tip,
            raw =>
            {
                double snapped = Math.Clamp(min + Math.Round((raw - min) / step) * step, min, max);
                return data?.FormatValue != null
                    ? data.FormatValue((float)snapped)
                    : ((float)snapped).ToString(data?.Format ?? "0.##", CultureInfo.InvariantCulture) + (data?.Suffix ?? "");
            });
        return true;
    }

    private static bool SupportsCustomInput(Setting setting) =>
        setting is Setting<int> or Setting<float> or Setting<double> or Setting<decimal> or Setting<string>;

    internal void PopulateExtraInputs(CustomUIWindow window, TMP_FontAsset font)
    {
        if (window?.ContentRoot == null || textInputSettings.Count == 0 || CustomUIManager.Instance == null) return;
        var scroll = window.ContentRoot.GetComponentInChildren<ScrollRect>(true);
        var targetRoot = scroll?.content != null ? scroll.content : window.ContentRoot;
        if (targetRoot.Find("po_extra_mod_inputs") != null) return;

        var builder = CustomUIManager.Instance.BuildInto(targetRoot, true, "po_extra_mod_inputs");
        string currentSection = null;
        var pendingApply = new List<Action>();

        foreach (var setting in textInputSettings)
        {
            string title = SectionTitle(setting);
            if (!string.Equals(currentSection, title, StringComparison.Ordinal))
            {
                currentSection = title;
                builder.AddSeparator(null, 4);
                builder.AddHeader(title, null);
            }

            builder.BeginRow(8f, TextAnchor.MiddleLeft);
            string desc = setting.Description?.Value;
            builder.AddLabel(SettingLabel(setting), null);
            if (!string.IsNullOrEmpty(desc)) builder.WithTooltip(desc);

            string initial = ReadInputValue(setting);
            string edited = initial;
            builder.AddInput("", initial, value => edited = value, null, value => edited = value);
            if (builder.Last?.input != null)
            {
                if (setting is Setting<int>) builder.Last.input.contentType = TMP_InputField.ContentType.IntegerNumber;
                else if (setting is Setting<float> or Setting<double> or Setting<decimal>)
                    builder.Last.input.contentType = TMP_InputField.ContentType.DecimalNumber;
                if (font != null)
                {
                    if (builder.Last.input.textComponent != null) builder.Last.input.textComponent.font = font;
                    if (builder.Last.input.placeholder is TMP_Text ph) ph.font = font;
                }
            }
            builder.End();

            var captured = setting;
            pendingApply.Add(() =>
            {
                if (ApplyInputValue(captured, edited)) saveSettings();
            });
        }

        if (pendingApply.Count > 0)
        {
            foreach (var button in window.ContentRoot.GetComponentsInChildren<Button>(true))
            {
                if (button.transform.IsChildOf(targetRoot)) continue;
                button.onClick.AddListener(() =>
                {
                    foreach (var apply in pendingApply) apply();
                });
            }
        }
    }

    private static string ReadInputValue(Setting setting) => setting switch
    {
        Setting<int> i => i.ConfiguredValue.ToString(CultureInfo.InvariantCulture),
        Setting<float> f => f.ConfiguredValue.ToString("0.###", CultureInfo.InvariantCulture),
        Setting<double> d => d.ConfiguredValue.ToString("0.###", CultureInfo.InvariantCulture),
        Setting<decimal> m => m.ConfiguredValue.ToString("0.###", CultureInfo.InvariantCulture),
        Setting<string> s => s.ConfiguredValue ?? "",
        _ => ""
    };

    internal static bool ApplyInputValue(Setting setting, string raw, bool rejectMalformed = false)
    {
        bool Malformed() => rejectMalformed
            ? throw new FormatException($"Invalid {setting.ValueType.Name} value for {setting.Id}.")
            : false;
        if (setting is Setting<string> str)
        {
            var data = setting.Slot?.BoxedData as TextSetting;
            string value = raw ?? "";
            if (data != null && data.MaxLength > 0 && value.Length > data.MaxLength)
                value = value.Substring(0, data.MaxLength);
            return str.SetValue(value);
        }
        if (setting is Setting<int> intSetting)
        {
            if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)) return Malformed();
            var data = setting.Slot?.BoxedData as IntSetting;
            if (data != null) parsed = Math.Clamp(parsed, Math.Min(data.Min, data.Max), Math.Max(data.Min, data.Max));
            return intSetting.SetValue(parsed);
        }
        if (setting is Setting<float> fSetting)
        {
            if (!float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)) return Malformed();
            var data = setting.Slot?.BoxedData as FloatSetting;
            if (data != null) parsed = Math.Clamp(parsed, Math.Min(data.Min, data.Max), Math.Max(data.Min, data.Max));
            return fSetting.SetValue(parsed);
        }
        if (setting is Setting<double> dSetting)
        {
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)) return Malformed();
            var data = setting.Slot?.BoxedData as FloatSetting;
            if (data != null) parsed = Math.Clamp(parsed, Math.Min(data.Min, data.Max), Math.Max(data.Min, data.Max));
            return dSetting.SetValue(parsed);
        }
        if (setting is Setting<decimal> mSetting)
        {
            if (!decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal parsed)) return Malformed();
            var data = setting.Slot?.BoxedData as FloatSetting;
            if (data != null) parsed = Math.Clamp(parsed, (decimal)Math.Min(data.Min, data.Max), (decimal)Math.Max(data.Min, data.Max));
            return mSetting.SetValue(parsed);
        }
        return false;
    }

    public void Dispose()
    {
        if (!registered) return;
        registered = false;
        foreach (var binding in openWindows.Values) binding.Unbind?.Invoke();
        openWindows.Clear();
        ModHook.OnModConfigApplied -= OnModConfigApplied;
        content.Settings.ChangesCommitted -= PushCommittedValues;
        textInputSettings.Clear();
        groupSections.Clear();
        modConfigs.Clear();
        bridgedModIds.Clear();
        ModHelper.RemoveGameOptions(BridgeSource);
    }
}
