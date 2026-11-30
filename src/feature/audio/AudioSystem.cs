using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Audio;

public interface IAudioChannel : IComponent { }

/// <summary>Process-owned on the Unity main thread. Each registered contract is assembled once per host.</summary>
public sealed class AudioSystem : IComponent, IComponentHost, IDisposable
{
    private readonly int mainThread = Environment.CurrentManagedThreadId;
    private ComponentHost channels = new();
    private readonly AudioCatalog catalog;
    private readonly IAudioOutput output;
    private readonly Action<Exception> report;
    internal void Report(Exception error) => report?.Invoke(error);
    private readonly List<AudioChannel> active = new();
    private readonly List<IDisposable> owned = new();
    private readonly List<CueBindings> bindings = new();
    public double Time
    {
        get
        {
            RequireMainThread();
            if (channels == null) throw new ObjectDisposedException(nameof(AudioSystem));
            return output.Time;
        }
    }
    internal void RequireMainThread()
    {
        if (mainThread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Use the audio system on the game thread.");
    }

    internal AudioSystem(AudioCatalog catalog, IAudioOutput output, Action<Exception> report = null)
    {
        this.catalog = catalog;
        this.output = output;
        this.report = report;
        try { catalog.Assemble(this); }
        catch { Dispose(); throw; }
    }

    internal void Attach<T>(T channel) where T : class, IAudioChannel
    {
        channels.Set(channel);
        if (channel is IDisposable lifetime) owned.Add(lifetime);
    }

    public T Channel<T>() where T : class, IAudioChannel => Get<T>();
    public T Get<T>() where T : class, IComponent =>
        (channels ?? throw new ObjectDisposedException(nameof(AudioSystem))).Get<T>();
    public bool TryGet<T>(out T component) where T : class, IComponent
    {
        component = null;
        return channels != null && channels.TryGet(out component);
    }

    // The registration result wins over bindings supplied by the installed scene's resource adapter.
    internal AudioCue Resolve(ResourceId id)
    {
        RequireMainThread();
        if (catalog.TryGetSound(id, out var cue)) return cue;
        for (int i = bindings.Count - 1; i >= 0; i--)
            if (bindings[i].TryGet(id, out cue)) return cue;
        return catalog.FindNative(id);
    }

    internal IDisposable Bind(IReadOnlyDictionary<ResourceId, AudioCue> sounds, Func<ResourceId, AudioCue> find = null)
    {
        var scope = new CueBindings(this, sounds, find);
        bindings.Add(scope);
        return scope;
    }
    private sealed class CueBindings : IDisposable
    {
        private readonly AudioSystem system;
        private readonly IReadOnlyDictionary<ResourceId, AudioCue> sounds;
        private readonly Func<ResourceId, AudioCue> find;
        private readonly Dictionary<ResourceId, AudioCue> resolved = new();
        internal CueBindings(AudioSystem system, IReadOnlyDictionary<ResourceId, AudioCue> sounds, Func<ResourceId, AudioCue> find)
        { this.system = system; this.sounds = sounds; this.find = find; }
        internal bool TryGet(ResourceId id, out AudioCue cue)
        {
            if (sounds.TryGetValue(id, out cue) || resolved.TryGetValue(id, out cue)) return true;
            cue = find?.Invoke(id);
            if (cue == null) return false;
            resolved.Add(id, cue);
            return true;
        }
        public void Dispose() => system.bindings.Remove(this);
    }

    internal IAudioVoice OpenVoice(AudioCue cue) => output.Open(cue);
    internal void Activate(AudioChannel channel) => active.Add(channel);
    internal void Deactivate(AudioChannel channel) => active.Remove(channel);
    internal void Update()
    {
        catalog.Assets?.UpdateSounds();
        if (active.Count == 0) return;
        double now = output.Time;
        for (int i = active.Count - 1; i >= 0; i--) active[i].Update(now);
    }

    public void Dispose()
    {
        RequireMainThread();
        if (channels == null) return;
        channels = null;
        try
        {
            List<Exception> errors = null;
            for (int i = owned.Count - 1; i >= 0; i--)
                try { owned[i].Dispose(); } catch (Exception error) { (errors ??= new()).Add(error); }
            // A custom channel may compose private AudioChannel instances of its own.
            while (active.Count > 0) active[active.Count - 1].StopAllVoices();
            if (errors != null) throw new AggregateException(errors);
        }
        finally { owned.Clear(); active.Clear(); bindings.Clear(); output.Dispose(); }
    }
}

internal interface IAudioOutput : IDisposable
{
    double Time { get; }
    IAudioVoice Open(AudioCue cue);
}

internal interface IStreamingVoice { bool Pump(); }

internal interface IAudioVoice : IDisposable
{
    bool Playing { get; }
    float Volume { set; }
    void Play(double? dspStart);
    void Pause();
    void Resume();
}
