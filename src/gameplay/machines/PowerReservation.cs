using System;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Machines;

/// <summary>A power source that can hold capacity for an operation with other fallible inputs.</summary>
public interface IReservableItemPower : IItemPower
{
    PowerReservation ReserveUpTo(int maximum);
}

public sealed class PowerReservation : ItemResourceReservation
{
    public PowerReservation(int amount, Action<bool> settle, Action changed = null)
        : base(amount, settle, changed) { }
}
