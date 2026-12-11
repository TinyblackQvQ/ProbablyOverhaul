using System;
using System.Globalization;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

internal static class CounterMerchants
{
    internal static CustomerDefinition Visitor(DefinitionWriter<CustomerDefinition> w, ResourceId id, string name,
        Action<ShopVisit> portrait, int lines, Action<ShopSession> complete, CustomerTrade trade = null,
        bool dismissable = true, Func<ShopSession, int, int> nextLine = null)
    {
        var speaker = w.Texts.Bind(id, "name");
        var dialogue = new TextRef[lines];
        for (int i = 0; i < lines; i++) dialogue[i] = w.Texts.Bind(id, "line_" + (i + 1).ToString(CultureInfo.InvariantCulture));
        var customer = CustomerDefinition.Invited(id, name, _ => { });
        customer.LocalizedName = speaker;
        customer.Trade = trade;
        customer.Extend(portrait);
        customer.Extend((shop, visit) => visit.Set<IConversation>(new Conversation("1", cursor =>
        {
            int index = int.Parse(cursor, CultureInfo.InvariantCulture);
            int next = nextLine?.Invoke(shop, index) ?? index + 1;
            return new DialogueLine(speaker, dialogue[index - 1], next > lines ? null : next.ToString(CultureInfo.InvariantCulture),
                next > lines ? () => complete(shop) : null);
        }, dismissable)));
        w.Register(customer);
        return customer;
    }

    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Customers, w =>
        {
            Visitor(w, new ResourceId("ps", "customer", "evidence_seller"), "Evidence seller",
                CustomerPortraits.BlackMarket, 2, shop => CrateLoot.Offer(shop, "evidence"), new CustomerTrade());
            var meteor = new ResourceId("ps", "market_event", "meteor_shower");
            Visitor(w, new ResourceId("ps", "customer", "lucky_scavenger"), "Scavenger", CustomerPortraits.Scavenger, 3, shop =>
            {
                CrateLoot.Offer(shop, "engineering", stolen: false);
                if (shop.Day < int.MaxValue && shop.Catalog.Results.Get(BuiltInFlows.MarketEvents).TryGet(meteor, out var occurrence))
                    shop.GetMarketEvents()?.Schedule(occurrence, shop.Day + 1, announced: false);
            }, new CustomerTrade());
        });
    }
}
