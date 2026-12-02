using System;
using ProbablyOverhaul.Settings;
using HarmonyLib;

namespace ProbablyOverhaul.Adapters.Vanilla.Settings;

/// <summary>Imports a test package's public registrations during its synchronous activation.</summary>
internal static class LegacyOptionContent
{
    [ThreadStatic] private static OptionSettingsContent capture;

    internal static OptionSettingsContent Collect(string source, Action register)
    {
        if (capture != null) throw new InvalidOperationException("A legacy settings registration is already active.");
        var content = new OptionSettingsContent(source);
        var harmony = new Harmony("probablyoverhaul.prototype.settings.capture");
        capture = content;
        try
        {
            harmony.Patch(AccessTools.Method(typeof(ModHelper), nameof(ModHelper.AddGameOptionSection)),
                prefix: new HarmonyMethod(typeof(LegacyOptionContent), nameof(AddSection)));
            harmony.Patch(AccessTools.Method(typeof(ModHelper), nameof(ModHelper.AddGameOptionToggle)),
                prefix: new HarmonyMethod(typeof(LegacyOptionContent), nameof(AddToggle)));
            register();
            return content;
        }
        finally
        {
            capture = null;
            harmony.UnpatchAll(harmony.Id);
        }
    }

    private static bool AddSection(string modId, string sectionId, Func<string> label)
    {
        if (capture == null || capture.Source != modId) return true;
        var section = ReadSection(sectionId);
        if (label != null) section.Label = label;
        return false;
    }

    private static bool AddToggle(string modId, string sectionId, string optionId, Func<string> label,
        Func<bool> get, Action<bool> set, Func<string> tooltip)
    {
        if (capture == null || capture.Source != modId) return true;
        var section = ReadSection(sectionId);
        capture.AddToggle(section, optionId, label ?? (() => modId + ":" + optionId), get, set, tooltip);
        return false;
    }

    private static OptionSettingsContent.Section ReadSection(string id)
    {
        if (GameOptionRegistry.IsVanillaSection(id))
            throw new NotSupportedException("This prototype accepts custom settings groups only.");
        return capture.GetOrAddSection(id);
    }
}
