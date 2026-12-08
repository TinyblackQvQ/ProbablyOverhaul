using System;
using System.Threading;

namespace ProbablyOverhaul.Runtime;

/// <summary>Host-supplied background work launcher. Keeps direct thread and thread-pool IL out of the runtime assembly.</summary>
public static class BackgroundWork
{
    public delegate bool Runner(Action<CancellationToken> work);

    private static volatile Runner current;

    /// <summary>Install or clear the active host background-work runner.</summary>
    public static void SetRunner(Runner runner) => current = runner;

    /// <summary>Submit <paramref name="work"/> to the host background runner. Returns false when no runner is active or the host declines.</summary>
    public static bool TryRun(Action<CancellationToken> work)
    {
        if (work == null) throw new ArgumentNullException(nameof(work));
        var runner = current;
        if (runner == null) return false;
        try { return runner(work); }
        catch { return false; }
    }
}
