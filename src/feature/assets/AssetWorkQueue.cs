using System;
using System.Collections.Generic;
using System.Threading;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Resources;

// Serializes queue ownership and worker retirement under the same gate.
internal sealed class AssetWorkQueue
{
    private readonly object gate = new();
    private readonly Queue<(Action<CancellationToken> Run, Action Cancel)> pending = new();
    private readonly int maxWorkers;
    private readonly Action onDrained;
    private int activeWorkers;
    private bool closed;

    internal AssetWorkQueue(int maxWorkers, Action onDrained)
    {
        this.maxWorkers = maxWorkers;
        this.onDrained = onDrained;
    }

    internal bool HasActiveWorkers { get { lock (gate) return activeWorkers > 0; } }

    internal void Enqueue(Action<CancellationToken> run, Action cancel)
    {
        bool runInline = false;
        bool startWorker = false;
        lock (gate)
        {
            if (closed) { cancel(); return; }
            pending.Enqueue((run, cancel));
            if (activeWorkers < maxWorkers)
            {
                activeWorkers++;
                startWorker = true;
            }
        }
        if (!startWorker) return;
        if (!BackgroundWork.TryRun(Drain))
        {
            runInline = true;
        }
        if (runInline) Drain(CancellationToken.None);
    }

    private void Drain(CancellationToken hostToken)
    {
        bool retired = false;
        bool notify = false;
        try
        {
            while (true)
            {
                (Action<CancellationToken> Run, Action Cancel) item;
                lock (gate)
                {
                    if (pending.Count == 0)
                    {
                        // Enqueue must see the free worker slot as soon as we decide to leave.
                        notify = RetireWorker();
                        retired = true;
                        return;
                    }
                    item = pending.Dequeue();
                    if (closed || hostToken.IsCancellationRequested)
                    {
                        item.Cancel();
                        continue;
                    }
                }
                try { item.Run(hostToken); }
                catch { item.Cancel(); }
            }
        }
        finally
        {
            if (!retired)
                lock (gate) notify = RetireWorker();
            if (notify) onDrained();
        }
    }

    // The caller holds gate.
    private bool RetireWorker() => --activeWorkers == 0 && closed;

    internal void Close()
    {
        List<Action> toCancel = null;
        bool notify;
        lock (gate)
        {
            if (closed) return;
            closed = true;
            if (pending.Count > 0)
            {
                toCancel = new List<Action>(pending.Count);
                while (pending.Count > 0) toCancel.Add(pending.Dequeue().Cancel);
            }
            notify = activeWorkers == 0;
        }
        if (toCancel != null)
            foreach (var cancel in toCancel) cancel();
        if (notify) onDrained();
    }
}
