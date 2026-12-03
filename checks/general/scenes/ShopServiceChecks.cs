using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;

static class ShopServiceChecks
{
    internal static void Run()
    {
        using var bus = new EventBus(error => throw error);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        var fixture = new ServiceContent();
        content.Load(new ContentMod[] { new BaseContent(), fixture });
        using var player = Player.CreateNew(content.Perks);
        player.Get<StoryFlags>().Set("tutorial.afterhoursIntroduced", true);
        using var shop = new ShopSession(player, content.ItemFactory, content.Shop);
        Check(!shop.TryWelcomeCustomer(fixture.Customer), "only admit customers when open");
        shop.SetShutterOpen(true);
        Check(shop.TryWelcomeCustomer(fixture.Customer) && fixture.Arrivals == 1 && !shop.TryTravelTo(fixture.Destination), "welcome a registered customer");
        Check(shop.TryDismissCustomer() && fixture.Departures == 1, "dismiss that customer");
        Check(!shop.TryUsePhoneService(fixture.Service) && shop.TryUsePhoneService(fixture.Upgrade) && player.Credits == 500,
            "charge for the required upgrade before offering its service");
        Check(!shop.TryUsePhoneService(fixture.Upgrade) && shop.TryUsePhoneService(fixture.Service) && player.Credits == 490,
            "enforce one-time upgrades and repeatable paid options");
        try { shop.TryUsePhoneService(fixture.Failed); throw new InvalidOperationException("Expected the registered failure."); }
        catch (ApplicationException) { }
        Check(player.Credits == 490 && !shop.HasPhoneUpgrade(fixture.Failed), "refund and clear entitlement after a failed upgrade");
        try { shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(fixture.FailedReward); throw new InvalidOperationException("Expected reward preparation to fail."); }
        catch (ApplicationException) { }
        Check(fixture.Prepared.Lifecycle == ItemLifecycle.Destroyed && player.Credits == 490 && !shop.Get<NetworkAccount>().HasNetworkUpgrade(fixture.FailedReward),
            "an external reward initializer can fail without charging, granting access or orphaning an item");
        Check(!shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(fixture.Package) && shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(fixture.Contact) &&
            shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(fixture.Package) && player.Credits == 457 && !shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(fixture.Package) &&
            player.HeldItems.Count(content.Items.Get(fixture.Supply)) == 2,"external network definitions grant their own items once through the shop");
        shop.SetShutterOpen(false);
        Check(shop.TryTravelTo(fixture.Destination) && shop.IsOutside && fixture.Visits == 1 && !shop.TryUsePhoneService(fixture.Service),
            "enter the registered destination and leave shop services behind");

        using var secondPlayer = Player.CreateNew(content.Perks);
        secondPlayer.Get<StoryFlags>().Set("tutorial.afterhoursIntroduced", true);
        using var secondShop = new ShopSession(secondPlayer, content.ItemFactory, content.Shop);
        Check(secondShop.TryTravelTo(fixture.Destination), "start the same route as a different player");
        var runtime = new ProbablyOverhaul.Runtime.ItemRuntimeContext(bus);
        using var firstScene = new ProbablyOverhaul.Scenes.SceneHost(content.Scenes, runtime, shop.PrepareDestinationScene);
        using var secondScene = new ProbablyOverhaul.Scenes.SceneHost(content.Scenes, runtime, secondShop.PrepareDestinationScene);
        var scene = content.Scenes.Get(fixture.Scene);
        firstScene.Open(scene);
        secondScene.Open(scene);
        Check(((VisitScene)firstScene.Active).Traveller == player && ((VisitScene)secondScene.Active).Traveller == secondPlayer,
            "two scenes of a shared route receive separate owners through the registered destination");
        using var restoredPlayer = Player.Restore(content.Perks, player.SaveData(), content.ItemFactory);
        using var restored = new ShopSession(restoredPlayer, content.ItemFactory, content.Shop);
        restored.ReadData(shop.SaveData());
        Check(restoredPlayer.Credits == 457 && restored.Get<NetworkAccount>().HasNetworkUpgrade(fixture.Package) && restored.HasPhoneUpgrade(fixture.Upgrade) && restored.CurrentDestination?.Id.Equals(fixture.Destination) == true &&
            fixture.Visits == 2, "restore the purchase and route without replaying callbacks");
        Check(restored.TryReturnFromOutside() && !restored.IsOutside && fixture.Returns == 1, "return through the registered route");
        Console.WriteLine("SHOP SERVICES PASS external registrations, prerequisites, charge, refund, visitors, outside and restore.");
    }

