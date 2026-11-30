using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ProbablyOverhaul.Runtime;

/// <summary>Bounded CPU work over private inputs, on the existing managed thread pool.</summary>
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
        return Task.Run(() => {
            var results = new TResult[snapshot.Length];
            var completed = discard == null ? null : new bool[snapshot.Length];
            try
            {
                Parallel.For(0, snapshot.Length, new ParallelOptions {
                    MaxDegreeOfParallelism = concurrency, CancellationToken = cancellationToken
                }, i => {
                    results[i] = prepare(snapshot[i]);
                    if (completed != null) completed[i] = true;
                });
                return results;
            }
            catch (Exception failure)
            {
                List<Exception> cleanupErrors = null;
                if (completed != null)
                    for (int i = 0; i < completed.Length; i++)
                        if (completed[i])
                            try { discard(results[i]); }
                            catch (Exception error) { (cleanupErrors ??= new List<Exception>()).Add(error); }
                if (cleanupErrors != null) { cleanupErrors.Insert(0, failure); throw new AggregateException(cleanupErrors); }
                throw;
            }
        }, cancellationToken);
    }
}
