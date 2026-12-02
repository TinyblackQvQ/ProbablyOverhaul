using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Newtonsoft.Json;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.I18n.Native;
using ProbablyOverhaul.Unity;
using HarmonyLib;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

internal static class Program
{
    private static Locale selected;
    private static readonly List<string> logs = new();
    private static readonly FieldInfo modList = AccessTools.Field(typeof(ModLoader), "mods");
    private static readonly FieldInfo warningSet = AccessTools.Field(typeof(ModHelper), "warnedLocalizationKeys");
    private static readonly MethodInfo query = AccessTools.Method(typeof(ModHelper), nameof(ModHelper.GetLocalized));
    private static readonly MethodInfo loader = AccessTools.Method(typeof(ModLoader), "LoadLocalization");

    private static void Main()
    {
        // Only the engine locale getter and log sink are supplied by the headless fixture.
        // The oracle below executes the real, unmodified game query and file loader first.
        var fixture = new Harmony("checks.ao.i18n.engine-fixture");
        fixture.Patch(AccessTools.PropertyGetter(typeof(LocalizationSettings), nameof(LocalizationSettings.SelectedLocale)),
            prefix: new HarmonyMethod(typeof(Program), nameof(Selected)));
        foreach (string method in new[] { "Log", "LogWarning" })
            fixture.Patch(AccessTools.Method(typeof(UnityEngine.Debug), method, new[] { typeof(object) }),
                prefix: new HarmonyMethod(typeof(Program), nameof(Log)));
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        var cases = new[] {
            new Case("en", "example", "title", null),
            new Case("zh", "example", "title", null),
            new Case("zh", "example", "description", null),
            new Case("fr", "example", "title", null),
            new Case("en", "example", "format", new object[] { 12.5, 3 }),
            new Case("en", "example", "broken", new object[] { 1 }),
            new Case("en", "example", "empty", null),
            new Case("zh", "example", "null", null),
            new Case("en", "missing", "title", null),
            new Case("en", null, "title", null),
            new Case("en", "EXAMPLE", "title", null),
            new Case("en", "example", "title", null, Remove: true),
            new Case("en", "example", null, null)
        };
        var expected = cases.Select(test => Run(test, null)).ToArray();

        string folder = Path.Combine(Path.GetDirectoryName(typeof(Program).Assembly.Location), "fixture");
        System.IO.Directory.CreateDirectory(Path.Combine(folder, "Localization"));
        File.WriteAllText(Path.Combine(folder, "Localization", "en.csv"),
            "# input owned and read by the original loader\nitem/bottle:title,\"Bottle, glass\"\nexample::item/bottle:desc,\"Line 1\\nLine 2\"\ninvalid_line\n");
        string originalLoader = RunLoader(folder);
        Run(cases[0], null);
        var before = MeasureQuery();

        using var texts = new I18n();
        using var adapter = new GameI18n(texts);
        adapter.Attach();
        for (int i = 0; i < cases.Length; i++)
            Equal(expected[i], Run(cases[i], adapter), "GetLocalized A/B case " + i);
        Equal(originalLoader, RunLoader(folder), "LoadLocalization native state and logs");
        Equal("Bottle, glass", texts.Bind("example::item/bottle:title").Value, "captured native input");
        Equal("Line 1\nLine 2", texts.Bind("example::item/bottle:desc").Value, "captured native CSV escaping");
        Run(cases[0], adapter);
        var after = MeasureQuery();
        Console.WriteLine("Mono query measurement: " + JsonConvert.SerializeObject(new { mods = 50, calls = 50000, before, after }));
        adapter.Dispose();
        if (Harmony.GetPatchInfo(query)?.Owners.Contains(GameI18n.PatchId) == true ||
            Harmony.GetPatchInfo(loader)?.Owners.Contains(GameI18n.PatchId) == true)
            throw new Exception("Adapter hooks remained after disposal");
        NativeAssets(texts, folder);
        fixture.UnpatchAll(fixture.Id);
        Console.WriteLine("Compatibility passed: real GetLocalized A/B inputs=" + cases.Length + "; real loader state/logs matched; input capture and hook removal passed.");
        var references = System.IO.Directory.GetFiles(Path.GetDirectoryName(typeof(LoadedMod).Assembly.Location), "*.dll")
            .Select(Path.GetFileNameWithoutExtension).Concat(new[] { "NVorbis", "NLayer" });
        var scan = ModScanner.Scan(new[] { typeof(GameI18n).Assembly.Location }, references);
        if (scan.Refused || scan.Findings.Any(f => f.Kind == "files" &&
            (f.Location.StartsWith("ProbablyOverhaul.I18n.") || f.Location.StartsWith("ProbablyOverhaul.Unity.VanillaLocalizationSource"))))
            throw new Exception("Localization adapter permissions: " + scan.FormatFindings());

    }

