using System;

namespace ProbablyOverhaul.Audio;

/// <summary>One shared decode result. Its host completes or fails it on the Unity main thread.</summary>
public sealed class DeferredSound
{
    internal AudioCue Ready { get; private set; }
    public bool Failed { get; private set; }
    public bool Pending => Ready == null && !Failed;
    public void Complete(AudioCue cue)
    {
        if (cue == null || cue.Deferred != null) throw new ArgumentException("Expected a ready audio cue.", nameof(cue));
        if (!Pending) throw new InvalidOperationException("Sound already completed.");
        Ready = cue;
    }
    public void Fail() { if (Pending) Failed = true; }
}

