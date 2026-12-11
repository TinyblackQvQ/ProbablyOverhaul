using System;
using Newtonsoft.Json.Linq;
using System.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

CassettePlaybackChecks.Run();
using var events = new EventBus(error => throw error);
var content = new ContentRegistration(new ItemRegistry(), events);
var fixture = new Services();
content.Load(new ContentMod[] { new EmptyBase(), fixture });
using var owner = Player.CreateNew(content);
using var otherOwner = Player.CreateNew(content);
using var shop = new ShopSession(owner, content.ItemFactory, content.Shop);
using var other = new ShopSession(otherOwner, content.ItemFactory, content.Shop);

Require(fixture.Created == 2 && !ReferenceEquals(shop.Get<Ledger>(), other.Get<Ledger>()), "shop component per owner");
shop.Get<ShopStorefront>().SetShutterOpen(true);
Require(shop.TryWelcomeCustomer(Services.Customer) && shop.CurrentVisit.Get<ICustomerStock>().TryOffer(Services.Item), "external merchant offers stock");
Require(shop.Get<ShopCounterTrade>().TryGetCustomerAsk(VisitTradeStock.Items(shop.CurrentVisit).Single(), out var price) && price == 120, "quote goes through the registered adjustment");
Require(shop.TryDismissCustomer(), "merchant departure");
shop.Get<ShopStorefront>().SetShutterOpen(false);
Require(shop.Get<ShopTravel>().TryTravelTo(Services.Destination) && shop.Get<ShopTravel>().TryReturnFromOutside(), "standalone destination round trip");
Require(shop.Get<Ledger>().Visits == 11 && other.Get<Ledger>().Visits == 0, "main handler and after hook affect only the visiting shop");
var snapshot = shop.SaveData();
Require((int?)snapshot["components"]?["fixture::component/ledger"]?["visits"] == 11, "external ledger owns its snapshot section");
using var restoredOwner = Player.CreateNew(content);
using var restored = new ShopSession(restoredOwner, content.ItemFactory, content.Shop);
restored.ReadData(snapshot);
Require(restored.Get<Ledger>().Visits == 11 && fixture.Created == 3, "restore into the assembled component exactly once");
Require(fixture.StaleRejected, "replaced definitions cannot be edited");
try { fixture.LateEdit(); throw new Exception("Registration remained writable after publication."); }
catch (InvalidOperationException) { }
using var secondBus = new EventBus(error => throw error);
var anotherCatalog = new ContentRegistration(new ItemRegistry(), secondBus);
var probe = new ForeignHandle(fixture.PublishedDestination);
anotherCatalog.Load(new ContentMod[] { new EmptyBase(), probe });
Require(probe.Rejected, "a writer cannot edit a definition belonging to another catalogue");
Console.WriteLine("Shop host PASS two shops, snapshot, standalone destination, per-definition callbacks, supplier quote and sealed registration.");

static void Require(bool condition, string what)
{
    if (!condition) throw new Exception(what);
}

sealed class EmptyBase : ContentMod
{
    public EmptyBase() : base(ResourceId.VanillaSource) { }
}

sealed class Ledger : IHostStateComponent
{
    private static readonly ResourceId SnapshotId = new("fixture", "component", "ledger");
    ResourceId IHostStateComponent.StateId => SnapshotId;
    public JObject SaveState(IItemFactory factory) => new JObject { ["visits"] = Visits };
    public void RestoreState(JObject state, IItemFactory factory) => Visits = (int)state["visits"];
    public int Visits { get; set; }
}

sealed class Services : ContentMod
{
    internal static readonly ResourceId Item = new("fixture", "item", "stock");
    internal static readonly ResourceId Customer = new("fixture", "customer", "merchant");
    internal static readonly ResourceId Destination = new("fixture", "outside_destination", "harbor");
    internal int Created { get; private set; }
    internal bool StaleRejected { get; private set; }
    internal Action LateEdit { get; private set; }
    internal OutsideDestinationDefinition PublishedDestination { get; private set; }
    public Services() : base("fixture") { }
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, w => w.Register(new ItemDefinition(Item, ShapeGrid.SingleCell) { DefaultUnitValue = 100 }));
        plan.OnRegister(BuiltInFlows.Customers, w =>
        {
            w.OnShopCreated(shop => { Created++; shop.Set(new Ledger()); });
            w.Register(new CustomerDefinition(Customer, "Merchant", _ => { }) { Trade = new CustomerTrade() });
            w.Edit(w.Shop.SupplierMarketAdjustment).RegAfter(static (ref FunctionCall<SupplierQuote, decimal> call) => call.Result += 20);
        });
        plan.OnRegister(BuiltInFlows.OutsideDestinations, w =>
        {
            var replaced = new OutsideDestinationDefinition(Destination, "Old harbor", _ => throw new Exception());
            w.Register(replaced);
            var current = new OutsideDestinationDefinition(Destination, "Harbor", shop => shop.Get<Ledger>().Visits++);
            w.Register(current);
            PublishedDestination = current;
            try { w.Edit(replaced.Enter); }
            catch (InvalidOperationException) { StaleRejected = true; }
            var edit = w.Edit(current.Enter);
            edit.RegAfter(static (ref FunctionCall<ShopSession, ValueTuple> call) => call.Arguments.Get<Ledger>().Visits += 10);
            LateEdit = () => edit.RegAfter(static (ref FunctionCall<ShopSession, ValueTuple> _) => { });
        });
    }
}

sealed class ForeignHandle : ContentMod
{
    private readonly OutsideDestinationDefinition previous;
    public bool Rejected { get; private set; }
    public ForeignHandle(OutsideDestinationDefinition previous) : base("probe") => this.previous = previous;
    public override void ConfigureRegistration(RegistrationPlan plan) =>
        plan.OnRegister(BuiltInFlows.OutsideDestinations, writer =>
        {
            try { writer.Edit(previous.Enter); }
            catch (InvalidOperationException) { Rejected = true; }
        });
}
