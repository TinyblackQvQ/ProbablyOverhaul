using System;
using System.Threading;
using System.Threading.Tasks;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;

var timeout = TimeSpan.FromSeconds(10);
var drained = 0;
var inline = new AssetWorkQueue(1, () => drained++);
var ran = false;
inline.Enqueue(_ => ran = true, () => throw new Exception("Inline work should not be cancelled."));
Check(ran && !inline.HasActiveWorkers, "declined background work runs inline and retires");
inline.Close();
inline.Close();
Check(drained == 1, "retired inline worker notifies shutdown once");

BackgroundWork.SetRunner(work => { _ = Task.Run(() => work(CancellationToken.None)); return true; });
try
{
    using var idle = new AutoResetEvent(false);
    var queue = new AssetWorkQueue(1, () => { });
    // Repeatedly submit work while the previous worker reaches the empty-queue handoff.
    for (int i = 0; i < 10_000; i++)
    {
        queue.Enqueue(_ => idle.Set(), () => throw new Exception("Accepted work should not be cancelled."));
        Check(idle.WaitOne(timeout), "accepted work was stranded while the worker retired");
    }
    queue.Close();

    using var started = new ManualResetEventSlim();
    using var resume = new ManualResetEventSlim();
    using var closed = new ManualResetEventSlim();
    int cancellations = 0, wakeups = 0;
    var stopping = new AssetWorkQueue(1, () => { Interlocked.Increment(ref wakeups); closed.Set(); });
    stopping.Enqueue(_ => { started.Set(); resume.Wait(); }, () => throw new Exception("Started work should not be cancelled."));
    try
    {
        Check(started.Wait(timeout), "worker did not start");
        stopping.Enqueue(_ => throw new Exception("Queued work ran after closing."), () => Interlocked.Increment(ref cancellations));
        stopping.Close();
        stopping.Enqueue(_ => throw new Exception("Closed queue accepted work."), () => Interlocked.Increment(ref cancellations));
        Check(cancellations == 2 && !closed.IsSet, "pending and new work cancel before the active worker retires");
    }
    finally { resume.Set(); }
    Check(closed.Wait(timeout) && !stopping.HasActiveWorkers && wakeups == 1, "closing notifies once after active work has retired");
}
finally { BackgroundWork.SetRunner(null); }

Console.WriteLine("Asset work queue handoff and shutdown passed.");

static void Check(bool valid, string message)
{
    if (!valid) throw new InvalidOperationException(message);
}
