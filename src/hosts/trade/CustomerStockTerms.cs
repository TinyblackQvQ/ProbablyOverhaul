using System;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Agreed listing terms. A null basis denotes custody without an asking price.</summary>
public readonly struct CustomerStockTerms
{
    public long? Basis { get; }
    public bool Market { get; }
    public int Adjustment { get; }
    public ResourceId? Reason { get; }
    public CustomerStockTerms(long? basis, bool market = false, int adjustment = 0, ResourceId? reason = null)
    {
        if (basis < 0 || !basis.HasValue && (market || adjustment != 0 || reason.HasValue))
            throw new ArgumentException("Invalid customer stock terms.");
        Basis = basis;
        Market = market;
        Adjustment = adjustment;
        Reason = reason;
    }
}