    private static void Check(bool success, string expectation)
    { if (!success) throw new InvalidOperationException("Expected to " + expectation + "."); }

    private sealed class VisitScene : ProbablyOverhaul.Scenes.IScene
    {
        internal Player Traveller;
        public void Mount(ProbablyOverhaul.Runtime.ItemRuntimeContext runtime) =>
            Check(Traveller != null, "receive the actual traveller before scene mount");
        public void Unmount() { }
    }

    private sealed class BaseContent : ContentMod
    { internal BaseContent() : base("ps") { } }

    private sealed class ServiceContent : ContentMod
    {
        internal readonly ResourceId Customer = ResourceId.Parse("outside_mod::customer/visitor");
        internal readonly ResourceId Destination = ResourceId.Parse("outside_mod::outside_destination/route");
        internal readonly ResourceId Upgrade = ResourceId.Parse("outside_mod::phone_service/upgrade");
        internal readonly ResourceId Service = ResourceId.Parse("outside_mod::phone_service/service");
        internal readonly ResourceId Failed = ResourceId.Parse("outside_mod::phone_service/fail");
        internal readonly ResourceId Scene = ResourceId.Parse("outside_mod::scene/stop");
        internal readonly ResourceId Contact = ResourceId.Parse("outside_mod::network_upgrade/contact");
        internal readonly ResourceId Package = ResourceId.Parse("outside_mod::network_upgrade/package");
        internal readonly ResourceId FailedReward = ResourceId.Parse("outside_mod::network_upgrade/fail");
        internal readonly ResourceId Supply = ResourceId.Parse("outside_mod::item/supply");
        internal IGameItem Prepared;
        internal int Arrivals, Departures, Visits, Returns;
        internal ServiceContent() : base("outside_mod", "ps") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Scenes, w => w.Register(new ProbablyOverhaul.Scenes.SceneDefinition<VisitScene>(Scene, () => new VisitScene())));
            plan.OnRegister(BuiltInFlows.Customers, RegisterCustomers);
            plan.OnRegister(BuiltInFlows.PhoneServices, RegisterPhoneServices);
            plan.OnRegister(BuiltInFlows.Items, w => w.Register(new ItemDefinition(Supply,ShapeGrid.SingleCell,_ => { })));
            plan.OnRegister(BuiltInFlows.NetworkUpgrades, w =>
            {
                w.Register(new NetworkUpgradeDefinition(Contact,"Contact",3));
                w.Register(new NetworkUpgradeDefinition(Package,"Supply package",30,r => r.Add(Supply,count:2),Contact));
                w.Register(new NetworkUpgradeDefinition(FailedReward,"Failed delivery",30,r =>
                    r.Add(Supply,item => { Prepared = item; throw new ApplicationException(); })));
            });
            plan.OnRegister(BuiltInFlows.OutsideDestinations, RegisterOutsideDestinations);
        }

        private void RegisterCustomers(DefinitionWriter<CustomerDefinition> context) => context.Register(new CustomerDefinition(Customer, "Visitor", _ => Arrivals++, _ => Departures++));
        private void RegisterPhoneServices(DefinitionWriter<PhoneServiceDefinition> context)
        {
            context.Register(new PhoneServiceDefinition(Upgrade, "Upgrade", _ => { }, 100, oneTime: true));
            context.Register(new PhoneServiceDefinition(Service, "Service", _ => { }, 10, prerequisites: new[] { Upgrade }));
            context.Register(new PhoneServiceDefinition(Failed, "Failure", _ => throw new ApplicationException(), 30, oneTime: true));
        }
        private void RegisterOutsideDestinations(DefinitionWriter<OutsideDestinationDefinition> context) => context.Register(new OutsideDestinationDefinition(Destination, "Route", _ => Visits++, _ => Returns++)
            { SceneId = Scene, PrepareScene = (scene, owner) => ((VisitScene)scene).Traveller = owner });
    }
}
