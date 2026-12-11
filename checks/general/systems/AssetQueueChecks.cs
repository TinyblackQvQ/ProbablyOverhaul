using System;
using System.Threading;
using ProbablyOverhaul.Resources;

static class AssetQueueChecks
{
    internal static void Run()
    {
        using var catalog = new AssetCatalog();
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var timeout = TimeSpan.FromSeconds(10);
        // Keep one audio reader busy so only the retiring reader can accept the next task.
        var busy = catalog.RunSound(_ =>
        {
            started.Set();
            release.Wait();
            return true;
        });
        try
        {
            Verify.That(started.Wait(timeout), "audio reader starts");
            for (int i = 0; i < 10000; i++)
            {
                var next = catalog.RunSound(_ => true);
                if (!next.Wait(timeout))
                    throw new TimeoutException($"Audio work was stranded during reader handoff {i}.");
            }
        }
        finally
        {
            release.Set();
            busy.GetAwaiter().GetResult();
        }
    }
}
