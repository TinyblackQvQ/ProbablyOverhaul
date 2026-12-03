using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;

namespace ProbablyOverhaul.Shop;

public static class ShopRegistration
{
    internal static void Configure(RegistrationPlan plan, ShopCatalog catalog)
    {
        plan.OnRegister(BuiltInFlows.Items, writer => catalog.BindAreaAdmission(writer));
        plan.OnRegister(BuiltInFlows.Customers, writer =>
        {
            catalog.AllowsNewOffer = writer.DeclareFunction<Func<ShopSession, Items.IGameItem, bool>>(static (_, _) => true, nameof(catalog.AllowsNewOffer));
            catalog.SupplierMarketAdjustment = writer.DeclareFunction<Func<SupplierQuote, decimal>>(static _ => 0m, nameof(catalog.SupplierMarketAdjustment));
            catalog.SupplierPlayerAdjustment = writer.DeclareFunction<Func<SupplierQuote, int>>(static _ => 0, nameof(catalog.SupplierPlayerAdjustment));
            catalog.CanSettleDay = writer.DeclareFunction<Func<ShopSession, bool>>(static _ => true, nameof(catalog.CanSettleDay));
            catalog.VisitInteractive = writer.DeclareFunction<Func<ShopSession, bool>>(static _ => true, nameof(catalog.VisitInteractive));
            catalog.ResumeVisit = writer.DeclareFunction<Func<ShopSession, bool>>(static _ => false, nameof(catalog.ResumeVisit));
        });
        plan.OnRegister(BuiltInFlows.NightServices, writer =>
        {
            catalog.Night = new ShopNightSchedule(writer);
            catalog.TryRouteOverflow = writer.DeclareFunction<Func<ShopGrid, Items.IGameItem, bool>>(static (_, _) => false, nameof(catalog.TryRouteOverflow));
        });
        plan.OnRegister(BuiltInFlows.PlayerProperties, writer => writer.OnPlayerCreated(player => player.Set(catalog)));
        plan.OnRegister(BuiltInFlows.OutsideDestinations, writer =>
        {
            catalog.GroundAdmission = writer.DeclareFunction<Func<ShopSession, Items.IGameItem, bool>>(static (_, _) => true, nameof(catalog.GroundAdmission));
            catalog.OpenTransit = writer.DeclareFunction<Func<ShopSession, bool>>(static _ => true, nameof(catalog.OpenTransit));
            catalog.EnterDestination = writer.DeclareFunction<Func<ShopSession, OutsideDestinationDefinition, bool>>(
                static (_, _) => true, nameof(catalog.EnterDestination));
        });
    }

    /// <summary>Assemble a per-shop component and serialize its named shop snapshot fields.
    /// Assembly runs before restoration. Both callbacks resolve the component currently installed on that shop.</summary>
    public static void RegisterShopState<T>(this ContentContext writer, Func<ShopSession, T> create,
        Action<T, JObject> write, Action<T, JObject> read) where T : class, IComponent
    {
        writer.RequireActive();
        if (create == null || write == null || read == null) throw new ArgumentNullException(
            create == null ? nameof(create) : write == null ? nameof(write) : nameof(read));
        var catalog = writer.Shop;
        catalog.OnShopCreated(shop => shop.Set<T>(create(shop)));
        catalog.OnSnapshot((shop, data) => { if (shop.TryGet<T>(out var state)) write(state, data); },
            (shop, data) => { if (shop.TryGet<T>(out var state)) read(state, data); });
    }

    /// <summary>Persist provider-owned visit fields, including while a visitor is still queued. The cursor is supplied for the active dialogue.</summary>
    public static void OnVisitSnapshot(this DefinitionWriter<CustomerDefinition> writer,
        Action<ShopVisit, JObject, string> write, Action<ShopVisit, JObject> read = null)
    {
        writer.RequireActive();
        writer.Shop.WriteVisitSnapshot += write ?? throw new ArgumentNullException(nameof(write));
        writer.Shop.ReadVisitSnapshot += read;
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
