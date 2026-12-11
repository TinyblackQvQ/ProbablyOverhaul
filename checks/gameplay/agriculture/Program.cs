using System;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

using var bus = new EventBus(error => throw error);
var content = new ContentRegistration(new ItemRegistry(),bus);
content.Load(new[] {new BaseGameContent(_ => {})});
var factory=content.ItemFactory;
int checks=0;
void Check(bool value,string assertion)
{
    if (!value) throw new Exception(assertion);
    checks++;
}
IGameItem Item(string name) => factory.Create("ps::item/"+name);
PelletPortionChecks.Run(content, Check);
var registeredGenes = content.Results.Get(AgricultureFlows.PlantGenes);
IPlantGene PlantGene(string id) => registeredGenes[ResourceId.Parse("ps::plant_gene/" + id)];
foreach (var species in new[] { "coffee_bean", "bloomberry_seed", "hydroreed_seed", "nutrifruit_seed", "kotton_seed", "dream_cap_seed", "fillerweed_seed" })
{
    using var firstSeed = Item(species);
    using var otherSeed = Item(species);
    var first = firstSeed.Get<IPlantGeneHost>();
    var other = otherSeed.Get<IPlantGeneHost>();
    Check(!ReferenceEquals(first, other) && first.Owner == firstSeed && other.Owner == otherSeed &&
        !ReferenceEquals(first.Traits, other.Traits) &&
        ReferenceEquals(firstSeed.Get<IItemHydroponicSeed>().BaseCrop, otherSeed.Get<IItemHydroponicSeed>().BaseCrop), species + " owns its initial genome at construction");
}
using (var edited = Item("coffee_bean"))
using (var ordinary = Item("coffee_bean"))
{
    var gene = PlantGene("fast_grower");
    var potency = PlantGene("potent");
    var genome = edited.Get<IPlantGeneHost>();
    genome.SetRank(gene, 1);
    genome.SetRank(potency, 0);
    genome.SetHeat(11);
    var sibling = ordinary.Get<IPlantGeneHost>();
    Check(sibling.Heat == 0 && sibling.Rank(gene) == 0 && sibling.Rank(potency) == 1 &&
        edited.Get<IItemHydroponicSeed>().Crop.GrowthRequired == 17 &&
        ordinary.Get<IItemHydroponicSeed>().Crop.GrowthRequired == 21, "edited growth, traits and heat stay local");
    using var restored = factory.Restore(factory.Save(edited));
    var copy = restored.Get<IPlantGeneHost>();
    Check(copy.Owner == restored && copy.Rank(gene) == 1 && copy.Rank(potency) == 0 && copy.Heat == 11,
        "the factory reconstructs one edited genome including removed traits");
    void CheckHarvest(IGameItem seed, bool altered)
    {
        using var machineItem = Item("hydroponic");
        var farm = machineItem.Get<IHydroponicMachine>();
        var water = Item("large_bottled_water");
        var clean = content.Chemicals.Get(ResourceId.Parse("ps::chemical/water"));
        var mineral = content.Chemicals.Get(ResourceId.Parse("ps::chemical/mineral"));
        water.Get<ILiquidContainer>().SetContents(new GameLiquid(content.Chemicals, components: new[] {
            new ChemicalAmount(clean, 1_000_000), new ChemicalAmount(mineral, 25_000) }));
        Check(farm.TryPutItem(Item("energy_credit"), 0) && farm.TryPutItem(water, 1) && farm.TryPutItem(seed, 2), "plant comparison crop");
        for (int i = 0; i < 3; i++) farm.AdvanceNight();
        var beans = machineItem.Get<IItemContents>().ContainedItems.Where(x => x.Definition.Id.Id == "coffee_bean").ToArray();
        var caffeine = content.Chemicals.Get(ResourceId.Parse("ps::chemical/caffeine"));
        Check(beans.Length == 8 && beans.All(x => x.Get<IPlantGeneHost>().Heat == 0 &&
            x.Get<IPlantGeneHost>().Rank(gene) == (altered ? 1 : 0) &&
            x.Get<IBlendableIngredient>().Composition.GetAmount(caffeine) == (altered ? 6400 : 8000)),
            "each harvest inherits the actual parent's traits and bean composition with zero heat");
        beans[0].Get<IPlantGeneHost>().SetRank(gene, 3);
        Check(beans[1].Get<IPlantGeneHost>().Rank(gene) == (altered ? 1 : 0), "editing one offspring leaves its siblings independent");
    }
    CheckHarvest(restored, true);
    CheckHarvest(ordinary, false);
}
using (var player = Player.CreateNew(content.Perks))
using (var shop = new ShopSession(player, factory))
{
    var tool = Item("plant_analyser");
    var seed = Item("bloomberry_seed");
    var trap = Item("mouse_trap");
    Check(shop.Storage.Place(tool, 0, 0) && shop.Storage.Place(seed, 3, 0) && shop.Storage.Place(trap, 4, 0),
        "stock the analyser, a seed and the three-cell trap");
    Check(shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, 0, 0, ShopArea.Storage, 3, 0) && ItemWindows.Build(tool) is ItemHostedWindow,
        "dropping the analyser on a seed supplies its inspection window");
    Check(!tool.Get<IItemInspectionTool>().CanInspect(trap) && !shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, 0, 0, ShopArea.Storage, 4, 0),
        "the analyser declines a container without a seed reading");
}
using (var animal = Item("rat"))
{
    var body = (IAnimalGrowthShape)animal.Shape;
    body.CommitStage(0);
    var cells = Enumerable.Range(0, 4).Select(_ => new BasicSlot()).ToArray();
    var floor = new SlotStorage(cells, new ClosedPen());
    var grid = new SlotGrid(0, 4, 1);
    Check(floor.TryPutGrid(animal, grid, 2, 0, 0), "place a small resident on the right edge");
    int version = floor.Version, notices = 0;
    const int stage = 1;
    void Observe()
    {
        notices++;
        Check(floor.TryGetPlacement(animal, out var placement) && placement.OriginIndex == 1 &&
            cells[1].Item == animal && !floor.GetSlot(3).IsEmpty && body.Stage == stage && floor.Version > version, "observer sees committed stage and cells");
    }
    int layoutNotices = 0;
    void LayoutChanged()
    {
        layoutNotices++;
        Check(floor.TryGetPlacement(animal, out var placement) && placement.OriginIndex == 1 &&
            body.Stage == stage && !floor.GetSlot(3).IsEmpty, "layout listener sees the committed growth");
    }
    floor.LayoutChanged += LayoutChanged;
    animal.Components.InformationChanged += Observe;
    Check(floor.TryChangeFootprint(animal, body.PreviewStage(stage), 0, () => body.CommitStage(stage), true), "grow within a plain slot storage");
    Check(notices == 1 && layoutNotices == 1, "nearest in-grid growth relocation notifies the item once");
    version = floor.Version;
    Check(!floor.TryChangeFootprint(animal, body.PreviewStage(4), 0, () => body.CommitStage(4), true), "reject oversized footprint");
    Check(notices == 1 && layoutNotices == 1 && floor.Version == version && body.Stage == stage, "oversize growth neither wanders nor publishes");
    floor.LayoutChanged -= LayoutChanged;
    animal.Components.InformationChanged -= Observe;
    floor.DestroyContents();
}
var closed = new ClosedPen();
using (var resident = Item("rat"))
{
    var shape = resident.Get<IItemShape>();
    var grid = new SlotGrid(0, shape.Grid.GetWidth(shape.Rotation) + 1, shape.Grid.GetHeight(shape.Rotation));
    var cells = new BasicSlot[grid.Width * grid.Height];
    for (int i = 0; i < cells.Length; i++) cells[i] = new BasicSlot();
    var pen = new AnimalEnclosure(new SlotStorage(cells, closed), grid);
    Check(!pen.TryPlace(resident) && closed.Attempts == 2 && !pen.Contains(resident), "non-machine enclosure owns admission");
    Check(!pen.TryPlaceAt(resident, 0, grid.Height, shape.Rotation) && closed.Attempts == 2,
        "outside coordinates never reach the holder as a different flat slot");
}

