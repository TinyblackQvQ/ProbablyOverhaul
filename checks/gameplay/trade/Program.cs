using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

using var bus = new EventBus(error => throw error);
var content = new ContentRegistration(new ItemRegistry(), bus);
content.Load(new[] { new TradeTools() });
using var owner = Player.CreateNew(content);
using var shop = new ShopSession(owner, content.ItemFactory, content.Shop);
var visit = new ShopVisit(TradeTools.Merchant);
visit.Set(new PerfumeInfluence(2));
if (visit.TryApplyBargainAnalysis(9, static () => false) || !visit.TryApplyBargainAnalysis(0))
    throw new Exception("A failed payment must leave the analysis available; a successful zero bonus consumes it.");
shop.QueueCustomer(visit);
var snapshot = shop.SaveData();
using var other = Player.CreateNew(content);
using var restored = new ShopSession(other, content.ItemFactory, content.Shop);
restored.ReadData(snapshot);
restored.SetShutterOpen(true);
if (!restored.TryCallNextCustomer() || !restored.OfferCounterItem(TradeTools.Stock))
    throw new Exception("The saved merchant could not offer its stock.");
var current = restored.CurrentVisit;
var goods = restored.CustomerStock.Single();
if (current.GetBargainBonus() != 0 || current.TryApplyBargainAnalysis(8) ||
    current.Get<PerfumeInfluence>().Strength != 2 ||
    !restored.TryGetCustomerAsk(goods, out var price) || price != 75)
    throw new Exception("Reload lost a queued visit effect or applied the supplier discount twice.");
var live = restored.SaveData();
if ((int?)live["visit"]?["bargain_analysis"] != 0 || (int?)live["visit"]?["perfume"] != 2)
    throw new Exception("Active and queued visits must use the same snapshot fields.");
Console.WriteLine("Trade gameplay PASS perfume, zero bonus, failed charge, queued restore and supplier price.");

sealed class TradeTools : ContentMod
{
    internal static readonly ResourceId Stock = new("ps", "item", "trade_fixture");
    internal static readonly ResourceId Merchant = new("ps", "customer", "trade_fixture");
    public TradeTools() : base(ResourceId.VanillaSource) { }
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        PerfumeInfluence.Configure(plan);
        BargainAnalysisRules.Configure(plan);
        plan.OnRegister(BuiltInFlows.Customers, w => w.Register(new CustomerDefinition(Merchant, "Fixture", _ => { }) { Trade = new CustomerTrade() }));
        plan.OnRegister(BuiltInFlows.Items, w => w.Register(new ItemDefinition(Stock, ShapeGrid.SingleCell) { DefaultUnitValue = 100 }));
    }
}
