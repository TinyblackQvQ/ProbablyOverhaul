using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Audio;

/// <summary>Each instance owns its pending and playing voices. Derived channels may override Play or expose their own operations.</summary>
public class AudioChannel : IAudioChannel, IDisposable
{
    protected AudioSystem System { get; }
    private readonly Transition previousEnd, incoming;
    private readonly List<AudioPlayback> voices = new();
    private bool disposed;

    public AudioChannel(AudioSystem system, Transition prevEnd, Transition play)
    {
        System = system ?? throw new ArgumentNullException(nameof(system));
        if (play.Keep) throw new ArgumentException("None applies to previous voices.", nameof(play));
        previousEnd = prevEnd; incoming = play;
    }

    /// <summary>A missing optional sound leaves current playback untouched and returns null.</summary>
    public AudioPlayback Play(ResourceId sound, Transition? prevEnd = null, Transition? play = null) =>
        Play(System.Resolve(sound), prevEnd, play);

    public virtual AudioPlayback Play(AudioCue cue, Transition? prevEnd = null, Transition? play = null)
        => Start(cue, System.Time, 0, prevEnd, play);

    /// <summary>Schedule multiple layers on the same DSP timestamp. Previous voices react at request time.</summary>
    public AudioPlayback PlayAt(AudioCue cue, double dspTime, Transition? prevEnd = null, Transition? play = null)
    {
        if (!(dspTime >= 0) || double.IsInfinity(dspTime)) throw new ArgumentOutOfRangeException(nameof(dspTime));
        double now = System.Time;
        return Start(cue, now, Math.Max(0, dspTime - now), prevEnd, play);
    }

    private AudioPlayback Start(AudioCue cue, double now, double delay, Transition? prevEnd, Transition? play)
    {
        if (disposed) throw new ObjectDisposedException(GetType().Name);
        if (cue == null) return null;
        var start = play ?? incoming;
        if (start.Keep) throw new ArgumentException("None applies to previous voices.", nameof(play));
        var voice = new AudioPlayback(this, cue, now + delay + start.Delay, start.Fade);
        try
        {
            // Resolve the source before retiring previous voices. The mixer owns the scheduled start.
            voice.Open(now);
            if (voice.Finished) return null;
            StopAt(prevEnd ?? previousEnd, now);
            if (voices.Count == 0) System.Activate(this);
            voice.Index = voices.Count;
            voices.Add(voice);
            return voice;
        }
        catch { voice.Stop(); throw; }
    }

    /// <summary>True when at least one active, non-fading-out voice plays a cue different from <paramref name="allowed"/>.</summary>
    public bool IsPlayingOtherThan(ResourceId allowed) => IsPlayingOtherThan(System.Resolve(allowed));

    /// <summary>True when at least one active, unpaused, non-fading-out voice plays a cue different from <paramref name="allowed"/>.</summary>
    public bool IsPlayingOtherThan(AudioCue allowed)
    {
        var allowedReady = allowed?.Deferred?.Ready;
        for (int i = 0; i < voices.Count; i++)
        {
            var voice = voices[i];
            if (voice.Finished || voice.IsEnding || voice.Paused) continue;
            if (ReferenceEquals(voice.Cue, allowed) || ReferenceEquals(voice.RequestedCue, allowed) ||
                (allowedReady != null && ReferenceEquals(voice.Cue, allowedReady)))
                continue;
            return true;
        }
        return false;
    }

    public void Stop(Transition? transition = null) =>
        StopAt(transition ?? (previousEnd.Keep ? Transition.Immediate : previousEnd), System.Time);
    private void StopAt(Transition transition, double now)
    {
        if (transition.Keep) return;
        for (int i = voices.Count - 1; i >= 0; i--) voices[i].End(transition, now);
    }
    internal void Update(double now)
    {
        for (int i = voices.Count - 1; i >= 0; i--) voices[i].Update(now);
    }
    internal void Release(AudioPlayback voice)
    {
        if (voice.Index < 0) return;
        int last = voices.Count - 1;
        voices[voice.Index] = voices[last];
        voices[voice.Index].Index = voice.Index;
        voices.RemoveAt(last);
        voice.Index = -1;
        if (voices.Count == 0) System.Deactivate(this);
    }
    internal void RequireMainThread() => System.RequireMainThread();
    internal void Report(Exception error) => System.Report(error);
    internal double Time => System.Time;
    internal IAudioVoice Open(AudioCue cue) => System.OpenVoice(cue);
    internal void StopAllVoices()
    {
        for (int i = voices.Count - 1; i >= 0; i--) voices[i].Stop();
    }
    public virtual void Dispose()
    {
        RequireMainThread();
        if (disposed) return;
        disposed = true;
        StopAllVoices();
    }
}

public class BackgroundChannel : AudioChannel
{
    public static readonly ResourceId Id = new("ps", "audio_channel", "background");
    public BackgroundChannel(AudioSystem system) : base(system, Transition.Smooth(.35), Transition.Smooth(.35)) { }
}

public class EffectsChannel : AudioChannel
{
    public static readonly ResourceId Id = new("ps", "audio_channel", "effects");
    public EffectsChannel(AudioSystem system) : base(system, Transition.None, Transition.Immediate) { }
}