void Trait(IGameItem item,ResourceId gene,float value)
{
    Check(item.Components.Get<IAnimalGeneHost>().TryGetTrait(gene,out var trait),"registered rat gene "+gene);
    trait.A=trait.B=value;
}
void PrepareParent(IGameItem item,bool female)
{
    var state=item.Components.Get<Rat>().State;
    state.Female=female; state.Age=3; state.Fertility=200; state.Hunger=220; state.Health=100;
    Trait(item,Rat.Fertility,200);
    Trait(item,Rat.HungerRate,1);
    Trait(item,Rat.Immunity,100);
    Trait(item,Rat.Litter,2);
    Trait(item,Rat.Growth,female ? 1 : 4);
}
using (var player = Player.CreateNew(content))
using (var second = Player.CreateNew(content))
using (var shop = new ShopSession(player, factory))
{
    var first = Item("gene_scanner");
    var other = Item("gene_scanner");
    var bag = Item("satchel");
    var compartment = bag.Get<IItemGridStorage>();
    var visible = new List<bool>();
    var kinds = new List<bool>();
    var firstOnly = new List<bool>();
    var index = player.HeldItems;
    using var effectWatch = index.Observe(GeneScanner.Readout, visible.Add);
    using var typeWatch = index.Observe(first.Definition, kinds.Add);
    using var instanceWatch = index.Observe(first, firstOnly.Add);
    first.Get<IGeneScanner>().SetEnabled(true);
    other.Get<IGeneScanner>().SetEnabled(true);
    Check(compartment.TryPutItem(first, 0) && !index.Contains(first), "placing inside an unowned bag gives no player title");
    shop.RestoreItem(bag);
    shop.RestoreItem(other, ShopArea.Storage);
    Check(index.Contains(first) && index.Count(GeneScanner.Readout) == 2 && index.Count(first.Definition) == 2 &&
        !second.HeldItems.Contains(first), "two enabled sources in different shop containers belong to one player");
    Check(shop.TryMove(ShopArea.Counter, 0, 0, ShopArea.Storage, 4, 0) && firstOnly.Count == 2,
        "moving a full container between owned shop grids sends no false loss");
    var actions = new List<ItemContextAction>();
    first.Get<IItemContextActions>().GetActions(first, player, actions);
    Check(actions.Single().Available(), "owned scanner offers its real toggle");
    actions.Single().Execute();
    Check(index.Count(GeneScanner.Readout) == 1 && visible.SequenceEqual(new[] { false, true }), "the other active scanner still grants the effect");
    var independent = new HeldItemEffect();
    independent.SetActive(first, true);
    Check(index.Count(independent) == 1, "a mod-defined effect coexists with scanner state");
    Check(compartment.TryExportItem(0, out var exported) && second.Get<PlayerCarryInventory>().TryEquip(CarrySlot.RightHand, exported), "transfer nested item to another player");
    Check(!actions.Single().Available() && !index.Contains(first) && second.HeldItems.Count(independent) == 1 && index.Count(independent) == 0,
        "previous owner's open action and contributed effect follow real title");
    var loadedRobot = Item("vacuum_robot");
    shop.RestoreItem(loadedRobot, ShopArea.Storage);
    var tray = loadedRobot.Get<IWorkstationAccess>();
    for (int slot = 0; slot < 32; slot++) Check(tray.TryPutItem(Item("feces_small"), slot), "fill the robot tray");
    var rows = new ProbablyOverhaul.Unity.ShopItemInfoRows();
    using var seed = Item("coffee_bean");
    long coldBytes = GC.GetAllocatedBytesForCurrentThread(), coldStart = System.Diagnostics.Stopwatch.GetTimestamp();
    rows.Read(seed, ItemInfoView.Details, viewer: index);
    long coldTicks = System.Diagnostics.Stopwatch.GetTimestamp() - coldStart;
    coldBytes = GC.GetAllocatedBytesForCurrentThread() - coldBytes;
    int scannedRows = rows.Count;
    rows.Read(seed, ItemInfoView.Details, viewer: second.HeldItems);
    Check(rows.Count == scannedRows - 1, "seed readout follows the viewer, even for the same detached sample");
    rows.Read(seed, ItemInfoView.Details, viewer: index);
    Check(seed.Get<IPlantGeneHost>().Complexity == 0, "unchanged coffee has zero edit complexity");
    long repeatedStart = System.Diagnostics.Stopwatch.GetTimestamp();
    var before = GC.GetAllocatedBytesForCurrentThread();
    int redraws = 0;
    for (int i = 0; i < 1000; i++)
        if (rows.Read(seed, ItemInfoView.Details, viewer: index) || !index.Contains(other) || index.Count(other.Definition) != 1) redraws++;
    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    long repeatedTicks = System.Diagnostics.Stopwatch.GetTimestamp() - repeatedStart;
    Check(redraws == 0 && allocated == 0, "repeated seed hover and possession query allocate nothing or redraw");
    using var alternate = Item("nutrifruit_seed");
    rows.Read(alternate, ItemInfoView.Details, viewer: index);
    rows.Read(seed, ItemInfoView.Details, viewer: index);
    before = GC.GetAllocatedBytesForCurrentThread();
    long switchStart = System.Diagnostics.Stopwatch.GetTimestamp();
    int rebound = 0;
    for (int i = 0; i < 100; i++)
        if (rows.Read((i & 1) == 0 ? alternate : seed, ItemInfoView.Details, viewer: index)) rebound++;
    long switchTicks = System.Diagnostics.Stopwatch.GetTimestamp() - switchStart;
    long switchBytes = GC.GetAllocatedBytesForCurrentThread() - before;
    Check(rebound == 100 && switchBytes == 0, "switching between two inspected seeds redraws their cached readouts without allocations");
    double Ms(long ticks) => ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    Console.WriteLine($"Possession, 32/32 tray (offline .NET): first seed {Ms(coldTicks):F3} ms / {coldBytes} B; " +
        $"1000 repeated hover/instance/definition reads {Ms(repeatedTicks):F3} ms / {allocated} B / {redraws} redraws; " +
        $"100 switches {Ms(switchTicks):F3} ms / {switchBytes} B / {rebound} redraws.");
    seed.Get<IPlantGeneHost>().SetRank(PlantGene("potent"), 0);
    Check(seed.Get<IPlantGeneHost>().Complexity == 3 && rows.Read(seed, ItemInfoView.Details, viewer: index),
        "removing an innate trait costs its absolute complexity and refreshes the readout");
    other.Destroy();
    Check(index.Count(first.Definition) == 0 && visible.SequenceEqual(new[] { false, true, false }) &&
        kinds.SequenceEqual(visible) && firstOnly.SequenceEqual(visible), "only the last source clears each watched condition");
    first.Destroy();
    Check(second.HeldItems.Count(independent) == 0, "destroying an equipped item clears an independent mod's effect");
}
using (var player = Player.CreateNew(content))
using (var shop = new ShopSession(player, factory))
{
    var robot = Item("vacuum_robot");
    var waste = Item("feces_small");
    var remote = Item("feces_medium");
    shop.RestoreItem(robot); shop.RestoreItem(waste); shop.RestoreItem(remote, ShopArea.Storage);
    shop.Get<ShopNightPhases>().RunPhase(NightPhase.Late);
    Check(robot.Get<IItemContents>().ContainedItems.Single() == waste && shop.Storage.Contains(remote), "robot collects only inside its own grid");
    var farm = Item("hydroponic");
    var sample = Item("gene_scanner");
    sample.Get<IGeneScanner>().SetEnabled(true);
    var state = factory.Save(farm);
    var reserve = (JArray)((JObject)state["components"]).Properties().Select(p => p.Value["contents"]).First(v => v is JArray);
    var scannerData = factory.Save(sample);
    foreach (var field in ((JObject)scannerData["componentSchemas"]).Properties()) state["componentSchemas"][field.Name] = field.Value.DeepClone();
    reserve.Add(new JObject { ["slot"] = 999, ["item"] = scannerData });
    factory.ApplyData(farm, state);
    shop.RestoreItem(farm);
    var retained = farm.Get<IUnplacedItemContents>().UnplacedItems.Single();
    Check(player.HeldItems.Contains(retained) && player.HeldItems.Count(GeneScanner.Readout) == 1,
        "an owned machine's unplaced item contributes while waiting for space");
    Check(!player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.LeftHand, retained), "a reference to a waiting child cannot equip it twice");
    Check(farm.Get<IHydroponicMachine>().TryTakeUnplacedItem(0, out var released) && released == retained &&
        player.HeldItems.Count(GeneScanner.Readout) == 0, "releasing a waiting item withdraws its contribution");
    released.Destroy(); sample.Destroy();
    var circuit = Item("common_electronic");
    long price = robot.UnitValue + circuit.UnitValue;
    Check(robot.Get<IItemDropTarget>().OnDropItem.Invoke(circuit, ItemDropPhase.Use) == ItemDropResult.Accept && circuit.Lifecycle == ItemLifecycle.Destroyed && robot.UnitValue == price,
        "one electronics upgrade installs an enabled incinerator and adds the cost of the actual material");
    Check(robot.Get<IManualMachineAction>().Activate() && waste.Lifecycle == ItemLifecycle.Destroyed && remote.Lifecycle == ItemLifecycle.Alive,
        "manual incineration clears only the robot's waste");
    var actions = new List<ItemContextAction>();
    robot.Get<IItemContextActions>().GetActions(robot, player, actions);
    actions.Single().Execute();
    var next = Item("feces_large"); shop.RestoreItem(next);
    shop.Get<ShopNightPhases>().RunPhase(NightPhase.Late);
    Check(robot.Get<IItemContents>().ContainedItems.Single() == next, "switching the incinerator off keeps collected waste");
}
var runtime=new ItemRuntimeContext(bus);
using(var player=Player.CreateNew(content.Perks))
using(var shop=new ShopSession(player,factory))
{
    shop.Mount(runtime);
    var machine=Item("ras");
    var ras=machine.Components.Get<IRasMachine>();
    var tank=machine.Components.Get<IAnimalBreedMachine>().Enclosure;
    var waterTank=Item("ras_water_tank");
    var water=waterTank.Components.Get<ILiquidContainer>();
    var clean=content.Chemicals.Get(ResourceId.Parse("ps::chemical/water"));
    var organic=content.Chemicals.Get(ResourceId.Parse("ps::chemical/organic_waste"));
    water.SetAmount(clean,10_000_000);
    var cell=Item("energy_credit"); var battery=(ItemPower)cell.Components.Get<IItemPower>();
    var neighbor=Item("energy_credit"); var adjacent=(ItemPower)neighbor.Components.Get<IItemPower>();
    Check(shop.Storage.Place(machine,0,0) && shop.Storage.Place(neighbor,4,0) && ras.TryPutItem(cell,0) && ras.TryPutItem(waterTank,1),"place mounted RAS equipment");
    battery.TrySupply(10); adjacent.TrySupply(20);
    shop.Get<ShopNightPhases>().RunPhase(NightPhase.Normal);
    Check(battery.Charge==90,"empty tank draws no power");
    var eel=Item("electric_eel");
    Check(tank.TryPlace(eel),"stock electric eel");
    shop.Get<ShopNightPhases>().RunPhase(NightPhase.Early);
    Check(battery.Charge==91 && adjacent.Charge==81,"early eel output charges installed and edge-adjacent batteries once");
    shop.Get<ShopNightPhases>().RunPhase(NightPhase.Normal);
    var fish=eel.Get<FishStock>();
    Check(!fish.State.Dead && fish.State.Age==1 && battery.Charge==91-ras.PowerUse && water.Contents.GetAmount(organic)>0,"one powered growth step and waste");
    Check(ras.TryExportItem(0,out var detachedBattery),"remove power source");
    shop.Get<ShopNightPhases>().RunPhase(NightPhase.Normal);
    Check(Math.Abs(fish.State.Health-120*.66f)<.001f && fish.State.Age==2,"unpowered tank ages stock and costs 34 percent health");
    Check(ras.TryPutItem(detachedBattery,0),"restore power");
    Check(!TurboBoost.IsEligible(machine) && !machine.Components.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.TurboBoost),"RAS declines turbo");
    var saved=factory.Save(machine);
    using var restored=factory.Restore(saved);
    Check(restored.Components.Get<IAnimalBreedMachine>().Enclosure.Residents().Single().Get<FishStock>().State.Age==2,"restore fish through nested RAS save");
    var cageItem=Item("animal_cage");
    Check(shop.Counter.Place(cageItem,0,0),"place cage");
    var cage=cageItem.Components.Get<IRatCage>();
    Check(!TurboBoost.IsEligible(cageItem),"cage declines turbo");
    var stray=Item("tilapia"); var fry=Item("tilapia_fry"); var roe=Item("tilapia_roe");
    Check(cage.Enclosure.TryPlace(stray) && cage.Enclosure.TryPlace(fry) && cage.Enclosure.TryPlace(roe),"stock fish in a cage through normal admission");
    shop.Get<ShopNightPhases>().RunPhase(NightPhase.Normal);
    Check(stray.Get<FishStock>().State.Dead && fry.Lifecycle==ItemLifecycle.Destroyed &&
        cage.Enclosure.Contains(roe) && !roe.Get<FishStock>().State.Fertilized && cage.Health==100,"outside tank fish dies, fry disappears, roe persists without cage wear");

    var ratA=Item("rat"); var ratB=Item("rat");
    Check(cage.Enclosure.TryPlace(ratA) && cage.Enclosure.TryPlace(ratB) && !tank.TryPlace(ratA),"two rats in cage and no rat in RAS");
    ratA.Components.Get<Rat>().State.CrowdingMark=1;
    Check(cageItem.Components.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight) && cage.Health==98 &&
        ratA.Components.Get<Rat>().State.Age==0,"wear uses occupied cells and crowding without ticking rats");
}
using(var player=Player.CreateNew(content.Perks))
using(var shop=new ShopSession(player,factory))
{
    shop.Mount(runtime);
    var mother=Item("rat"); var father=Item("rat");
    PrepareParent(mother,true); PrepareParent(father,false);
    Check(shop.Storage.Place(mother,0,0) && shop.Storage.Place(father,4,0),"place free-ranging rats");
    Check(shop.TryMove(ShopArea.Storage,0,0,ShopArea.Counter,0,0) && shop.TryMove(ShopArea.Counter,0,0,ShopArea.Storage,0,0),"cross-holder transfer of tracked animal");
    shop.Get<ShopNightPhases>().RunPhase(NightPhase.Normal);
    var pregnancy=mother.Components.Get<Rat>().State;
    Check(!pregnancy.Dead && pregnancy.Age==4 && pregnancy.PregnancyDays==1 && pregnancy.PartnerAlleles!=null,"free-ranging rats mate in storage");
    father.Destroy();
    var savedMother=JObject.Parse(factory.Save(mother).ToString());
    var restored=factory.Restore(savedMother);
    mother.Destroy();
    var cageItem=Item("animal_cage");
    Check(shop.Counter.Place(cageItem,0,0) && cageItem.Components.Get<IRatCage>().Enclosure.TryPlace(restored),"pregnant animal restored into another holder");
    shop.Get<IShopNightCycle>().ProcessNight(); shop.Get<IShopNightCycle>().ProcessNight();
    var newborns=cageItem.Components.Get<IRatCage>().Enclosure.Residents().Where(i => i!=restored && i.Components.TryGet<Rat>(out _)).ToArray();
    Check(restored.Components.Get<Rat>().State.PartnerAlleles==null && newborns.Length>=1,"third-day birth survives removal of sire and relocation");
    foreach(var child in newborns)
    {
        Check(child.Components.Get<Rat>().State.Age==0 && child.Components.Get<Rat>().State.Hunger==125,"newborn starts processing next night");
        Check(child.Components.Get<IAnimalGeneHost>().TryGetTrait(Rat.Growth,out var trait) && trait.A<1.5f && trait.B>3,"inherits detached paternal alleles");
    }
    var looseMother=factory.Restore(savedMother);
    Check(shop.Storage.Place(looseMother,8,0),"restore the same pregnancy into an open shop grid");
    shop.Get<ShopNightPhases>().RunPhase(NightPhase.Normal); shop.Get<ShopNightPhases>().RunPhase(NightPhase.Normal);
    Check(shop.Storage.Placed.Any(p=>p.Item!=looseMother && p.Item.Components.TryGet<Rat>(out var pup) && pup.State.Age==0) &&
        looseMother.Components.Get<Rat>().State.PartnerAlleles==null,"pregnancy completes outside the cage");
}
using(var player=Player.CreateNew(content.Perks))
using(var shop=new ShopSession(player,factory))
{
    var machine=Item("ras"); var ras=machine.Components.Get<IRasMachine>();
    Check(ras.TryApplySlotsDefinition(new RasSlotsDefinition(4,12,8)),"give the hatchery room for a full brood");
    var pool=machine.Components.Get<IAnimalBreedMachine>().Enclosure;
    var water=Item("ras_water_tank");
    water.Components.Get<ILiquidContainer>().SetAmount(content.Chemicals.Get(ResourceId.Parse("ps::chemical/water")),12_000_000);
    var female=Item("tilapia"); var stock=female.Get<FishStock>();
    stock.State.Age=8; stock.State.Hunger=700; stock.State.Female=true; stock.Species.BreedChance=100;
    Check(shop.Storage.Place(machine,0,0) && ras.TryPutItem(water,1) && ras.TryPutItem(Item("energy_credit"),0) && pool.TryPlace(female),"install broodstock");
    var feederItem=Item("livestock_feed_dispenser"); var feeder=feederItem.Components.Get<LivestockFeedDispenser>();
    Check(feeder.TryLoad(Item("industrial_fish_feed")) && ras.TryPutItem(feederItem,ras.SlotsDefinition.DispenserIndex),"load and install dispenser");
    shop.Get<ShopNightPhases>().RunPhase(NightPhase.Normal);
    var eggs=pool.Residents().Single(i=>i.Definition.Id.Id=="tilapia_roe");
    Check(!eggs.Get<FishStock>().State.Fertilized,"female lays without male");
    stock.Species.BreedChance=0;
    var male=Item("tilapia");
    var dad=male.Get<FishStock>().State; dad.Age=8; dad.Female=false; dad.Hunger=700;
    Check(pool.TryPlace(male),"introduce matching male");
    shop.Get<ShopNightPhases>().RunPhase(NightPhase.Normal);
    Check(eggs.Get<FishStock>().State.Fertilized && eggs.Get<FishStock>().State.Age==0,"fertilization defers hatching");
    shop.Get<ShopNightPhases>().RunPhase(NightPhase.Normal);
    var fry=pool.Residents().Single(i=>i.Definition.Id.Id=="tilapia_fry");
    Check(fry.Get<FishStock>().State.Count==6 && eggs.Lifecycle==ItemLifecycle.Destroyed,"one fertilized clutch hatches into a group");
    for(int day=0;day<4 && fry.Lifecycle==ItemLifecycle.Alive;day++) shop.Get<ShopNightPhases>().RunPhase(NightPhase.Normal);
    Check(fry.Lifecycle==ItemLifecycle.Destroyed && pool.Residents().Count(i=>i.Definition.Id.Id=="tilapia")>2 &&
        feeder.Total<5000,"fed fry mature into juveniles in free tank cells");
    using var savedFeeder=factory.Restore(factory.Save(feederItem));
    Check(savedFeeder.Components.Get<LivestockFeedDispenser>().Total==feeder.Total,"restore partially drawn feed bins");
}
using(var dryRas=Item("ras"))
{
    var ras=dryRas.Components.Get<IRasMachine>();
    var tank=dryRas.Components.Get<IAquaticHabitat>().Enclosure;
    var cell=Item("energy_credit"); var battery=(ItemPower)cell.Components.Get<IItemPower>();
    var dryTank=Item("ras_water_tank"); var fish=Item("tilapia");
    Check(ras.TryPutItem(cell,0) && ras.TryPutItem(dryTank,1) && tank.TryPlace(fish),"stock an empty water tank");
    NightItemProcessing.RunNormal(new[] {dryRas,fish});
    Check(fish.Get<FishStock>().State.Dead && battery.Charge==100 &&
        dryTank.Components.Get<ILiquidContainer>().Contents.Volume>0,"without water fish dies, releases waste and draws no power");
}
using(var fullRas=Item("ras"))
{
    var ras=fullRas.Components.Get<IRasMachine>();
    Check(ras.TryApplySlotsDefinition(new RasSlotsDefinition(2,2,1)),"prepare a full two-cell tank");
    var area=fullRas.Components.Get<IAquaticHabitat>().Enclosure;
    var fish=Item("tilapia"); var stock=fish.Get<FishStock>();
    var tank=Item("ras_water_tank"); var liquid=tank.Components.Get<ILiquidContainer>();
    var water=content.Chemicals.Get(ResourceId.Parse("ps::chemical/water"));
    var microbe=content.Chemicals.Get(ResourceId.Parse("ps::chemical/microbe"));
    liquid.SetAmount(water,1_000_000); liquid.SetAmount(microbe,1000);
    stock.State.Age=4;
    Check(area.TryPlace(fish) && ras.TryPutItem(tank,1) && ras.TryPutItem(Item("uv_filter"),2),"fit juvenile and UV filter");
    NightItemProcessing.RunNormal(new[] {fullRas});
    Check(stock.State.Age==5 && fish.Components.Get<IItemShape>().Grid.OccupiedCount==2 && liquid.Contents.GetAmount(microbe)==1000,
        "full tank retains footprint while age advances, unpowered filter stays idle");
    Check(ras.TryApplySlotsDefinition(new RasSlotsDefinition(2,4,3)) && ras.TryPutItem(Item("energy_credit"),0),"expand stocked tank and power filter");
    NightItemProcessing.RunNormal(new[] {fullRas,fish});
    Check(fish.Components.Get<IItemShape>().Grid.OccupiedCount==4 && liquid.Contents.GetAmount(microbe)==0 &&
        AnimalEnclosure.Of(fish).Grid.Width==4,"growth retries after expansion, UV removes microbes");
}
var extensions=new ContentRegistration(new ItemRegistry(),bus);
extensions.Load(new ContentMod[] {new HusbandryExtension(), new FridgeChecks.PoweredUpgradeMod(), new BaseGameContent(_=>{})});
FridgeChecks.CheckUpgradeHooks(extensions, Check);
using(var cage=extensions.ItemFactory.Create("ps::item/animal_cage"))
{
    var rat=extensions.ItemFactory.Create("ps::item/rat");
    var feeder=extensions.ItemFactory.Create("ps::item/livestock_feed_dispenser");
    var food=extensions.ItemFactory.Create("addon::item/rat_meat");
    var feed=feeder.Components.Get<LivestockFeedDispenser>();
    Check(rat.Components.Get<IAnimalGeneHost>().TryGetTrait(Rat.Litter,out var trait) && trait.Expressed>=10,
        "base-game rat uses the final, dependency-overridden litter gene");
    rat.Components.Get<Rat>().State.Hunger=100;
    Check(feed.TryLoad(food) && food.Lifecycle==ItemLifecycle.Destroyed &&
        cage.Components.Get<IItemMachine>().TryPutItem(feeder,RatCage.FeederSlot) &&
        cage.Components.Get<IRatCage>().Enclosure.TryPlace(rat),"slot the dispenser containing external species-specific food");
    NightItemProcessing.RunNormal(new[] {cage,rat});
    Check(rat.Components.Get<Rat>().State.PrionDisease && rat.Components.Get<Rat>().State.Hunger==425 && feed.Total<1000,
        "feed to the dispenser target and preserve the same-species tag through blending");
}
using (var machine = extensions.ItemFactory.Create("ps::item/auto_butcher"))
{
    var custom = extensions.ItemFactory.Create("addon::item/livestock");
    var control = machine.Components.Get<IAutoButcher>();
    Check(control.TryDrop(custom) && control.Tray.Residents().Single().Definition.Id.Equals(ResourceId.Parse("addon::item/rat_meat")),
        "registered external stock supplies its own product without a built-in rat or fish component");
}
using (var machine = extensions.ItemFactory.Create("ps::item/ras"))
{
    var area = machine.Get<IAnimalBreedMachine>().Enclosure;
    using var resident = extensions.ItemFactory.Create("addon::item/resident");
    Check(area.TryPlace(resident), "third-party aquatic resident enters a tank");
    var response = (TestResident)resident.Get<IAquaticStock>();
    var processor = machine.Get<ICheckedItemProcessor>();
    processor.CheckProcess(ItemProcessTrigger.Overnight);
    Check(response.Stage == 0, "preflight leaves the external resident untouched");
    NightItemProcessing.RunNormal(new[] { machine });
    Check(response.Stage == 2 && !response.Dead, "resident controls its own response to dry, unpowered water conditions");
}
using (var cage = extensions.ItemFactory.Create("ps::item/animal_cage"))
{
    using var sire = extensions.ItemFactory.Create("ps::item/rat");
    using var dam = extensions.ItemFactory.Create("addon::item/breeder");
    PrepareParent(sire, false);
    var area = cage.Get<IRatCage>().Enclosure;
    Check(area.TryPlace(sire) && area.TryPlace(dam), "built-in and third-party breeders share a cage");
    NightItemProcessing.RunNormal(new[] { sire });
    var mating = (TestBreeder)dam.Get<ILivestockBreeder>();
    Check(ReferenceEquals(mating.Sire, sire) && mating.RemainingMatings == 0 && sire.Get<Rat>().State.Matings == 1,
        "third-party dam handles conception and both parents count their own attempt");
}
EquipmentChecks.Run(content,runtime,Check);
FridgeChecks.Run(content,runtime,Check);
BatchFourChecks.Run(content,runtime,Check);
Console.WriteLine($"Agriculture night integration passed ({checks} assertions).");

