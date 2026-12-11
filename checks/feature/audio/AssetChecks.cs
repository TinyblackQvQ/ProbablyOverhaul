using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

internal static class AssetChecks
{
    private static readonly ResourceId Icon = ResourceId.Parse("ps::sprite/Items/example/icon");
    private static readonly ResourceId ConventionSprite = ResourceId.Parse("example::sprite/crates/mini");
    private static readonly ResourceId ConventionTexture = ResourceId.Parse("example::texture/panels/bench");
    private static readonly ResourceId IconAlias = ResourceId.Parse("example::sprite/Items/example/alias1");
    private static readonly ResourceId IconChainedAlias = ResourceId.Parse("example::sprite/Items/example/alias2");
    private static readonly ResourceId Paper = ResourceId.Parse("example::texture/Paper/note");
    private static readonly ResourceId Tone = ResourceId.Parse("example::sound/tone");
    private static readonly ResourceId Data = ResourceId.Parse("ps::data/tables/example");
    private static readonly ResourceId DataAlias = ResourceId.Parse("example::data/tables/alias");
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    internal static void Run(string[] args)
    {
        var warnings = new List<string>();
        var owners = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ResourceId.VanillaSource] = InstalledGameContent.ModId,
            ["orchard"] = "Author.Orchard"
        };
        VanillaModIds.BindInstalled(new[] { "ExampleMod", "Pairs", "pairs", "ps", "ProbablyStolen", "OldOnly", "bad/key", "Orchard", "Author.Orchard" },
            new[] { "examplemod", "pairs", "orchard", ResourceId.VanillaSource }, owners, warnings.Add);
        Check(owners.Count == 3 && owners["examplemod"] == "ExampleMod" &&
            owners["orchard"] == "Author.Orchard" && owners[ResourceId.VanillaSource] == InstalledGameContent.ModId,
            "only registered PO sources resolve and explicit package owners take precedence");
        Check(!owners.ContainsKey("pairs") && warnings.Count == 1, "ambiguous package names are reported and skipped");
        VerifyPackageTextImport();
        using var events = new EventBus(e => throw e);
        var host = new Host();
        using var assets = new AssetCatalog(host);
        var registration = new ContentRegistration(new ItemRegistry(), events, assets);
        registration.BeginLoad(new ContentMod[] { new Mod(true), new Mod(false) });
        Check(host.Started.Wait(5000) && !registration.TryPublish() && registration.Phase == ContentPhase.PreparingAssets, "visual reads hold publication without blocking the main thread");
        host.Release.Set();
        Check(SpinWait.SpinUntil(registration.TryPublish, 5000), "ready assets publish");
        Check(ReferenceEquals(assets.Resolve(Icon), host.Uploaded[Icon]) &&
            ReferenceEquals(assets.Resolve(IconAlias), host.Uploaded[Icon]) &&
            ReferenceEquals(assets.Resolve(IconChainedAlias), host.Uploaded[Icon]) &&
            host.Uploaded.Count == 4 && host.LookupCount == 0 &&
            assets.TryGetSource(Icon, out var iconSource) && iconSource == "example" &&
            assets.TryGetSource(IconAlias, out var aliasSource) && aliasSource == "example" &&
            assets.TryGetAliasTarget(IconChainedAlias, out var aliasTarget) && aliasTarget.Equals(IconAlias) &&
            host.Paths.OrderBy(s => s).SequenceEqual(new[] { "example/assets/drawable/crates/mini.png", "example/assets/drawable/panels/bench.png", "example/override.png", "example/paper.png" }), "winning file uses contributor's directory, convention drawables derive assets/drawable/<id>.png, aliases reuse upload, and precedes native lookup");
        Check(registration.Conflicts.Any(c => c.TargetId.Equals(Icon) && c.WinningSource == "example"), "override reported");
        using (var table = new StreamReader(assets.OpenRead(Data)))
            Check(table.ReadToEnd() == "example/overrides/table.tsv" &&
                registration.Conflicts.Any(c => c.TargetId.Equals(Data) && c.WinningSource == "example"),
                "a data reader resolves the winning contributor by resource ID alone");
        using (var aliasedTable = new StreamReader(assets.OpenRead(DataAlias)))
            Check(aliasedTable.ReadToEnd() == "example/overrides/table.tsv", "aliased data ID opens canonical data file");
        var native = ResourceId.Parse("ps::sprite/Items/other");
        Check(ReferenceEquals(assets.Resolve(native), assets.Resolve(native)) && host.LookupCount == 1, "native lookup cached on first use");
        var output = new RecordingOutput();
        using var system = new AudioSystem(registration.Results.Get(BuiltInFlows.Audio), output);
        var channel = system.Channel<EffectsChannel>();
        var first = channel.Play(Tone);
        var paused = channel.Play(Tone);
        var active = channel.Play(Tone);
        first.Dispose(); paused.Gain = .25f; paused.Pause(); active.Gain = .5f;
        Check(output.Opened.Count == 0 && first.Finished && !paused.Finished && host.Pending.Pending, "requests precede decode");
        host.Pending.Complete(new AudioCue(null, .8f));
        system.Update();
        Check(output.Opened.Count == 1 && output.Last.Level == .4f, "only live unpaused request starts with its gain");
        paused.Resume();
        Check(output.Opened.Count == 2 && output.Last.Level == .2f, "paused request resumes at current gain");
        var failure = new DeferredSound();
        var bad = channel.Play(AudioCue.FromDeferred(failure));
        var cancelled = channel.Play(AudioCue.FromDeferred(failure));
        failure.Fail(); system.Update();
        Check(bad.Finished && cancelled.Finished && !paused.Finished, "failed asset retires only its requests");
        var replacedSound = new DeferredSound();
        var music = system.Channel<BackgroundChannel>();
        var replaced = music.Play(AudioCue.FromDeferred(replacedSound));
        music.Play(new AudioCue(null), prevEnd: Transition.Immediate);
        int opened = output.Opened.Count;
        replacedSound.Complete(new AudioCue(null)); system.Update();
        Check(replaced.Finished && output.Opened.Count == opened, "replaced pending music stays silent");
        var abandoned = channel.Play(AudioCue.FromDeferred(new DeferredSound()));
        system.Dispose(); assets.Dispose();
        Check(abandoned.Finished && host.Disposed, "unload cancels pending requests and releases assets");

        var broken = new Host { RejectUpload = true };
        broken.Release.Set();
        var badBatch = new ContentRegistration(new ItemRegistry(), events, new AssetCatalog(broken));
        try { badBatch.Load(new[] { new Mod(false) }); throw new Exception("Broken image was published."); }
        catch (InvalidOperationException error) when (error.Message.Contains(Icon.FullId)) { }
        Check(badBatch.Phase == ContentPhase.Failed && broken.Disposed, "failed image aborts publication and releases staged assets");

        foreach (var (name, decoder) in new (string Name, AudioDecoder Decoder)[] { ("tone.ogg", LocalAudio.Vorbis), ("tone.mp3", LocalAudio.Mpeg) })
        {
            Func<Stream> open = () => File.OpenRead(Path.Combine("checks/feature/audio/fixtures", name));
            var clip = LocalAudio.Prepare(open, decoder, AudioLoadMode.Auto, default);
            Check(!clip.Streaming && clip.SampleRate == 44100 && clip.Samples.Length > 10000 && clip.Samples.Any(v => Math.Abs(v) > .05f), "decode actual " + name);
            var force = LocalAudio.Prepare(open, decoder, AudioLoadMode.RuntimeDecode, default);
            Check(force.Streaming && force.Samples == null, "explicit streaming overrides short asset default");
        }
        CheckWave();
        if (args.Length != 0) CheckLong(args[0]);
        Console.WriteLine("Assets passed: publication, override, namespace conflicts, pending playback, decode failure and unload.");
    }
    private static void CheckWave()
    {
        using var bytes = new MemoryStream();
        using (var writer = new BinaryWriter(bytes, System.Text.Encoding.ASCII, true))
        {
            writer.Write(0x46464952); writer.Write(42); writer.Write(0x45564157);
            writer.Write(0x20746d66); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
            writer.Write(8000); writer.Write(16000); writer.Write((short)2); writer.Write((short)16);
            writer.Write(0x61746164); writer.Write(6); writer.Write(short.MinValue); writer.Write((short)0); writer.Write((short)16384);
        }
        byte[] wave = bytes.ToArray();
        var pcm = LocalAudio.Prepare(() => new MemoryStream(wave), LocalAudio.Wave, AudioLoadMode.Auto, default);
        Check(pcm.Frames == 3 && pcm.Samples.SequenceEqual(new[] { -1f, 0f, .5f }), "PCM WAV preserves signed samples");
        var cancellation = new CancellationToken(true);
        try { LocalAudio.Prepare(() => new MemoryStream(wave), LocalAudio.Wave, AudioLoadMode.Predecode, cancellation); }
        catch (OperationCanceledException) { return; }
        throw new Exception("Cancelled decode ran to completion.");
    }
    private static void CheckLong(string path)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        long before = GC.GetAllocatedBytesForCurrentThread();
        var clip = LocalAudio.Prepare(() => File.OpenRead(path), LocalAudio.Vorbis, AudioLoadMode.Auto, default);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(clip.Streaming && clip.Samples == null && clip.Frames == 660 * 44100 && allocated < 4 * 1024 * 1024, "long track leaves its PCM on disk");
        using var left = new StreamedPcm(clip);
        using var right = new StreamedPcm(clip);
        Check(SpinWait.SpinUntil(() => left.Pump() && right.Pump(), 5000), "independent cursors prime");
        var a = new float[2048]; var b = new float[2048];
        left.Read(a); right.Read(b);
        Check(a.SequenceEqual(b) && a.Any(x => Math.Abs(x) > .05f), "same first frames for concurrent voices");
        left.Seek(clip.Frames - 2048);
        Check(SpinWait.SpinUntil(left.Pump, 5000), "seek close to end");
        left.Read(a);
        Check(a.Any(x => Math.Abs(x) > .05f), "tail of track decodes");
        Console.WriteLine($"11-min Ogg: {new FileInfo(path).Length} encoded bytes; {(long)clip.Frames * clip.Channels * 4} potential PCM bytes; {allocated} B allocated probing; {StreamedPcm.BufferFrames} ring frames per voice; metadata/two cursors/seek {clock.Elapsed.TotalMilliseconds:F1} ms offline.");
    }

    private static void VerifyPackageTextImport()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "po-i18n-check-" + Guid.NewGuid().ToString("N"));
        try
        {
            string baseDir = Path.Combine(tempRoot, "assets", "i18n");
            string buildDir = Path.Combine(tempRoot, "builds", "rev", "assets", "i18n");
            Directory.CreateDirectory(baseDir);
            Directory.CreateDirectory(buildDir);
            var utf8Bom = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            File.WriteAllText(Path.Combine(baseDir, "zh-CN.csv"),
                "item/bar:name,\"能量棒，\"\"强化\"\"\\n二代\"\nExampleMod::item/bar:desc,来自 assets/i18n\nitem/bar:build,基础版本\n",
                utf8Bom);
            File.WriteAllText(Path.Combine(buildDir, "zh-CN.csv"),
                "item/bar:build,构建覆盖版本\n",
                System.Text.Encoding.UTF8);
            File.WriteAllText(Path.Combine(baseDir, "pt_BR.csv"),
                "item/bar:name,Barra\n",
                System.Text.Encoding.UTF8);

            using var i18n = new ProbablyOverhaul.I18n.I18n();
            var catalog = i18n.ForSource("examplemod");
            catalog.Register("zh-CN", new Dictionary<string, string>
            {
                ["item/bar:legacy"] = "旧目录保留项",
                ["item/bar:desc"] = "旧目录待覆盖项"
            });

            VanillaModIds.ImportPackageTextFiles(tempRoot, "builds/rev", "ExampleMod", catalog);
            Check(i18n.SetLocale("zh-CN"), "switch to zh-CN");
            Check(catalog.Get("item/bar:legacy") == "旧目录保留项", "non-colliding legacy localization entry preserved");
            Check(catalog.Get("item/bar:name") == "能量棒，\"强化\"\n二代", "CSV parses BOM, quotes, commas, and newline escape");
            Check(catalog.Get("item/bar:desc") == "来自 assets/i18n", "assets/i18n overrides colliding legacy localization and strips manifest prefix");
            Check(catalog.Get("item/bar:build") == "构建覆盖版本", "ActiveBuild assets/i18n overrides root assets/i18n");
            Check(i18n.SetLocale("pt-BR") && catalog.Get("item/bar:name") == "Barra", "locale stem normalized on import");

            bool rejectedTraversal = false;
            try { VanillaModIds.ImportPackageTextFiles(tempRoot, "../escape", "ExampleMod", catalog); }
            catch (ArgumentException) { rejectedTraversal = true; }
            Check(rejectedTraversal, "activeBuild folder traversal rejected");
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    private sealed class Mod : ContentMod
    {
        private readonly bool extension;
        internal Mod(bool extension) : base(extension ? "example" : "ps") => this.extension = extension;
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Assets, writer => {
                writer.RegisterFile(Data, extension ? "overrides/table.tsv" : "tables/original.tsv");
                writer.RegisterSprite(Icon, extension ? "override.png" : "original.png");
                if (extension)
                {
                    writer.RegisterTexture(Paper, "paper.png");
                    writer.RegisterSprite(ConventionSprite);
                    writer.RegisterTexture(ConventionTexture);
                    writer.RegisterAlias(IconAlias, Icon);
                    writer.RegisterAlias(IconChainedAlias, IconAlias);
                    writer.RegisterAlias(DataAlias, Data);
                    Check(writer.TryGetSource(Icon, out var owner) && owner == "example" && writer.IsRegistered(IconAlias),
                        "asset writer exposes active registration owner and alias presence");
                }
            });
            if (!extension) GameAudio.Configure(plan);
            else plan.OnRegister(BuiltInFlows.Audio, writer => writer.RegisterSound(Tone, "tone.wav"));
        }
    }
    private sealed class Host : IAssetHost
    {
        internal readonly List<string> Paths = new();
        internal readonly Dictionary<ResourceId, object> Uploaded = new();
        internal readonly CountdownEvent Started = new(4);
        internal readonly ManualResetEventSlim Release = new();
        internal int LookupCount;
        internal bool Disposed, RejectUpload;
        internal DeferredSound Pending;
        private readonly int main = Environment.CurrentManagedThreadId;
        public Func<Stream> OpenRead(string source, string path)
        {
            if (path.EndsWith(".tsv", StringComparison.Ordinal))
                return () => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(source + "/" + path));
            Paths.Add(source + "/" + path);
            return () => {
                Check(Environment.CurrentManagedThreadId != main, "read on worker");
                Started.Signal(); if (!Release.Wait(5000)) throw new TimeoutException();
                return new MemoryStream(new byte[] { 1 });
            };
        }
        public object Upload(ResourceId id, byte[] bytes)
        {
            Check(Environment.CurrentManagedThreadId == main, "upload on publishing thread");
            if (RejectUpload) throw new InvalidDataException("bad pixels");
            return Uploaded[id] = new object();
        }
        public object FindGraphic(ResourceId id) { LookupCount++; return new object(); }
        public AudioCue FindSound(ResourceId id) => null;
        public void BeginSound(string source, string path, DeferredSound sound, AssetCatalog assets, AudioDecoder decode, AudioLoadMode mode) => Pending = sound;
        public void UpdateSounds() { }
        public void Dispose() { Disposed = true; Release.Set(); }
    }
}
