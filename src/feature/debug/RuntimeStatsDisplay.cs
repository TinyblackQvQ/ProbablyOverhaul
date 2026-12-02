using System;
using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Diagnostics;

[Flags]
public enum RuntimeStat { None = 0, FPS = 1, TPS = 2, All = FPS | TPS }

/// <summary>Visible series for the current application. The overlay observes this service on the main thread.</summary>
public sealed class RuntimeStatsDisplay : IComponent
{
    public RuntimeStat Visible { get; private set; }
    public event Action Changed;

    public void SetVisible(RuntimeStat metrics, bool visible)
    {
        if ((metrics & ~RuntimeStat.All) != 0) throw new ArgumentOutOfRangeException(nameof(metrics));
        var next = visible ? Visible | metrics : Visible & ~metrics;
        if (next == Visible) return;
        Visible = next;
        Changed?.Invoke();
    }
}
