using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Components;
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
        var extension = new ServiceExtension();
        content.Load(new ContentMod[] { extension, new BaseContent(), fixture });
        using var player = Player.CreateNew(content.Perks);
        player.Get<IPlayerWallet>().SetBalance(600);
        player.Get<StoryFlags>().Set("tutorial.afterhoursIntroduced", true);
        using var shop = new ShopSession(player, content.ItemFactory, content.Shop);
        Check(!shop.TryWelcomeCustomer(fixture.Customer), "only admit customers when open");
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        Check(shop.TryWelcomeCustomer(fixture.Customer) && fixture.Arrivals == 1 && !shop.Get<ShopTravel>().TryTravelTo(fixture.Destination), "welcome a registered customer");
        var lines = new System.Collections.Generic.List<string>();
        var bill = content.Results.Get(BuiltInFlows.NightServices)[0];
        bill.DescribeBill.Value(shop, true, (_, amount) => lines.Add(amount));
        Check(lines.Count == 2 && lines[0] == "11" && lines[1] == "12", "the three-argument billing hook receives the same quote and row writer");
        var testSupply = content.ItemFactory.Create(fixture.Supply);
        var buyer = shop.CurrentVisit.Get<ProbablyOverhaul.Trading.ITradeAbility>();
        Check(buyer.Funds == 73 && buyer.Bid(player, testSupply, null) == 28, "external budget and bid edits reach the live visit");
        testSupply.Destroy();
        Check(shop.TryDismissCustomer() && fixture.Departures == 1, "dismiss that customer");
        Check(!shop.Get<ShopPhoneServices>().TryUsePhoneService(fixture.Service) && shop.Get<ShopPhoneServices>().TryUsePhoneService(fixture.Upgrade) && player.Get<IPlayerWallet>().Balance == 500,
            "charge for the required upgrade before offering its service");
        Check(!shop.Get<ShopPhoneServices>().TryUsePhoneService(fixture.Upgrade) && shop.Get<ShopPhoneServices>().TryUsePhoneService(fixture.Service) && player.Get<IPlayerWallet>().Balance == 490,
            "enforce one-time upgrades and repeatable paid options");
        try { shop.Get<ShopPhoneServices>().TryUsePhoneService(fixture.Failed); throw new InvalidOperationException("Expected the registered failure."); }
        catch (ApplicationException) { }
        Check(player.Get<IPlayerWallet>().Balance == 490 && !shop.Get<ShopPhoneServices>().HasPhoneUpgrade(fixture.Failed), "refund and clear entitlement after a failed upgrade");
        try { shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(fixture.FailedReward); throw new InvalidOperationException("Expected reward preparation to fail."); }
        catch (ApplicationException) { }
        Check(fixture.Prepared.Lifecycle == ItemLifecycle.Destroyed && player.Get<IPlayerWallet>().Balance == 490 && !shop.Get<NetworkAccount>().HasNetworkUpgrade(fixture.FailedReward),
            "an external reward initializer can fail without charging, granting access or orphaning an item");
        Check(!shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(fixture.Package) && shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(fixture.Contact) &&
            shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(fixture.Package) && player.Get<IPlayerWallet>().Balance == 464 && !shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(fixture.Package) &&
            extension.Applied == 1 && player.HeldItems.Count(content.Items.Get(fixture.Supply)) == 3,"external network definitions grant their own items once through the shop");
        Check(shop.Get<Discount>().Percent.Value == 12, "base and extension both contribute to the same property");
        shop.Get<ShopStorefront>().SetShutterOpen(false);
        Check(shop.Get<ShopTravel>().TryTravelTo(fixture.Destination) && shop.Get<ShopTravel>().IsOutside && fixture.Visits == 1 && !shop.Get<ShopPhoneServices>().TryUsePhoneService(fixture.Service),
            "enter the registered destination and leave shop services behind");

        using var secondPlayer = Player.CreateNew(content.Perks);
        secondPlayer.Get<StoryFlags>().Set("tutorial.afterhoursIntroduced", true);
        using var secondShop = new ShopSession(secondPlayer, content.ItemFactory, content.Shop);
        Check(secondShop.Get<ShopTravel>().TryTravelTo(fixture.Destination), "start the same route as a different player");
        var runtime = new ProbablyOverhaul.Runtime.ItemRuntimeContext(bus);
        using var firstScene = new ProbablyOverhaul.Scenes.SceneHost(content.Scenes, runtime, shop.Get<ShopTravel>().PrepareDestinationScene);
        using var secondScene = new ProbablyOverhaul.Scenes.SceneHost(content.Scenes, runtime, secondShop.Get<ShopTravel>().PrepareDestinationScene);
        var scene = content.Scenes.Get(fixture.Scene);
        firstScene.Open(scene);
        secondScene.Open(scene);
        Check(((VisitScene)firstScene.Active).Traveller == player && ((VisitScene)secondScene.Active).Traveller == secondPlayer,
            "two scenes of a shared route receive separate owners through the registered destination");
        using var restoredPlayer = Player.Restore(content.Perks, player.SaveData(), content.ItemFactory);
        using var restored = new ShopSession(restoredPlayer, content.ItemFactory, content.Shop);
        restored.ReadData(shop.SaveData());
        Check(restoredPlayer.Get<IPlayerWallet>().Balance == 464 && restored.Get<NetworkAccount>().HasNetworkUpgrade(fixture.Package) && restored.Get<ShopPhoneServices>().HasPhoneUpgrade(fixture.Upgrade) && restored.Get<ShopTravel>().CurrentDestination?.Id.Equals(fixture.Destination) == true &&
            fixture.Visits == 2, "restore the purchase and route without replaying callbacks");
        var restoredRate = restored.Get<Discount>().Percent;
        Check(restoredRate.Value == 12 && extension.Applied == 1 && secondShop.Get<Discount>().Percent.Value == 0,
            "ongoing contributions restore once and are scoped to the purchasing shop");
        var accountState = (IHostStateComponent)restored.Get<NetworkAccount>();
        accountState.RestoreState(accountState.SaveState(content.ItemFactory), content.ItemFactory);
        var brokenSnapshot = accountState.SaveState(content.ItemFactory);
        var brokenPurchases = (Newtonsoft.Json.Linq.JObject)brokenSnapshot["networkUpgrades"];
        brokenPurchases[fixture.FailedBinding.FullId] = brokenPurchases[fixture.Package.FullId].DeepClone();
        brokenPurchases.Remove(fixture.Package.FullId);
        try { accountState.RestoreState(brokenSnapshot, content.ItemFactory); throw new InvalidOperationException("Expected binding failure."); }
        catch (ApplicationException) { }
        Check(restored.Get<NetworkAccount>().HasNetworkUpgrade(fixture.Package) && !restored.Get<NetworkAccount>().HasNetworkUpgrade(fixture.FailedBinding) &&
            restoredRate.Value == 12 && extension.Applied == 1, "failed restore reinstates the previous entitlement without repeating rewards");
        Check(restoredRate.Value == 12 && restored.Get<NetworkAccount>().TryConsumeNetworkUpgrade(fixture.Package) &&
            restoredRate.Value == 0 && shop.Get<Discount>().Percent.Value == 12, "consumption releases both contributors on this shop only");
        Check(restored.Get<ShopTravel>().TryReturnFromOutside() && !restored.Get<ShopTravel>().IsOutside && fixture.Returns == 1, "return through the registered route");
        Console.WriteLine("SHOP SERVICES PASS external registrations, prerequisites, charge, refund, visitors, outside and restore.");
    }

    private static void Check(bool success, string expectation)
    { if (!success) throw new InvalidOperationException("Expected to " + expectation + "."); }

    private sealed class Discount : IComponent
    {
        public IWritableBaseProperty<int> Percent { get; } = new ModifiableProperty<int>(0, static (a, b) => a + b);
    }

    private sealed class ServiceExtension : ContentMod
    {
        internal int Applied { get; private set; }
        internal ServiceExtension() : base("service_extension", "outside_mod") { }

        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnPostRegister(BuiltInFlows.NightServices, writer =>
            {
                var bill = writer.Get(ResourceId.Parse("outside_mod::store_service/bill"));
                writer.Edit(bill.DescribeBill).RegAfter((ref FunctionCall<(ShopSession First, bool Second, Action<ProbablyOverhaul.Dialogue.DialogueText, string> Third), ValueTuple> call) =>
                    call.Arguments.Third("extra", "12"));
            });
            plan.OnPostRegister(BuiltInFlows.Customers, writer =>
            {
                var guest = writer.Get(ResourceId.Parse("outside_mod::customer/visitor"));
                writer.ReplaceMain(guest.StartingBudget, shop => 73L);
                writer.Edit(guest.Bid).RegAfter((ref FunctionCall<(ShopVisit First, IGameItem Second), long?> call) => call.Result += 5);
            });
            plan.OnPostRegister(BuiltInFlows.NetworkUpgrades, writer =>
            {
                var package = writer.Get(ResourceId.Parse("outside_mod::network_upgrade/package"));
                package.Price.SetModifier(this, -7);
                writer.Edit(package.Rewards).RegAfter((ref FunctionCall<NetworkUpgradeRewards, ValueTuple> call) =>
                    call.Arguments.Add(ResourceId.Parse("outside_mod::item/supply")));
                writer.Edit(package.WhileHeld).RegAfter((ref FunctionCall<NetworkBenefitBinding, ValueTuple> call) =>
                    call.Arguments.Contribute(call.Arguments.Shop.Get<Discount>().Percent, 7));
                writer.ReplaceMain(package.ApplyToShop, _ => Applied++);
            });
        }
    }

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
        internal readonly ResourceId FailedBinding = ResourceId.Parse("outside_mod::network_upgrade/invalid_binding");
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
            plan.OnRegister(BuiltInFlows.NightServices, writer => writer.Register(new NightServiceDefinition(
                ResourceId.Parse("outside_mod::store_service/bill"), "Statement", _ => 11, (_, _) => { },
                describeBill: (_, selected, row) => { if (selected) row("fee", "11"); })));
            plan.OnRegister(BuiltInFlows.Items, w => w.Register(new ItemDefinition(Supply,ShapeGrid.SingleCell,_ => { })));
            plan.OnRegister(BuiltInFlows.NetworkUpgrades, w =>
            {
                w.OnShopCreated(shop => shop.Set(new Discount()));
                w.Register(new NetworkUpgradeDefinition(Contact,"Contact",3));
                w.Register(new NetworkUpgradeDefinition(Package,"Supply package",30,r => r.Add(Supply,count:2),new[] { Contact },
                    whileHeld: binding => binding.Contribute(binding.Shop.Get<Discount>().Percent, 5)) { RenewalDays = 1 });
                w.Register(new NetworkUpgradeDefinition(FailedBinding, "Invalid benefit", 0, whileHeld: binding =>
                {
                    var rate = binding.Shop.Get<Discount>().Percent;
                    Check(rate.Value == 0, "release the superseded entitlement before attaching its replacement");
                    binding.Contribute(rate, 31);
                    throw new ApplicationException();
                }));
                w.Register(new NetworkUpgradeDefinition(FailedReward,"Failed delivery",30,r =>
                    r.Add(Supply,item => { Prepared = item; throw new ApplicationException(); })));
            });
            plan.OnRegister(BuiltInFlows.OutsideDestinations, RegisterOutsideDestinations);
        }

        private void RegisterCustomers(DefinitionWriter<CustomerDefinition> context) => context.Register(new CustomerDefinition(Customer, "Visitor", _ => Arrivals++, _ => Departures++)
            { Trade = new CustomerTrade((visit, item) => 23, _ => 10) });
        private void RegisterPhoneServices(DefinitionWriter<PhoneServiceDefinition> context)
        {
            context.Register(new PhoneServiceDefinition(Upgrade, "Upgrade", _ => { }, 100, oneTime: true));
            context.Register(new PhoneServiceDefinition(Service, "Service", _ => { }, 10, prerequisites: new[] { Upgrade }));
            context.Register(new PhoneServiceDefinition(Failed, "Failure", _ => throw new ApplicationException(), 30, oneTime: true));
        }
        private void RegisterOutsideDestinations(DefinitionWriter<OutsideDestinationDefinition> context) => context.Register(new OutsideDestinationDefinition(Destination, "Route", _ => Visits++, _ => Returns++,
                prepareScene: (scene, owner) => ((VisitScene)scene).Traveller = owner) { SceneId = Scene });
    }
}
