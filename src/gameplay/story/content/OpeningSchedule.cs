using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

/// <summary>REV13 opening customer order. A visit is assembled only when its customer definition is available.</summary>
internal static class OpeningSchedule
{
    private static readonly string[][] days =
    {
        new[] { "mentor", "food_scav_story", "spacerFoodStory", "spacerFoodStory2", "wanted_intro" },
        new[] { "junker2", "lowerRepairman", "food_scav_story2", "mentorAfterhours" },
        new[] { "mentor_visual_inspection", "story_cigarette_vendor", "spacerFoodI", "scavGeneral", "wanted3" },
        new[] { "story_cigarette_vendor2", "upperLowerVisitor", "lower_level_flexi_buyer", "insuranceIntroduction" },
        new[] { "story_scrap_seller", "lower_level_flexi_buyer", "scavGenericFoodSeller", "mentor_display_case" },
        new[] { "storyFoodBarter", "lower_level_flexi_buyer", "inventorIntro" },
        new[] { "wild2", "scavGeneral", "mentor_event_tip" },
        new[] { "mentor_bargain", "food_scav_story3", "lower_level_flexi_buyer", "appraisalBoardIntro", "inventor" },
        new[] { "wanted_intro2", "lowerLevelChemist", "offDutyOfficerStoryTreat", "scavAppraisal" },
        new[] { "janitorIntroduction", "wanted4", "maintenanceWorker", "scavGeneral" },
        new[] { "scavStamp", "lucky_scavenger" },
        new[] { "scavStamp", "scavGeneral", "inventor" },
        new[] { "shadyPharma", "addictBarter", "thief", "foodieTourist" },
        new[] { "mentor_outro", "shadyCustomerInformation" }
    };
    private static readonly ResourceId Inventor = Customer("inventor");
    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.StoryEvents, (writer, results) =>
        {
            var showcase = new ShowcaseVisitors(results.Get(BuiltInFlows.Categories));
            var supplied = results.Get(BuiltInFlows.Customers).ToDictionary(c => c.Id);
            var visits = days.Select(row => row.Select(Customer).Where(supplied.ContainsKey).Select(id => supplied[id]).ToArray()).ToArray();
            supplied.TryGetValue(Customer("lower_level_flexi_buyer"), out var buyer);
            writer.Register(StoryEventDefinition.Listen(ResourceId.Parse("ps::story/opening/customers"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.Events.GetEvent<OpeningShopCustomers>(), opening =>
                {
                    var day = opening.Queue;
                    showcase.Generate(shop, day);
                    if (shop.Get<RunOpening>().SkipIntro && day.Day == 1)
                    {
                        day.Enqueue(new ShopVisit(Customer("scavGeneral")));
                        var suppliers = OpeningSuppliers.Pool;
                        day.Enqueue(new ShopVisit(Customer(suppliers[Gameplay.GameplayRandom.Current.Next(suppliers.Length)])));
                    }
                    if (shop.Get<RunOpening>().SkipIntro && day.Day == 2 && Allowed("wanted4", shop, scope)) day.Enqueue(new ShopVisit(Customer("wanted4")));
                });
                scope.On(shop.Events.GetEvent<GenerateShopCustomers>(), day =>
                {
                    if (!shop.Get<RunOpening>().SkipIntro && day.Day <= visits.Length)
                        foreach (var guest in visits[day.Day - 1])
                        {
                            var id = guest.Id;
                            if (!Allowed(id.Id, shop, scope)) continue;
                            day.Enqueue(new ShopVisit(id, id.Id == "lowerLevelChemist" ? new JObject { ["carryContraband"] = true } : null));
                        }
                    if (day.Day >= 12 && day.Day % 7 == 5 && !day.Contains(Inventor) &&
                        !shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.SupplierBoycott))
                        day.TryEnqueue(new ShopVisit(Inventor));
                    // HandleContentUnlockClient contributes independently of the tutorial.
                    if (buyer != null && (day.Day % 7 == 6 || day.Day >= 50 && day.Day % 7 == 3))
                        day.Enqueue(new ShopVisit(buyer.Id));
                });
            }, initiallyActive: true));
        });
    }

    private static bool Allowed(string id, ShopSession shop, StoryEventScope scope)
    {
        switch (id)
        {
            case "inventor":
                return !shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.SupplierBoycott);
            case "wanted_intro":
            case "wanted3":
            case "wanted4":
                return shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.PostedFugitivesVisit);
            case "janitorIntroduction":
                return !shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.JanitorialMembership) && shop.Player.Get<StoryFlags>().Get<bool>("sawyer.dead") == false;
            case "scavAppraisal":
                return shop.Player.Get<StoryFlags>().Get<bool>("appraisal.member");
            default: return true;
        }
    }

    internal static ResourceId Customer(string id) => new("ps", "customer", id);


}
