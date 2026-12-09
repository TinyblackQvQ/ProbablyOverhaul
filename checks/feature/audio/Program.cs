using System;
using System.Collections.Generic;
using Orchard;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Scenes;

AssetChecks.Run(args);
using var events = new EventBus(error => throw error);
var registration = new ContentRegistration(new ItemRegistry(), events);
// Stand-in assets for the recording output; UnityAudioOutput requires a real Unity AudioClip.
var menu = new AudioCue(null, .8f);
var loading = new AudioCue(null);
var shop = new AudioCue(null);
var extension = new AudioExtension(loading);
registration.Load(new ContentMod[] { extension, new AudioBase() });
var catalog = registration.Results.Get(BuiltInFlows.Audio);
var output = new RecordingOutput();
using var system = new AudioSystem(catalog, output);
var runtime = new ItemRuntimeContext(events);
runtime.Set(system);
var background = runtime.Get<AudioSystem>().Channel<BackgroundChannel>();
Require(background is AudioExtension.CustomBackground, "registered replacement");
var menuHandle = background.Play(menu, play: Transition.Immediate);
var menuVoice = output.Last;
Require(menuVoice.Level == .8f, "original clip volume");
var delayed = background.Play(AudioExtension.Loading, prevEnd: Transition.Immediate,
    play: Transition.Wait(3) + Transition.Smooth(3));
Require(menuHandle.Finished && output.Last.StartsAt == 3 && !output.Last.Playing && !delayed.Finished, "immediate cut and deferred start");
void At(double time) { output.Time = time; system.Update(); }
At(2); Require(!output.Last.Playing, "stays silent through wait");
At(3); var loadingVoice = output.Last;
Require(loadingVoice.Cue == loading && loadingVoice.Level == 0, "starts from silence");
At(4.5); Require(loadingVoice.Level == .5f, "halfway through entrance");
At(6); Require(loadingVoice.Level == 1, "reaches full gain");

background.Play(shop, prevEnd: Transition.Smooth(2), play: Transition.Smooth(2));
var shopVoice = output.Last;
Require(!background.IsPlayingOtherThan(shop), "fading outgoing voice excluded from IsPlayingOtherThan");
Require(background.IsPlayingOtherThan(menu), "active shop voice differs from menu");
At(7); Require(loadingVoice.Level == .5f && shopVoice.Level == .5f, "overlapping fades share one time origin");
At(8); Require(loadingVoice.Released && shopVoice.Level == 1, "releases outgoing voice");
var overlay = background.Play(menu, prevEnd: Transition.None, play: Transition.Immediate);
Require(!shopVoice.Released, "None preserves previous voice");
Require(background.IsPlayingOtherThan(shop), "retained non-ending overlay detected by IsPlayingOtherThan");
overlay.Pause();
Require(!background.IsPlayingOtherThan(shop), "paused voice excluded from IsPlayingOtherThan");
overlay.Resume();
Require(background.IsPlayingOtherThan(shop), "resumed voice included in IsPlayingOtherThan");
background.Stop(Transition.Immediate);
Require(shopVoice.Released && overlay.Finished, "replace includes all retained voices");
Require(!background.IsPlayingOtherThan(shop), "stopped channel reports no other voice");

var count = output.Opened.Count;
using var host = new SceneHost(registration.Scenes, runtime);
var destination = ProbablyOverhaul.Shop.ShopSession.StoreScene;
host.BeginLoading(destination);
var pendingVoice = output.Last;
Require(extension.Pending != null && count + 1 == output.Opened.Count, "loading starts exactly one request from external mod");
using (system.Bind(new Dictionary<ResourceId, AudioCue> { [GameAudio.Shop] = shop }))
    host.Open(registration.Scenes.Get(destination));
At(12);
Require(extension.Pending.Finished && pendingVoice.Released && !pendingVoice.Playing && output.Last.Cue == shop, "arrival cancels scheduled loading clip");

