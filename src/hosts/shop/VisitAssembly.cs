namespace ProbablyOverhaul.Shop;

/// <summary>Valid for one assembly. Fresh is false when a saved visit already has its budget.</summary>
public readonly struct VisitAssembly
{
    public ShopSession Shop { get; }
    public ShopVisit Visit { get; }
    public CustomerDefinition Customer { get; }
    public bool Fresh { get; }
    internal VisitAssembly(ShopSession shop, ShopVisit visit, CustomerDefinition customer, bool fresh)
    { Shop = shop; Visit = visit; Customer = customer; Fresh = fresh; }
}
