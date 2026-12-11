using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Agriculture;

/// <summary>Fish feed that can be physically split or combined. Read the active IPortionedFishFeed on each item.</summary>
public interface IPelletPortions : IRefillableFishFeed
{
    int MaxCalories { get; }
    int MinimumSplitCalories { get; }

    /// <summary>Reserve an exact signed change. A positive amount adds calories, a negative one removes them.
    /// Return null to reject the transfer. A committed draw to zero destroys the item in the deferred notification.</summary>
    ItemResourceReservation TryReserveCalories(int delta);
}
