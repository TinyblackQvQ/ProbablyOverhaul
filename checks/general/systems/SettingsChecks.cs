using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Settings;
using ProbablyOverhaul.Adapters.Vanilla;
using Newtonsoft.Json.Linq;

static class SettingsChecks
{
    enum Mode { Slow = 10, Fast = 70, Hidden = 999 }
    static ResourceId Id(string text) => ResourceId.Parse(text);
    internal static void Run()
    {
        int before = Verify.Count;
        CheckLifecycle(); CheckValues(); CheckErrors(); CheckCommitNotifications(); CheckNativeBatchFailure(); CheckRegistryIsolation(); CheckWindowRetry(); CheckSettingSlots();
        Console.WriteLine($"SETTINGS PASS {Verify.Count - before} assertions.");
    }
    sealed class ExternalSlot : ISettingSlot
    {
        public Type DataType => BoxedData.GetType();
        public object BoxedData { get; }
        internal ExternalSlot(object descriptor) => BoxedData = descriptor;
    }
    static void CheckSettingSlots()
    {
        var choices = new ExternalSlot(new ChoiceSetting { FormatOption = n => "[" + n + "]" });
        var count = new Setting<int>(Id("test::setting/count"), 5, allowedValues: new[] { 5, 20 }) { Slot = choices };
        var mode = new Setting<string>(Id("test::setting/mode"), "a", allowedValues: new[] { "a", "b" }) { Slot = choices };
        foreach (var setting in new Setting[] { count, mode })
        {
            Verify.That(ChoiceSetting.TryRead(setting, true, out var values, out var descriptor) && values.Count == 2 &&
                descriptor.FormatOption(values[0]) == "[" + setting.BoxedConfiguredValue + "]",
                "the native integer/string defaults yield to the explicitly supplied choice and formatter");
        }
        var price = new Setting<decimal>(Id("test::setting/price"), 600m)
        { Slot = new ExternalSlot(new FloatSetting { Min = 500, Max = 900 }) };
        Verify.That(VanillaSettingsBridge.ApplyInputValue(price, "1000") && price.ConfiguredValue == 900,
            "external slot enforces its range on the native numeric input");
    }
    sealed class TestScene : IWindowScene, IWindow
    {
        public WindowHost Windows { get; private set; }
        public void Mount(ItemRuntimeContext runtime) { }
        public void Mount(WindowHost host) => Windows = host;
        public void Unmount() => Windows = null;
    }
    static void CheckWindowRetry()
    {
        var scene = new TestScene();
        bool fail = true;
        using var host = new WindowHost(scene, () => { if (fail) throw new InvalidOperationException("raise"); });
        var id = Id("test::window/retry");
        host.Register(id, () => scene);
        Verify.Throws<InvalidOperationException>(() => host.Open(id));
        Verify.That(!host.IsOpen(id) && host.Count == 0, "failed placement clears the named window");
        fail = false;
        Verify.That(ReferenceEquals(host.Open(id), scene) && ReferenceEquals(scene.Windows, host) && host.Close(id),
            "retry really mounts the window and it can close");
    }
    static void CheckRegistryIsolation()
    {
        var first = new SettingsRegistry();
        var second = new SettingsRegistry();
        var group = first.RegisterGroup(Id("test::setting_group/root"));
        var other = first.RegisterGroup(Id("test::setting_group/other"));
        var setting = first.Register(new Setting<int>(Id("test::setting/shown"), 3));
        var replaced = first.Register(new Setting<int>(setting.Id, 4, group: group) { ShowInGameOptions = true });
        Verify.That(ReferenceEquals(replaced, setting) && setting.ShowInGameOptions, "stable setting handle takes the replacement visibility");
        first.CompleteRegistration();
        first.ApplyStartup();
        setting.SetValue(27);
        first.ApplyChanges();
        Verify.Throws<InvalidOperationException>(() => second.Register(setting));
        Verify.Throws<InvalidOperationException>(() => setting.Group = other);
        Verify.Throws<InvalidOperationException>(() => group.Parent = other);
        Verify.That(group.Settings.Count == 1 && other.Settings.Count == 0 && setting.ConfiguredValue == 27 && setting.AppliedValue == 27,
            "rejected metadata and cross-registry writes preserve the published index and settings");
        using var events = new EventBus(error => throw error);
        var registryA = new ContentRegistration(new ItemRegistry(), events);
        var registryB = new ContentRegistration(new ItemRegistry(), events);
        var sequence = new List<string>();
        Mod Renderer(string label) => new Mod("ps") { SettingsAction = writer => {
            SettingControlRegistry.RegisterValueType<int>(_ => sequence.Add(label));
        } };
        registryA.Load(new[] { Renderer("A") });
        registryB.Load(new[] { Renderer("B") });
        Verify.That(registryA.Settings.Controls.TryResolve(setting, out var a) && registryB.Settings.Controls.TryResolve(setting, out _),
            "legacy renderer registration resolves against the active settings callback");
        registryB.Settings.Controls.TryResolve(setting, out var b);
        a(null); b(null); a(null);
        Verify.That(string.Join("", sequence) == "ABA", "each published registry keeps its own renderer");
        Verify.Throws<InvalidOperationException>(() => registryA.Settings.Controls.RegisterValueType<int>(_ => { }));
    }
    static void CheckCommitNotifications()
    {
        var registry = new SettingsRegistry();
        var restart = registry.Register(new Setting<bool>(Id("test::setting/restart_only"), false, requiresRestart: true));
        registry.CompleteRegistration();
        registry.ApplyStartup();
        int commits = 0;
        bool nativeValue = false;
        registry.ChangesCommitted += () => { commits++; nativeValue = restart.ConfiguredValue; };
        var snapshot = registry.SaveData();
        restart.SetValue(true);
        registry.ReadData(snapshot);
        Verify.That(commits == 0 && !nativeValue && !restart.ConfiguredValue, "editing and cancelling leave the committed value untouched");
        restart.SetValue(true);
        Verify.That(registry.ApplyChanges() == 0 && !restart.AppliedValue && nativeValue && commits == 1,
            "commit publishes restart-only values while leaving their live effects for the next launch");
    }
    static void CheckNativeBatchFailure()
    {
        var registry = new SettingsRegistry();
        var first = registry.Register(new Setting<int>(Id("test::setting/first"), 1));
        var middle = registry.Register(new Setting<int>(Id("test::setting/middle"), 2, validate: value => value < 10));
        var last = registry.Register(new Setting<int>(Id("test::setting/last"), 3));
        registry.CompleteRegistration();
        registry.ApplyStartup();
        var settings = new[] { first, middle, last };
        var native = new[] { 4, 20, 6 };
        var bindings = new VanillaSettingsBridge.BoundModEntry[settings.Length];
        for (int i = 0; i < bindings.Length; i++)
        {
            int index = i;
            var setting = settings[i];
            bindings[i] = new VanillaSettingsBridge.BoundModEntry
            {
                Setting = setting,
                PullFromConfig = () => setting.SetValue(native[index]),
                PushToConfig = () => native[index] = setting.ConfiguredValue
            };
        }
        JObject saved = null;
        void Save() { registry.ApplyChanges(); saved = registry.SaveData(); }
        try
        {
            VanillaSettingsBridge.ApplyModConfigEntries(bindings, Save);
            throw new Exception("Missing rejected native setting error");
        }
        catch (AggregateException error)
        {
            Verify.That(error.InnerExceptions.Count == 1 && error.InnerException.InnerException is ArgumentException,
                "native batch preserves the validation error");
        }
        Verify.That(native[1] == 2 && first.AppliedValue == 4 && last.AppliedValue == 6 &&
            saved.Value<int>(first.Id.FullId) == 4 && saved.Value<int>(middle.Id.FullId) == 2 && saved.Value<int>(last.Id.FullId) == 6,
            "invalid native input is corrected and surrounding valid values are applied and saved");
        native[1] = 7;
        VanillaSettingsBridge.ApplyModConfigEntries(bindings, Save);
        Verify.That(middle.AppliedValue == 7 && saved.Value<int>(middle.Id.FullId) == 7, "a corrected native setting is retryable");
    }
    static void CheckLifecycle()
    {
        var items = new ItemRegistry(); using var events = new EventBus(error => throw error);
        var content = new ContentRegistration(items, events);
        var order = new List<string>();
        Setting<double> speed = null;
        Setting<bool> restart = null;
        Setting<Mode> mode = null;
        SettingGroup group = null, child = null;
        ContentContext retained = null;
        SettingsWriter settingsWriter = null;
        int applicationCount = 0, edited = 0, thread = Thread.CurrentThread.ManagedThreadId;
        double actualSpeed = 0; bool actualRestart = false;
        var speedId = Id("ps::setting/speed");
        var vanilla = new Mod("ps") {
            SettingsAction = c => {
                order.Add("base settings");
                settingsWriter = c;
                c.SetDefaultTickRate(30);
                group = c.RegisterSettingGroup("root"); child = c.RegisterSettingGroup("child", group);
                speed = c.RegisterSetting("speed", 1.0, value => { actualSpeed = value; applicationCount++; }, child,
                    validate: value => value >= 1 && value <= 10);
                restart = c.RegisterSetting("restart", true, value => { actualRestart = value; applicationCount++; }, group, true);
                mode = c.RegisterEnumSetting("mode", Mode.Slow, new[] { Mode.Fast, Mode.Slow }, group: child);
                speed.Changed += _ => edited++;
                Verify.Throws<InvalidOperationException>(() => c.Settings.Register(new Setting<int>(Id("ps::setting/bypass"), 0)));
                Verify.Throws<InvalidOperationException>(() => c.Settings.CompleteRegistration());
            },
            PostSettingsAction = c => {
                order.Add("base post");
                Verify.That(c.Settings.Get<bool>(Id("mod::setting/extra")) != null, "PostSettingRegister sees all normal declarations");
                c.RegisterSetting("late", "ready", group: child);
            },
            CategoriesAction = c => {
                order.Add("base categories");
                Verify.That(speed.ConfiguredValue == 3 && !speed.HasAppliedValue && applicationCount == 0,
                    "persisted settings load before other registration, without applying callbacks");
                Verify.That(restart.ConfiguredValue == false && mode.ConfiguredValue == Mode.Fast, "typed saved values include explicit enum values");
            },
            SetupAction = c => {
                retained = c;
                Verify.That(content.DefaultTicksPerSecond == 30, "registered startup tick rate belongs to this batch");
                Verify.Throws<InvalidOperationException>(() => settingsWriter.SetDefaultTickRate(60));
                Verify.Throws<InvalidOperationException>(() => settingsWriter.RegisterSetting("closed", false));
            }
        };
        var mod = new Mod("mod") {
            SettingsAction = c => { order.Add("mod settings"); c.RegisterSetting("extra", false); },
            PostSettingsAction = c => {
                order.Add("mod post");
                Verify.That(c.Settings.Get<string>(Id("ps::setting/late")).DefaultValue == "ready", "post-injected setting visible to following Mod");
                var current = c.Register(new Setting<double>(speedId, 2, value => actualSpeed = value, child, validate: value => value >= 1 && value <= 10));
                Verify.That(ReferenceEquals(speed, current), "whole setting override preserves typed references and listeners");
                c.ReplaceHandler(speed, value => {
                    Verify.That(Thread.CurrentThread.ManagedThreadId == thread, "settings application uses host calling thread");
                    Verify.That(content.Settings.EnsureStartupApplied() == 0, "a host entering during application cannot replay a setting");
                    actualSpeed = value; applicationCount++;
                });
            }
        };
        var saved = new JObject { [speedId.FullId] = 3, [restartId()] = false, ["probablystolen::setting/mode"] = "Fast", ["removed::setting/old"] = 99 };
        content.Load(new ContentMod[] { mod, vanilla }, saved);
        Verify.That(string.Join("|", order) == "base settings|mod settings|base post|mod post|base categories", "settings Register/Post complete before other resource phases");
        Verify.That(group.Groups.Count == 1 && ReferenceEquals(group.Groups[0], child) && child.Settings.Count == 3,
            "nested groups collect typed settings, including late registration");
        Verify.That(content.Conflicts.Count == 1 && content.Conflicts[0].PreviousSource == "mod", "setting definition and application callback share override history");
        Verify.That(edited == 0 && content.Settings.SaveData()["removed::setting/old"]?.Value<int>() == 99,
            "loading is silent and unregistered values survive saving");
        Verify.That(content.Settings.EnsureStartupApplied() == 5 && applicationCount == 2 && actualSpeed == 3 && !actualRestart, "startup applies defaults and persisted values including restart settings");
        Verify.That(content.Settings.EnsureStartupApplied() == 0 && applicationCount == 2, "second startup host leaves applied settings alone");
        Verify.Throws<InvalidOperationException>(() => content.Settings.ApplyStartup());
        Verify.That(!speed.SetValue(3) && edited == 0, "same-value setting edits are silent");
        speed.SetValue(4); restart.SetValue(true);
        Verify.That(speed.AppliedValue == 3 && actualSpeed == 3 && restart.NeedsRestart && edited == 1, "editing does not claim application or bypass restart");
        var nextSave = content.Settings.SaveData();
        Verify.That(nextSave[speedId.FullId].Value<double>() == 4 && nextSave[restartId()].Value<bool>() && actualSpeed == 3, "save contains configured values and does not apply them");
        Verify.That(content.Settings.ApplyChanges() == 1 && actualSpeed == 4 && speed.AppliedValue == 4 && !actualRestart && restart.NeedsRestart,
            "runtime apply skips restart-only setting and applies actual ordinary change once");
        Verify.That(content.Settings.ApplyChanges() == 0, "repeating ApplyChanges does not recalculate unchanged settings");
        Verify.Throws<ArgumentException>(() => speed.SetValue(11));
        Verify.Throws<ArgumentException>(() => mode.SetValue(Mode.Hidden));
        Verify.Throws<InvalidOperationException>(() => retained.ReplaceHandler(speed, _ => { }));
        for (int i = 0; i < 10000; i++) _ = speed.AppliedValue;
        var watch = new Stopwatch(); long bytes = GC.GetAllocatedBytesForCurrentThread(); double sum = 0; watch.Start();
        for (int i = 0; i < 1000000; i++) sum += speed.AppliedValue;
        watch.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Verify.That(sum == 4000000 && bytes == 0, "typed setting reads allocate nothing");
        Console.WriteLine($"SETTINGS READ 1000000 calls, {watch.Elapsed.TotalMilliseconds:F3} ms, {bytes} B. Offline, not UI FPS.");
        static string restartId() => "probablystolen::setting/restart";
    }
    static void CheckValues()
    {
        var registry = new SettingsRegistry();
        var integer = registry.Register(new Setting<int>(Id("test::setting/int"), 7));
        var single = registry.Register(new Setting<float>(Id("test::setting/float"), .5f));
        var text = registry.Register(new Setting<string>(Id("test::setting/text"), "default"));
        var toggle = registry.Register(new Setting<bool>(Id("test::setting/bool"), false));
        registry.CompleteRegistration(new JObject { [integer.Id.FullId] = long.MaxValue, [single.Id.FullId] = .25,
            [text.Id.FullId] = "restored", [toggle.Id.FullId] = "wrong", ["absent::setting/config"] = new JObject { ["value"] = 10 } });
        Verify.That(integer.ConfiguredValue == 7 && single.ConfiguredValue == .25f && text.ConfiguredValue == "restored" && !toggle.ConfiguredValue && registry.InvalidValues.Count == 2,
            "invalid primitive data uses defaults and reports only invalid registered keys");
        Verify.That(registry.SaveData()["absent::setting/config"]?["value"]?.Value<int>() == 10,
            "unknown mod settings survive a round trip");
        Verify.Throws<ArgumentException>(() => single.SetValue(float.NaN));
        Verify.Throws<ArgumentException>(() => new Setting<Mode>(Id("test::setting/no_choices"), Mode.Fast));
        var choices = new[] { Mode.Fast, Mode.Slow };
        var codec = SettingCodecs.Enum(choices);
        Verify.That(codec.TryRead(new JValue("Slow"), out var selected) && selected == Mode.Slow && codec.Write(Mode.Fast).Value<string>() == "Fast",
            "enum persistence uses actual named values rather than dropdown position");
        choices[0] = Mode.Hidden;
        Verify.That(codec.IsValid(Mode.Fast) && !codec.IsValid(Mode.Hidden), "enum codec owns its allowed choices");
        registry.ReadData(null);
        Verify.That(text.ConfiguredValue == "default" && registry.InvalidValues.Count == 0, "missing persisted input restores defaults without preserving old keys");
    }
    static void CheckErrors()
    {
        var cycle = new SettingsRegistry();
        var a = cycle.RegisterGroup(Id("test::setting_group/a"));
        var b = cycle.RegisterGroup(Id("test::setting_group/b"), a);
        var c = cycle.RegisterGroup(Id("test::setting_group/c"), b);
        b.Parent = c;
        Verify.Throws<ArgumentException>(() => cycle.CompleteRegistration());
        var registry = new SettingsRegistry();
        bool fail = true;
        var value = registry.Register(new Setting<int>(Id("test::setting/failure"), 1, v => { if (fail) throw new InvalidOperationException("apply fixture"); }));
        registry.CompleteRegistration();
        Verify.Throws<InvalidOperationException>(() => registry.ApplyStartup());
        Verify.That(!value.HasAppliedValue, "failed application does not report success");
        fail = false; registry.ApplyStartup(); value.SetValue(2); fail = true;
        Verify.Throws<InvalidOperationException>(() => registry.ApplyChanges());
        Verify.That(value.AppliedValue == 1 && value.ConfiguredValue == 2, "failed runtime callback retains previous applied record");
        var types = new SettingsRegistry(); var original = types.Register(new Setting<int>(Id("test::setting/type"), 1));
        Verify.Throws<ArgumentException>(() => types.Register(new Setting<string>(original.Id, "wrong")));
        Verify.That(types.Get<int>(original.Id).DefaultValue == 1, "type mismatch cannot partially overwrite a definition");
    }
    sealed class Mod : ContentMod
    {
        internal Action<SettingsWriter> SettingsAction;
        internal Action<SettingsWriter> PostSettingsAction;
        internal Action<CategoryWriter> CategoriesAction;
        internal Action<ContentContext> SetupAction;
        internal Mod(string source) : base(source) { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Settings, RegisterSettings);
            plan.OnPostRegister(BuiltInFlows.Settings, PostSettingRegister);
            plan.OnRegister(BuiltInFlows.Categories, RegisterCategories);
        }

        private void RegisterSettings(SettingsWriter context) => SettingsAction?.Invoke(context);
        private void PostSettingRegister(SettingsWriter context) => PostSettingsAction?.Invoke(context);
        private void RegisterCategories(CategoryWriter context) => CategoriesAction?.Invoke(context);
        public override void PostSetupContent(ContentContext context) => SetupAction?.Invoke(context);
    }
}
