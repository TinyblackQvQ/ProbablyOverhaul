using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.NewGame;

/// <summary>Per-session editable custom difficulty state, preset matcher, and PSD1 share-code codec.</summary>
public class CustomDifficultyState
{
    public static string CodePrefix => "PSD1";
    public static string MenuIndexKey => "customDifficultyLast";

    private readonly NewGameCatalog catalog;
    private readonly IReadOnlyList<ResourceId> presets;
    private readonly Dictionary<string, float> values = new(StringComparer.Ordinal);
    private readonly HashSet<string> brokenGetters = new(StringComparer.Ordinal);
    private string basePreset = "normal";
    private ResourceId? matchedPresetId;
    private bool exactMatch;

    public IReadOnlyList<DifficultySectionDefinition> Sections { get; }
    public IReadOnlyList<DifficultySettingDefinition> Settings { get; }
    public IReadOnlyList<ResourceId> Presets => presets;
    public string BasePreset => basePreset;
    public ResourceId? MatchedPresetId => matchedPresetId;
    public bool IsExactMatch => matchedPresetId.HasValue && exactMatch;
    public ResourceId? ExactMatchId => IsExactMatch ? matchedPresetId : null;

    public event Action Changed;
    public Action<string> OnDiagnostic { get; set; }

    public CustomDifficultyState(NewGameCatalog catalog,
        IReadOnlyList<DifficultySectionDefinition> sections,
        IReadOnlyList<DifficultySettingDefinition> settings,
        IReadOnlyList<ResourceId> presets = null)
    {
        this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        Sections = sections ?? throw new ArgumentNullException(nameof(sections));
        Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        this.presets = Array.AsReadOnly(presets?.ToArray() ?? catalog.Difficulties
            .Where(preset => !preset.Unranked && !preset.Id.Equals(CustomDifficultyContent.CustomDifficultyId))
            .OrderBy(preset => preset.Order).Select(preset => preset.Id).ToArray());
        ResetToPreset("normal");
    }

    public DifficultyDefinition MatchedPresetDefinition =>
        matchedPresetId.HasValue && catalog.TryGetDifficulty(matchedPresetId.Value, out var definition) ? definition : null;

    public string PlainTitle =>
        catalog.TryGetDifficulty(CustomDifficultyContent.CustomDifficultyId, out var custom) && custom.Title != null
            ? custom.Title.Value
            : "House Rules";

    public string PlainSubtitle =>
        catalog.TryGetDifficulty(CustomDifficultyContent.CustomDifficultyId, out var custom) && custom.Description != null
            ? custom.Description.Value
            : "Custom Mode";

    public string DisplayTitle
    {
        get
        {
            var matched = MatchedPresetDefinition;
            if (matched == null) return PlainTitle;
            string title = matched.Title?.Value ?? matched.Id.Id;
            return IsExactMatch ? title : title + "+";
        }
    }

    public string DisplaySubtitle
    {
        get
        {
            var matched = MatchedPresetDefinition;
            if (matched == null) return PlainSubtitle;
            string subtitle = matched.Description?.Value ?? string.Empty;
            return IsExactMatch ? subtitle : subtitle + "+";
        }
    }

    public float PresetValue(DifficultySettingDefinition setting, string presetId)
    {
        if (setting == null) throw new ArgumentNullException(nameof(setting));
        var preset = ResolvePresetDefinition(presetId);
        if (preset == null) return setting.Sanitize(setting.Min);
        try
        {
            return setting.Sanitize(setting.ReadValue.Value(preset));
        }
        catch (Exception ex)
        {
            if (brokenGetters.Add(setting.Key))
                OnDiagnostic?.Invoke($"[CustomDifficulty] Getter of setting '{setting.Key}' threw: {ex}");
            return setting.Sanitize(setting.Min);
        }
    }

    public void ResetToPreset(string presetId)
    {
        basePreset = NormalizePreset(presetId);
        values.Clear();
        for (int i = 0; i < Settings.Count; i++)
        {
            var setting = Settings[i];
            values[setting.Key] = PresetValue(setting, basePreset);
        }
        EnforceFloors();
        RefreshMatch();
        Changed?.Invoke();
    }

