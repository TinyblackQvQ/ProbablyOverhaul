using System;
using System.IO;
using System.Reflection;
using ProbablyOverhaul.Adapters.Vanilla.Settings;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using HarmonyLib;
using ProbablyOverhaul.SettingsPrototype;

internal static class Program
{
    private const string Source = "probablyoverhaul.registration_check";
    private const string SectionId = "sample";
    private const string NativeId = Source + ":" + SectionId;
    private const string ToggleId = "toggle";
    private static readonly MethodInfo AddSection = AccessTools.Method(typeof(ModHelper),
        nameof(ModHelper.AddGameOptionSection), new[] { typeof(string), typeof(string), typeof(Func<string>) });
    private static readonly MethodInfo AddToggle = AccessTools.Method(typeof(ModHelper), nameof(ModHelper.AddGameOptionToggle));

    private static void Main()
    {
        Check(Harmony.GetPatchInfo(AddSection) == null && Harmony.GetPatchInfo(AddToggle) == null,
            "The baseline methods are already patched.");
        var expected = Observe(register =>
        {
            register();
            var section = GameOptionRegistry.FindSection(NativeId);
            Check(section != null && section.source == Source, "The original section was not registered.");
            Check(GameOptionRegistry.Sections.Count == 1, "The original API must produce one section.");
            Check(section.entries.Count == 1 && section.entries[0].id == Source + ":" + ToggleId,
                "The original API did not register the toggle.");
            var toggle = section.entries[0];
            return new Option(section.label, toggle.getBool, toggle.setBool);
        });
        Check(GameOptionRegistry.RemoveBySource(Source) == 1, "The original fixture toggle could not be cleaned up.");
        Check(GameOptionRegistry.FindSection(NativeId) == null, "Reset the original registry before B.");

        using var events = new EventBus(error => throw new InvalidOperationException("Unexpected event failure.", error));
        var content = new ContentRegistration(new ItemRegistry(), events);
        var native = new MenuSettingsContent();
        var actual = Observe(register =>
        {
            var input = LegacyOptionContent.Collect(Source, register);
            Check(GameOptionRegistry.FindSection(NativeId) == null, "B wrote to the original registry.");
            content.Load(new ContentMod[] { native, input });
            var group = content.Settings.GetGroup(new ResourceId(Source, "setting_group", SectionId));
            Check(input.Sections.Count == 1 && group.Settings.Count == 1, "The replacement did not publish one group and toggle.");
            var section = input.Sections[0];
            var toggle = section.Toggles[0];
            Check(ReferenceEquals(group, section.Group) && ReferenceEquals(group.Settings[0], toggle.Value),
                "The view bindings are not backed by the published Core definitions.");
            return new Option(section.Label, () => { toggle.BeginEdit(); return toggle.Value.ConfiguredValue; },
                value => { toggle.Value.SetValue(value); toggle.Apply(); });
        });
        Check(expected == actual, $"A/B differed: A={expected}; B={actual}");
        Check((Harmony.GetPatchInfo(AddSection)?.Owners.Count ?? 0) == 0 &&
            (Harmony.GetPatchInfo(AddToggle)?.Owners.Count ?? 0) == 0,
            "Registration hooks survived the capture scope.");
        Console.WriteLine("PASS ModHelper section/toggle A/B and scoped cleanup: " + actual);

        Check(native.MasterVolume.ConfiguredValue == 0.5f, "Master volume default differs from the game.");
        native.MasterVolume.SetValue(0.75f);
        Check(native.MasterVolume.ConfiguredValue == 0.75f, "Master volume edit failed.");
        Console.WriteLine("PASS Core master volume draft. Native audio and persistence require Unity.");

        string package = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(Program).Assembly.Location),
            "../../../../../packages/ProbablyOverhaulSettingsPrototype"));
        VerifyPackagedExample(package);
        ScanPackage(package);
    }

    private static string Observe(Func<Action, Option> open)
    {
        string language = "English";
        int labels = 0, reads = 0, writes = 0;
        bool backingValue = false;
        Func<string> firstLabel = () => { labels++; return "Initial label"; };
        Func<string> laterLabel = () => { labels++; return language; };
        Func<bool> get = () => { reads++; return backingValue; };
        Action<bool> set = value => { writes++; backingValue = value; };
        var option = open(() =>
        {
            AddSection.Invoke(null, new object[] { Source, SectionId, firstLabel });
            AddSection.Invoke(null, new object[] { Source, SectionId, laterLabel });
            AddSection.Invoke(null, new object[] { Source, SectionId, null });
            AddToggle.Invoke(null, new object[] { Source, SectionId, ToggleId, firstLabel, get, set, null });
        });
        Check(labels == 0 && reads == 0 && writes == 0, "Registration must not execute Mod callbacks.");
        string first = option.Label();
        language = "中文";
        string second = option.Label();
        bool initial = option.Read();
        backingValue = true;
        bool reopened = option.Read();
        option.Apply(false);
        return $"labels={first}/{second}, label calls={labels}, initial/reopened={initial}/{reopened}, reads={reads}, writes={writes}, final={backingValue}";
    }

    private static void VerifyPackagedExample(string package)
    {
        const string packageId = "tinyblack.probablyoverhaul.settingsprototype";
        const string nameSpace = "ProbablyOverhaul.SettingsPrototype.";
        var assembly = Assembly.LoadFrom(Path.Combine(package, "ProbablyOverhaul.SettingsPrototype.dll"));
        var modType = assembly.GetType(nameSpace + "SettingsPrototypeMod", throwOnError: true);
        var mod = (IMod)Activator.CreateInstance(modType);
        mod.Init(new ModManifest { ID = packageId });
        var register = modType.GetMethod("RegisterExample", BindingFlags.Instance | BindingFlags.NonPublic);
        var legacy = LegacyOptionContent.Collect(packageId, () => register.Invoke(mod, null));
        using var events = new EventBus(error => throw new InvalidOperationException("Unexpected event failure.", error));
        var content = new ContentRegistration(new ItemRegistry(), events);
        content.Load(new ContentMod[] { new MenuSettingsContent(), legacy });
        var group = content.Settings.GetGroup(new ResourceId(packageId, "setting_group", "example"));
        Check(group.Settings.Count == 1 && group.Settings[0].Id.Id == "sample_toggle" &&
            GameOptionRegistry.FindSection(packageId + ":example") == null,
            "The packaged Mod's direct public API calls bypassed the capture.");
        Console.WriteLine("PASS packaged prototype's direct ModHelper calls publish only in Core.");
    }

    private static void ScanPackage(string package)
    {
        var result = ModScanner.Scan(new[] { Path.Combine(package, "ProbablyOverhaul.dll"),
            Path.Combine(package, "ProbablyOverhaul.SettingsPrototype.dll") },
            new[] { "Assembly-CSharp", "Assembly-CSharp-firstpass", "0Harmony", "Newtonsoft.Json", "netstandard",
                "UnityEngine.CoreModule", "UnityEngine.AudioModule", "UnityEngine.TextRenderingModule", "UnityEngine.UI",
                "UnityEngine.UIModule", "UnityEngine.InputLegacyModule", "Unity.TextMeshPro", "Unity.Localization", "Unity.ResourceManager" },
            folderPath: package, localFolder: true);
        Console.WriteLine("Game scanner: capabilities=" + string.Join(",", result.Capabilities) +
            "; deprecated=" + string.Join(",", result.DeprecatedCapabilities) +
            "; hard flags=" + string.Join(",", result.HardFlags) + "; error=" + result.Error);
        Check(!result.Refused && string.IsNullOrEmpty(result.Error), "The native mod scanner refused the prototype.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class Option
    {
        internal readonly Func<string> Label;
        internal readonly Func<bool> Read;
        internal readonly Action<bool> Apply;

        internal Option(Func<string> label, Func<bool> read, Action<bool> apply)
        { Label = label; Read = read; Apply = apply; }
    }
}
