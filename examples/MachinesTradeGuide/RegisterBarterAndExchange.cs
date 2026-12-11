using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace MachinesTradeGuide;

public static class RegisterBarterAndExchange
{
    public static void Register(RegistrationPlan plan)
    {
        var scrap = new ResourceId("ps", "item", "scrap_metal");
        var filter = new ResourceId("ps", "item", "water_filter");

        plan.OnRegister(BuiltInFlows.BarterStock, stock =>
        {
            stock.Register(new BarterStockOption(
                id: new ResourceId("mtguide", "barter_stock", "extra_scrap"),
                customer: new ResourceId("ps", "customer", "normalFoodBarter"),
                order: 40,
                chancePercent: 25,
                items: new[] { scrap, scrap }));
        });

        plan.OnRegister(UndergroundExchangeOffer.Definitions, offers =>
        {
            var id = new ResourceId("mtguide", "exchange_offer", "scrap_for_filter");
            var desc = offers.Texts.ForSource("mtguide").Bind(id, "desc", "Trade 2 scrap metal for 1 water filter.");
            offers.Register(new UndergroundExchangeOffer(
                id, priority: 2, promotional: false, desc,
                conditions: new System.Predicate<ProbablyOverhaul.Items.IGameItem>[]
                {
                    item => item.Definition.Id.Equals(scrap),
                    item => item.Definition.Id.Equals(scrap)
                },
                reward: (shop, _, output) => output.Add(shop.ItemFactory.Create(filter))));
        });
    }
}
