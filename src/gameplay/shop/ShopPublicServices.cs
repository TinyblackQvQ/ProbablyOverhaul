using System.Globalization;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

internal static class ShopPublicServices
{
    internal static readonly WantedBulletin PrintedBulletin = new(
        Notice("wanted1"), Notice("wanted2"), Notice("wanted3"), Notice("wanted4"), Notice("wanted5"),
        Notice("wanted6"), Notice("wanted7"), Notice("wanted8"), Notice("wanted9"));
    private static ResourceId Notice(string key) => new("ps","wanted_notice",key);

    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.WantedNotices, w =>
        {
            w.OnShopCreated(shop => shop.Set<ICounterShotDialogue>(CounterShotDialogue.Instance));
            int[] rewards = { 300, 450, 100, 300, 1500, 400, 125, 125, 300 };
            for (int i = 0; i < rewards.Length; i++)
            {
                var notice = Notice("wanted" + (i + 1));
                w.Register(new WantedNotice(notice, w.Texts.Bind(notice, "name"), rewards[i].ToString(CultureInfo.InvariantCulture)));
            }
        });
        plan.OnRegister(BuiltInFlows.PlayerProperties, ShopReputationProperties.Register);
        plan.OnRegister(BuiltInFlows.Factions, w =>
        {
            void Faction(string id, string color)
            {
                var key = new ResourceId("ps", "faction", id);
                var faction = new FactionDefinition(key, w.Texts.Bind(key, "name"), color,
                    id == "black_market" ? (binding, standing) => binding.Own(standing.AddLossMultiplier(2)) : null);
                faction.Ranks = FactionRanks.For(w, id, w.Texts.ForSource(w.Source));
                w.Register(faction);
                if (id == "cartel") w.ReplaceMain(faction.Visible, shop => shop.Player.Get<PlayerProperties>().TryGet(ShopPlayerProperties.CartelAccess, out bool access) && access);
            }
            Faction("lower_level", "645355"); Faction("upper_level", "743d70"); Faction("security", "853737");
            Faction("black_market", "44464c"); Faction("revolution", "413f2d"); Faction("cartel", "44464c");
        });
        plan.OnRegister(BuiltInFlows.PhoneContacts, w =>
        {
            var contact = new ResourceId("ps", "phone_contact", "wild");
            DialogueText Line(string field) => w.Texts.Bind(contact, field);
            var name = Line("name");
            var greeting = Line("greeting");
            var prompt = Line("prompt");
            var browse = Line("browse");
            var endCall = Line("end_call");
            var services = Line("services");
            var goodbye = Line("goodbye");
            w.Register(new PhoneContactDefinition(contact, 8376, (shop, quickDial) =>
                new Conversation(quickDial ? "2" : "1", key => key switch
                {
                    "1" => new DialogueLine(name, greeting, "2"),
                    "2" => new DialogueLine(name, prompt, null, null,
                        new DialogueChoice(browse, "services"), new DialogueChoice(endCall, "end")),
                    "services" => new DialogueLine(name, services) { Enter = shop.Get<ShopServiceAccess>().OpenNetworkServices },
                    _ => new DialogueLine(name, goodbye)
                }), directoryCooldown: _ => 0) { DirectoryName = name });
        });
        plan.OnRegister(BuiltInFlows.Categories, writer => writer.RegisterCategory("protected_property").ShowInTooltip = false);
        ScavengingScannerDefinition.Configure(plan);
        DumpingGroundLoot.Register(plan);
        DumpingGroundActivity.RegisterNews(plan);
        ShopImprovements.Register(plan);
        TradeFeedback.Configure(plan);
        SupplierContacts.Register(plan);
        OutingEvents.Register(plan);
        CommissaryStock.Register(plan);
        plan.OnRegister(BuiltInFlows.OutsideDestinations, (w, results) =>
        {
            void Route(string id, System.Func<ShopSession, bool> discovered, OutingActivity activity = null, ResourceId? window = null, DestinationMerchant merchant = null, System.Action<ShopSession> leave = null, bool allowsWaste = false, Dialogue.DialogueText warning = null)
            {
                var key = new ResourceId("ps", "outside_destination", id);
                w.Register(new OutsideDestinationDefinition(key, id, _ => { }, leave, discovered: discovered)
                { AllowsHazardousWaste = allowsWaste, LeaveWarning = warning, Title = w.Texts.Bind(key, "title"), StageArtwork = id, Activity = activity, ActivityWindow = window, Merchant = merchant, Ambience = new ResourceId("ps", "sound", "shop/ambient/" + id) });
            }
            w.Register(new Scavenging.ScavengingDestination(results.Get(ShopLoot.Tables)[DumpingGroundLoot.Key],
                results.Get(BuiltInFlows.Items), w.Texts.ForSource(w.Source))
            {
                AllowsHazardousWaste = true, Title = w.Texts.Bind(OutingEvents.Dump, "title"), StageArtwork = "dumping_ground",
                ActivityWindow = Unity.ShopWindows.Scavenging, Ambience = new ResourceId("ps", "sound", "shop/ambient/dumping_ground")
            });
            Route("commissary", shop => shop.Player.Get<StoryFlags>().Get<bool>(ShopStoryContent.StampsIntroduced) && shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.CommissaryAccess), window: Unity.ShopWindows.Commissary);
            Route("dr_jackson", shop => shop.Player.Get<StoryFlags>().Get<bool>(ShopStoryContent.JacksonIntroduced) &&
                !shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.SupplierBoycott), merchant: new DestinationMerchant(WaterMerchants.OutingMerchant, 14, 21),
                warning: w.Texts.Bind(OutingEvents.Jackson, "leave_warning"));
        });
    }
}
