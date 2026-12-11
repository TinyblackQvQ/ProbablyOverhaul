using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using System.Globalization;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class ShopStoryContent
{

    internal static readonly string AugIntroducedDay = new ResourceId("ps", "story_flag", "aug_introduced_day").FullId;
    internal static readonly string AugIntroduced = new ResourceId("ps", "story_flag", "aug_introduced").FullId;
    internal static readonly string SidearmUnlocked = new ResourceId("ps", "story_flag", "sidearm_unlocked").FullId;
    internal static readonly string JacksonIntroduced = new ResourceId("ps", "story_flag", "jackson_introduced").FullId;
    internal static readonly string StampsIntroduced = new ResourceId("ps", "story_flag", "stamps_introduced").FullId;

    internal static readonly ResourceId Paper = ResourceId.Parse("ps::item/tutorial_page");
    internal static readonly ResourceId PaperNote = ResourceId.Parse("ps::item/handnote");
    internal static readonly ResourceId Token = ResourceId.Parse("ps::item/scav_token");

    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            PaperItem(w, Paper, ShapeGrid.Rectangle(2, 2), "Title", "Items/itematlas", "tutorial_page", 0);
            PaperItem(w, PaperNote, ShapeGrid.Rectangle(2, 2), "Handwritten Note", "Items/items_misc", "handnote", 0);
            PaperItem(w, Token, ShapeGrid.Rectangle(1, 2), "Scav Token", "Items/itematlas", "scav_medal", 100);
        });
        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(
            ResourceId.Parse("ps::story/shop/dialogue_recorder"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.Track(shop.Get<ShopDialogueHistory>().Listen(shop));
            }, initiallyActive: true)));
        plan.OnRegister(BuiltInFlows.StoryCalendar, CharacterCalendar.RegisterVanilla);
        plan.OnRegister(BuiltInFlows.CustomerProfiles, CustomerReception.RegisterVanilla);
        plan.OnPostRegister(BuiltInFlows.Customers, (writer, results) =>
            CustomerReception.SyncRegisteredCustomers(writer, results.Get(BuiltInFlows.CustomerProfiles)));
        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(
            ResourceId.Parse("ps::story/character_calendar"), ShopSession.StoreScene, CharacterCalendar.Mount, initiallyActive: true)));

        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(
            ResourceId.Parse("ps::story/mentor/skip_intro"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                if (shop.Get<RunOpening>().SkipIntro)
                {
                    shop.Get<ShopServiceAccess>().IntroduceService(Insurance);
                    shop.Get<ShopServiceAccess>().IntroduceService(Janitorial);
                    shop.Player.Get<StoryFlags>().Set("tutorial.bargainingIntroduced", true);
                }
                scope.Finish();
            }, initiallyActive: true)));

        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(
            ResourceId.Parse("ps::story/mentor/morning_deliveries"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                if (shop.Get<RunOpening>().SkipIntro || shop.Day > 13) { scope.Finish(); return; }
                scope.On(shop.ShutterOpened, morning =>
                {
                    switch (morning.Day)
                    {
                        case 2:
                            shop.GiveCounterItem(Gameplay.StockItem.Item("tutorial_book"), ShopArea.FrontCounter);
                            GiveMentorPage(shop, "wholesale");
                            break;
                        case 4:
                            shop.GiveCounterItem(Gameplay.StockItem.Item("labeler"), ShopArea.FrontCounter);
                            GiveMentorPage(shop, "labels");
                            break;
                        case 6:
                            GiveMentorPage(shop, "upgrades");
                            GiveMentorPage(shop, "barter");
                            break;
                        case 9:
                            GiveMentorPage(shop, "contraband");
                            GiveMentorPage(shop, "inspection");
                            shop.Player.Get<StoryFlags>().Set("tutorial.contrabandIntroduced", true);
                            break;
                        case 13:
                            GiveMentorPage(shop, "stolen");
                            shop.Player.Get<StoryFlags>().Set("tutorial.stolenIntroduced", true);
                            scope.Finish();
                            break;
                    }
                });
            }, initiallyActive: true)));

        new StoryVisit("mentor/display_case","mentor_display_case","Mentor",null,(shop,_,key) =>
        {
            int step = int.Parse(key,CultureInfo.InvariantCulture);
            string dialogue = step <= 4 ? "dialog_mentor_display_case_"+step : "dialog_mentor_display_case_reminder_"+(step+1);
            return new DialogueLine(StoryVisit.Name("name_the_mentor"),StoryVisit.Text(dialogue),step < 6 ? (step+1).ToString() : null,
                step == 3 ? () =>
                {
                    void Give(string sign) => shop.GiveCounterItem(Gameplay.StockItem.Item(sign),ShopArea.FrontCounter);
                    switch (shop.Get<RunOpening>().StartingScenarioId?.Id)
                    {
                        case "water_merchant": Give("sign_water"); break;
                        default: Give("sign_food"); Give("sign_household"); break;
                    }
                    GiveMentorPage(shop,"display_case");
                    shop.Player.Get<StoryFlags>().Set("tutorial.displayCaseIntroduced",true);
                } : null);
        }).Register(plan,CustomerPortraits.Fixed("mentor"));
        WaterMerchants.Register(plan);
        new StoryVisit("wild/network", "wild2", "Joe Wild", null,
            StoryVisit.Lines("name_joe_wild","dialog_network_intro_",8),
            onEnd: (shop, _) => {
                shop.Get<NetworkAccount>().AddNetworkFavor(shop.Get<RunOpening>().Difficulty?.NetworkIntroFavor ?? 200);
                shop.Get<ShopServiceAccess>().OpenNetworkServices();
            }).Register(plan,CustomerPortraits.Fixed("joe"));
        new StoryVisit("mentor/opening", "mentor", "Mentor", null, MentorOpening).Register(plan, CustomerPortraits.Fixed("mentor"));
        new StoryVisit("mentor/event_tip", "mentor_event_tip", "Mentor", null,
            StoryVisit.Lines("name_mentor", "dialog_mentor_intro2_", 7), onEnd: (shop, _) =>
            {
                GiveMentorPage(shop, "events");
                var eventId = new ResourceId("ps", "market_event", "miningExpeditionReturn");
                if (shop.GetMarketEvents() != null && shop.Catalog.Results.Get(BuiltInFlows.MarketEvents).TryGet(eventId, out var mining))
                    shop.GetMarketEvents().ScheduleFor(mining, shop.Day + 1, 1, announced: true);
            }).Register(plan, CustomerPortraits.Fixed("mentor"));
        new StoryVisit("wild/insurance", "insuranceIntroduction", "Joe Wild", null,
            StoryVisit.Lines("name_joe_wild", "dialog_insurance_", 11),
            onEnd: (shop, _) => shop.Get<ShopServiceAccess>().IntroduceService(Insurance)).Register(plan, CustomerPortraits.Fixed("joe"));
        new StoryVisit("mentor/bargaining", "mentor_bargain", "Mentor", null,
            StoryVisit.Lines("name_the_mentor", "dialog_mentor_bargain_", 8, (line, shop, _) =>
            {
                if (line == 1) shop.Player.Get<StoryFlags>().Set("tutorial.bargainingIntroduced", true);
            })).Register(plan, CustomerPortraits.Fixed("mentor"));
        new StoryVisit("mentor/shotgun", "mentor_shotgun", "Mentor", (shop, _) => shop.Day == 12 && !shop.Player.Get<StoryFlags>().Get<bool>(AugIntroduced),
            StoryVisit.Lines("name_mentor", "dialog_mentor_shotgun_", 11, (line, shop, _) =>
            {
                if (line != 6) return;
                var flags = shop.Player.Get<StoryFlags>();
                flags.Set(AugIntroduced, true); flags.Set(SidearmUnlocked, true); flags.Set(AugIntroducedDay, shop.Day);
            }), onEnd: (shop, _) => {
                GiveMentorPage(shop,"shotgun");
                shop.GiveCounterItem(ResourceId.Parse("ps::item/aug_id_guide"),ShopArea.FrontCounter);
            }).Register(plan,CustomerPortraits.Fixed("mentor"));
        new StoryVisit("lun/wanted_reminder", "wanted_intro2", "Officer Lun", null,
            StoryVisit.Lines("name_officer_lun", "dialog_sec_wanted_intro2_", 8)).Register(plan, CustomerPortraits.Fixed("officer_lun"));
        void ExchangeIntroduction(string story, string customer, int last, int grant, Func<ShopSession, StoryEventScope, bool> when)
        {
            var id = OpeningSchedule.Customer(customer);
            new StoryVisit("sawyer/" + story, customer, "Sawyer", when, (shop, _, key) =>
            {
                int line = int.Parse(key);
                return new DialogueLine(shop.Texts.Bind(id, "name"), shop.Texts.Bind(id, "line_" + key),
                    line == last ? null : (line + 1).ToString(), line == grant ? () =>
                    {
                        shop.Get<UndergroundExchange>().Unlocked = true;
                        shop.GiveCounterItem(Gameplay.StockItem.Item("exchange_directive"), ShopArea.FrontCounter, nearCenter: true);
                    } : null);
            }).Register(plan, CustomerPortraits.Fixed("sawyer"));
        }
        ExchangeIntroduction("exchange_introduction", "janitorUEIntroductionFence", 9, 3, (shop, _) =>
            shop.Day == 1 && (shop.Get<RunOpening>().SkipIntro
                ? shop.Get<RunOpening>().StartingScenarioId?.Equals(new ResourceId("ps", "scenario", "fence")) == true || shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.JanitorialMembership)
                : shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.JanitorialMembership) && !shop.Get<UndergroundExchange>().Unlocked &&
                    !shop.Player.Get<StoryFlags>().Get<bool>("sawyer.dead")));
        ExchangeIntroduction("exchange", "janitorUEIntroduction", 11, 8, (shop, _) => shop.Day == 25 &&
            !shop.Get<UndergroundExchange>().Unlocked && !shop.Player.Get<StoryFlags>().Get<bool>("sawyer.dead"));
        new StoryVisit("sawyer/janitorial", "janitorIntroduction", "Sawyer", null, StoryVisit.Lines("name_sawyer", "dialog_janitor_intro_", 10),
            onEnd: (shop, _) => shop.Get<ShopServiceAccess>().IntroduceService(Janitorial)).Register(plan, CustomerPortraits.Fixed("sawyer"));
        new StoryVisit("mentor/outro", "mentor_outro", "Mentor", null,
            StoryVisit.Lines("name_the_mentor", "dialog_mentor_outro_", 7),
            onEnd: (shop, _) => shop.Player.Get<StoryFlags>().Set("tutorial.completed", true)).Register(plan, CustomerPortraits.Fixed("mentor"));
        CustomerTrades.Register(plan);
        OpeningVisitors.Register(plan);
        LunInspection.Register(plan);
        FlexibleBuyer.Register(plan);
        EleanorRelief.Register(plan);
        CharacterVisits.BeforeOpening(plan);
        plan.OnRegister(BuiltInFlows.OutsideDestinations, writer =>
            writer.Edit(writer.Shop.OpenTransit).RegBefore(static (ref FunctionCall<ShopSession, bool> call) =>
            {
                if (!call.Arguments.Player.Get<StoryFlags>().Get<bool>("tutorial.afterhoursIntroduced")) call.Return(false);
            }));
        RegularVisitors.Register(plan);
        OpeningSchedule.Configure(plan);
        WeeklySupplier.Register(plan);
        OccasionalVisitors.Register(plan);
        SpecialtyVisitors.Register(plan);
        GeorgioLoan.RegisterRepayment(plan);
        LandlordVisit.Register(plan);
        CharacterVisits.BeforeLoan(plan);
        GeorgioLoan.RegisterOffer(plan);
        CharacterVisits.BeforeBail(plan);
        EleanorBail.Register(plan);
        CharacterVisits.AfterBail(plan);
        new StoryVisit("serpico/officer_warning", "serpico5", "Security Officer", (shop, s) =>
            !shop.Get<RunOpening>().Endless && shop.Day == CharacterCalendar.Start(s, "serpico") + 5,
            StoryVisit.Lines("name_security_officer", "dialog_serpico5_", 8)).Register(plan, CustomerPortraits.Security);
        SerpicoVisits.Register(plan);
        CharacterVisits.Late(plan);
        plan.OnRegister(BuiltInFlows.StoryEvents, writer => writer.Register(StoryEventDefinition.Listen(
            ResourceId.Parse("ps::story/shop/ordinary_visitors"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.Events.GetEvent<GenerateShopCustomers>(), day =>
                {
                    shop.Get<RegularVisitors>().Generate(day);
                    FactionVisitors.Generate(shop, day);
                });
            }, initiallyActive: true)));
    }

    internal static readonly ResourceId Insurance = ResourceId.Parse("ps::store_service/insurance");
    internal static readonly ResourceId Janitorial = ResourceId.Parse("ps::store_service/janitorial");

    private static void PaperItem(ItemWriter writer, ResourceId id, ShapeGrid shape, string name, string atlas, string sprite, long price)
    {
        var def = new StockItemDefinition(id, name, shape) { DefaultUnitValue = price };
        if (id.Equals(Paper) || id.Equals(PaperNote))
        {
            bool tutorial = id.Equals(Paper);
            var document = new ReadableDocument(Gameplay.StockItem.Document(tutorial ? "note" : "handnote"), item =>
            {
                var note = item.Get<HandwrittenNote>();
                return (note.Body ?? item.Description, note.Signature);
            }, item => item.Get<HandwrittenNote>().Heading);
            var templates = tutorial ? MentorPages.Bind(writer.Texts) : null;
            def.Extend(b => b.Add<HandwrittenNote>(new HandwrittenNote(templates)));
            if (tutorial) def.NameSource = item => item.Get<HandwrittenNote>().Heading ?? def.DefaultName;
            def.Extend(b => b.Add<ReadableDocument>(document));
            def.AddCategory(writer.Categories.Get(ResourceId.Parse("ps::category/document")));
            def.AddCategory(writer.Categories.Get(ResourceId.Parse("ps::category/dossier_item")));
        }
        if (id.Equals(Paper)) def.AddCategory(writer.Categories.Get(ResourceId.Parse("ps::category/tutorial_paper")));
        var art = new ShopSpriteReference(atlas, sprite);
        def.Extend(b => b.Add<ShopSpriteReference>(art));
        writer.Register(def);
        if (id.Equals(Paper) || id.Equals(PaperNote)) writer.SetWindowBuilder(id, ItemDocumentWindow.FromItem);
    }

    private static DialogueLine MentorOpening(ShopSession shop, StoryEventScope scope, string key)
    {
        int n = int.Parse(key, CultureInfo.InvariantCulture);
        if (n == 11) return new DialogueLine("PLAYER", StoryVisit.Text("dialog_mentor_intro_player"));
        if (n < 1 || n > 10) throw new InvalidOperationException("Invalid mentor line.");
        return new DialogueLine(StoryVisit.Name("name_mentor"), StoryVisit.Text("dialog_mentor_intro_" + key),
            (n + 1).ToString(CultureInfo.InvariantCulture), n == 4 ? () =>
            {
                GiveMentorPage(shop, "basic_trading");
                GiveMentorPage(shop, "food");
                shop.Player.Get<StoryFlags>().Set("tutorial.quickTransferIntroduced", true);
            } : null);
    }

    internal static void GiveMentorPage(ShopSession shop, string topic) =>
        shop.GiveCounterItem(Paper, ShopArea.FrontCounter, item => MentorPages.Print(item, topic));
}
