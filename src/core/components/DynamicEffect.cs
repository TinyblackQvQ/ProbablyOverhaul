using System;

namespace ProbablyOverhaul.Components;

/// <summary>Coalesces invalidations for one mounted effect. The owner chooses the commit boundary.
/// Dispose cancels outstanding work. Calls and scheduled work belong to the same thread.</summary>
public sealed class DynamicEffect : IDisposable
{
    private Action refresh;
    private readonly Action<Action> schedule;
    private readonly Action flush;
    private bool dirty;

    public DynamicEffect(Action refresh, Action<Action> schedule)
    {
        this.refresh = refresh ?? throw new ArgumentNullException(nameof(refresh));
        this.schedule = schedule ?? throw new ArgumentNullException(nameof(schedule));
        flush = Flush;
    }

    public void Invalidate()
    {
        if (dirty || refresh == null) return;
        dirty = true;
        try { schedule(flush); }
        catch { dirty = false; throw; }
    }

    private void Flush()
    {
        dirty = false;
        refresh?.Invoke();
    }

    public void Dispose() => refresh = null;
}
