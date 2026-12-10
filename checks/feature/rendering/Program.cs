using ProbablyOverhaul.Gameplay;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Unity.Visuals;
using UnityEngine;

internal static class Program
{
    private static void Main(string[] args)
    {
        Check(typeof(ItemRenderBinding).GetConstructor(new[] { typeof(IGameItem), typeof(ItemRenderQueue),
            typeof(Func<IPrefixCompositor>) }) != null, "compiled mods can resolve the three-argument compositor constructor");
        if (args.Length != 1) throw new ArgumentException("Provide the local RAS animation PNG.");
        using var sheet = File.OpenRead(args[0]);
        Span<byte> header = stackalloc byte[24];
        sheet.ReadExactly(header);
        Check(header[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }), "PNG signature");
        int width = BinaryPrimitives.ReadInt32BigEndian(header[16..20]);
        int height = BinaryPrimitives.ReadInt32BigEndian(header[20..24]);
        Check(width == 8 * 64 && height == 8 * 48, "real RAS atlas dimensions");

        using var events = new EventBus(error => throw error);
        var registry = new ItemRegistry();
        var content = new ContentRegistration(registry, events);
        var baseMod = new BaseContent();
        var addon = new AnimationContent(baseMod, new RasClip(width, height));
        content.Load(new ContentMod[] { addon, baseMod });
        var factory = new ItemFactory(registry);
        using var first = factory.Create(RasRules.RasId);
        using var second = factory.Create(RasRules.RasId);
        var assets = first.Components.Get<IRenderAssets>();
        Check(ReferenceEquals(assets, second.Components.Get<IRenderAssets>()), "same definition shares render assets");
        Check(assets.Layers[0].Id == "body" && assets.Layers[1].Id == "overlay", "queue order follows list edits");
        Check(ReferenceEquals(assets.Layers[0].Content, addon.Clip), "Mod replaced body through SetContent(IRenderable)");
        baseMod.Visuals.Layer("body").SetContent(new StaticLayer());
        Check(ReferenceEquals(assets.Layers[0].Content, addon.Clip), "published queue is independent of subsequent builder edits");

        var layers = new[] { assets.Layers[0] };
        var explicitAssets = new ItemVisualBuilder.RenderAssets(layers);
        layers[0] = assets.Layers[1];
        Check(ReferenceEquals(explicitAssets.Layers[0], assets.Layers[0]), "direct render assets own the published layer sequence");

        var queue = new ItemRenderQueue();
        using var firstView = new ItemRenderBinding(first, queue);
        using var secondView = new ItemRenderBinding(second, queue);
        var firstPlayback = first.Components.Get<Playback>();
        var secondPlayback = second.Components.Get<Playback>();
        firstPlayback.Frame = 2;
        RenderLayerBinding body = firstView.Layer("body");
        RenderLayerBinding otherBody = secondView.Layer("body");
        var normal = new Observer();
        var preview = new Observer();
        body.Changed += normal.Apply;
        body.Changed += preview.Apply;
        firstView.Flush();
        secondView.Flush();
        Check(body.Current.Uv.x == 2f / 8 && otherBody.Current.Uv.x == 0, "independent phases with the same atlas");
        Check(normal.Updates == 1 && preview.Updates == 1 && normal.Frame.Equals(preview.Frame), "one sampled frame shared by both consumers");

