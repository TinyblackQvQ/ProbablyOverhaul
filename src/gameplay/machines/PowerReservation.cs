using System;

namespace ProbablyOverhaul.Machines;

/// <summary>Optional support for splitting one atomic draw. Reserve actual capacity immediately, including at any
/// shared backing account. Return null if the source cannot reserve. Resolve reservations on the requesting thread.</summary>
public interface IReservableItemPower : IItemPower
{
    PowerReservation ReserveUpTo(int maximum);
}

/// <summary>One guaranteed draw. The settlement action must only update owned state and cannot fail.
/// Pass observable change notifications separately so a pooled draw commits all sources before notifying readers.</summary>
public sealed class PowerReservation : IDisposable
{
    private Action<bool> settle;
    private readonly Action changed;
    public int Amount { get; }

    public PowerReservation(int amount, Action<bool> settle, Action changed = null)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        Amount = amount;
        this.settle = settle ?? throw new ArgumentNullException(nameof(settle));
        this.changed = changed;
    }

    /// <summary>Settle the reserved amount once. Invoke the returned notification after all participants have settled.</summary>
    public Action Resolve(bool commit)
    {
        var finish = settle;
        settle = null;
        if (finish == null) return null;
        finish(commit);
        return commit ? changed : null;
    }

    public void Commit() => Resolve(true)?.Invoke();
    public void Dispose() => Resolve(false);
}
