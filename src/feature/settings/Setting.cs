using System;
using System.Collections.Generic;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Resources;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Settings;

public abstract class Setting
{
    public ResourceId Id { get; }
    internal SettingsRegistry Registry { get; set; }
    private SettingGroup group;
    public SettingGroup Group { get => group; set { Registry?.RequireOpen(); group = value; } }
    public TextRef Label { get; set; }
    public TextRef Description { get; set; }
    public ISettingSlot Slot { get; set; }
    public bool RequiresRestart { get; set; }
    public bool ShowInGameOptions { get; set; }
    internal object OwnerModule { get; set; }
    public abstract Type ValueType { get; }
    public abstract bool HasAppliedValue { get; }
    public abstract bool HasPendingChange { get; }
    public bool NeedsRestart => RequiresRestart && HasAppliedValue && HasPendingChange;
    public virtual IReadOnlyList<object> AllowedBoxedValues => Array.Empty<object>();
    public virtual object BoxedConfiguredValue => null;
    public virtual bool TrySetBoxedValue(object value) => false;
    public virtual bool TryResetToDefault() => false;
    public event Action BoxedChanged;
    protected void NotifyBoxedChanged() => BoxedChanged?.Invoke();
    protected Setting(ResourceId id)
    {
        if (id.Kind != "setting" || string.IsNullOrEmpty(id.Id)) throw new ArgumentException("A setting resource ID is required.", nameof(id));
        Id = id;
    }
    internal abstract JToken SaveValue();
    internal abstract bool LoadValue(JToken input);
    internal abstract bool ApplyValue(bool startup);
    internal abstract void ReplaceDefinition(Setting source);
}

/// <summary>Configured and applied values are distinct. Reading either is a direct typed field access.</summary>
public class Setting<T> : Setting
{
    private T defaultValue, configured, applied;
    private bool hasApplied;
    private SettingCodec<T> codec;
    private Func<T, bool> validate;
    private T[] allowed;
    public override Type ValueType => typeof(T);
    public T DefaultValue { get => defaultValue; set { Validate(value); defaultValue = value; } }
    public T ConfiguredValue => configured;
    public T AppliedValue => applied;
    public override bool HasAppliedValue => hasApplied;
    public override bool HasPendingChange => !hasApplied || !EqualityComparer<T>.Default.Equals(configured, applied);
    public IReadOnlyList<T> AllowedValues { get; private set; }
    public Action<T> Application { get; internal set; }
    public event Action<T> Changed;
    public event Action<T> Applied;

    public Setting(ResourceId id, T defaultValue, Action<T> apply = null, SettingGroup group = null,
        bool requiresRestart = false, Func<T, bool> validate = null, T[] allowedValues = null, SettingCodec<T> codec = null) : base(id)
    {
        this.codec = codec ?? SettingCodecs.Default<T>(); this.validate = validate;
        allowed = allowedValues == null ? Array.Empty<T>() : (T[])allowedValues.Clone();
        AllowedValues = Array.AsReadOnly(allowed);
        Validate(defaultValue);
        this.defaultValue = configured = applied = defaultValue;
        Application = apply; Group = group; RequiresRestart = requiresRestart;
    }
    public override IReadOnlyList<object> AllowedBoxedValues
    {
        get
        {
            if (allowed.Length == 0) return Array.Empty<object>();
            var boxed = new object[allowed.Length];
            for (int i = 0; i < allowed.Length; i++) boxed[i] = allowed[i];
            return Array.AsReadOnly(boxed);
        }
    }
    public override object BoxedConfiguredValue => configured;
    public override bool TrySetBoxedValue(object value) => value is T typed && SetValue(typed);
    public override bool TryResetToDefault() => ResetToDefault();
    public Setting<T> WithSlot<TData>(TData data)
    {
        Slot = new SettingSlot<TData>(data);
        return this;
    }
    public bool SetValue(T value)
    {
        Validate(value);
        if (EqualityComparer<T>.Default.Equals(configured, value)) return false;
        configured = value;
        Changed?.Invoke(value);
        NotifyBoxedChanged();
        return true;
    }
    public bool ResetToDefault() => SetValue(defaultValue);
    private bool IsValid(T value) => (codec.IsValid == null || codec.IsValid(value)) &&
        (validate == null || validate(value)) && (allowed.Length == 0 || Array.IndexOf(allowed, value) >= 0);
    private void Validate(T value)
    { if (!IsValid(value)) throw new ArgumentException("Invalid setting value for " + Id, nameof(value)); }
    internal override JToken SaveValue() => codec.Write(configured);
    internal override bool LoadValue(JToken input)
    {
        if (input == null) { configured = defaultValue; return true; }
        if (codec.TryRead(input, out var candidate) && IsValid(candidate)) { configured = candidate; return true; }
        configured = defaultValue; return false;
    }
    internal override bool ApplyValue(bool startup)
    {
        if (!startup && RequiresRestart || !HasPendingChange) return false;
        T value = configured;
        Application?.Invoke(value); // Failure does not claim an applied value or rollback external effects.
        applied = value; hasApplied = true;
        Applied?.Invoke(value);
        return true;
    }
    internal override void ReplaceDefinition(Setting source)
    {
        if (!(source is Setting<T> other)) throw new ArgumentException("A setting ID cannot change its value type.", nameof(source));
        codec = other.codec; validate = other.validate; allowed = other.allowed; AllowedValues = other.AllowedValues;
        defaultValue = configured = applied = other.defaultValue; hasApplied = false;
        Application = other.Application; Group = other.Group; RequiresRestart = other.RequiresRestart;
        ShowInGameOptions = other.ShowInGameOptions;
        Label = other.Label; Description = other.Description; Slot = other.Slot;
    }
}