    public float GetValue(DifficultySettingDefinition setting)
    {
        if (setting == null) throw new ArgumentNullException(nameof(setting));
        return values.TryGetValue(setting.Key, out float value) ? value : PresetValue(setting, basePreset);
    }

    public float GetValue(string settingKey)
    {
        for (int i = 0; i < Settings.Count; i++)
            if (string.Equals(Settings[i].Key, settingKey, StringComparison.Ordinal))
                return GetValue(Settings[i]);
        throw new KeyNotFoundException("Unknown difficulty setting: " + settingKey);
    }

    public float SetValue(DifficultySettingDefinition setting, float value)
    {
        if (setting == null) throw new ArgumentNullException(nameof(setting));
        values[setting.Key] = setting.Sanitize(value);
        EnforceFloors();
        RefreshMatch();
        Changed?.Invoke();
        return values[setting.Key];
    }

    public float SetValue(string settingKey, float value)
    {
        for (int i = 0; i < Settings.Count; i++)
            if (string.Equals(Settings[i].Key, settingKey, StringComparison.Ordinal))
                return SetValue(Settings[i], value);
        throw new KeyNotFoundException("Unknown difficulty setting: " + settingKey);
    }

    public bool IsChanged(DifficultySettingDefinition setting) =>
        !DifficultySettingDefinition.SameValue(GetValue(setting), PresetValue(setting, basePreset));

    public int ChangedCount()
    {
        int count = 0;
        for (int i = 0; i < Settings.Count; i++)
            if (IsChanged(Settings[i])) count++;
        return count;
    }

    public DifficultyDefinition BuildDefinition()
    {
        string templateKey = matchedPresetId is { } id ? PresetKey(id) : basePreset;
        var template = ResolvePresetDefinition(templateKey)
            ?? throw new InvalidOperationException("No base difficulty preset registered.");
        catalog.TryGetDifficulty(CustomDifficultyContent.CustomDifficultyId, out var customMeta);
        var composed = template.CloneWithId(
            CustomDifficultyContent.CustomDifficultyId,
            customMeta?.Title,
            customMeta?.Description);
        composed.Icon = customMeta?.Icon;
        composed.RuleDescriptions = customMeta?.RuleDescriptions;
        composed.Order = customMeta?.Order ?? 500;
        composed.Unranked = customMeta?.Unranked ?? true;
        composed.AchievementsDisabled = customMeta?.AchievementsDisabled ?? true;
        composed.HideEffectLines = customMeta?.HideEffectLines ?? true;
        composed.MatchedPresetId = matchedPresetId;
        composed.IsExactPresetMatch = IsExactMatch;
        composed.CustomDisplayTitle = DisplayTitle;
        composed.CustomDisplaySubtitle = DisplaySubtitle;

        for (int i = 0; i < Settings.Count; i++)
        {
            var setting = Settings[i];
            if (!values.TryGetValue(setting.Key, out float value)) continue;
            try { setting.WriteValue.Value(composed, value); }
            catch (Exception ex) { OnDiagnostic?.Invoke($"[CustomDifficulty] Setting '{setting.Key}' threw: {ex}"); }
        }
        return composed;
    }

    public string Export()
    {
        var sb = new StringBuilder();
        sb.Append(CodePrefix).Append(':').Append(basePreset);
        for (int i = 0; i < Settings.Count; i++)
        {
            var setting = Settings[i];
            sb.Append(';').Append(setting.Key).Append('=').Append(DifficultySettingDefinition.Format(GetValue(setting)));
        }
        return sb.ToString();
    }

    public string ExportForRun()
    {
        if (matchedPresetId.HasValue) basePreset = PresetKey(matchedPresetId.Value);
        return Export();
    }

