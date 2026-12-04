using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

using var bus = new EventBus(e => throw e);
var content = new ContentRegistration(new ItemRegistry(),bus);
content.Load(new[] { new BaseGameContent() });
var setup = new NewGameSetup(content.NewGame,content.Perks,false);
Check(setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice")), "select scenario");
setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
using var run = GameRun.Create(setup.CreateRequest(),content);
var shop = run.Shop;
var published = content.Results.Get(BuiltInFlows.NetworkUpgrades);
var vanilla = NetworkUpgrade.GetDefinitionsInOrder();
foreach (var original in vanilla.Where(upgrade => !upgrade.hidden))
{
    var id = VanillaNetworkArtwork.UpgradeId(original.id);
    Check(published.TryGet(id,out var restored),"missing " + original.id);
    Check(restored.Price.Value == original.cost,"base price " + original.id);
    Check(restored.Prerequisites.SequenceEqual(original.prerequisite.Select(VanillaNetworkArtwork.UpgradeId)), "prerequisites " + original.id);
}
void CheckLayout(bool purchased)
{
    var offered = published.Where(u => u.IsVisible.Value(shop)).Select(u => u.Id).ToHashSet();
    var expected = NetworkUpgradeLayout.Build(vanilla.FindAll(u => !u.hidden && (purchased || u.tab != "Advanced")));
    var actual = VanillaNetworkArtwork.Layout(vanilla,offered);
    IEnumerable<string> Cells(List<NetworkUpgradeLayout.Tab> tabs) =>
        from tab in tabs from card in tab.cards from cell in card.cells
        select $"{tab.tab}/{card.subtitle}/{card.recommended}/{cell.id}/{cell.column}/{cell.row}/{cell.connectorToNext}";
    Check(Cells(expected).SequenceEqual(Cells(actual)), "groups, order, recommended copies and connectors");
    foreach (var (group,count) in new[] { ("Favor",2),("Informant",5) })
        Check(actual.SelectMany(t => t.cards).Single(c => !c.recommended && c.subtitle == group).cells.Count == count, group);
}
CheckLayout(false);
var lease = shop.GetLease();
Check(lease.Buy(run.Player,lease.DueDay,0),"test shop acquires property");
CheckLayout(true);
var account = shop.Get<NetworkAccount>();
run.Player.AddCredits(20000);
var removeId = ResourceId.Parse("ps::network_upgrade/evidence_removal");
var ledger = shop.Get<ShopInvestigation>();
ledger.Record(run.Player,ResourceId.Parse("ps::crime/fencing"),1500);
ledger.Advance(shop);
long outstanding = ledger.Outstanding;
Check(ledger.Evidence > 0 && account.TryPurchaseNetworkUpgrade(removeId) && ledger.Evidence == 0 &&
    ledger.Outstanding == outstanding && !account.HasNetworkUpgrade(removeId) && !account.CanPurchaseNetworkUpgrade(published[removeId]) &&
    account.NetworkCooldown(published[removeId]) == 14 && account.NetworkPrice(published[removeId]) == 600,"evidence removal, debt and cooldown");
var fixtures = shop.Get<ShopFacilities>();
Check(fixtures.TryGet(ShopWaterSupply.DrainFixture,out var drain) && !drain.Get<IShopFixture>().CanRelocate,"ordinary new game has a fixed drain");
var snapshot = run.SaveData();
var savedFixtures = snapshot["shop"]["facilities"];
var items = (JArray)savedFixtures["items"]["items"];
var index = items.IndexOf(items.Single(x => (string)x["itemID"] == ShopWaterSupply.DrainFixture.FullId));
items.RemoveAt(index);
((JArray)savedFixtures["positions"]).RemoveAt(index);
using (var resumed = GameRun.Restore(snapshot,content))
{
    Check(resumed.Shop.Get<ShopFacilities>().TryGet(ShopWaterSupply.DrainFixture,out _),"existing store without a drain installs it on load");
    using var reloaded = GameRun.Restore(resumed.SaveData(),content);
    Check(reloaded.Shop.GetGrid(ShopArea.Facilities).Placed.Count(p => p.Item.Definition.Id.Equals(ShopWaterSupply.DrainFixture)) == 1,"one drain after consecutive loads");
}
Check(!fixtures.TryGet(ShopWaterSupply.Fixture,out _) && !account.TryPurchaseNetworkUpgrade(ShopWaterSupply.Gutter),"tap requires water connection");
Check(account.TryPurchaseNetworkUpgrade(ResourceId.Parse("ps::network_upgrade/water_trader")) &&
    account.TryPurchaseNetworkUpgrade(ShopWaterSupply.Gutter) && fixtures.TryGet(ShopWaterSupply.Fixture,out _),"first tap installation");
foreach (var (id,purity) in new[] { (ShopWaterSupply.Gutter,8000), (ShopWaterSupply.Rust,9000) })
{
    if (id.Equals(ShopWaterSupply.Rust)) Check(account.TryPurchaseNetworkUpgrade(id),"upgrade existing tap");
    var bottle = content.ItemFactory.Create("ps::item/bottled_water");
    Check(shop.Counter.PlaceInFirstSpace(bottle),"place owned bottle");
    var surface = new InventorySurface(shop,ShopArea.Counter);
    Check(shop.DropIntoFacility(surface,new HashSet<IGameItem> { bottle },ShopWaterSupply.Fixture) == 1, "fill via shop drag");
    var mix = bottle.Get<ILiquidContainer>().Contents;
    Check(mix.Volume == bottle.Get<ILiquidCapacity>().Microlitres && WaterStock.Purity(mix) == purity && shop.Counter.Contains(bottle),"volume, quality and location");
    Check(shop.DropIntoFacility(surface,new HashSet<IGameItem> { bottle },ShopWaterSupply.Fixture) == 0,"full bottle");
    var selection = new HashSet<IGameItem> { bottle };
    Check(shop.DropIntoFacility(surface,selection,ShopWaterSupply.DrainFixture) == 1 &&
        bottle.Get<ILiquidContainer>().Contents.Volume == 0 && shop.Counter.Contains(bottle),"drain the mixture while retaining the bottle");
    Check(shop.DropIntoFacility(surface,selection,ShopWaterSupply.DrainFixture) == 0,"empty bottle cannot be drained twice");
}
using (var restored = GameRun.Restore(run.SaveData(),content))
{
    Check(restored.Shop.Get<ShopFacilities>().TryGet(ShopWaterSupply.Fixture,out _) &&
        restored.Shop.Get<ShopWaterSupply>().Tier.Value == 2 && restored.Shop.Get<ShopWaterSupply>().Purity == 9000,
        "restore tap, both benefits and daily water sample");
    Check(restored.Shop.Get<NetworkAccount>().NetworkCooldown(published[removeId]) == 14,"restore cooldown");
    Check(restored.Shop.Get<ShopFacilities>().TryGet(ShopWaterSupply.DrainFixture,out _),"drain available after restore");
}
Check(setup.TryTogglePerk(ResourceId.Parse("ps::perk/working_pipes")),"select working pipes");
using (var start = GameRun.Create(setup.CreateRequest(),content))
    Check(start.Shop.Get<ShopFacilities>().TryGet(ShopWaterSupply.Fixture,out _) && start.Shop.Get<ShopWaterSupply>().Tier.Value == 2,
        "working pipes installs the upgraded fixture at game start");
Console.WriteLine($"REV13 network: {vanilla.Count} definitions, {vanilla.Count(x => !x.hidden)} visible with property, both layouts and purchase effects passed.");
static void Check(bool value,string issue) { if (!value) throw new Exception(issue); }
