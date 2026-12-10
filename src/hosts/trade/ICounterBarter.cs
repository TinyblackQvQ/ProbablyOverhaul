using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

/// <summary>
/// Counter barter or free-reward bundle offer placed physically on the shop counters and settled via the trade tablet.
/// </summary>
public interface ICounterBarter : IComponent
{
    /// <summary>Whether the offer is active and awaiting acceptance (introduced and not yet completed).</summary>
    bool Pending { get; }
    /// <summary>Whether the visitor has finished their intro line and placed an offer set on the counter.</summary>
    bool Introduced { get; }
    /// <summary>Whether accepting this offer requires no player payment items.</summary>
    bool IsFreeReward { get; }
    /// <summary>Requirement or reward caption displayed in the trade tablet info strip.</summary>
    string Prompt { get; }
    /// <summary>Zero-based index of the currently displayed offer set.</summary>
    int OfferIndex { get; }
    /// <summary>Total number of selectable offer sets.</summary>
    int OfferCount { get; }
    /// <summary>Whether the current weighing-counter items satisfy the barter conditions (always true for free rewards once introduced).</summary>
    bool CanAccept { get; }
    /// <summary>Side-effect-free check for whether <paramref name="item"/> satisfies at least one required payment condition.</summary>
    bool AcceptsPayment(IGameItem item);
    /// <summary>Monotonic revision incremented when introduction, selected offer set, or completion changes.</summary>
    int Version { get; }
    /// <summary>Switch the active counter bundle by a wrapping relative offset.</summary>
    bool TryCycleOffer(int offset);
    /// <summary>Accept the currently displayed bundle, consuming required payments and transferring offered items to the player.</summary>
    bool TryAccept();
}

/// <summary>A barter presented or withdrawn by the active visitor's story. Bind it as ICounterBarter on the visit.</summary>
public interface ICounterBarterOffer : ICounterBarter
{
    /// <summary>Present this visitor's initial offer when the story introduction ends.</summary>
    bool InstantiateOffer();
    /// <summary>Withdraw this visitor's offer and end its dialogue.</summary>
    void Cancel();
}