    public bool TryImport(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        string trimmed = code.Trim();
        string prefix = CodePrefix + ":";
        if (!trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        string[] parts = trimmed.Substring(prefix.Length).Split(';');
        if (parts.Length == 0 || string.IsNullOrWhiteSpace(parts[0])) return false;

        string normalizedBase = NormalizePreset(parts[0].Trim());
        var parsed = new Dictionary<string, float>(StringComparer.Ordinal);
        for (int i = 1; i < parts.Length; i++)
        {
            int separator = parts[i].IndexOf('=');
            if (separator <= 0) continue;
            string key = parts[i].Substring(0, separator).Trim();
            string rawValue = parts[i].Substring(separator + 1).Trim();
            if (float.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedValue))
                parsed[key] = parsedValue;
        }

        basePreset = normalizedBase;
        values.Clear();
        for (int i = 0; i < Settings.Count; i++)
        {
            var setting = Settings[i];
            values[setting.Key] = parsed.TryGetValue(setting.Key, out float imported)
                ? setting.Sanitize(imported)
                : PresetValue(setting, basePreset);
        }
        EnforceFloors();
        RefreshMatch();
        Changed?.Invoke();
        return true;
    }

    private void EnforceFloors()
    {
        for (int i = 0; i < Settings.Count; i++)
        {
            var setting = Settings[i];
            if (!string.IsNullOrEmpty(setting.FloorSettingKey) &&
                values.TryGetValue(setting.Key, out float current) &&
                values.TryGetValue(setting.FloorSettingKey, out float floor) &&
                current < floor)
            {
                values[setting.Key] = setting.Sanitize(floor);
            }
        }
    }

    private void RefreshMatch()
    {
        matchedPresetId = null;
        exactMatch = false;
        for (int i = presets.Count - 1; i >= 0; i--)
        {
            var candidate = presets[i];
            if (!catalog.TryGetDifficulty(candidate, out _)) continue;
            if (CompareToPreset(PresetKey(candidate), out bool equal) && equal)
            {
                matchedPresetId = candidate;
                exactMatch = true;
                return;
            }
        }
        for (int i = presets.Count - 1; i >= 0; i--)
        {
            var candidate = presets[i];
            if (!catalog.TryGetDifficulty(candidate, out _)) continue;
            if (CompareToPreset(PresetKey(candidate), out _))
            {
                matchedPresetId = candidate;
                return;
            }
        }
    }

    private bool CompareToPreset(string presetId, out bool equal)
    {
        equal = true;
        for (int i = 0; i < Settings.Count; i++)
        {
            var setting = Settings[i];
            float reference = PresetValue(setting, presetId);
            float current = GetValue(setting);
            if (!DifficultySettingDefinition.SameValue(current, reference)) equal = false;
            if (!setting.IsAtLeastAsHard(current, reference)) return false;
        }
        return true;
    }

    public void ResetToPreset(ResourceId id) => ResetToPreset(PresetKey(id));

    private static string PresetKey(ResourceId id) => id.Source == ResourceId.VanillaSource ? id.Id :
        id.FullId.Replace("%", "%25").Replace(";", "%3B");

    private string NormalizePreset(string key)
    {
        ResourceId? legacy = null;
        bool ambiguous = false;
        foreach (var preset in presets)
        {
            if (preset.Source == ResourceId.VanillaSource && string.Equals(preset.Id, key, StringComparison.OrdinalIgnoreCase))
                return preset.Id;
            if (string.Equals(PresetKey(preset), key, StringComparison.Ordinal)) return PresetKey(preset);
            if (string.Equals(preset.Id, key, StringComparison.OrdinalIgnoreCase))
            {
                ambiguous |= legacy.HasValue;
                legacy = preset;
            }
        }
        return !ambiguous && legacy.HasValue ? PresetKey(legacy.Value) : "normal";
    }

    private DifficultyDefinition ResolvePresetDefinition(string presetId)
    {
        string normalized = NormalizePreset(presetId);
        foreach (var preset in presets)
            if (PresetKey(preset) == normalized && catalog.TryGetDifficulty(preset, out var definition)) return definition;
        if (catalog.TryGetDifficulty(CustomDifficultyContent.NormalDifficultyId, out var normal)) return normal;
        return catalog.Difficulties.Count > 0 ? catalog.Difficulties[0] : null;
    }
}
