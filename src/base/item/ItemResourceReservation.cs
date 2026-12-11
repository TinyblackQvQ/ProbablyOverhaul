using System;
using System.Threading;

namespace ProbablyOverhaul.Items;

/// <summary>A guaranteed amount reserved in a backing resource. The settlement action may only
/// update owned state and must not fail. Deliver notifications after every participant has settled.</summary>
public class ItemResourceReservation : IDisposable
{
    private Action<bool> settle;
    private readonly Action changed;
    public int Amount { get; }

    public ItemResourceReservation(int amount, Action<bool> settle, Action changed = null)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        Amount = amount;
        this.settle = settle ?? throw new ArgumentNullException(nameof(settle));
        this.changed = changed;
    }

    /// <summary>Resolve once. A committed reservation returns its deferred change notification.</summary>
    public Action Resolve(bool commit)
    {
        var finish = Interlocked.Exchange(ref settle, null);
        if (finish == null) return null;
        finish(commit);
        return commit ? changed : null;
    }

    public void Commit() => Resolve(true)?.Invoke();
    public void Dispose() => Resolve(false);
}
