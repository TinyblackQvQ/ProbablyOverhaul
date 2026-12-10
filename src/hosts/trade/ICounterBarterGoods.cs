using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

/// <summary>One offer's terminal state. Each new bundle gets its own instance. Save Completed alongside the offer
/// and restore it with the constructor. Only a successful host transaction can commit an active instance.</summary>
public sealed class CounterBarterSettlement
{
    public bool Completed { get; private set; }
    public CounterBarterSettlement(bool completed = false) => Completed = completed;
    internal void Complete() => Completed = true;
}

/// <summary>Visit-scoped ownership of the selected exchange. Bind this contract on the visit and register its
/// state reader on the customer flow. Items, Settlement and CanSettle must be side-effect-free reads.</summary>
public interface ICounterBarterGoods : IHostStateComponent
{
    IReadOnlyList<IGameItem> Items { get; }
    CounterBarterSettlement Settlement { get; }
    bool Completed => Settlement.Completed;
    bool CanSettle { get; }
    /// <summary>Advance when the displayed offer or its availability changes.</summary>
    int Version { get; }
    void Bind(ShopSession shop);
    /// <summary>Take responsibility for the new items on success. Keep the previous offer on failed admission.</summary>
    bool TryShow(IReadOnlyList<IGameItem> items, bool nearCenter = false);
    void Withdraw();
    /// <summary>One of the visitor's stock titles changed or was destroyed. Withdraw its claim if this offer held it.</summary>
    void Relinquish(IGameItem item);
}
