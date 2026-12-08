using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ProbablyOverhaul.Runtime;

/// <summary>Bounded CPU work over private inputs, dispatched through the host <see cref="BackgroundWork"/> runner.</summary>
public static class BatchExecutor
{
    public static Task<TResult[]> RunAsync<TInput, TResult>(IReadOnlyList<TInput> inputs,
        Func<TInput, TResult> prepare, int maximumConcurrency = 0, CancellationToken cancellationToken = default,
        Action<TResult> discard = null)
    {
        if (inputs == null) throw new ArgumentNullException(nameof(inputs));
        if (prepare == null) throw new ArgumentNullException(nameof(prepare));
        if (maximumConcurrency < 0) throw new ArgumentOutOfRangeException(nameof(maximumConcurrency));
        cancellationToken.ThrowIfCancellationRequested();
        if (inputs.Count == 0) return Task.FromResult(Array.Empty<TResult>());

        var snapshot = new TInput[inputs.Count];
        for (int i = 0; i < snapshot.Length; i++) snapshot[i] = inputs[i];

        int concurrency = maximumConcurrency == 0 ? Math.Max(1, Environment.ProcessorCount - 1) : maximumConcurrency;
        int workerTarget = Math.Min(concurrency, snapshot.Length);
        var results = new TResult[snapshot.Length];
        var completed = discard == null ? null : new bool[snapshot.Length];
        var errors = new ConcurrentQueue<Exception>();
        var tcs = new TaskCompletionSource<TResult[]>(TaskCreationOptions.RunContinuationsAsynchronously);

        int nextIndex = -1;
        int stop = 0;
        int canceled = 0;
        // Start with a sentinel count of 1 so the spawning loop finishes before any worker can complete the TCS.
        int active = 1;

        void Finish()
        {
            var failures = new List<Exception>();
            while (errors.TryDequeue(out var ex)) failures.Add(ex);
            bool wasCanceled = Volatile.Read(ref canceled) != 0 || cancellationToken.IsCancellationRequested;
            if (failures.Count == 0 && !wasCanceled)
            {
                tcs.TrySetResult(results);
                return;
            }
            if (completed != null)
            {
                for (int i = 0; i < completed.Length; i++)
                {
                    if (!Volatile.Read(ref completed[i])) continue;
                    try { discard(results[i]); }
                    catch (Exception error) { failures.Add(error); }
                }
            }
            if (failures.Count > 0)
            {
                tcs.TrySetException(new AggregateException(failures));
                return;
            }
            tcs.TrySetCanceled(cancellationToken);
        }

        void Worker(CancellationToken hostToken)
        {
            try
            {
                while (Volatile.Read(ref stop) == 0)
                {
                    if (cancellationToken.IsCancellationRequested || hostToken.IsCancellationRequested)
                    {
                        Volatile.Write(ref canceled, 1);
                        Volatile.Write(ref stop, 1);
                        break;
                    }
                    int index = Interlocked.Increment(ref nextIndex);
                    if (index >= snapshot.Length) break;
                    try
                    {
                        results[index] = prepare(snapshot[index]);
                        if (completed != null) Volatile.Write(ref completed[index], true);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || hostToken.IsCancellationRequested)
                    {
                        Volatile.Write(ref canceled, 1);
                        Volatile.Write(ref stop, 1);
                        break;
                    }
                    catch (Exception failure)
                    {
                        errors.Enqueue(failure);
                        Volatile.Write(ref stop, 1);
                        break;
                    }
                }
            }
            finally
            {
                if (Interlocked.Decrement(ref active) == 0) Finish();
            }
        }

        int launched = 0;
        for (int w = 0; w < workerTarget; w++)
        {
            Interlocked.Increment(ref active);
            if (BackgroundWork.TryRun(Worker))
            {
                launched++;
            }
            else
            {
                Interlocked.Decrement(ref active);
                break;
            }
        }

        if (launched == 0)
        {
            // No active background runner (e.g. during synchronous IMod.OnEnable or standalone host): run inline without hanging.
            Worker(CancellationToken.None);
            return tcs.Task;
        }

        if (Interlocked.Decrement(ref active) == 0) Finish();
        return tcs.Task;
    }
}
