using ProbablyOverhaul.NewGame;
using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Trading;

internal static class VisitTradeRegistration
{
    private static readonly DialogueText noLuxuryLine = new("Dialogue", "dialogue_no_luxury");

    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.BargainingRules, writer =>
            writer.Register(new BargainingRulesDefinition(BargainingRulesDefinition.DefaultId)));
        plan.OnRegister(BuiltInFlows.Customers, writer =>
        {
            writer.RegisterVisitState<ICounterBarterGoods>(CounterBarterGoods.Id, static visit => new CounterBarterGoods(visit));
            var stock = writer.DeclareFunction<Func<ShopSession, ShopVisit, ICustomerStock>>(
                static (shop, visit) => new CustomerStock(shop, visit), nameof(ShopCatalog.CreateCustomerStock));
            writer.Shop.CreateCustomerStock = stock;
            writer.RegisterVisitState(VisitTradeStock.Id, AssembleStock);
            writer.OnPreparingVisit(Prepare);
            writer.OnPreparedVisit(Finish);
        });
    }

    private static VisitTradeStock AssembleStock(ShopSession shop, ShopVisit visit)
    {
        if (!visit.TryGet<VisitTradeStock>(out var state)) visit.Set(state = new VisitTradeStock(shop, visit));
        if (!visit.TryGet<ICustomerStock>(out _)) visit.Set(shop.Catalog.CreateCustomerStock.Value(shop, visit));
        return state;
    }

    private static void Prepare(VisitAssembly assembly)
    {
        var shop = assembly.Shop;
        var visit = assembly.Visit;
        AssembleStock(shop, visit);
        var trade = assembly.Customer.Trade;
        if (trade == null) return;
        if (assembly.Fresh) visit.Get<VisitTrading>().InitializeBudget(assembly.Customer.StartingBudget.Value(shop), trade.RequireVariety);
        shop.Catalog.Results.Get(BuiltInFlows.BargainingRules).TryGet(BargainingRulesDefinition.DefaultId, out var rules);
        var bargaining = new CustomerBargaining(shop, visit, trade, rules);
        visit.Set<IBargaining>(bargaining);
        visit.Set<IBargainForecast>(bargaining);
        visit.Set<IVisitPressure>(bargaining);
        var buyer = new CustomerTradeAbility(visit, shop.Day, assembly.Customer, shop.Get<RunOpening>().RetailMarkupPercent, shop.GetMarketPrices());
        visit.Set<ITradeAbility>(buyer);
        if (trade.AcceptsDonations) visit.Set<IDonationOffer>(buyer);
    }

    private static void Finish(VisitAssembly assembly)
    {
        var visit = assembly.Visit;
        var trade = assembly.Customer.Trade;
        if (trade?.BuysItems == true)
        {
            var inner = visit.TryGet<ICounterItemObserver>(out var existing) ? existing : null;
            visit.Set<ICounterItemObserver>(new LuxuryWaterCounterObserver(inner));
        }
        if (!assembly.Fresh) return;
        if (trade?.BuysItems == true)
        {
            int chance = assembly.Customer.RefuseContrabandChance.Value(assembly.Shop) ??
                (visit.TryGet<ICustomerIdentity>(out var identity) && identity.IsSecurityOfficer ? 100 : 0);
            visit.Get<VisitTrading>().RefusesContraband |= chance >= 100 || chance > 0 && GameplayRandom.Current.Next(100) < chance;
        }
        if (visit.Get<VisitTrading>().Budget is long basis)
            visit.Get<VisitTrading>().Budget = assembly.Shop.Catalog.CustomerBudgetAdjustment.Value(
                new CustomerBudgetContext(assembly.Shop, visit, basis));
    }

    private sealed class LuxuryWaterCounterObserver : ICounterItemObserver
    {
        private readonly ICounterItemObserver inner;
        private IGameItem lastReacted;
        internal LuxuryWaterCounterObserver(ICounterItemObserver inner) => this.inner = inner;
        public void OnCounterItem(ShopSession shop, ShopVisit visit, IGameItem item)
        {
            inner?.OnCounterItem(shop, visit, item);
            if (!shop.Counter.Contains(item) || VisitTradeStock.Contains(shop.CurrentVisit, item) || shop.Get<DialogueSession>().IsActive ||
                ReferenceEquals(lastReacted, item) || !CustomerTradeAbility.RefusesLuxuryItem(visit, item)) return;
            lastReacted = item;
            var speaker = shop.CurrentCustomerName;
            shop.Get<DialogueSession>().Open(new Conversation("0",
                _ => new DialogueLine(speaker, noLuxuryLine) { AllowsTrade = true }, allowsDismiss: true));
        }
    }
}
