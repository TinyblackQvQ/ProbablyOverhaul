using System;
using ProbablyOverhaul.Resources;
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
            catalog.VisitQueuePosition = writer.DeclareFunction<Func<ShopVisit, int, int, int>>(
                static (_, _, requested) => requested, nameof(catalog.VisitQueuePosition));
            catalog.BeforeAssembly(shop =>
            {
                var conversation = new Dialogue.DialogueSession();
                conversation.Completed += shop.ResumeTradeDialogue;
                shop.SetScoped(conversation);
                shop.SetScoped(new ShopDialogueHistory());
                shop.SetScoped(new ShopVisitQueue(shop));
                shop.SetScoped(new ShopItemActions(shop));
                shop.SetScoped(new ShopConfirmations(shop));
                shop.SetScoped(new ShopStorefront(shop));
                shop.SetScoped(new ShopCounterTrade(shop));
                shop.SetScoped(new ShopTravel(shop));
                shop.SetScoped(new ShopSalesHistory(shop));
                shop.SetScoped(new ShopServiceAccess(shop));
                shop.SetScoped(new ShopAttraction());
                shop.SetScoped(new ShopPhoneServices(shop));
                shop.Get<ShopTravel>().Attach();
            });
            catalog.CollectBarterReward = writer.DeclareFunction<Func<ShopSession, Items.IGameItem, bool>>(
                static (shop, item) => shop.TryGet<ICounterBarterDelivery>(out var delivery) && delivery.MoveToInventory(shop, item),
                nameof(catalog.CollectBarterReward));
            catalog.AllowsNewOffer = writer.DeclareFunction<Func<ShopSession, Items.IGameItem, bool>>(static (_, _) => true, nameof(catalog.AllowsNewOffer));
            catalog.SupplierMarketAdjustment = writer.DeclareFunction<Func<SupplierQuote, decimal>>(static _ => 0m, nameof(catalog.SupplierMarketAdjustment));
            catalog.SupplierPlayerAdjustment = writer.DeclareFunction<Func<SupplierQuote, int>>(static _ => 0, nameof(catalog.SupplierPlayerAdjustment));
            catalog.CustomerBudgetAdjustment = writer.DeclareFunction<Func<CustomerBudgetContext, long>>(
                static ctx => FactionRanks.Budget(ctx.Shop, ctx.Visit, ctx.Basis), nameof(catalog.CustomerBudgetAdjustment));
            catalog.CanSettleDay = writer.DeclareFunction<Func<ShopSession, bool>>(static _ => true, nameof(catalog.CanSettleDay));
            catalog.VisitInteractive = writer.DeclareFunction<Func<ShopSession, bool>>(static _ => true, nameof(catalog.VisitInteractive));
            catalog.ResumeVisit = writer.DeclareFunction<Func<ShopSession, bool>>(static _ => false, nameof(catalog.ResumeVisit));
        });
        plan.OnRegister(BuiltInFlows.NightServices, writer =>
        {
            catalog.Night = new ShopNightSchedule(writer);
            writer.OnShopCreated(shop =>
            {
                shop.Set(new ShopNightPhases(shop));
                shop.Set<IShopNightCycle>(new ShopNightCycle(shop));
            });
            catalog.TryRouteOverflow = writer.DeclareFunction<Func<ShopGrid, Items.IGameItem, bool>>(RouteOverflow, nameof(catalog.TryRouteOverflow));
        });
        plan.OnRegister(BuiltInFlows.PlayerProperties, writer => writer.OnPlayerCreated(player => player.Set(catalog)));
        plan.OnRegister(BuiltInFlows.OutsideDestinations, writer =>
        {
            catalog.GroundAdmission = writer.DeclareFunction<Func<ShopSession, Items.IGameItem, bool>>(static (_, _) => true, nameof(catalog.GroundAdmission));
            catalog.OpenTransit = writer.DeclareFunction<Func<ShopSession, bool>>(
                static shop => shop.Get<ShopTravel>().OutingRestNightsLeft == 0 && (!shop.HasDayCycle || shop.Get<ShopTravel>().LastOutingDay != shop.Day),
                nameof(catalog.OpenTransit));
            catalog.EnterDestination = writer.DeclareFunction<Func<ShopSession, OutsideDestinationDefinition, bool>>(
                static (_, _) => true, nameof(catalog.EnterDestination));
        });
    }

    /// <summary>Restore an optional component from its own section as soon as a queued or active visit is loaded.</summary>
    public static void RegisterVisitState<T>(this DefinitionWriter<CustomerDefinition> writer, ResourceId id,
        Func<ShopVisit, T> create) where T : class, IHostStateComponent
    {
        if (create == null) throw new ArgumentNullException(nameof(create));
        RegisterVisitState(writer, id, (_, visit) => create(visit));
    }

    /// <summary>Restore a visit capability that also interacts with its shop.</summary>
    public static void RegisterVisitState<T>(this DefinitionWriter<CustomerDefinition> writer, ResourceId id,
        Func<ShopSession, ShopVisit, T> create) where T : class, IHostStateComponent
    {
        writer.RequireActive();
        if (id.Kind != "component") throw new ArgumentException("Expected a component ID.", nameof(id));
        if (create == null) throw new ArgumentNullException(nameof(create));
        writer.Record(id, id, nameof(RegisterVisitState));
        writer.Shop.VisitStateReaders[id.FullId] = (shop, visit, data, factory) =>
        {
            var component = create(shop, visit);
            if (component == null || !component.StateId.Equals(id)) throw new InvalidOperationException("Mismatched visit component: " + id);
            visit.Set(component);
            component.RestoreState(data, factory);
        };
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

    private static bool RouteOverflow(ShopGrid origin, Items.IGameItem item)
    {
        var shop = origin.Session;
        var travel = shop.Get<ShopTravel>();
        if (origin == travel.AwayCounter || origin == travel.AwayStock) return origin.PlaceInFirstSpace(item);
        foreach (var area in ProductionOverflowOrder)
        {
            var grid = shop.HomeGrid(area);
            if (shop.Accepts(item, area) && grid.PlaceInFirstSpace(item)) return true;
        }
        return false;
    }
    private static readonly ShopArea[] ProductionOverflowOrder = { ShopArea.Counter, ShopArea.Storage, ShopArea.DisplayCase, ShopArea.FrontCounter };
}
