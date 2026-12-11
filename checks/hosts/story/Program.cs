using ProbablyOverhaul.Players;
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Integration;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;

static class Program
{
    private static readonly ResourceId Shop = ResourceId.Parse("scene_fixture::scene/shop");
    private static readonly ResourceId Street = ResourceId.Parse("scene_fixture::scene/street");
    private static readonly ResourceId Scenario = ResourceId.Parse("scene_fixture::scenario/default");
    private static readonly ResourceId Difficulty = ResourceId.Parse("scene_fixture::difficulty/default");
    private static readonly ResourceId Permit = ResourceId.Parse("po_shop_fixture::phone_service/permit");
    private static readonly ResourceId Visitor = ResourceId.Parse("po_shop_fixture::customer/visitor");
    private static readonly ResourceId OutsideEvent = ResourceId.Parse("observer::story/wait_outside");

    public static void Main()
    {
        using var bus = new EventBus(error => throw error);
        var runtime = new ItemRuntimeContext(bus);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        var observer = new Observer(bus);
        content.Load(new ContentMod[] { observer, new Fixture(), new BaseGame() });
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        Check(setup.TrySelectScenario(Scenario), "registered opening");
        setup.SelectDifficulty(Difficulty);
        var request = setup.CreateRequest();
        var link = content.Stories.Get(PermitStory.Schedule).Link;
        Check(link.Source.Equals(PermitStory.Purchase) && link.Target.Equals(PermitStory.Visit), "declared edge is inspectable");

        JObject savedRun;
        int listenerErrors = 0;
        using (var run = GameRun.Create(request, content, r => ShopSession.ForRun(r, content, Shop, reportListenerError: _ => listenerErrors++)))
        using (var shop = run.Shop)
        {
            using var brokenAddon = shop.ServicePurchased.Subscribe(_ => throw new ApplicationException("fixture listener"));
            run.Mount(runtime);
            shop.Mount(runtime);
            Check(run.Day == 1 && !Offered(shop), "initial day");
            run.Player.Get<IPlayerWallet>().SetBalance(0);
            Check(!shop.Get<ShopPhoneServices>().TryUsePhoneService(Permit) && run.Get<StoryProgress>().Status(PermitStory.Visit) == StoryStatus.Inactive, "failed payment");
            run.Player.Get<IPlayerWallet>().SetBalance(75);
            Check(shop.Get<ShopPhoneServices>().TryUsePhoneService(Permit) && observer.Purchases == 1 && listenerErrors == 1 && run.Player.Get<IPlayerWallet>().Balance == 0,
                "successful purchase reaches the other mod even after a failing listener");
            Check(run.Get<StoryProgress>().Status(PermitStory.Visit) == StoryStatus.Active && !Offered(shop), "queued for a future day");
            Check(run.Get<StoryProgress>().Status(OutsideEvent) == StoryStatus.Active && observer.OutsideMounts == 0, "deferred across scenes");
            shop.Get<IShopNightCycle>().ProcessNight();
            Check(run.Day == 1, "machine processing is independent of day advancement");
            savedRun = run.SaveData();

            shop.Dispose();
            using (run.Get<StoryProgress>().Mount(content.Stories, Street, new object(), runtime))
            {
                bus.Publish(1);
                Check(observer.OutsideMounts == 1 && observer.Pulses == 1, "destination mounts its pending event");
            }
            bus.Publish(1);
            Check(observer.Pulses == 1, "leaving the scene unhooks an external publisher");
        }

        JObject invitedRun;
        using (var run = GameRun.Restore(savedRun, content, r => ShopSession.ForRun(r, content, Shop)))
        using (var shop = run.Shop)
        {
            run.Mount(runtime);
            shop.Mount(runtime);
            Check(observer.Purchases == 1 && !Offered(shop), "loading does not replay purchase");
            int generations = 0;
            using var count = shop.Events.GetEvent<GenerateShopCustomers>().Subscribe(_ => generations++);
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            shop.Get<ShopStorefront>().SetShutterOpen(false);
            shop.EndDay();
            Check(run.Day == 2 && generations == 1 && !Offered(shop), "visitors wait for the new day's opening");
            Check(!shop.TryWelcomeCustomer(PermitStory.Inspector), "closed shop rejects arrival");
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            Check(generations == 2 && Offered(shop), "opening composes today's invitations");
            Check(shop.TryWelcomeCustomer(Visitor) && shop.TryDismissCustomer(), "another guest can visit");
            Check(run.Get<StoryProgress>().Status(PermitStory.Visit) == StoryStatus.Active && Offered(shop), "arrival matched by customer ID");
            invitedRun = run.SaveData();
        }

        JObject midConversation;
        using (var run = GameRun.Restore(invitedRun, content, r => ShopSession.ForRun(r, content, Shop)))
        using (var shop = run.Shop)
        {
            run.Mount(runtime);
            int generations = 0;
            using var count = shop.Events.GetEvent<GenerateShopCustomers>().Subscribe(_ => generations++);
            shop.Mount(runtime);
            Check(generations == 0 && Offered(shop), "same-day resume restores the original invitation list");
            Check(shop.TryWelcomeCustomer(PermitStory.Inspector) && !Offered(shop), "success consumes the invitation");
            Check(run.Get<StoryProgress>().Status(PermitStory.Visit) == StoryStatus.Finished, "completion on actual arrival");
            var visit = shop.CurrentVisit;
            visit.Data["line"] = "participant data";
            run.Player.Get<StoryFlags>().Set("fixture.stage", DayOfWeek.Tuesday);
            Check((int?)visit.Data["entries"] == 1 && shop.Get<DialogueSession>().Advance() &&
                visit.Get<IConversation>().Cursor == "acknowledge" && (int?)visit.Data["entries"] == 2,
                "the custom conversation must enter each line once");
            midConversation = run.SaveData();
        }

        using (var run = GameRun.Restore(midConversation, content, r => ShopSession.ForRun(r, content, Shop)))
        using (var shop = run.Shop)
        {
            run.Mount(runtime);
            shop.Mount(runtime);
            var visit = shop.CurrentVisit;
            Check(run.Player.Get<StoryFlags>().Get<DayOfWeek>("fixture.stage") == DayOfWeek.Tuesday &&
                run.Get<StoryProgress>().Status(PermitStory.Visit) == StoryStatus.Finished &&
                visit.Customer.Equals(PermitStory.Inspector) && visit.Get<IConversation>().Cursor == "acknowledge" &&
                (int?)visit.Data["entries"] == 2 && (string)visit.Data["line"] == "participant data",
                "restore the finished event and active dialogue without replaying entry effects or overwriting participant state");
            Check(shop.Get<DialogueSession>().Advance() && visit.Get<IConversation>().Finished && (int?)visit.Data["entries"] == 2,
                "the restored conversation must be able to finish");
            if (shop.CurrentVisit != null) Check(shop.TryDismissCustomer(), "leave the completed conversation");
            shop.Get<ShopStorefront>().SetShutterOpen(false);
            shop.EndDay();
            int openings = 0;
            using var watch = shop.Events.GetEvent<GenerateShopCustomers>().Subscribe(_ => openings++);
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            Check(openings == 1 && !Offered(shop) && !shop.TryWelcomeCustomer(PermitStory.Inspector),
                "a completed invitation must not be regenerated when the shop reopens");
            Check(shop.TryWelcomeCustomer(Visitor), "other registered visitors must still be able to arrive");
            Check(observer.Purchases == 1, "resuming the chain must not publish the permit purchase again");
        }

        savedRun.Remove("day");
        ((JObject)savedRun["components"]).Remove(ResourceId.Parse("ps::component/story_progress").FullId);
        var savedShop = (JObject)savedRun["shop"];
        savedShop.Remove("customersDay"); savedShop.Remove("invitedCustomers");
        using (var run = GameRun.Restore(savedRun, content, r => ShopSession.ForRun(r, content, Shop)))
        using (var shop = run.Shop)
        {
            run.Mount(runtime);
            observer.FailOnEntry = true;
            try { shop.Mount(runtime); throw new InvalidOperationException("broken mount unexpectedly succeeded"); }
            catch (ApplicationException) { }
            Check(run.Get<StoryProgress>().Status(PermitStory.Purchase) == StoryStatus.Active && observer.Purchases == 1,
                "failed scene entry does not consume a recovered completion");
            shop.Mount(runtime);
            Check(run.Day == 1 && run.Get<StoryProgress>().Status(PermitStory.Visit) == StoryStatus.Active && observer.Purchases == 2,
                "existing permit reconciled during mount before later observers subscribed");
        }
        using var freshRun = GameRun.Create(request, content);
        Check(freshRun.Get<StoryProgress>().Status(PermitStory.Purchase) == StoryStatus.Inactive, "progress isolated per run");
        Console.WriteLine("STORY PASS registration, typed completion across Mods, purchases, daily invitations, arrival, scene lifetime and run/shop restore.");
    }