        addon.Clip.RequestRedraw(body);
        body.RequestRedraw();
        firstView.Flush();
        Check(addon.Clip.Resolves == 3 && normal.Updates == 1, "requests merge and unchanged frame is retained");
        firstPlayback.Frame = 4;
        firstPlayback.Frame = 3;
        firstView.Flush();
        Check(normal.Updates == 2 && normal.Frame.x == 3f / 8 && normal.Frame.Equals(preview.Frame), "new frame reaches the ordinary and preview consumers");
        Check(addon.Clip.Resolves == 4 && baseMod.Badge.Resolves == 3 && baseMod.Overlay.Resolves == 2 && otherBody.Current.Uv.x == 0,
            "state changes update only both linked layers of this item once per batch");
        try
        {
            addon.Clip.RequestRedraw(firstView.Layer("overlay"));
            throw new InvalidOperationException("An unrelated renderable requested the overlay.");
        }
        catch (ArgumentException) { }
        first.Destroy();
        Check(firstPlayback.ListenerCount == 0, "binding unsubscribes both layers on destruction");
        firstPlayback.Frame = 5;
        body.RequestRedraw();
        firstView.Flush();
        Check(addon.Clip.Resolves == 4, "destroyed item no longer resolves layers");
        CheckWaterContainerLayers();
        CheckRenderStateLifecycle(secondView, queue, secondPlayback, events);
        CheckPrefixInvalidation(false);
        CheckPrefixInvalidation(true);
        var source = new RenderLayerContent(null, new Rect(-0.25f, 0, 1, 1), uv: new Rect(0.125f, 0.125f, 0.5f, 0.5f));
        Check(source.GetUvForBounds(new Rect(-0.5f, 0, 1.5f, 1)).Equals(new Rect(0, 0.125f, 0.75f, 0.5f)),
            "expanded output samples in item coordinates even when the source occupies only part of the texture");
        Console.WriteLine("Rendering checks passed with the RAS atlas metadata. Unity drawing and GPU costs were not exercised.");
    }

    private sealed class LiquidFrames : ISpriteLayerSource
    {
        internal readonly List<string> Names = new();
        public void Prepare(ResourceId id) { }
        public RenderLayerContent GetLayer(ResourceId id)
        {
            const string atlas = "Items/water_container4/";
            Check(id.Source == ResourceId.VanillaSource && id.Kind == "sprite" && id.Id.StartsWith(atlas), "jug atlas");
            Names.Add(id.Id.Substring(atlas.Length));
            return new RenderLayerContent(null, uv:new Rect(Names.Count,0,1,1));
        }
    }

    private static void CheckWaterContainerLayers()
    {
        using var events = new EventBus(error => throw error);
        var registry = new ItemRegistry();
        var content = new ContentRegistration(registry,events);
        var frames = new LiquidFrames();
        content.Load(new ContentMod[] { new BaseGameContent(liquidSprites:frames) });
        using var jug = new ItemFactory(registry).Create(ResourceId.Parse("ps::item/water_jug"));
        var source = jug.Get<ILiquidContainer>();
        var water = content.Chemicals.Get(ResourceId.Parse("ps::chemical/water"));
        using var display = new ItemRenderBinding(jug,new ItemRenderQueue());
        var fill = display.Layer("liquid");
        var reflection = display.Layer("reflection");
        var cursor = new Observer();
        var inventory = new Observer();
        fill.Changed += cursor.Apply;
        fill.Changed += inventory.Apply;
        source.SetAmount(water,6000000);
        display.Flush();
        Check(string.Join(" ",frames.Names)=="xl_blue_100 xl_hl_100", "full bottle and reflection");
        source.SetAmount(water,3000000);
        display.Flush();
        Check(string.Join(" ",frames.Names)=="xl_blue_100 xl_hl_100 xl_blue_50 xl_hl_50" && cursor.Frame.Equals(inventory.Frame), "same half-full sprite for inventory and drag preview");
        source.SetAmount(water,0);
        display.Flush();
        Check(fill.Current.Uv.width==0 && reflection.Current.Uv.width==0, "empty bottle removes both layers");
        source.SetAmount(water,3000000);
        display.Flush();
        Check(frames.Names.Count==4 && cursor.Updates==4 && inventory.Updates==4,"shared bottle artwork survives refills");
        Console.WriteLine("Water jug fill/shine: full, half, empty, refill passed (4 atlas reads).");
    }

    private static void Check(bool result, string name)
    {
        if (!result) throw new InvalidOperationException(name);
    }

    private static void CheckPrefixInvalidation(bool useSecondEffect)
    {
        var log = new List<string>();
        using var events = new EventBus(error => throw error);
        var registry = new ItemRegistry();
        var content = new ContentRegistration(registry, events);
        var sample = new PrefixContent(log, useSecondEffect);
        content.Load(new ContentMod[] { sample });
        using var item = new ItemFactory(registry).Create(sample.Id);
        using var binding = new ItemRenderBinding(item, new ItemRenderQueue(), () => new PrefixProbe(log));
        var firstVisible = typeof(ItemRenderBinding).GetProperty("FirstVisibleLayer", BindingFlags.Instance | BindingFlags.NonPublic);
        Check(binding.Layers[(int)firstVisible.GetValue(binding)].Id == (useSecondEffect ? "X" : "W"),
            "only the last effect and its suffix are presented");
        var output = binding.Layer(useSecondEffect ? "X" : "W");
        int updates = 0;
        output.Changed += _ => updates++;

        binding.Flush();
        Check(string.Join(" ", log) == (useSecondEffect ? "A B C D compose123 W compose45 X" : "A B C D compose123 W"),
            "initial composition uses preceding layers in queue order");
        var initialBounds = new Rect(-0.125f, 0, useSecondEffect ? 1.625f : 1.125f, 1.25f);
        Check(output.Current.Bounds.Equals(initialBounds), "an effect inherits the union of its input layer bounds");
        log.Clear();

        binding.Layer("B").RequestRedraw();
        binding.Layer("B").RequestRedraw();
        binding.Layer("W").RequestRedraw();
        binding.Flush();
        Check(string.Join(" ", log) == (useSecondEffect ? "B compose123 W compose45 X" : "B compose123 W"),
            "upstream and explicit effect requests merge even if the texture reference was reused");
        log.Clear();

        binding.Layer("D").RequestRedraw();
        binding.Flush();
        Check(string.Join(" ", log) == (useSecondEffect ? "D compose45 X" : "D"), "suffix keeps the earlier prefix cached");
        log.Clear();

        sample.EffectState.Frame = 1;
        binding.Flush();
        Check(string.Join(" ", log) == (useSecondEffect ? "W compose45 X" : "W"), "effect parameter update reuses its input texture");
        var expandedBounds = new Rect(-0.25f, -0.125f, useSecondEffect ? 1.75f : 1.375f, 1.5f);
        Check(output.Current.Bounds.Equals(expandedBounds) && updates == 2,
            "asymmetric bounds alone update the view and flow through the next effect");
        log.Clear();

        sample.EffectState.Frame = 0;
        binding.Flush();
        Check(output.Current.Bounds.Equals(initialBounds) && updates == 3,
            "shrinking the effect restores the bounds of its current input");
        log.Clear();

        binding.Dispose();
        Check(string.Join(" ", log) == (useSecondEffect ? "dispose dispose" : "dispose"), "binding releases every prefix texture");
        log.Clear();

        var baseQueue = new ItemRenderQueue();
        int baseReads = 0;
        using var baseBinding = new ItemRenderBinding(item, baseQueue, () => new PrefixProbe(log),
            () => { baseReads++; return new RenderLayerContent(null, new Rect(0, 0, 1, 1), uv: new Rect(9, 0, 1, 1)); });
        var activate = typeof(ItemRenderBinding).GetMethod("ActivateView", BindingFlags.Instance | BindingFlags.NonPublic);
        var deactivate = typeof(ItemRenderBinding).GetMethod("DeactivateView", BindingFlags.Instance | BindingFlags.NonPublic);
        activate.Invoke(baseBinding, null);
        baseQueue.Flush();
        int before = baseReads;
        log.Clear();
        baseBinding.RequestBaseRedraw();
        baseQueue.Flush();
        Check(baseReads == before + 1 && string.Join(" ", log) == (useSecondEffect ? "compose9123 W compose45 X" : "compose9123 W"),
            "base redraw schedules the queue even when no individual layer is pending");
        deactivate.Invoke(baseBinding, null);
    }

    private sealed class PrefixContent : ContentMod
    {
        private readonly List<string> log;
        private readonly bool useSecondEffect;
        internal ResourceId Id { get; } = new ResourceId("ps", "item", "prefix_probe");
        internal Playback EffectState { get; } = new Playback();

        internal PrefixContent(List<string> log, bool useSecondEffect) : base("ps")
        { this.log = log; this.useSecondEffect = useSecondEffect; }

        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Items, RegisterItems);
        }

        private void RegisterItems(ItemWriter context)
        {
            var visuals = new ItemVisualBuilder();
            visuals.AddLayer("A", new LoggedLayer(log, "A", 1, new Rect(0, 0, 1, 1)));
            visuals.AddLayer("B", new LoggedLayer(log, "B", 2, new Rect(-0.125f, 0.25f, 0.75f, 1)));
            visuals.AddLayer("C", new LoggedLayer(log, "C", 3));
            visuals.AddLayer("W", new LoggedEffect(log, "W", 4, EffectState));
            visuals.Layer("W").BindState(_ => EffectState);
            visuals.AddLayer("D", new LoggedLayer(log, "D", 5, new Rect(1, 0.25f, 0.5f, 0.5f)));
            if (useSecondEffect) visuals.AddLayer("X", new LoggedEffect(log, "X", 6));
            var assets = visuals.Build();
            context.Register(new ItemDefinition(Id, ShapeGrid.SingleCell, builder => builder.Add<IRenderAssets>(assets)));
        }
    }

    private sealed class PrefixProbe : IPrefixCompositor
    {
        internal static readonly Rect ValidUv = new Rect(0, 0, 0.5f, 0.75f);
        private readonly List<string> log;
        internal PrefixProbe(List<string> log) => this.log = log;
        public RenderLayerContent Compose(IReadOnlyList<RenderLayerContent> layers, Rect bounds)
        {
            string input = "compose";
            foreach (var layer in layers) input += (int)layer.Uv.x;
            log.Add(input);
            // The offline check observes ordering and invalidation without allocating native Unity textures.
            return new RenderLayerContent(null, bounds, uv: ValidUv);
        }
        public void Dispose() => log.Add("dispose");
    }

    private sealed class LoggedLayer : IRenderable
    {
        private readonly List<string> log;
        private readonly string name;
        private readonly int value;
        private readonly Rect? bounds;
        internal LoggedLayer(List<string> log, string name, int value, Rect? bounds = null)
        {
            this.log = log;
            this.name = name;
            this.value = value;
            this.bounds = bounds;
        }
        public RenderLayerContent Resolve(IGameItem item, IRenderState state)
        {
            log.Add(name);
            var uv = new Rect(value, 0, 1, 1);
            return bounds is Rect draw ? new RenderLayerContent(null, draw, uv: uv) : new RenderLayerContent(null, uv: uv);
        }
    }

    private sealed class LoggedEffect : IWithPrevTexture
    {
        private readonly LoggedLayer result;
        private readonly IRenderState expectedState;
        internal LoggedEffect(List<string> log, string name, int value, IRenderState expectedState = null)
        {
            result = new LoggedLayer(log, name, value);
            this.expectedState = expectedState;
        }
        public RenderLayerContent Resolve(IGameItem item, IRenderState state) => throw new InvalidOperationException("Missing prefix input.");
        public RenderLayerContent Resolve(IGameItem item, IRenderState state, RenderLayerContent prefix)
        {
            Check(ReferenceEquals(state, expectedState), "prefix effect receives the state selected for its layer");
            Check(prefix.Bounds.HasValue && prefix.Uv.Equals(PrefixProbe.ValidUv), "prefix carries its bounds and valid UV");
            var output = result.Resolve(item, state);
            if (state is not Playback playback || playback.Frame == 0) return output;
            var input = prefix.Bounds.Value;
            var bounds = Rect.MinMaxRect(input.xMin - 0.125f, input.yMin - 0.125f, input.xMax + 0.125f, input.yMax + 0.125f);
            return new RenderLayerContent(output.Texture, bounds, output.Material, output.Uv);
        }
    }

    private static void CheckRenderStateLifecycle(ItemRenderBinding binding, ItemRenderQueue queue, Playback playback, IEventBus events)
    {
        var phase = new PlaybackProbe();
        using var registration = binding.RegisterState(phase);
        queue.OnUpdate(0.016);
        queue.OnFixedUpdate(0.02);
        Check(phase.Frames == 0 && phase.FixedSteps == 0, "hidden bindings do not tick");

        // Exercise the callbacks used by Unity without constructing native GameObjects in the offline check.
        var activate = typeof(ItemRenderBinding).GetMethod("ActivateView", BindingFlags.Instance | BindingFlags.NonPublic);
        var deactivate = typeof(ItemRenderBinding).GetMethod("DeactivateView", BindingFlags.Instance | BindingFlags.NonPublic);
        activate.Invoke(binding, null);
        activate.Invoke(binding, null);
        var runtime = new ItemRuntimeContext(events, 50);
        using var host = new ProbablyOverhaul.Scenes.SceneHost(new ProbablyOverhaul.Scenes.SceneRegistry(), runtime);
        runtime.Loop.Bind(host, queue);
        runtime.Loop.Update(.02, .016, true);
        Check(phase.Frames == 1 && phase.FixedSteps == 1, "two views drive the same state once per phase");
        Check(playback.Updates == 1, "one component drives both linked layers once per update");
        runtime.Loop.LateUpdate(.016);
        var standalone = binding.Layer("standalone");
        Check(standalone.Current.Uv.x == 1 && standalone.Current.Uv.y == 1,
            "a state outside the item component collection receives both update phases and drives its layer");
        deactivate.Invoke(binding, null);
        queue.OnUpdate(0.016);
        Check(phase.Frames == 2, "remaining view keeps the state active");
        deactivate.Invoke(binding, null);
        queue.OnUpdate(0.016);
        Check(phase.Frames == 2, "last view stops frame dispatch");
        try { deactivate.Invoke(binding, null); throw new Exception("unpaired deactivate was accepted"); }
        catch (TargetInvocationException error) when (error.InnerException is InvalidOperationException) { }

        activate.Invoke(binding, null);
        phase.OnFrame = registration.Dispose;
        queue.OnUpdate(0.016);
        queue.OnUpdate(0.016);
        queue.OnFixedUpdate(0.02);
        Check(phase.Frames == 3 && phase.FixedSteps == 1, "a state can unregister during its frame callback");
        deactivate.Invoke(binding, null);

        RejectWorker(() => binding.Layer("body").RequestRedraw());
        RejectWorker(queue.Flush);
        RejectWorker(binding.Flush);
    }

    private static void RejectWorker(Action action) => Task.Run(() =>
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Worker render operation was accepted.");
    }).GetAwaiter().GetResult();

    private sealed class PlaybackProbe : IRenderState, IUpdatable, IFixedUpdatable
    {
        public event Action Changed;
        public int Frames, FixedSteps;
        public Action OnFrame;
        public void OnUpdate(double elapsedSeconds) { Frames++; Changed?.Invoke(); OnFrame?.Invoke(); }
        public void OnFixedUpdate(double elapsedSeconds) { FixedSteps++; Changed?.Invoke(); }
    }

    private sealed class BaseContent : ContentMod
    {
        public ItemVisualBuilder Visuals { get; } = new ItemVisualBuilder();
        public StaticLayer Overlay { get; } = new StaticLayer();
        public BadgeLayer Badge { get; } = new BadgeLayer();
        public BaseContent() : base("ps") { }

        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Categories, RegisterCategories);
            plan.OnRegister(BuiltInFlows.Items, RegisterItems);
        }

        private void RegisterCategories(CategoryWriter context)
        {
            foreach (string name in new[] { "power_source", "water_filter", "feed_dispenser", "auto_butcher",
                     "container", "fish", "fish_group", "food" }) context.RegisterCategory(name);
        }

        private void RegisterItems(ItemWriter context)
        {
            context.Register(RasRules.CreateRas(ShapeGrid.Rectangle(2, 2)));
            Visuals.AddLayer("body", new StaticLayer());
        }
    }

    private sealed class AnimationContent : ContentMod
    {
        private readonly BaseContent baseMod;
        public RasClip Clip { get; }
        public AnimationContent(BaseContent baseMod, RasClip clip) : base("ras_visuals")
        { this.baseMod = baseMod; Clip = clip; }

        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnPostRegister(BuiltInFlows.Items, PostItemRegister);
        }

        private void PostItemRegister(ItemWriter context)
        {
            var visual = baseMod.Visuals;
            visual.InsertLayer(0, "overlay", baseMod.Overlay);
            visual.MoveLayer("body", 0);
            visual.Layer("body").SetContent(Clip);
            visual.Layer("body").BindState(Clip.SelectState);
            visual.AddLayer("badge", baseMod.Badge);
            visual.Layer("badge").BindState(Clip.SelectState);
            visual.AddLayer("standalone", new StandaloneLayer());
            visual.Layer("standalone").BindState(_ => new PlaybackProbe());
            var assets = visual.Build();
            context.Items.Get(RasRules.RasId).Extend(builder =>
            {
                builder.Add<IRenderAssets>(assets);
                builder.Add<Playback>(new Playback());
            });
        }
    }

    private sealed class Playback : IItemComponent, IRenderState, IUpdatable
    {
        private int frame;
        public event Action Changed;
        public int Updates { get; private set; }
        public int ListenerCount => Changed?.GetInvocationList().Length ?? 0;
        public int Frame
        {
            get => frame;
            set
            {
                if (frame == value) return;
                frame = value;
                Changed?.Invoke();
            }
        }
        public void OnUpdate(double elapsedSeconds) => Updates++;
    }

    private sealed class StaticLayer : IRenderable
    {
        public int Resolves;
        public RenderLayerContent Resolve(IGameItem item, IRenderState state) { Resolves++; return default; }
    }

    private sealed class BadgeLayer : IRenderable
    {
        public int Resolves;
        public RenderLayerContent Resolve(IGameItem item, IRenderState state)
        {
            Resolves++;
            return new RenderLayerContent(null, uv: new Rect(((Playback)state).Frame, 0, 1, 1));
        }
    }

    private sealed class StandaloneLayer : IRenderable
    {
        public RenderLayerContent Resolve(IGameItem item, IRenderState state)
        {
            var playback = (PlaybackProbe)state;
            return new RenderLayerContent(null, uv: new Rect(playback.Frames, playback.FixedSteps, 1, 1));
        }
    }

    private sealed class RasClip : IRenderable
    {
        private readonly int width, height;
        public int Resolves;
        public RasClip(int width, int height) { this.width = width; this.height = height; }

        public IRenderState SelectState(IGameItem item) => item.Components.Get<Playback>();

        public RenderLayerContent Resolve(IGameItem item, IRenderState state)
        {
            Resolves++;
            int frame = ((Playback)state).Frame;
            int row = frame / 8;
            int column = frame % 8;
            return new RenderLayerContent(null, uv: new Rect(column * 64f / width, 1 - (row + 1) * 48f / height,
                64f / width, 48f / height));
        }
    }

    private sealed class Observer
    {
        public int Updates;
        public Rect Frame;
        public void Apply(RenderLayerContent content) { Updates++; Frame = content.Uv; }
    }
}
