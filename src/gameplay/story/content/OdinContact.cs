using ProbablyOverhaul.Players;
using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Story.Content;

internal static class OdinContact
{
    private static readonly ResourceId[] buys = Array.ConvertAll(
        new[] { "ammunition", "weapon", "melee_weapon", "access_card", "munition", "supply_crate", "armor", "poison" },
        key => new ResourceId("ps", "category", key));
    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.PhoneContacts, w => w.Register(new PhoneContactDefinition(new ResourceId("ps", "phone_contact", "odin"), 51189, (shop, _) => Answer(shop), directoryCooldown: shop =>
            {
                var flags = shop.Player.Get<StoryFlags>();
                return flags.Get<bool>("odin.available") && !flags.Get<bool>("odin.unavailable")
                    ? Math.Max(0, flags.Get<int>("odin.nextCall") - shop.Day) : null;
            }) { DirectoryName = StoryVisit.Name("name_odin") }));
        var terms = new CustomerTrade((_, item) => Array.Exists(buys, key => item.Categories.Contains(key)) ? TradeValue.Of(item) : null,
            shop => shop.Player.Get<StoryFlags>().Get("odin.budget", 350), acceptsRetailMarkup: true,
            bidAdjustmentPercent: (_, item) => item.HeldRestriction() switch { 1 => -17, 2 => -35, 3 => -50, 4 => -75, _ => 0 });
        new StoryVisit("odin/requested_visit", "wanted4Normal", "Odin",
            (shop, _) => shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.PostedFugitivesVisit) &&
                shop.Player.Get<StoryFlags>().Get<int>("odin.visitDay") == shop.Day && !shop.Player.Get<StoryFlags>().Get<bool>("odin.unavailable"),
            StoryVisit.Lines("name_odin", "dialog_wanted4normal_", 3), trade: terms, recurring: true, dismissable: true, assemble: visit => WantedEncounters.Odin(visit,350))
            .Register(plan, CustomerPortraits.Fixed("wanted4"));
        plan.OnPostRegister(BuiltInFlows.Customers, (w, results) =>
        {
            var categories = results.Get(BuiltInFlows.Categories);
            var interests = new CustomerInterests(Array.ConvertAll(buys, categories.Get));
            if (w.Shop.TryGetCustomer(OpeningSchedule.Customer("wanted4Normal"),out var odin))
                odin.Extend(v =>
                {
                    v.Set<ICustomerInterests>(interests);
                    v.Set<ITradeConversation>(new TradeReplies(v,"name_odin",false,true));
                });
        });
        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(
            new ResourceId("ps","story","odin/budget"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.Get<ShopCounterTrade>().TradeCompleted, trade =>
                {
                    if (trade.Visit.Customer.Id != "wanted4Normal" || trade.Direction != TradeDirection.PlayerSells) return;
                    var flags = shop.Player.Get<StoryFlags>();
                    decimal gain = trade.Price >= 15 ? decimal.Truncate(trade.Price * .15m) : trade.Price >= 10 ? 2 : trade.Price >= 8 ? 1 : 0;
                    flags.Set("odin.budget", (int)Math.Min(1500, flags.Get("odin.budget",350) + gain));
                });
            }, initiallyActive: true)));
    }
    private static IConversation Answer(ShopSession shop)
    {
        var flags = shop.Player.Get<StoryFlags>();
        if (!flags.Get<bool>("odin.available") || flags.Get<bool>("odin.unavailable") || flags.Get<int>("odin.nextCall") > shop.Day ||
            shop.CurrentVisit?.Customer.Id is "wanted4" or "wanted4Normal") return null;
        var name = StoryVisit.Name("name_odin");
        DialogueText T(string key, params object[] args) => new("PhoneDialogue", key, args);
        bool blacklisted = shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.RevolutionBuyerBoycott);
        string first = blacklisted ? "black1" : shop.GetMarketEvents()?.IsActive(MarketContent.Crackdown) == true ? "crack1" : "offer";
        return new Conversation(first, key => key switch
        {
            "black1" => new(name,T("odin_blacklisted1"),"black2"),
            "black2" => new(name,T("odin_blacklisted2"),"black3"),
            "black3" => new(name,T("odin_blacklisted3"),leave: () => flags.Set("odin.available", false)),
            "crack1" => new(name,T("odin_crackdown1"),"crack2"),
            "crack2" => new(name,T("odin_crackdown2")),
            "offer" => new(name,T("odin_regular1"),null,null,new DialogueChoice(T("odin_yes"),"hold", () =>
            {
                flags.Set("odin.visitDay", checked(shop.Day + 2));
                flags.Set("odin.nextCall", checked(shop.Day + 5));
            }),new DialogueChoice(T("odin_no"),"bye")),
            "hold" => new(name,T("odin_hold"),"drop"),
            "drop" => new(name,T("odin_dropby",2)),
            _ => new(name,T("odin_goodbye"))
        });
    }
}
