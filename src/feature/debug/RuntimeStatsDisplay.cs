using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Diagnostics;

[Flags]
public enum RuntimeStat { None = 0, FPS = 1, TPS = 2, All = FPS | TPS }

/// <summary>Visible series for the current application. The overlay observes this service on the main thread.</summary>
public sealed class RuntimeStatsDisplay : IComponent
{
    private readonly ItemRuntimeContext runtime;
    public RuntimeStatsDisplay(ItemRuntimeContext runtime) => this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
    public RuntimeStat Visible { get; private set; }
    public event Action Changed;

    public void SetVisible(RuntimeStat metrics, bool visible)
    {
        runtime.RequireMainThread();
        if ((metrics & ~RuntimeStat.All) != 0) throw new ArgumentOutOfRangeException(nameof(metrics));
        var next = visible ? Visible | metrics : Visible & ~metrics;
        if (next == Visible) return;
        Visible = next;
        Changed?.Invoke();
    }
}