    private static void NativeAssets(I18n texts, string folder)
    {
        var mod = new LoadedMod { IsEnabled = true, Manifest = new ModManifest { ID = "ExamplePack" }, FolderPath = folder };
        mod.Localization["en"] = new Dictionary<string, string> { ["ExamplePack::item/note:title"] = "Note" };
        var paper = (UnityEngine.Sprite)FormatterServices.GetUninitializedObject(typeof(UnityEngine.Sprite));
        var image = (UnityEngine.Texture2D)FormatterServices.GetUninitializedObject(typeof(UnityEngine.Texture2D));
        var sound = (UnityEngine.AudioClip)FormatterServices.GetUninitializedObject(typeof(UnityEngine.AudioClip));
        mod.PaperSprites.Add("note", paper); mod.Textures.Add("Paper/note", image); mod.Sprites.Add("item", paper);
        modList.SetValue(null, new List<LoadedMod> { mod });
        var errors = new List<Exception>();
        using var assets = new ProbablyOverhaul.Adapters.Vanilla.VanillaAssets(errors.Add);
        assets.BindContributor("examplepack", "ExamplePack");
        assets.BindContributor("examplepack", "ExamplePack");
        try { assets.BindContributor("examplepack", "AnotherPack"); throw new Exception("Accepted two package owners."); }
        catch (InvalidOperationException) { }
        assets.Index(texts);
        var ids = new ProbablyOverhaul.Adapters.Vanilla.VanillaModIds(new[] { "ExamplePack", "Twin", "twin" }, null);
        ProbablyOverhaul.Adapters.Vanilla.VanillaItemRegistration.BatchNamespaces = ids;
        try
        {
            foreach (var denied in new[] { "ps", "ProbablyStolen", "Twin", "twin" })
            {
                try
                {
                    ProbablyOverhaul.Adapters.Vanilla.VanillaItemRegistration.Bridge(denied, "probe", () => throw new Exception("Callback reached for " + denied));
                    throw new Exception("Accepted unavailable source " + denied);
                }
                catch (ArgumentException) { }
            }
        }
        finally { ProbablyOverhaul.Adapters.Vanilla.VanillaItemRegistration.BatchNamespaces = null; }
        var spriteId = ProbablyOverhaul.Resources.ResourceId.Parse("examplepack::sprite/Paper/note");
        var texId = ProbablyOverhaul.Resources.ResourceId.Parse("examplepack::texture/Paper/note");
        var itemId = ProbablyOverhaul.Resources.ResourceId.Parse("examplepack::sprite/item");
        var soundId = ProbablyOverhaul.Resources.ResourceId.Parse("examplepack::sound/chime");
        if (!ReferenceEquals(assets.FindGraphic(spriteId), paper) || !ReferenceEquals(assets.FindGraphic(texId), image) ||
            !ReferenceEquals(assets.FindGraphic(itemId), paper) || texts.Bind("examplepack::item/note:title").Value != "Note")
            throw new Exception("Native namespace did not resolve its assets and text.");
        var pending = assets.FindSound(soundId);
        if (!pending.Deferred.Pending) throw new Exception("Expected pending native audio.");
        mod.Sounds.Add("chime", sound);
        AccessTools.Method(typeof(ModHook), "FireOnModAssetsLoaded").Invoke(null, new object[] { mod });
        assets.UpdateSounds();
        if (!ReferenceEquals(pending.Deferred.Ready.Clip, sound) || errors.Count != 0) throw new Exception("Late native clip not delivered.");
        if (!assets.FindSound(ProbablyOverhaul.Resources.ResourceId.Parse("examplepack::sound/missing")).Deferred.Failed || errors.Count != 1)
            throw new Exception("Missing native sound did not terminate.");
        assets.Dispose();
        using var reloaded = new ProbablyOverhaul.Adapters.Vanilla.VanillaAssets(errors.Add);
        reloaded.Index(texts);
        if (!reloaded.FindSound(ProbablyOverhaul.Resources.ResourceId.Parse("examplepack::sound/absent")).Deferred.Failed || errors.Count != 2)
            throw new Exception("Reloaded host waited on a completed native loader.");
        Console.WriteLine("Native assets passed: item sprites, paper sprites/textures, localization, late sounds and host reload.");
    }

