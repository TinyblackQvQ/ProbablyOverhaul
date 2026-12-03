using System;
using ProbablyOverhaul.Content;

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

public static class ShopRegistration
{
    internal static void Configure(RegistrationPlan plan, ShopCatalog catalog)
    {
        plan.OnRegister(BuiltInFlows.PlayerProperties, writer => writer.OnPlayerCreated(player => player.Set(catalog)));
        plan.OnRegister(BuiltInFlows.OutsideDestinations, writer =>
        {
            catalog.OpenTransit = writer.DeclareFunction<Func<ShopSession, bool>>(static _ => true, nameof(catalog.OpenTransit));
            catalog.EnterDestination = writer.DeclareFunction<Func<ShopSession, OutsideDestinationDefinition, bool>>(
                static (_, _) => true, nameof(catalog.EnterDestination));
        });
    }

    /// <summary>Install shared abilities before each customer's own assembly, on creation and restoration.</summary>
    public static void OnPreparingVisit(this DefinitionWriter<CustomerDefinition> writer, Action<VisitAssembly> assemble)
    {
        writer.RequireActive();
        writer.Shop.PreparingVisit += assemble ?? throw new ArgumentNullException(nameof(assemble));
    }

    /// <summary>Inspect or extend the assembled visit before its saved component state is read.</summary>
    public static void OnPreparedVisit(this DefinitionWriter<CustomerDefinition> writer, Action<VisitAssembly> assemble)
    {
        writer.RequireActive();
        writer.Shop.PreparedVisit += assemble ?? throw new ArgumentNullException(nameof(assemble));
    }
}