sealed class HusbandryExtension : ContentMod
{
    public HusbandryExtension() : base("addon","ps") {}
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, w => {
            var resident = new ItemDefinition(ResourceId.Parse("addon::item/resident"), b => {
                b.Add<IAquaticStock>(new TestResident());
                b.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(1, 1)));
            });
            resident.AddCategory(w.Categories.Get(ResourceId.Parse("ps::category/fish")));
            w.Register(resident);
            w.Register(new ItemDefinition(ResourceId.Parse("addon::item/breeder"), b => {
                b.Add<ILivestockBreeder>(new TestBreeder());
                b.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(1, 1)));
            }));
        });
        plan.OnRegister(AgricultureFlows.AnimalGenes,w=>w.Register(new AnimalGene(Rat.Litter,20)));
        plan.OnRegister(BuiltInFlows.Items,w=>w.Register(new ItemDefinition(ResourceId.Parse("addon::item/rat_meat"), b => {
            b.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(1,1)));
            var meat=new Meat();
            b.Add<IAnimalFood>(meat);
            b.Add<IItemCalories>(meat);
        })));
        plan.OnRegister(BuiltInFlows.Items,w=>w.Register(new ItemDefinition(ResourceId.Parse("addon::item/livestock"), b => {
            b.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(1,1)));
            b.Add<IHarvestableStock>(new Stock());
        })));
    }
    private sealed class Stock : IHarvestableStock
    {
        public StockHabitat Habitat => StockHabitat.Land;
        public ResourceId Species => ResourceId.Parse("addon::species/livestock");
        public float Weight => 200;
        public int Age => 5;
        public bool Female => false;
        public bool Dead { get; private set; }
        public void Kill() => Dead = true;
        public IEnumerable<IGameItem> CreateCuts(IItemFactory factory)
        {
            yield return factory.Create("addon::item/rat_meat");
        }
    }
    private sealed class Meat : ILivestockMeat,IItemCalories,ISharableComponent
    {
        public int? Calories=>1000;
        bool IAnimalFood.Meat=>true;
        public bool Canned=>false;
        public ResourceId Species=>Rat.RatSpecies;
        public bool CarriesPrions=>true;
    }
}
