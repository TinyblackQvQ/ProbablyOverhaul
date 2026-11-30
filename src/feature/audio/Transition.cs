using System;

namespace ProbablyOverhaul.Audio;

/// <summary>Times in seconds relative to the same playback request. Smooth ramps linearly in gain.</summary>
public readonly struct Transition
{
    internal readonly double Delay, Fade;
    internal readonly bool Keep;
    private Transition(double delay, double fade, bool keep = false)
    {
        if (!(delay >= 0 && fade >= 0) || double.IsInfinity(delay + fade))
            throw new ArgumentOutOfRangeException(nameof(delay), "Transition durations must be finite and nonnegative.");
        Delay = delay; Fade = fade; Keep = keep;
    }

    public static Transition None => new(0, 0, true);
    public static Transition Immediate => default;
    public static Transition Wait(double seconds) => new(seconds, 0);
    public static Transition Smooth(double seconds) => new(0, seconds);
    public static Transition operator +(Transition first, Transition next)
    {
        if (first.Keep || next.Keep || (first.Fade > 0 && next.Delay > 0))
            throw new ArgumentException("A transition supports a wait followed by a fade.");
        return new Transition(first.Delay + next.Delay, first.Fade + next.Fade);
    }
}