    private static bool Offered(ShopSession shop) => shop.Get<ShopVisitQueue>().CustomerChoices.Any(x => x.Id.Equals(PermitStory.Inspector));
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }

    private sealed class BaseGame : ContentMod
    {
        internal BaseGame() : base("ps") { }
        public override void ConfigureRegistration(RegistrationPlan plan) { }
    }

    private sealed class Fixture : ContentMod
    {
        internal Fixture() : base("po_shop_fixture") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.StartingScenarios, w => w.Register(new StartingScenarioDefinition(Scenario)));
            plan.OnRegister(BuiltInFlows.Difficulties, w => w.Register(new DifficultyDefinition(Difficulty)));
            plan.OnRegister(BuiltInFlows.PhoneServices, w => w.Register(new PhoneServiceDefinition(Permit, "Permit", _ => { }, 75, true)));
            plan.OnRegister(BuiltInFlows.Customers, w => w.Register(new CustomerDefinition(Visitor, "Visitor", _ => { })));
            PermitStory.Register(plan, Shop, Permit);
        }
    }

    private sealed class Observer : ContentMod
    {
        private readonly IEventBus bus;
        internal int Purchases, OutsideMounts, Pulses;
        internal bool FailOnEntry;
        internal Observer(IEventBus bus) : base("observer", "po_shop_fixture") => this.bus = bus;
        public override void ConfigureRegistration(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.StoryEvents, writer =>
        {
            writer.Register(StoryEventDefinition.Listen(ResourceId.Parse("observer::story/on_permit"), Shop, scope =>
            {
                if (FailOnEntry)
                {
                    FailOnEntry = false;
                    throw new ApplicationException("fixture mount");
                }
                scope.OnFinished<IPermitAcquisition>(PermitStory.Purchase, result =>
                {
                    Check(result.Bought, "published purchase result");
                    Purchases++;
                    scope.Activate(OutsideEvent);
                    scope.Finish();
                });
            }, initiallyActive: true));
            writer.Register(StoryEventDefinition.Listen(OutsideEvent, Street, scope =>
            {
                OutsideMounts++;
                scope.Track(bus.Subscribe<int>(_ => Pulses++));
            }));
        });
    }
}
