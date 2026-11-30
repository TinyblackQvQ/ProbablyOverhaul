using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Settings;

public delegate bool TryReadSetting<T>(JToken input, out T value);

/// <summary>Bound once at definition time. Codecs only run at explicit save/load boundaries.</summary>
public sealed class SettingCodec<T>
{
    public Func<T, JToken> Write { get; }
    public TryReadSetting<T> TryRead { get; }
    public Func<T, bool> IsValid { get; }
    public SettingCodec(Func<T, JToken> write, TryReadSetting<T> read, Func<T, bool> isValid = null)
    { Write = write ?? throw new ArgumentNullException(nameof(write)); TryRead = read ?? throw new ArgumentNullException(nameof(read)); IsValid = isValid; }
}

public static class SettingCodecs
{
    public static readonly SettingCodec<bool> Boolean = new SettingCodec<bool>(v => new JValue(v),
        (JToken t, out bool v) => { v = t?.Type == JTokenType.Boolean && t.Value<bool>(); return t?.Type == JTokenType.Boolean; });
    public static readonly SettingCodec<int> Integer = new SettingCodec<int>(v => new JValue(v), ReadInteger);
    // A JSON reader may parse a fractional JSON number as double before it reaches the codec.
    public static readonly SettingCodec<decimal> Decimal = new(v => new JValue(v.ToString(System.Globalization.CultureInfo.InvariantCulture)), (JToken t, out decimal v) =>
    {
        v = default;
        if (t?.Type == JTokenType.String)
            return decimal.TryParse(t.Value<string>(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v);
        if (!IsNumber(t)) return false;
        try { v = t.Value<decimal>(); return true; } catch (OverflowException) { return false; }
    });
    public static readonly SettingCodec<float> Float = new SettingCodec<float>(v => new JValue(v), ReadFloat,
        v => !float.IsNaN(v) && !float.IsInfinity(v));
    public static readonly SettingCodec<double> Double = new SettingCodec<double>(v => new JValue(v), ReadDouble,
        v => !double.IsNaN(v) && !double.IsInfinity(v));
    public static readonly SettingCodec<string> Text = new SettingCodec<string>(v => new JValue(v),
        (JToken t, out string v) => { v = t?.Type == JTokenType.String ? t.Value<string>() : null; return v != null; }, v => v != null);

    public static SettingCodec<T> Default<T>()
    {
        if (typeof(T) == typeof(bool)) return (SettingCodec<T>)(object)Boolean;
        if (typeof(T) == typeof(int)) return (SettingCodec<T>)(object)Integer;
        if (typeof(T) == typeof(decimal)) return (SettingCodec<T>)(object)Decimal;
        if (typeof(T) == typeof(float)) return (SettingCodec<T>)(object)Float;
        if (typeof(T) == typeof(double)) return (SettingCodec<T>)(object)Double;
        if (typeof(T) == typeof(string)) return (SettingCodec<T>)(object)Text;
        throw new ArgumentException("Supply an explicit codec for this setting type; enums require explicit allowed values.");
    }
    public static SettingCodec<T> Enum<T>(IReadOnlyList<T> allowed) where T : struct, Enum
    {
        if (allowed == null || allowed.Count == 0) throw new ArgumentException("Allowed enum values are required.", nameof(allowed));
        var values = new T[allowed.Count]; var names = new string[allowed.Count];
        for (int i = 0; i < values.Length; i++) { values[i] = allowed[i]; names[i] = allowed[i].ToString(); }
        return new SettingCodec<T>(value => {
            for (int i = 0; i < values.Length; i++) if (EqualityComparer<T>.Default.Equals(values[i], value)) return new JValue(names[i]);
            throw new ArgumentException("Enum value is not an allowed choice.", nameof(value));
        }, (JToken input, out T value) => {
            if (input?.Type == JTokenType.String)
                for (int i = 0; i < names.Length; i++)
                    if (StringComparer.Ordinal.Equals(names[i], input.Value<string>())) { value = values[i]; return true; }
            value = default; return false;
        }, value => Array.IndexOf(values, value) >= 0);
    }
    private static bool ReadInteger(JToken token, out int value)
    {
        value = default;
        if (token?.Type != JTokenType.Integer) return false;
        try { value = token.Value<int>(); return true; } catch (OverflowException) { return false; }
    }
    private static bool ReadFloat(JToken token, out float value)
    {
        value = default;
        if (!IsNumber(token)) return false;
        value = token.Value<float>(); return !float.IsNaN(value) && !float.IsInfinity(value);
    }
    private static bool ReadDouble(JToken token, out double value)
    {
        value = default;
        if (!IsNumber(token)) return false;
        value = token.Value<double>(); return !double.IsNaN(value) && !double.IsInfinity(value);
    }
    private static bool IsNumber(JToken token) => token?.Type == JTokenType.Integer || token?.Type == JTokenType.Float;
}
