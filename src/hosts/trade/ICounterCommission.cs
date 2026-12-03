using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

/// <summary>A counter commission may permit work on a customer-owned item. Its holder retains title until settlement.</summary>
public interface ICounterCommission : IComponent
{
    bool Pending { get; }
    IGameItem Candidate { get; }
    string SubmitLabel { get; }
    string PaymentLabel { get; }
    long BasePayment { get; }
    long? Quote(IGameItem item);
    void Describe(IGameItem candidate, Action<string, string> addRow, Func<long,string> credits);
    bool TrySubmit(IGameItem item, long expectedPrice);
    bool AllowsWork(IGameItem workpiece, IGameItem supply);
    Action PrepareWork(IGameItem workpiece, IGameItem supply);
}

/// <summary>Describe only the materials supplied by the player for a service sale. Return false for ordinary sales.</summary>
public interface IServiceSaleMaterials : IComponent
{
    bool VisitServiceParts(IGameItem delivered, Action<IGameItem,long> accept);
}
