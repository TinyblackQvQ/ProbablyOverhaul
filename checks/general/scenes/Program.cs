using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Scenes;

static class Program
{
    static int checks;
    static readonly ResourceId Menu = new ResourceId("ps", "scene", "main_menu");
    static void Check(bool value, string why) { checks++; if (!value) throw new Exception(why); }
    static void Throws<T>(Action action) where T : Exception
    { try { action(); } catch (T) { checks++; return; } throw new Exception("Expected " + typeof(T).Name); }
    static void Main()
    {
        string selected = Environment.GetEnvironmentVariable("PO_CHECK_CASE");
        if (string.IsNullOrEmpty(selected)) selected = "all";
        switch (selected)
        {
            case "all": CheckSceneHost(true); NewGameChecks.Run(); ShopChecks.Run(); break;
            case "host": CheckSceneHost(false); break;
            case "opening": NewGameChecks.Run(); break;
            case "shop": ShopChecks.Run(); break;
            case "dispatch-performance": CheckSceneHost(true); break;
            default: throw new ArgumentException("Unknown general/scenes case: " + selected);
        }
        Console.WriteLine($"SCENE PASS: {selected}.");
    }

    private static void CheckSceneHost(bool measureDispatch)
    {
        var log = new List<string>();
        using var bus = new EventBus(error => throw error);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        var baseMod = new Base(log);
        var addon = new Addon("addon", log, false);
        var later = new Addon("later", log, true, "addon");
        var runtime = new ItemRuntimeContext(bus);
        using var host = new SceneHost(content.Scenes, runtime);
        Throws<InvalidOperationException>(() => host.Open(baseMod.MenuDefinition));
        baseMod.BeforePublish = () => Throws<InvalidOperationException>(() => host.Open(baseMod.MenuDefinition));
        content.Load(new ContentMod[] { later, addon, baseMod });
        Check(content.Scenes.IsReady, "scene publication");
        Check(string.Join(",", log) == "base-register,addon-register,later-register,base-post,addon-post,later-post,base-final", "all RegisterScenes precede dedicated PostSceneRegister, dependency order");
        Check(content.Scenes.Definitions.Count == 3, "PostSceneRegister can register new scenes");
        Check(content.Conflicts.Count == 1 && content.Conflicts[0].PreviousSource == "addon" && content.Conflicts[0].WinningSource == "later", "first factory replacement silent, second warns and last wins");
        var definition = content.Scenes.Get<Probe>(Menu);
        Check(ReferenceEquals(baseMod.MenuDefinition, definition), "registered typed identity");
        Throws<InvalidOperationException>(() => definition.Extend(_ => { }));
        Throws<InvalidOperationException>(() => definition.Extend(scene => new ProbeExtension(scene, "late")));
        Throws<InvalidOperationException>(() => addon.Context.Register(definition));
        Throws<InvalidOperationException>(() => addon.Context.ReplaceHandler(definition, definition.Factory, () => new Probe("invalid")));
        log.Clear();
        host.Open(definition);
        var first = (Probe)host.Active;
        Check(first.Name == "later" && first.Mounted, "last factory produces and mounts new scene");
        Check(first.Extensions == "addon,later", "extensions execute after Mount in registration order");
        Check(string.Join(",", first.ExtensionLog) == "+addon,+later", "instance extensions mount in registration order");
        Check(first.SawRuntime == runtime, "host passes exact runtime");
        host.OnFixedUpdate(0.02);
        Check(first.Updates == 1 && first.Elapsed == 0.02, "one holder dispatch");
        host.OnUpdate(0.01);
        host.OnLateUpdate(0.01);
        Check(string.Join(",", first.FrameLog) == "update:scene,update:addon,update:later,late:scene,late:addon,late:later",
            "frame phases reach the scene and mounted extensions in order");
        Task.Run(() => Throws<InvalidOperationException>(() => host.Open(definition))).GetAwaiter().GetResult();
        Task.Run(() => Throws<InvalidOperationException>(() => host.Close())).GetAwaiter().GetResult();
        Task.Run(() => Throws<InvalidOperationException>(() => host.OnFixedUpdate(0.02))).GetAwaiter().GetResult();
        Task.Run(() => Throws<InvalidOperationException>(() => host.OnUpdate(0.01))).GetAwaiter().GetResult();
        Check(host.Active == first && first.Exits == 0, "worker rejected before state mutation");
        host.Open(definition);
        Check(first.Exits == 1 && !first.Mounted, "old scene disconnected");
        Check(string.Join(",", first.ExtensionLog) == "+addon,+later,-later,-addon", "extensions unmount in reverse order");
        Check(host.Active != first && ((Probe)host.Active).Extensions == "addon,later", "new entry gets fresh view and extensions");
        var current = (Probe)host.Active;
        current.FailExtensionExit = "addon";
        Throws<InvalidOperationException>(() => host.Close());
        Check(host.Active == current && current.Mounted, "failed extension cleanup retains its scene");
        host.OnFixedUpdate(0.02);
        host.OnUpdate(0.01);
        host.OnLateUpdate(0.01);
        Check(current.Updates == 0 && current.FrameLog.Count == 0, "failed extension cleanup disables all update phases");
        current.FailExtensionExit = null;
        current.FailExit = true;
        Throws<Exception>(() => host.Close());
        Check(string.Join(",", current.ExtensionLog) == "+addon,+later,-later,-addon!,-addon", "retry resumes with the failed extension");
        Check(host.Active == current && !current.Mounted, "failed cleanup retains scene for explicit retry");
        host.OnFixedUpdate(0.02);
        Check(current.Updates == 0, "no updates during failed cleanup");
        current.FailExit = false;
        host.Close();
        Check(host.Active == null && host.ActiveDefinition == null, "retry clears references");
        var failing = content.Scenes.Get<Probe>(new ResourceId("addon", "scene", "failure"));
        Throws<Exception>(() => host.Open(failing));
        Check(addon.Failed.Exits == 1 && !addon.Failed.Mounted && host.Active == null, "partial Mount is cleaned up");
        var failingExtension = content.Scenes.Get<Probe>(new ResourceId("addon", "scene", "extension_failure"));
        Throws<InvalidOperationException>(() => host.Open(failingExtension));
        Check(host.Active == null && addon.FailedExtension.Exits == 1, "failed extension mount cleans up the base scene");
        Check(string.Join(",", addon.FailedExtension.ExtensionLog) == "+first,+broken,-broken,-first",
            "partly mounted extension and earlier extensions are released in reverse order");
        host.Open(definition);
        current = (Probe)host.Active;
        current.UpdateAction = host.Close;
        host.OnUpdate(0.01);
        Check(host.Active == null && string.Join(",", current.FrameLog) == "update:scene",
            "transition during Update stops dispatch to the closed scene's extensions");
        host.Open(definition);
        runtime.NextFrame(() => host.Open(definition));
        host.OnUpdate(.75);
        current = (Probe)host.Active;
        Check(current.FrameLog.Count != 0 && current.FrameSeconds == 0, "a scene opened inside the frame queue receives no time from the previous scene");
        if (measureDispatch)
        {
            for (int i = 0; i < 10000; i++) host.OnFixedUpdate(0.02);
            var watch = new Stopwatch();
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            watch.Start();
            for (int i = 0; i < 1000000; i++) host.OnFixedUpdate(0.02);
            watch.Stop();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
            Check(bytes == 0, "repeated bound frame dispatch allocates nothing");
            Console.WriteLine($"SCENE PERF 1000000 bound updates: {watch.Elapsed.TotalMilliseconds:F3} ms, {bytes} B. One no-op scene hook; offline {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}, no Unity/FPS claim.");
        }
        host.Dispose();
        Check(current.Exits == 1, "Dispose exits once");
        host.Dispose();
        Throws<ObjectDisposedException>(() => host.Open(definition));
        Console.WriteLine($"SCENE HOST PASS {checks} assertions. Offline only.");
    }
    sealed class Base : ContentMod
    {
        readonly List<string> log;
        internal SceneDefinition<Probe> MenuDefinition = new SceneDefinition<Probe>(Menu, () => new Probe("base"));
        internal Action BeforePublish;
        internal Base(List<string> log) : base("ps") { this.log = log; }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Scenes, RegisterScenes);
            plan.OnPostRegister(BuiltInFlows.Scenes, PostSceneRegister);
        }

        private void RegisterScenes(DefinitionWriter<SceneDefinition> context) { log.Add("base-register"); context.Register(MenuDefinition); }
        private void PostSceneRegister(DefinitionWriter<SceneDefinition> context) => log.Add("base-post");
        public override void PostSetupContent(ContentContext context)
        {
            log.Add("base-final");
            BeforePublish?.Invoke();
        }
    }
    sealed class Addon : ContentMod
    {
        readonly List<string> log;
        readonly bool later;
        internal DefinitionWriter<SceneDefinition> Context;
        internal Probe Failed, FailedExtension;
        internal Addon(string source, List<string> log, bool later, params string[] dependencies) : base(source, dependencies)
        { this.log = log; this.later = later; }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Scenes, RegisterScenes);
            plan.OnPostRegister(BuiltInFlows.Scenes, PostSceneRegister);
        }

        private void RegisterScenes(DefinitionWriter<SceneDefinition> context) { log.Add(Source + "-register"); Context = context; }
        private void PostSceneRegister(DefinitionWriter<SceneDefinition> context)
        {
            log.Add(Source + "-post");
            var menu = context.Scenes.Get<Probe>(Menu);
            context.ReplaceHandler(menu, menu.Factory, () => new Probe(Source));
            menu.Extend(scene => new ProbeExtension(scene, Source));
            menu.Extend(scene =>
            {
                Check(scene.Mounted, "extension sees mounted display");
                scene.Extensions += (scene.Extensions.Length == 0 ? "" : ",") + Source;
            });
            if (later) return;
            context.Register(new SceneDefinition<Probe>(new ResourceId(Source, "scene", "failure"), () => Failed = new Probe("failure") { FailEnter = true }));
            var failingExtension = new SceneDefinition<Probe>(new ResourceId(Source, "scene", "extension_failure"),
                () => FailedExtension = new Probe("extension_failure"));
            failingExtension.Extend(scene => new ProbeExtension(scene, "first"));
            failingExtension.Extend(scene => new ProbeExtension(scene, "broken"));
            failingExtension.Extend(scene => new ProbeExtension(scene, "unreached"));
            context.Register(failingExtension);
        }
    }
    sealed class ProbeExtension : ISceneExtension, IUpdatable, ILateUpdatable
    {
        readonly Probe scene;
        readonly string name;
        internal ProbeExtension(Probe scene, string name) { this.scene = scene; this.name = name; }
        public void OnUpdate(double elapsedSeconds) => scene.FrameLog.Add("update:" + name);
        public void OnLateUpdate(double elapsedSeconds) => scene.FrameLog.Add("late:" + name);
        public void Mount()
        {
            scene.ExtensionLog.Add("+" + name);
            if (name == "broken") throw new InvalidOperationException("extension mount");
        }
        public void Unmount()
        {
            Check(scene.Mounted, "extension cleanup can still access mounted scene");
            if (scene.FailExtensionExit == name)
            {
                scene.ExtensionLog.Add("-" + name + "!");
                throw new InvalidOperationException("extension unmount");
            }
            scene.ExtensionLog.Add("-" + name);
        }
    }
    sealed class Probe : IScene, IUpdatable, IFixedUpdatable, ILateUpdatable
    {
        internal readonly string Name;
        internal string Extensions = "";
        internal readonly List<string> ExtensionLog = new List<string>();
        internal readonly List<string> FrameLog = new List<string>();
        internal Action UpdateAction;
        internal string FailExtensionExit;
        internal bool Mounted, FailEnter, FailExit;
        internal int Exits, Updates;
        internal double Elapsed, FrameSeconds;
        internal ItemRuntimeContext SawRuntime;
        internal Probe(string name) { Name = name; }
        public void Mount(ItemRuntimeContext runtime) { SawRuntime = runtime; Mounted = true; if (FailEnter) throw new Exception("enter"); }
        public void Unmount() { Mounted = false; Exits++; if (FailExit) throw new Exception("exit"); }
        public void OnUpdate(double elapsedSeconds) { FrameSeconds = elapsedSeconds; FrameLog.Add("update:scene"); UpdateAction?.Invoke(); }
        public void OnFixedUpdate(double elapsedSeconds) { Updates++; Elapsed += elapsedSeconds; }
        public void OnLateUpdate(double elapsedSeconds) => FrameLog.Add("late:scene");
    }
}
