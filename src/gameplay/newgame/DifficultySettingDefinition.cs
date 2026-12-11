using System;
using System.Globalization;
using System.Text.RegularExpressions;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.NewGame;

public enum DifficultySettingKind
{
    Slider,
    Toggle
}

public enum DifficultyHarderDirection
{
    Higher,
    Lower
}

/// <summary>A section header grouping custom difficulty settings.</summary>
public class DifficultySectionDefinition : FunctionDefinition
{
    public string Key { get; }
    private int order;
    public int Order { get => order; set { RequireEditable(); order = value; } }
    private TextRef label;
    public TextRef Label { get => label; set { RequireEditable(); label = value; } }

    public DifficultySectionDefinition(ResourceId id, string key, TextRef label, int order = 0) : base(id)
    {
        if (id.Kind != "difficulty_section") throw new ArgumentException("A difficulty section ID is required.", nameof(id));
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A section key is required.", nameof(key));
        Key = key;
        Label = label ?? throw new ArgumentNullException(nameof(label));
        Order = order;
    }
}

/// <summary>An editable custom difficulty rule exposed through <see cref="BuiltInFlows.DifficultySettings"/>.</summary>
public class DifficultySettingDefinition : FunctionDefinition
{
    private static readonly Regex GroupedThousands = new(@"^\d{1,3}([,. \u00a0]\d{3})+$", RegexOptions.Compiled);

    public static float CompareTolerance => 0.0005f;
    public static int InputCharacterLimit => 8;

    public string Key { get; }
    public string SectionKey { get; }
    private int order;
    public int Order { get => order; set { RequireEditable(); order = value; } }
    public DifficultySettingKind Kind { get; }
    public float Min { get; }
    public float Max { get; }
    public float Step { get; }
    public DifficultyHarderDirection Harder { get; }
    private string floorSettingKey;
    public string FloorSettingKey { get => floorSettingKey; set { RequireEditable(); floorSettingKey = value; } }
    private TextRef label;
    public TextRef Label { get => label; set { RequireEditable(); label = value; } }
    private TextRef tooltip;
    public TextRef Tooltip { get => tooltip; set { RequireEditable(); tooltip = value; } }
    public HandlerSlot<Func<DifficultyDefinition, float>> ReadValue { get; }
    public HandlerSlot<Action<DifficultyDefinition, float>> WriteValue { get; }

    public float SafeStep => Step > 0f ? Step : 1f;
    public int StepCount => Kind != DifficultySettingKind.Toggle
        ? Math.Max(1, RoundToInt((Max - Min) / SafeStep))
        : 1;

    public DifficultySettingDefinition(ResourceId id, string key, string sectionKey, DifficultySettingKind kind,
        float min, float max, float step, DifficultyHarderDirection harder, TextRef label, TextRef tooltip,
        Func<DifficultyDefinition, float> readValue, Action<DifficultyDefinition, float> writeValue,
        int order = 0, string floorSettingKey = null) : base(id)
    {
        if (id.Kind != "difficulty_setting") throw new ArgumentException("A difficulty setting ID is required.", nameof(id));
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A setting key is required.", nameof(key));
        if (string.IsNullOrWhiteSpace(sectionKey)) throw new ArgumentException("A section key is required.", nameof(sectionKey));
        if (max < min) throw new ArgumentOutOfRangeException(nameof(max), "Maximum cannot be less than minimum.");
        Key = key;
        SectionKey = sectionKey;
        Kind = kind;
        Min = min;
        Max = max;
        Step = step;
        Harder = harder;
        Label = label ?? throw new ArgumentNullException(nameof(label));
        Tooltip = tooltip;
        Order = order;
        FloorSettingKey = floorSettingKey;
        ReadValue = DefineFunction(readValue ?? throw new ArgumentNullException(nameof(readValue)), nameof(ReadValue));
        WriteValue = DefineFunction(writeValue ?? throw new ArgumentNullException(nameof(writeValue)), nameof(WriteValue));
    }

    public float Sanitize(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value)) value = Min;
        if (Kind == DifficultySettingKind.Toggle) return value >= 0.5f ? 1f : 0f;
        double clamped = Math.Max(Min, Math.Min(Max, value));
        double snapped = Min + Math.Round((clamped - Min) / SafeStep, MidpointRounding.ToEven) * SafeStep;
        snapped = Math.Max(Min, Math.Min(Max, snapped));
        return (float)Math.Round(snapped, 3, MidpointRounding.ToEven);
    }

    public static bool SameValue(float left, float right) => Math.Abs(left - right) <= CompareTolerance;

    public bool IsAtLeastAsHard(float value, float reference) =>
        Harder == DifficultyHarderDirection.Higher
            ? value >= reference - CompareTolerance
            : value <= reference + CompareTolerance;

    public int ToStepIndex(float value) =>
        Math.Clamp(RoundToInt((Sanitize(value) - Min) / SafeStep), 0, StepCount);

    public float FromStepIndex(float index) =>
        Sanitize(Min + RoundToInt(index) * SafeStep);

    public static string Format(float value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);

    public static bool TryParse(string text, out float value)
    {
        value = 0f;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string normalized = text.Trim()
            .Replace(',', '.')
            .Replace("%", string.Empty)
            .Replace("x", string.Empty)
            .Replace("X", string.Empty);
        return float.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    public bool TryParseInput(string text, out float value)
    {
        if (Kind == DifficultySettingKind.Slider && Step >= 1f && IsWhole(Step) && IsWhole(Min) && !string.IsNullOrWhiteSpace(text))
        {
            string trimmed = text.Trim().Replace("%", string.Empty);
            if (GroupedThousands.IsMatch(trimmed))
            {
                string digits = trimmed
                    .Replace(",", string.Empty)
                    .Replace(".", string.Empty)
                    .Replace(" ", string.Empty)
                    .Replace("\u00a0", string.Empty);
                return float.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
            }
        }
        return TryParse(text, out value);
    }

    internal static int RoundToInt(float value) => (int)Math.Round(value, MidpointRounding.ToEven);
    private static bool IsWhole(float value) => Math.Abs(value - MathF.Round(value)) <= 1e-5f;
}