var effects = system.Channel<EffectsChannel>();
var firstRing = effects.Play(menu);
var secondRing = effects.Play(menu);
var secondVoice = output.Last;
firstRing.Stop();
Require(!secondRing.Finished && !secondVoice.Released, "same cue, two owners");
secondRing.Pause(); At(13); Require(!secondRing.Finished && !secondVoice.Playing, "paused voice retained");
secondRing.Resume(); Require(secondVoice.Playing, "resumes the same instance");
secondVoice.Playing = false; At(14); Require(secondRing.Finished && secondVoice.Released, "natural end releases voice");
var stems = system.Channel<IStems>();
double beat = system.Time + 1;
var bass = stems.AddLayer(menu, beat);
var bassVoice = output.Last;
var treble = stems.AddLayer(shop, beat);
Require(bassVoice.StartsAt == output.Last.StartsAt && !bassVoice.Playing, "shared stem timestamp");
treble.Gain = .25f; At(15);
Require(!bass.Finished && output.Last.Level == .25f, "independent mod layered channel");
using (var scope = system.Bind(new Dictionary<ResourceId, AudioCue> { [AudioExtension.Loading] = shop, [GameAudio.Click] = menu }))
{
    Require(effects.Play(GameAudio.Click) != null, "active scene resource");
    effects.Play(AudioExtension.Loading);
    Require(output.Last.Cue == loading, "registered sound overrides imported resource");
}
Require(effects.Play(GameAudio.Click) == null, "closed scope no longer resolves cue");
Require(output.Opened.Exists(v => v.Cue == menu && !v.Released), "started sound survives source scope");
var pausedWait = effects.Play(menu, play: Transition.Wait(4));
At(16); pausedWait.Pause();
var original = output.Last;
At(30); Require(!pausedWait.Finished && original.Released, "suspend scheduled start");
pausedWait.Resume();
Require(output.Last.StartsAt == 33, "resume with remaining wait");
At(33);
int opened = output.Opened.Count;
for (int i = 0; i < 1000; i++) system.Update();
var timer = new System.Diagnostics.Stopwatch();
long before = GC.GetAllocatedBytesForCurrentThread();
timer.Start();
for (int i = 0; i < 100000; i++) system.Update();
timer.Stop();
long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
Require(output.Opened.Count == opened && bytes == 0, "stable playback repeated ticks");
Console.WriteLine($"100000 audio ticks, {output.Opened.FindAll(v => !v.Released).Count} live fake voices: {timer.Elapsed.TotalMilliseconds:F2} ms, {bytes} B.");
system.Dispose();
Require(bass.Finished && treble.Finished && output.Disposed && output.Opened.TrueForAll(v => v.Released), "process teardown");
Console.WriteLine("Audio passed: external contracts and override, timing, overlap, cancellation, scoped assets and lifetime (recording output).");

static void Require(bool result, string context) { if (!result) throw new Exception(context); }

sealed class AudioBase : ContentMod
{
    public AudioBase() : base("ps") { }
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        GameAudio.Configure(plan);
        plan.OnRegister(BuiltInFlows.Scenes, writer => writer.Register(new SceneDefinition<Arrival>(
            ProbablyOverhaul.Shop.ShopSession.StoreScene, () => new Arrival())));
    }
    private sealed class Arrival : IScene
    {
        public void Mount(ItemRuntimeContext runtime) => runtime.Get<AudioSystem>().Channel<BackgroundChannel>().Play(GameAudio.Shop);
        public void Unmount() { }
    }
}
sealed class RecordingOutput : IAudioOutput
{
    internal List<Voice> Opened = new();
    internal Voice Last => Opened[Opened.Count - 1];
    public double Time { get; set; }
    internal bool Disposed;
    public IAudioVoice Open(AudioCue cue) { var voice = new Voice(this, cue); Opened.Add(voice); return voice; }
    public void Dispose() => Disposed = true;
}
sealed class Voice : IAudioVoice
{
    internal readonly AudioCue Cue;
    internal float Level;
    internal bool Released;
    private readonly RecordingOutput output;
    internal double StartsAt;
    private bool running;
    internal Voice(RecordingOutput output, AudioCue cue) { this.output = output; Cue = cue; }
    public bool Playing { get => running && output.Time >= StartsAt; set => running = value; }
    public float Volume { set => Level = value; }
    public void Play(double? dspStart) { StartsAt = dspStart ?? output.Time; Playing = true; }
    public void Pause() => Playing = false;
    public void Resume() => Playing = true;
    public void Dispose()
    {
        if (Released) throw new InvalidOperationException("Double release");
        Released = true; Playing = false;
    }
}
