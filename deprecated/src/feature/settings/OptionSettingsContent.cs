using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;

namespace ProbablyOverhaul.Settings;

/// <summary>Grouped option declarations with callbacks owned by the contributing mod.</summary>
internal sealed class OptionSettingsContent : ContentMod
{
    private readonly List<Section> sections = new();
    private readonly List<Toggle> toggles = new();
    internal IReadOnlyList<Section> Sections => sections;
    internal OptionSettingsContent(string source) : base(source) { }

    internal Section GetOrAddSection(string id)
    {
        var section = sections.Find(entry => entry.Id == id);
        if (section != null) return section;
        section = new Section(id, () => Source + ":" + id);
        sections.Add(section);
        return section;
    }

    internal void AddToggle(Section section, string id, Func<string> label, Func<bool> get, Action<bool> set, Func<string> tooltip)
    {
        toggles.RemoveAll(toggle => toggle.Id == id);
        toggles.Add(new Toggle(section, id, label, get, set, tooltip));
    }

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Settings, RegisterSettings);
    }

    private void RegisterSettings(SettingsWriter context)
    {
        foreach (var section in sections)
        {
            section.Group = context.RegisterSettingGroup(section.Id);
            section.Toggles.Clear();
        }
        foreach (var toggle in toggles)
        {
            toggle.Value = context.RegisterSetting(toggle.Id, false, group: toggle.Section.Group);
            toggle.Section.Toggles.Add(toggle);
        }
    }

    internal sealed class Section
    {
        internal readonly string Id;
        internal Func<string> Label;
        internal SettingGroup Group;
        internal readonly List<Toggle> Toggles = new();

        internal Section(string id, Func<string> label) { Id = id; Label = label; }
    }

    internal sealed class Toggle
    {
        internal readonly Section Section;
        internal readonly string Id;
        internal readonly Func<string> Label;
        internal readonly Func<string> Tooltip;
        internal Setting<bool> Value;
        private readonly Func<bool> read;
        private readonly Action<bool> write;

        internal Toggle(Section section, string id, Func<string> label, Func<bool> read, Action<bool> write, Func<string> tooltip)
        {
            Section = section;
            Id = id;
            Label = label;
            Tooltip = tooltip;
            this.read = read;
            this.write = write;
        }

        // The Mod owns its state. Core holds only the editable draft for this panel.
        internal void BeginEdit() => Value.SetValue(read?.Invoke() ?? false);
        internal void Apply() => write?.Invoke(Value.ConfiguredValue);
    }
}
