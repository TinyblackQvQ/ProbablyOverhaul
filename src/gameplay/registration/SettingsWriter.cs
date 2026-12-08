using System;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Settings;
using ProbablyOverhaul.I18n;

namespace ProbablyOverhaul.Content;

public class SettingsWriter : ContentContext
{
    internal SettingsWriter(ContentContext context) : base(context) { }

    private static readonly ResourceId TickRate = new("ps", "runtime", "tick_rate");

    /// <summary>Override the initial PO tick rate for runtimes started with this content batch.</summary>
    public void SetDefaultTickRate(double ticksPerSecond)
    {
        RequireActive();
        Runtime.RuntimeLoop.ValidateRate(ticksPerSecond);
        Registration.DefaultTicksPerSecond = ticksPerSecond;
        Record(TickRate, TickRate, "DefaultTickRate", replacesDefault: true);
    }

    public SettingGroup RegisterSettingGroup(string id, SettingGroup parent = null, TextRef label = null) =>
        RegisterSettingGroup(new ResourceId(Source, "setting_group", id), parent, label);
    public SettingGroup RegisterSettingGroup(ResourceId id, SettingGroup parent = null, TextRef label = null)
    {
        RequireActive();
        var group = Settings.RegisterGroupDefinition(id, parent, label);
        Record(id, id, "Definition");
        return group;
    }
    public Setting<T> Register<T>(Setting<T> setting)
    {
        RequireActive();
        if (setting != null && setting.OwnerModule == null)
            setting.OwnerModule = Registration.CurrentMod;
        var current = Settings.RegisterDefinition(setting);
        Record(current.Id, current.Id, "Setting");
        return current;
    }
    public Setting<T> RegisterSetting<T>(string id, T defaultValue, Action<T> apply = null, SettingGroup group = null,
        bool requiresRestart = false, Func<T, bool> validate = null, T[] allowedValues = null, SettingCodec<T> codec = null,
        ISettingSlot slot = null) =>
        Register(new Setting<T>(new ResourceId(Source, "setting", id), defaultValue, apply, group, requiresRestart, validate, allowedValues, codec)
            { Slot = slot });
    public Setting<T> RegisterSetting<T, TSlotData>(string id, T defaultValue, TSlotData slotData,
        Action<T> apply = null, SettingGroup group = null, bool requiresRestart = false,
        Func<T, bool> validate = null, T[] allowedValues = null, SettingCodec<T> codec = null) =>
        RegisterSetting(id, defaultValue, apply, group, requiresRestart, validate, allowedValues, codec, new SettingSlot<TSlotData>(slotData));
    public Setting<T> RegisterEnumSetting<T>(string id, T defaultValue, T[] allowedValues,
        Action<T> apply = null, SettingGroup group = null, bool requiresRestart = false, ISettingSlot slot = null) where T : struct, Enum =>
        RegisterSetting(id, defaultValue, apply, group, requiresRestart, null, allowedValues, SettingCodecs.Enum(allowedValues), slot);
}
