using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Trading;

internal static class VisitTradeRegistration
{
    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.BargainingRules, writer =>
            writer.Register(new BargainingRulesDefinition(BargainingRulesDefinition.DefaultId)));
        plan.OnRegister(BuiltInFlows.Customers, writer =>
        {
            writer.OnPreparingVisit(Prepare);
            writer.OnPreparedVisit(Finish);
        });
    }

    private static void Prepare(VisitAssembly assembly)
    {
        var shop = assembly.Shop;
        var visit = assembly.Visit;
        var trade = assembly.Customer.Trade;
        if (trade == null) return;
        if (assembly.Fresh) visit.InitializeBudget(assembly.Customer.StartingBudget.Value(shop), trade.RequireVariety);
        shop.Catalog.Results.Get(BuiltInFlows.BargainingRules).TryGet(BargainingRulesDefinition.DefaultId, out var rules);
        var bargaining = new CustomerBargaining(shop, visit, trade, rules);
        visit.Set<IBargaining>(bargaining);
        visit.Set<IBargainForecast>(bargaining);
        visit.Set<IVisitPressure>(bargaining);
        var buyer = new CustomerTradeAbility(visit, shop.Day, assembly.Customer, shop.RetailMarkupPercent, shop.GetMarket());
        visit.Set<ITradeAbility>(buyer);
        if (trade.AcceptsDonations) visit.Set<IDonationOffer>(buyer);
    }

    private static void Finish(VisitAssembly assembly)
    {
        if (!assembly.Fresh) return;
        var visit = assembly.Visit;
        var trade = assembly.Customer.Trade;
        if (trade?.BuysItems == true)
        {
            int chance = assembly.Customer.RefuseContrabandChance.Value(assembly.Shop) ??
                (visit.TryGet<ICustomerIdentity>(out var identity) && identity.IsSecurityOfficer ? 100 : 0);
            visit.RefusesContraband |= chance >= 100 || chance > 0 && GameplayRandom.Current.Next(100) < chance;
        }
        if (visit.Budget is long basis)
            visit.Budget = assembly.Shop.Catalog.CustomerBudgetAdjustment.Value(
                new CustomerBudgetContext(assembly.Shop, visit, basis));
    }
}
