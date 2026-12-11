using ProbablyOverhaul.Players;
using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using static ProbablyOverhaul.Gameplay.StockItem;

namespace ProbablyOverhaul.Story.Content;

internal static class GeorgioVisits
{
    private static readonly DialogueText Georgio = StoryVisit.Name("name_georgio");

    private static readonly CustomerBusinessStatistics accounts = new(
        onArrival: (ledger, day) => ledger.Record(BusinessStatEvent.GeorgioVisit, day),
        onPurchase: (ledger, day, receipt) =>
        {
            ledger.Record(BusinessStatEvent.StockPurchase, day, receipt.Price);
            ledger.Record(BusinessStatEvent.GeorgioPurchase, day, receipt.Price);
        });
    internal static void TrackVisit(ShopSession _, ShopVisit visit) => visit.Set<ICustomerBusinessStatistics>(accounts);

    internal static void Register(RegistrationPlan plan)
    {
        void Seller(string id, string prefix, int length, int discount, Action<ShopSession> stock,
            int stockAt = 0, int playerLine = 0, int bounty = 0)
        {
            new StoryVisit("georgio/" + id, id, "Georgio", null, (shop, _, key) =>
            {
                int n = int.Parse(key);
                bool player = n == playerLine;
                return new DialogueLine(player ? (DialogueText)"PLAYER" : Georgio,
                    StoryVisit.Text(prefix + (player ? "player_1" : key)), n == length ? null : (n + 1).ToString(),
                    n == (stockAt == 0 ? length : stockAt) ? () => stock(shop) : null);
            }, trade: new CustomerTrade(), dismissable: true, assemble: visit =>
            {
                if (discount > 0) visit.Set<IWholesaleOffer>(new WholesaleOffer(discount));
                if (bounty > 0)
                {
                    visit.Set<IWantedCustomer>(new WantedCustomer(visit, bounty));
                    if (visit.TryGet<ICounterSecuritySubject>(out var behavior) && behavior.Profile is { } person)
                        person.NonShootable = true;
                    visit.Set<IArrestConversation>(new StoryArrest(new[] { "arrest_client", "arrest_officer_1", "arrest_officer_2" }));
                    visit.Set<ITradeConversation>(new TradeReplies(visit, "name_georgio", true, false, false, customDoneLines: 2));
                }
            }).Register(plan, CustomerPortraits.Fixed("george"), GeorgioVisits.TrackVisit);
        }
        plan.OnPostRegister(BuiltInFlows.Items, w =>
        {
            GeorgioGoods.Register(w, "scrap_metal", new ResourceId("ps", "customer", "georgio1"), true);
            GeorgioGoods.Register(w, "large_bottled_water", new ResourceId("ps", "customer", "georgio1_1"), false);
        });
        void OfferDisguised(ShopSession shop, string id)
        {
            for (int i = 0; i < 4; i++)
                ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item(id), item => item.Get<GeorgioGoods>().Disguise());
        }
        Seller("georgio1", "dialog_georgio_intro_", 5, 15, shop => OfferDisguised(shop, "scrap_metal"));
        Seller("georgio1_1", "dialog_georgio_intro2_", 5, 75, shop => OfferDisguised(shop, "large_bottled_water"));
        Seller("georgio_backpack", "dialog_georgio_backpack_", 3, 40, shop => ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item("kids_backpack_large")));
        Seller("georgio2", "dialog_georgio2_", 4, 25, shop =>
        {
            ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item("packet_red_cigarette"), it => it.Get<ICigaretteMarkings>().SetMarks(1, 3, 0, 0, true));
            ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item("packet_red_cigarette"), it => it.Get<ICigaretteMarkings>().SetMarks(-1, -1, -1, 1, true, damagedBox: true));
        });
        Seller("georgio3", "dialog_georgio3_", 5, 25, shop =>
        {
            foreach (var id in new[] { "birth_control_pill", "birth_control_pill", "birth_control_pill", "box_tampon", "shampoo",
                "toilet_paper", "toilet_paper", "toilet_paper", "toothpaste" })
                ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item(id), it => it.Get<IStolenGoods>().SetStolen(true));
        }, 3, 4, 100);
        Seller("georgio4", "dialog_georgio4_", 8, 0, shop => CrateLoot.Offer(shop, "evidence"), 4, 5, 100);
        new StoryVisit("georgio/luck_gift", "georgio_luck_intro", "Georgio", null,
            StoryVisit.Lines("name_georgio", "dialog_georgio_luck_intro_", 3), onEnd: (shop, _) =>
                shop.GiveCounterItem(Item("liquid_luck"), ShopArea.FrontCounter)).Register(plan, CustomerPortraits.Fixed("george"), GeorgioVisits.TrackVisit);
        Seller("georgio_luck_sale", "dialog_georgio_luck_sale_", 2, 20, shop =>
        {
            for (int i = 0; i < 3; i++) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item("liquid_luck"));
        });
        new StoryVisit("georgio/assistance", "georgio_assistance", "Georgio", null, (shop, _, key) =>
        {
            if (key == "5") return new DialogueLine(Georgio, StoryVisit.Text("dialog_georgio_assist_5", 50, 3), choices: new[] {
                new DialogueChoice(StoryVisit.Text("dialog_georgio_assist_choice_accept", 50), "yes", () =>
                {
                    shop.Player.Get<IPlayerWallet>().Add(-50);
                    shop.GetOutingEvents().StartOutingEvent(shop.Catalog.Results.Get(BuiltInFlows.OutingEvents)[OutingEvents.Key("georgio_assistance")], 3);
                }, () => shop.Player.Get<IPlayerWallet>().Balance >= 50 && shop.GetOutingEvents() != null),
                new DialogueChoice(StoryVisit.Text("dialog_georgio_loan_choice_decline"), "no") });
            if (key == "no") return new DialogueLine(Georgio, StoryVisit.Text("dialog_georgio_assist_decline_1"));
            if (key == "yes" || key == "paid") return new DialogueLine(Georgio,
                StoryVisit.Text("dialog_georgio_assist_accept_" + (key == "yes" ? 1 : 2)), key == "yes" ? "paid" : null);
            return new DialogueLine(Georgio, StoryVisit.Text("dialog_georgio_assist_" + key), (int.Parse(key) + 1).ToString());
        }).Register(plan, CustomerPortraits.Fixed("george"), GeorgioVisits.TrackVisit);
        new StoryVisit("georgio/waste_return", "georgio_nuclear_waste", "Georgio", null,
            StoryVisit.Lines("name_georgio", "dialog_georgio_nuclear_", 4, (n, shop, _) =>
            {
                if (n != 3) return;
                var state = shop.Player.Get<StoryFlags>();
                for (int i = state.Get<int>("georgio.nuclearWasteDumped"); i > 0; i--)
                    shop.GiveCounterItem(Item("nuclear_waste"), ShopArea.FrontCounter);
                state.Remove("georgio.nuclearWasteDumped");
                state.Remove("georgio.wasteVisitQueued");
            }), recurring: true).Register(plan, CustomerPortraits.Fixed("george"), GeorgioVisits.TrackVisit);
    }
}
