using System;

namespace ProbablyOverhaul.Audio;

/// <summary>One request, including any wait before it starts. Dispose stops only this request.</summary>
public class AudioPlayback : IDisposable
{
    private AudioChannel channel;
    internal int Index = -1;
    private readonly AudioCue requestedCue;
    private AudioCue cue;
    private IAudioVoice voice;
    private double start, remainingWait;
    private readonly double fadeIn;
    private double fadeOutAt = double.PositiveInfinity, fadeOut, endGain;
    private float gain = 1, appliedVolume = -1;
    private bool paused, started;
    public bool Finished { get; private set; }
    internal AudioCue RequestedCue => requestedCue;
    internal AudioCue Cue => cue;
    internal bool Paused => paused;
    internal bool IsEnding => !double.IsPositiveInfinity(fadeOutAt);

    internal AudioPlayback(AudioChannel channel, AudioCue cue, double start, double fadeIn)
    { this.channel = channel; requestedCue = cue; this.cue = cue; this.start = start; this.fadeIn = fadeIn; }
    public float Gain
    {
        get => gain;
        set
        {
            if (!(value >= 0 && value <= 1)) throw new ArgumentOutOfRangeException(nameof(value));
            if (Finished) return;
            double now = channel.Time;
            gain = value;
            if (voice != null) ApplyVolume(now);
        }
    }
    public void Pause()
    {
        if (paused || Finished) return;
        double now = channel.Time;
        paused = true;
        remainingWait = Math.Max(0, start - now);
        if (!started) return;
        if (now >= start) { voice.Pause(); return; }
        voice.Dispose(); voice = null; started = false;
    }
    public void Resume()
    {
        if (!paused || Finished) return;
        double now = channel.Time;
        paused = false;
        if (started) { voice.Resume(); return; }
        start = now + remainingWait;
        if (voice == null)
        {
            try { Open(now); }
            catch (Exception error) { Fail(error); }
        }
    }
    public void Stop()
    {
        if (Finished) return;
        channel.RequireMainThread();
        Finished = true;
        try { voice?.Dispose(); }
        finally { voice = null; cue = null; channel.Release(this); channel = null; }
    }
    public void Dispose() => Stop();

    private double Envelope(double now)
    {
        if (now >= fadeOutAt)
            return fadeOut == 0 ? 0 : endGain * Math.Max(0, 1 - (now - fadeOutAt) / fadeOut);
        return fadeIn == 0 ? 1 : Math.Min(1, Math.Max(0, (now - start) / fadeIn));
    }

    internal void End(Transition end, double now)
    {
        if (Finished) return;
        if ((voice != null && now < start) || (end.Delay == 0 && end.Fade == 0)) { Stop(); return; }
        double at = now + end.Delay;
        // Never extend an already-ending voice beyond its original deadline.
        double finish = at + end.Fade;
        if (finish >= fadeOutAt + fadeOut) return;
        at = Math.Max(now, Math.Min(at, fadeOutAt));
        endGain = Envelope(at);
        fadeOutAt = at; fadeOut = finish - at;
        Update(now);
    }

    internal void Open(double now)
    {
        if (cue.Deferred is { } asset)
        {
            if (asset.Failed) { Stop(); return; }
            if (asset.Ready == null || paused) return;
            cue = asset.Ready;
            start = Math.Max(start, now);
        }
        voice = channel.Open(cue);
        if (voice == null) { Stop(); return; }
        appliedVolume = -1;
        if (voice is IStreamingVoice) return;
        StartVoice(now);
    }
    private void Fail(Exception error)
    {
        var owner = channel;
        Stop();
        owner?.Report(error);
    }
    private void StartVoice(double now)
    {
        started = true;
        ApplyVolume(now);
        voice.Play(start > now ? start : null);
    }
    private void ApplyVolume(double now)
    {
        float volume = cue.Volume * gain * (float)Envelope(now);
        if (appliedVolume != volume) { voice.Volume = volume; appliedVolume = volume; }
    }
    internal void Update(double now)
    {
        if (now >= fadeOutAt + fadeOut) { Stop(); return; }
        if (voice == null)
        {
            if (cue.Deferred != null)
            {
                try { Open(now); }
                catch (Exception error) { Fail(error); }
            }
            return;
        }
        if (voice is IStreamingVoice stream)
        {
            try
            {
                bool ready = stream.Pump();
                if (!started)
                {
                    if (!paused && ready) { start = Math.Max(start, now); StartVoice(now); }
                    return;
                }
            }
            catch (Exception error) { Fail(error); return; }
        }
        if (now < start) return;
        if (!paused && !voice.Playing) { Stop(); return; }
        ApplyVolume(now);
    }
}