    private static object MeasureQuery()
    {
        long probeStart = GC.GetAllocatedBytesForCurrentThread();
        var probe = new byte[4096];
        GC.KeepAlive(probe);
        bool allocationCounterAvailable = GC.GetAllocatedBytesForCurrentThread() > probeStart;
        var call = (Func<string, string, object[], string>)Delegate.CreateDelegate(typeof(Func<string, string, object[], string>), query);
        for (int i = 0; i < 1000; i++) call("example", "title", null);
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        long started = Stopwatch.GetTimestamp();
        for (int i = 0; i < 50000; i++) call("example", "title", null);
        long elapsed = Stopwatch.GetTimestamp() - started;
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        return new { elapsedMs = elapsed * 1000.0 / Stopwatch.Frequency, allocationCounterAvailable,
            allocatedBytes = allocationCounterAvailable ? (long?)bytes : null };
    }

    private static string Run(Case test, GameI18n adapter)
    {
        var mods = new List<LoadedMod>();
        for (int i = 0; i < 49; i++) mods.Add(new LoadedMod { Manifest = new ModManifest { ID = "mod" + i } });
        var target = new LoadedMod { Manifest = new ModManifest { ID = "example" } };
        target.Localization["en"] = new Dictionary<string, string> {
            ["title"] = "Bottle", ["description"] = "Container", ["format"] = "{0:0.0} / {1}", ["broken"] = "{0", ["empty"] = ""
        };
        target.Localization["zh"] = new Dictionary<string, string> { ["title"] = "瓶子", ["null"] = null };
        if (!test.Remove) mods.Add(target);
        modList.SetValue(null, mods);
        adapter?.RefreshRegistry();
        selected = MakeLocale(test.Locale);
        ((HashSet<string>)warningSet.GetValue(null)).Clear();
        logs.Clear();
        string result = null, error = null;
        try { result = (string)query.Invoke(null, new object[] { test.Mod, test.Key, test.Args }); }
        catch (TargetInvocationException failure) { error = failure.InnerException.GetType().FullName; }
        return JsonConvert.SerializeObject(new { result, error, logs = logs.ToArray() });
    }

    private static string RunLoader(string folder)
    {
        var mod = new LoadedMod { Manifest = new ModManifest { ID = "example", Name = "Example" }, FolderPath = folder };
        var instance = (ModLoader)FormatterServices.GetUninitializedObject(typeof(ModLoader));
        logs.Clear();
        loader.Invoke(instance, new object[] { mod });
        AccessTools.Method(typeof(ModHook), "FireOnModAssetsLoaded").Invoke(null, new object[] { mod });
        return JsonConvert.SerializeObject(new { tables = mod.Localization, logs = logs.ToArray() });
    }

    private static Locale MakeLocale(string code)
    {
        var locale = (Locale)FormatterServices.GetUninitializedObject(typeof(Locale));
        AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(locale, new IntPtr(1));
        locale.Identifier = new LocaleIdentifier(code);
        return locale;
    }
    private static bool Selected(ref Locale __result) { __result = selected; return false; }
    private static bool Log(object message) { logs.Add(message?.ToString()); return false; }
    private static void Equal(string a, string b, string label) { if (a != b) throw new Exception(label + "\nA=" + a + "\nB=" + b); }
    private sealed class Case
    {
        internal readonly string Locale, Mod, Key;
        internal readonly object[] Args;
        internal readonly bool Remove;
        internal Case(string locale, string mod, string key, object[] args, bool Remove = false)
        { Locale = locale; Mod = mod; Key = key; Args = args; this.Remove = Remove; }
    }
}
