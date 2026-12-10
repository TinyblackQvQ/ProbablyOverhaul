using System;
using System.Collections.Generic;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Resources;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Settings;

public class SettingGroup
{
    private readonly List<SettingGroup> groups = new List<SettingGroup>();
    private readonly List<Setting> settings = new List<Setting>();
    public ResourceId Id { get; }
    private SettingGroup parent;
    public SettingGroup Parent { get => parent; set { Registry.RequireOpen(); parent = value; } }
    public TextRef Label { get; set; }
    public IReadOnlyList<SettingGroup> Groups { get; }
    public IReadOnlyList<Setting> Settings { get; }
    internal SettingsRegistry Registry { get; }
    internal SettingGroup(SettingsRegistry registry, ResourceId id)
    { Registry = registry; Id = id; Groups = groups.AsReadOnly(); Settings = settings.AsReadOnly(); }
    internal void ClearMembers() { groups.Clear(); settings.Clear(); }
    internal void Add(SettingGroup group) => groups.Add(group);
    internal void Add(Setting setting) => settings.Add(setting);
}

/// <summary>Startup metadata and explicit edit/apply/save operations. No Unity or filesystem access.</summary>
public class SettingsRegistry
{
    private readonly List<Setting> settings = new List<Setting>();
    private readonly List<SettingGroup> groups = new List<SettingGroup>();
    private readonly List<ResourceId> invalidValues = new List<ResourceId>();
    private readonly bool contentManaged;
    private JObject unregisteredValues;
    private bool applyingStartup;
    public bool HasStartupApplied { get; private set; }
    internal event Action ChangesCommitted;
    public bool IsReady { get; private set; }
    public Presentation.SettingControlBindings Controls { get; }
    public IReadOnlyList<Setting> Settings { get; }
    public IReadOnlyList<SettingGroup> Groups { get; }
    public IReadOnlyList<ResourceId> InvalidValues { get; }
    public SettingsRegistry() : this(false) { }
    internal SettingsRegistry(bool contentManaged)
    { Controls = new Presentation.SettingControlBindings(this); this.contentManaged = contentManaged; Settings = settings.AsReadOnly(); Groups = groups.AsReadOnly(); InvalidValues = invalidValues.AsReadOnly(); }
    public T Register<T>(T setting) where T : Setting { RequireStandalone(); return RegisterDefinition(setting); }
    internal T RegisterDefinition<T>(T setting) where T : Setting
    {
        RequireOpen();
        if (setting == null) throw new ArgumentNullException(nameof(setting));
        if (setting.Registry != null && !ReferenceEquals(setting.Registry, this))
            throw new InvalidOperationException("A setting instance belongs to one registry: " + setting.Id);
        for (int i = 0; i < settings.Count; i++)
        {
            if (!settings[i].Id.Equals(setting.Id)) continue;
            if (settings[i] is not T current)
                throw new ArgumentException("A setting override must preserve the registered contract.", nameof(setting));
            current.ReplaceDefinition(setting);
            return current;
        }
        setting.Registry = this;
        settings.Add(setting);
        return setting;
    }
    public SettingGroup RegisterGroup(ResourceId id, SettingGroup parent = null, TextRef label = null)
    { RequireStandalone(); return RegisterGroupDefinition(id, parent, label); }
    internal SettingGroup RegisterGroupDefinition(ResourceId id, SettingGroup parent, TextRef label)
    {
        RequireOpen();
        if (id.Kind != "setting_group" || string.IsNullOrEmpty(id.Id)) throw new ArgumentException("A setting group ID is required.", nameof(id));
        var group = FindGroup(id);
        if (group == null) { group = new SettingGroup(this, id); groups.Add(group); }
        group.Parent = parent; group.Label = label; return group;
    }
    public Setting Get(ResourceId id)
    {
        foreach (var setting in settings) if (setting.Id.Equals(id)) return setting;
        throw new KeyNotFoundException("Setting not registered: " + id);
    }
    public Setting<T> Get<T>(ResourceId id) => (Setting<T>)Get(id);
    private SettingGroup FindGroup(ResourceId id)
    { foreach (var group in groups) if (group.Id.Equals(id)) return group; return null; }
    public SettingGroup GetGroup(ResourceId id) => FindGroup(id) ?? throw new KeyNotFoundException("Setting group not registered: " + id);
    public void CompleteRegistration(JObject savedValues = null) { RequireStandalone(); Publish(savedValues); }
    internal void Publish(JObject savedValues)
    {
        RequireOpen();
        foreach (var group in groups)
        {
            group.ClearMembers();
            int depth = 0;
            for (var parent = group.Parent; parent != null; parent = parent.Parent)
            {
                if (!ReferenceEquals(parent.Registry, this)) throw new ArgumentException("Group belongs to another registry.");
                if (ReferenceEquals(parent, group) || ++depth > groups.Count) throw new ArgumentException("Cyclic setting group hierarchy.");
            }
        }
        foreach (var group in groups) group.Parent?.Add(group);
        foreach (var setting in settings)
        {
            if (setting.Group != null && !ReferenceEquals(setting.Group.Registry, this)) throw new ArgumentException("Setting group belongs to another registry.");
            setting.Group?.Add(setting);
        }
        IsReady = true;
        ReadData(savedValues);
    }
    public void ReadData(JObject data)
    {
        RequireReady(); invalidValues.Clear();
        unregisteredValues = (JObject)data?.DeepClone();
        foreach (var setting in settings)
        {
            unregisteredValues?.Remove(setting.Id.FullId);
            if (!setting.LoadValue(data?[setting.Id.FullId])) invalidValues.Add(setting.Id);
        }
    }
    public JObject SaveData()
    {
        RequireReady(); var result = (JObject)unregisteredValues?.DeepClone() ?? new JObject();
        foreach (var setting in settings) result.Add(setting.Id.FullId, setting.SaveValue());
        return result;
    }
    /// <summary>Apply startup settings once across host entry points. Returns the number applied on this call.</summary>
    public int EnsureStartupApplied() => HasStartupApplied || applyingStartup ? 0 : ApplyStartup();

    public int ApplyStartup()
    {
        RequireReady();
        if (HasStartupApplied || applyingStartup) throw new InvalidOperationException("Startup settings are already being or have been applied.");
        applyingStartup = true;
        try
        {
            int count = 0;
            foreach (var setting in settings) if (setting.ApplyValue(true)) count++;
            HasStartupApplied = true;
            return count;
        }
        finally { applyingStartup = false; }
    }
    public int ApplyChanges()
    {
        RequireReady();
        if (!HasStartupApplied) throw new InvalidOperationException("Apply startup settings first.");
        int count = 0;
        foreach (var setting in settings) if (setting.ApplyValue(false)) count++;
        // Restart-only values are committed too, even when no live value was applied.
        ChangesCommitted?.Invoke();
        return count;
    }
    internal void RequireOpen() { if (IsReady) throw new InvalidOperationException("Setting registration has ended."); }
    private void RequireReady() { if (!IsReady) throw new InvalidOperationException("Complete setting registration first."); }
    private void RequireStandalone()
    { if (contentManaged) throw new InvalidOperationException("Use ContentContext/ContentRegistration for managed settings."); }
}
