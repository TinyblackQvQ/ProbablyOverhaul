using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Settings;

/// <summary>UI presentation metadata attached to a <see cref="Setting"/> so settings screens can render typed controls automatically.</summary>
public interface ISettingSlot
{
    Type DataType { get; }
    object BoxedData { get; }
}

/// <summary>Associates a setting with a strongly typed UI descriptor (e.g., <see cref="IntSetting"/> or a mod-defined descriptor).</summary>
public class SettingSlot<TData> : ISettingSlot
{
    public TData Data { get; }
    public Type DataType => typeof(TData);
    public object BoxedData => Data;

    public SettingSlot(TData data)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        Data = data;
    }
}

/// <summary>Descriptor for integer settings rendered with an optional stepped slider and/or numeric input.</summary>
public class IntSetting
{
    public int Min { get; set; }
    public int Max { get; set; } = 100;
    public bool HasProgressBarSlider { get; set; } = true;
    public bool HasTextInput { get; set; }
    public int SliderStep { get; set; } = 1;
    public string Suffix { get; set; }
    public Func<int, string> Format { get; set; }
}

/// <summary>Descriptor for floating-point/decimal settings rendered with an optional slider, numeric box, and inherit toggle.</summary>
public class FloatSetting
{
    public float Min { get; set; }
    public float Max { get; set; } = 1f;
    public float Step { get; set; } = 0.1f;
    public bool HasProgressBarSlider { get; set; } = true;
    public bool HasTextInput { get; set; }
    public string Format { get; set; } = "0.##";
    public string Suffix { get; set; }
    public Func<float, string> FormatValue { get; set; }
    /// <summary>Optional sibling boolean setting controlling whether a global/inherited value is used instead.</summary>
    public ResourceId? InheritToggle { get; set; }
}

/// <summary>Descriptor for boolean toggle settings.</summary>
public class BoolSetting
{
    public string OnLabel { get; set; }
    public string OffLabel { get; set; }
}

/// <summary>Descriptor for key/mouse binding capture settings.</summary>
public class KeySetting
{
    public bool AllowMouse { get; set; } = true;
    public bool AllowJoystick { get; set; } = true;
    public bool ClearOnEscape { get; set; } = true;
}

/// <summary>Descriptor for string input settings.</summary>
public class TextSetting
{
    public int MaxLength { get; set; } = 128;
    public string Placeholder { get; set; }
}

/// <summary>Descriptor for dropdown/cycle selection settings.</summary>
public class ChoiceSetting
{
    public Func<object, string> FormatOption { get; set; }
    internal static bool TryRead(Setting setting, bool explicitOnly, out IReadOnlyList<object> values, out ChoiceSetting descriptor)
    {
        descriptor = setting.Slot?.BoxedData as ChoiceSetting;
        values = explicitOnly && descriptor == null ? null : setting.AllowedBoxedValues;
        return values is { Count: > 0 };
    }
}
