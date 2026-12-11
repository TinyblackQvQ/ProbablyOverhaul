using System;
using System.Linq;
using System.Collections.Generic;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

using var bus = new EventBus(e => throw e);
var content = new ContentRegistration(new ItemRegistry(), bus);
var extension = new PrintExtension();
content.Load(new ContentMod[] { new BaseGameContent(), extension });
var factory = content.ItemFactory;
IGameItem Item(string id) => factory.Create("ps::item/" + id);
Chemical Substance(string id) => content.Chemicals.Get(ResourceId.Parse("ps::chemical/" + id));
int checks = 0;
void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
const ItemProcessTrigger night = ItemProcessTrigger.Overnight;

using (var analyser = Item("plant_analyser"))
using (var seed = Item("hydroreed_seed"))
{
    Check(analyser.Get<IItemInspectionTool>().TryInspect(seed) && ItemWindows.Build(analyser) is ItemDocumentWindow replacement &&
        replacement.PageSet.Equals(ProbablyOverhaul.Resources.ResourceId.Parse("example::document/analysis")), "independent window builder can read the seed selected by the stock analyser");
}

using (var farm = Item("hydroponic"))
using (var blender = Item("blender"))
using (var player = Player.CreateNew(content.Perks))
using (var shop = new ShopSession(player, factory))
{
    var plots = farm.Components.Get<IHydroponicMachine>();
    var water = Item("large_bottled_water");
    var tank = water.Components.Get<ILiquidContainer>();
    tank.SetContents(new GameLiquid(content.Chemicals, components: new[] {
        new ChemicalAmount(Substance("water"), 1_000_000), new ChemicalAmount(Substance("mineral"), 25_000) }));
    Check(plots.TryPutItem(Item("energy_credit"), 0) && plots.TryPutItem(water, 1) && plots.TryPutItem(Item("coffee_bean"), 2), "plant coffee");
    for (int i = 0; i < 3; i++) Check(farm.Components.Get<IItemProcessor>().ProcessOnce(night), "coffee growth");
    var harvested = farm.Components.Get<IItemContents>().ContainedItems.Where(x => x.Definition.Id.Id == "coffee_bean").ToArray();
    Check(harvested.Length == 8 && harvested.All(x => x.Components.TryGet<IItemHydroponicSeed>(out _)), "eight replantable beans");
    Check(plots.TryExportItem(HydroponicDefinition.Output.Start, out var bean), "take one bean");
    var blend = bean.Components.Get<IBlendableIngredient>().Composition;
    Check(blend.GetAmount(Substance("caffeine")) == 8000, "inherited caffeine and potency");
    const ShopArea area = ShopArea.Storage;
    var bottle = Item("small_bottled_water");
    Check(shop.Storage.Place(blender, 0, 0) && shop.Storage.Place(bottle, 4, 0) && shop.Storage.Place(bean, 6, 0), "stock shop");
    Check(shop.Get<ShopItemActions>().TryDropOn(area, 4, 0, area, 0, 0) && shop.Get<ShopItemActions>().TryDropOn(area, 6, 0, area, 0, 0), "load blender by dropping items");
    Check(shop.Get<ShopItemActions>().TryActivate(area, 0, 0) && bean.Lifecycle == ItemLifecycle.Destroyed && !shop.Get<ShopItemActions>().TryActivate(area, 0, 0), "manual blend exactly once");
    Check(shop.Get<ShopItemActions>().TryEject(area, 0, 0), "take blended bottle");
    var liquid = bottle.Components.Get<ILiquidContainer>();
    Check(liquid.Contents.GetAmount(Substance("caffeine")) == 5200, "unmodified blender retains 65 percent");
    var heated = new LiquidReaction(content.Chemicals); heated.Load(liquid.Contents); heated.Temperature = 85;
    Check(content.Chemistry.CalculateNext(heated) && heated.GetAmount(Substance("caffeine")) > 5200 &&
        heated.GetAmount(Substance("plant_matter")) > 0, "warm water extracts the bean residue");
    var purifier = Item("water_purifier"); var battery = Item("energy_credit");
    Check(shop.Counter.Place(purifier, 0, 0) && shop.Counter.Place(battery, 5, 0), "place stock water purifier");
    var bottleCell = shop.Storage.Position(bottle).MainIndex;
    Check(shop.Get<ShopItemActions>().TryDropOn(area, bottleCell % shop.Storage.Width, bottleCell / shop.Storage.Width, ShopArea.Counter, 0, 0) &&
        shop.Get<ShopItemActions>().TryDropOn(ShopArea.Counter, 5, 0, ShopArea.Counter, 0, 0), "put blended sample and power into purifier");
    int mush = liquid.Contents.GetAmount(Substance("coffee_mush")), clean = liquid.Contents.GetAmount(Substance("water"));
    shop.Get<ShopNightPhases>().RunPhase(NightPhase.Normal);
    Check(liquid.Contents.GetAmount(Substance("coffee_mush")) < mush && liquid.Contents.GetAmount(Substance("water")) > clean,
        "overnight purifier converts large particles from blended coffee");
}

var reaction = new LiquidReaction(content.Chemicals);
reaction.SetAmount(Substance("water"), 100_000); reaction.SetAmount(Substance("organic_waste"), 400);
reaction.SetAmount(Substance("acid"), 14); reaction.SetAmount(Substance("base"), 7); reaction.SetAmount(Substance("microbe"), 101);
Check(content.Chemistry.CalculateNext(reaction) && reaction.GetAmount(Substance("mineral")) == 40 &&
    reaction.GetAmount(Substance("microbe")) == 0 && reaction.GetAmount(Substance("acid")) == 0 &&
    reaction.GetAmount(Substance("base")) == 5, "ordered mineralization, microbe removal, neutralization");

void Insert(IGameItem machine, IGameItem child)
{
    var access = machine.Components.Get<IWorkstationAccess>();
    var slot = access.FindInput(child);
    Check(slot >= 0 && access.TryPutItem(child, slot), "insert " + child.Definition.Id.Id);
}
void InstallCnc(IGameItem machine)
{
    Insert(machine, Item("printer_module_metal")); Insert(machine, Item("printer_module_cnc"));
}
using (var printer = Item("printer"))
using (var purifier = Item("water_purifier"))
using (var hydro = Item("hydroponic"))
using (var blender = Item("blender"))
{
    var module = factory.Create("example::item/test_module");
    var trays = printer.Get<IWorkstationAccess>();
    var manual = Item("postit");
    Check(trays.FindInput(manual) == PrinterSlots.Manual && !trays.TryPutItem(module,PrinterSlots.Manual) &&
        trays.TryPutItem(manual,PrinterSlots.Manual) && printer.Get<IItemInventoryPanel>().Region(5).Start == PrinterSlots.Manual,
        "printer routes a note to its own displayed socket");
    int origin = trays.FindInput(module);
    Check(PrinterSlots.Modules.ContainsIndex(origin) && purifier.Get<IWorkstationAccess>().FindInput(module) >= PurifierDefinition.ModuleGrid.Start &&
        hydro.Get<IWorkstationAccess>().FindInput(module) >= HydroponicDefinition.Modules.Start &&
        !blender.Get<IItemMachine>().CanPutItem(module, Blender.Modules.Start), "one common module contract serves all universal bays");
    var battery = Item("energy_credit");
    Insert(printer, battery);
    Check(trays.TryPutItem(module, origin), "place external module");
    Insert(printer, factory.Create("example::item/chip"));

    var snapshot = factory.Save(printer);
    var placements = (Newtonsoft.Json.Linq.JArray)snapshot["components"][((IItemStateComponent)trays).StateKey]["contents"];
    placements.Single(p => (int)p["slot"] == origin)["slot"] = PrinterSlots.Modules.Start;
    try { factory.ApplyData(printer, snapshot); throw new Exception("The module bay accepted a blocked cell."); }
    catch (ArgumentException) { }
    Check(trays.GetSlot(origin).Item == module && trays.GetSlot(PrinterSlots.Battery).Item == battery &&
        module.Lifecycle == ItemLifecycle.Alive && battery.Lifecycle == ItemLifecycle.Alive, "invalid layout preserves both original instances");

    var effects = module.Get<IModuleAffixes>();
    Check(effects.TryAddAffix(PrintExtension.Break) && effects.TryAddAffix(PrintExtension.Observe), "install both run effects");
    Check(printer.Get<IItemProcessor>().ProcessOnce(night) && ((ItemPower)battery.Get<IItemPower>()).Charge == 96 &&
        extension.Quality == 10 && extension.Observed == 1, "generic efficiency and quality reach the job and both effects run");
    Check(trays.GetSlot(origin).Item.Definition.Id.Id == "spent" && module.Lifecycle == ItemLifecycle.Destroyed,
        "breakdown during a locked job leaves the configured product at the original position");
}
using (var printer = Item("printer"))
{
    var module = factory.Create("example::item/oversize_breakdown_module");
    var trays = printer.Get<IWorkstationAccess>();
    int origin = trays.FindInput(module);
    Check(trays.TryPutItem(module, origin) && module.Get<IModuleAffixes>().TryAddAffix(PrintExtension.Break),
        "install a module whose configured product exceeds the bay");
    ModuleAffixes.AfterRun(((Workstation)trays).Slots, PrinterSlots.Modules);
    Check(trays.GetSlot(origin).Item == module && module.Lifecycle == ItemLifecycle.Alive,
        "a failed breakdown leaves the installed instance at its origin");
}
using (var original = Item("printer"))
{
    Insert(original, Item("energy_credit")); Insert(original, Item("printer_chip_handmade_pistol_frame"));
    var ingot = Item("metal_ingot"); ingot.Components.Get<IMetalMaterial>().Purity = MetalPurity.High; Insert(original, ingot);
    var processor = original.Components.Get<ICheckedItemProcessor>();
    var slots = original.Components.Get<IWorkstationAccess>();
    var power = (ItemPower)slots.GetSlot(PrinterSlots.Battery).Item.Components.Get<IItemPower>();
    Check(!processor.TryProcess(ItemProcessTrigger.TurboBoost).CanRun && power.Charge == 100 && ingot.Lifecycle == ItemLifecycle.Alive, "wrong modules spend nothing");
    InstallCnc(original);
    Check(processor.CheckProcess(night).CanRun && power.Charge == 100, "preview leaves power alone");
    Check(processor.ProcessOnce(night) && power.Charge == 86 && ingot.Lifecycle == ItemLifecycle.Destroyed &&
        !slots.TryExportItem(PrinterSlots.Chip, out _), "start consumes the ingot once and locks chip");
    using var restored = factory.Restore(factory.Save(original));
    var resumed = restored.Components.Get<ICheckedItemProcessor>();
    for (int i = 0; i < 3; i++) Check(resumed.ProcessOnce(night), "resume a paid print");
    var access = restored.Components.Get<IWorkstationAccess>();
    Check(access.TryExportItem(access.NextExport(), out var frame) && frame.Definition.Id.Id == "handmade_pistol_frame", "printed frame after four cycles");
    using var partsPrinter = Item("printer");
    InstallCnc(partsPrinter); Insert(partsPrinter, Item("energy_credit")); Insert(partsPrinter, Item("printer_chip_gun_part"));
    var perfect = Item("metal_ingot"); perfect.Components.Get<IMetalMaterial>().Purity = MetalPurity.Perfect; Insert(partsPrinter, perfect);
    var partsProcess = partsPrinter.Components.Get<IItemProcessor>();
    Check(partsProcess.ProcessOnce(night) && partsProcess.ProcessOnce(night), "print part batch");
    Check(partsPrinter.Components.Get<IItemContents>().ContainedItems.Count(i => i.Definition.Id.Id == "gun_part") == 5, "perfect metal gives five");
    var parts = partsPrinter.Components.Get<IWorkstationAccess>();
    Check(parts.TryExportItem(parts.NextExport(), out var part), "take one printed part");
    using var player = Player.CreateNew(content.Perks);
    using var shop = new ShopSession(player, factory);
    Check(shop.Storage.Place(frame, 0, 0) && shop.Storage.Place(part, 5, 0) &&
        shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, 5, 0, ShopArea.Storage, 0, 0), "assemble through shop interaction");
    var gun = shop.Storage.GetItem(0, 0);
    Check(part.Lifecycle == ItemLifecycle.Destroyed && frame.Lifecycle == ItemLifecycle.Destroyed &&
        gun.Components.Get<IEquipmentGrade>().Grade == EquipmentGrade.New &&
        gun.Components.Get<IEquipmentRatings>().Rating(EquipmentRating.Firepower) == 31, "frame quality carried to equipment");
    var spare = Item("gun_part");
    Check(shop.Storage.Place(spare, 6, 0) && !shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, 6, 0, ShopArea.Storage, 0, 0) &&
        spare.Lifecycle == ItemLifecycle.Alive, "new equipment leaves spare untouched");
    gun.Components.Get<IEquipmentGrade>().Grade = EquipmentGrade.Fair;
    Check(shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, 6, 0, ShopArea.Storage, 0, 0) &&
        gun.Components.Get<IEquipmentGrade>().Grade == EquipmentGrade.Good && spare.Lifecycle == ItemLifecycle.Destroyed, "successful stock repair");
}

using (var machine = Item("printer"))
using (var player = Player.CreateNew(content.Perks))
using (var shop = new ShopSession(player, factory))
{
    Insert(machine, Item("energy_credit")); Insert(machine, Item("printer_chip_box_cutter"));
    Insert(machine, Item("printer_plastic")); Insert(machine, Item("scrap_metal")); Insert(machine, Item("scrap_metal"));
    var process = machine.Components.Get<IItemProcessor>();
    Check(process.ProcessOnce(night) && process.ProcessOnce(night), "print blade batch");
    var slots = machine.Components.Get<IWorkstationAccess>();
    Check(slots.TryExportItem(slots.NextExport(), out var blade) && blade.Components.Get<IEquipmentGrade>().Grade <= EquipmentGrade.Fair, "unmodified print grade");
    var rat = Item("rat"); rat.Components.Get<Rat>().State.Weight = 410;
    Check(shop.Storage.Place(blade, 0, 0) && shop.Storage.Place(rat, 5, 0), "stock and tool placed");
    Check(shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, 0, 0, ShopArea.Storage, 5, 0) && rat.Components.Get<IHarvestableStock>().Dead &&
        rat.Lifecycle == ItemLifecycle.Alive, "first use leaves carcass");
    Check(shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, 0, 0, ShopArea.Storage, 5, 0) && rat.Lifecycle == ItemLifecycle.Destroyed &&
        shop.Storage.Placed.Any(p => p.Item.Definition.Id.Id == "raw_meat"), "second use yields meat");
    var fish = Item("tilapia"); var stock = fish.Get<FishStock>().State;
    stock.Grown = 600; stock.Eaten = 600;
    Check(shop.Counter.Place(fish, 0, 0) && shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, 0, 0, ShopArea.Counter, 0, 0) &&
        fish.Components.Get<IHarvestableStock>().Dead, "same blade leaves fish carcass");
    Check(shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, 0, 0, ShopArea.Counter, 0, 0) && fish.Lifecycle == ItemLifecycle.Destroyed &&
        shop.Counter.Placed.Any(p => p.Item.Components.TryGet<IHarvestProduct>(out _)), "second use fillets fish");
}
using (var farm = Item("hydroponic"))
{
    Insert(farm, Item("farm_module_hydroreed_filter")); Insert(farm, Item("hydroreed_seed"));
    var water = Item("large_bottled_water");
    var liquid = water.Components.Get<ILiquidContainer>();
    liquid.SetContents(new GameLiquid(content.Chemicals, components: new[] {
        new ChemicalAmount(Substance("water"), 950_000), new ChemicalAmount(Substance("organic_waste"), 50_000) }));
    Insert(farm, water); Insert(farm, Item("energy_credit"));
    var machine = farm.Components.Get<IWorkstationAccess>();
    int moduleSlot = HydroponicDefinition.Modules.Start + 1;
    Check(farm.Components.Get<IItemProcessor>().ProcessOnce(night) && liquid.Contents.Volume == 980_000 &&
        liquid.Contents.GetAmount(Substance("organic_waste")) < 36_000 &&
        !machine.TryExportItem(moduleSlot, out _), "growing reed cleans remaining water and locks module");
    using var restored = factory.Restore(factory.Save(farm));
    var process = restored.Components.Get<IItemProcessor>();
    Check(process.ProcessOnce(night) && process.ProcessOnce(night), "finish reed after restore");
    var crop = restored.Components.Get<IItemContents>().ContainedItems.ToList();
    var filter = crop.Single(i => i.Definition.Id.Id == "hydroreed_filter");
    Check(crop.Count(i => i.Definition.Id.Id == "hydroreed_seed") is 1 or 2 &&
        (int)((IItemStateComponent)filter.Components.Get<IInletWaterFilter>()).SaveData()["durability"] == 250,
        "one installed module yields one dense filter and viable seed");
    var saved = restored.Components.Get<IWorkstationAccess>();
    Check(saved.TryExportItem(saved.NextExport(), out var cartridge) && cartridge == filter, "collect the cartridge");
    using var pitcher = Item("water_pitcher");
    Check(pitcher.Components.Get<IItemSocket>().TryInstall(cartridge), "fit harvested cartridge to the stock pitcher");
}

using (var machine = Item("printer"))
{
    var battery = Item("energy_credit"); Insert(machine, battery);
    Insert(machine, factory.Create("example::item/chip"));
    var power = (ItemPower)battery.Components.Get<IItemPower>();
    Check(machine.Components.Get<IItemProcessor>().ProcessOnce(night) && power.Charge == 92, "third-party chip prints through stock service");
    int completed = extension.Finished;
    Check(!machine.Get<IItemProcessor>().ProcessOnce(night) && extension.Finished == completed, "blocked delivery retains the finalized product");
    using var restored = factory.Restore(factory.Save(machine));
    var tray = restored.Components.Get<IWorkstationAccess>();
    Check(!restored.Components.Get<ICheckedItemProcessor>().TryProcess(ItemProcessTrigger.TurboBoost).CanRun &&
        !tray.TryExportItem(PrinterSlots.Chip, out _), "full output tray holds the paid batch");
    Check(tray.TryExportItem(tray.NextExport(), out var first), "take first full-tray product"); first.Destroy();
    var restoredPower = (ItemPower)tray.GetSlot(PrinterSlots.Battery).Item.Components.Get<IItemPower>();
    Check(restored.Components.Get<IItemProcessor>().ProcessOnce(night) && restoredPower.Charge == 92 &&
        tray.TryExportItem(tray.NextExport(), out var second) && second.Definition.Id.Id == "crate" && extension.Finished == completed, "deliver the finalized remainder without a second charge or quality roll");
    using var player = Player.CreateNew(content.Perks);
    using var shop = new ShopSession(player, factory, 20, 12, 20, 8);
    Check(shop.Storage.Place(machine, 0, 0), "put printer with paused output in shop");
    shop.Get<ShopNightPhases>().RunPhase(NightPhase.Normal);
    Check(shop.Counter.Placed.Any(p => p.Item.Definition.Id.Id == "crate") && power.Charge == 92, "route overflow into shop on next night");
}
using (var player = Player.CreateNew(content.Perks))
using (var shop = new ShopSession(player, factory))
{
    var feeder = Item("livestock_feed_dispenser"); var feed = Item("industrial_fish_feed");
    var ras = Item("ras");
    var cage = Item("animal_cage"); var rat = Item("rat");
    Check(shop.Storage.Place(feeder, 0, 0) && shop.Storage.Place(feed, 4, 0) && shop.Storage.Place(ras, 8, 0) &&
        shop.Counter.Place(cage, 0, 0) && shop.Counter.Place(rat, 6, 0), "stock husbandry workstations");
    Check(shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, 4, 0, ShopArea.Storage, 0, 0) &&
        shop.Get<ShopItemActions>().TryActivate(ShopArea.Storage, 0, 0) && feeder.Components.Get<LivestockFeedDispenser>().Total > 0, "load and run feeder from shop");
    Check(shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, 0, 0, ShopArea.Storage, 8, 0), "install loaded feeder into RAS");
    Check(!shop.Get<ShopItemActions>().TryDropOn(ShopArea.Counter, 6, 0, ShopArea.Storage, 8, 0) &&
        shop.Get<ShopItemActions>().TryDropOn(ShopArea.Counter, 6, 0, ShopArea.Counter, 0, 0) &&
        shop.Get<ShopItemActions>().TryEject(ShopArea.Counter, 0, 0), "cage and RAS retain distinct intake rules");
}
using (var blender = Item("blender"))
using (var first = Item("chem_module"))
using (var second = Item("chem_module"))
{
    var trays = blender.Get<IItemMachine>();
    Check(trays.TryPutItem(first, Blender.Modules.Start) && first.Get<IModuleFastening>().Stuck &&
        !second.Get<IModuleFastening>().Stuck && !trays.TryExportItem(Blender.Modules.Start, out _), "install locks only this chemistry module");
    using var extractor = Item("module_extractor");
    Check(extractor.Get<IItemTargetTool>().TryUseOn(first) && trays.TryExportItem(Blender.Modules.Start, out var freed) && freed == first,
        "extractor releases the installed instance");
}
using (var source = Item("bottled_water"))
using (var target = Item("small_bottled_water"))
using (var strip = Item("water_test_strip"))
using (var tablet = Item("water_tablet"))
using (var powder = Item("dream_dust"))
{
    var receiver = target.Get<ILiquidContainer>();
    var marking = target.Get<IWaterQualityLabel>();
    var scan = target.Get<IWaterScanRecord>();
    var sample = source.Get<ILiquidContainer>();
    var sounds = source.Get<IItemHandlingSound>();
    Check(sounds.PickUp.Equals(ResourceId.Parse("ps::sound/empty_plastic_bottle_drag")), "empty bottle pickup");
    sample.SetAmount(Substance("water"), 250000);
    Check(sounds.PutDown.Equals(ResourceId.Parse("ps::sound/full_plastic_bottle_drop")), "filled bottle drop");
    var sourceLabel = source.Get<IWaterQualityLabel>();
    Check(strip.Get<IItemTargetTool>().TryUseOn(source) && strip.Get<IWaterTestStrip>().TestedContainer == source &&
        sourceLabel.StripTested && !sourceLabel.Exposed, "sampling keeps the bottle's advertised grade");
    sourceLabel.SetLabel(10000, true); // The pour below starts with an already matched label.
    source.Get<IWaterScanRecord>().RecordScan(10000);
    Check(LiquidTransfer.Pour(source, target, 100000) == 100000 && marking.Exposed && marking.StripTested && scan.LastScan == null &&
        source.Get<IWaterQualityLabel>().StripTested, "empty target inherits test-strip status while the scanner reading expires");
    scan.RecordScan(10000);
    Check(LiquidTransfer.Pour(source, target, 50000) == 50000 && !marking.Exposed && !marking.StripTested && scan.LastScan == null,
        "mixing clears the receiving bottle's scan and test-strip status");
    using var empty = Item("mini_bottle");
    sourceLabel.SetLabel(10000, false);
    sourceLabel.StripTested = true;
    Check(LiquidTransfer.Pour(source, empty, 10000) == 10000 && empty.Get<IWaterQualityLabel>().StripTested &&
        !empty.Get<IWaterQualityLabel>().Exposed && sourceLabel.StripTested,
        "a tested matching claim survives an empty-bottle pour without exposing the label");
    using var failingReceiver = Item("mini_bottle");
    var failure = new InvalidOperationException("receipt observer");
    failingReceiver.Get<ILiquidContainer>().Changed += _ => throw failure;
    try { LiquidTransfer.Pour(source, failingReceiver, 10000); throw new Exception("Expected the observer to throw."); }
    catch (InvalidOperationException error) when (ReferenceEquals(error, failure)) {}
    Check(failingReceiver.Get<ILiquidContainer>().Contents.Volume == 10000 && failingReceiver.Get<IWaterQualityLabel>().StripTested &&
        sourceLabel.StripTested, "inspection state follows the committed receipt even when its observer throws");
    var tool = powder.Get<IItemTargetTool>();
    using var dead = Item("small_bottled_water");
    dead.Destroy();
    Check(!tool.CanUseOn(null) && !tool.TryUseOn(dead) && !tool.TryUseOn(powder), "invalid dissolution targets keep the dry product");
    receiver.SetAmount(Substance("water"), 450000);
    Check(tablet.Get<IItemTargetTool>().TryUseOn(target) && tablet.Lifecycle == ItemLifecycle.Destroyed &&
        receiver.Contents.Volume == 450000 && receiver.Contents.GetAmount(Substance("chlorine")) == 15000,
        "tablet displaces water before dissolving in a full bottle");
    Check(tool.TryUseOn(target) && powder.Lifecycle == ItemLifecycle.Destroyed && receiver.Contents.Volume == 450000 &&
        !tool.CanUseOn(target), "dry product shares dissolution and a spent tool declines reuse");
}
using (var player = Player.CreateNew(content.Perks))
using (var shop = new ShopSession(player, factory))
{
    var gun = Item("printed_gun");
    var mod = Item("silencer");
    var blocker = Item("flux_agent");
    const ShopArea area = ShopArea.Storage;
    Check(shop.Storage.Place(gun, 0, 0) && shop.Storage.Place(blocker, 4, 0) && shop.Storage.Place(mod, 0, 4),
        "place a blocker in the proposed extended footprint");
    Check(!shop.Get<ShopItemActions>().TryDropOn(area, 0, 4, area, 0, 0) && gun.Shape.Grid.Width == 4 && shop.Storage.GetItem(0, 4) == mod &&
        gun.Get<IEquipmentRatings>().Suppression == SuppressionLevel.None, "blocked socket installation leaves both items in place");
    blocker.Destroy();
    Check(shop.Get<ShopItemActions>().TryDropOn(area, 0, 4, area, 0, 0) && gun.Shape.Grid.Width == 6 && shop.Storage.GetItem(5, 0) == gun &&
        gun.Get<IEquipmentRatings>().Suppression == SuppressionLevel.Regular, "shop installation reserves new cells and updates suppression");
    var mag = Item("mag_22_ext");
    Check(shop.Storage.Place(mag, 7, 0) && shop.Get<ShopItemActions>().TryDropOn(area, 7, 0, area, 0, 0) &&
        shop.Storage.GetItem(0, 3) == gun && shop.Storage.GetItem(1, 3) == null, "magazine and barrel footprints compose");
    using var copy = factory.Restore(factory.Save(gun));
    Check(copy.Shape.Grid.Width == 6 && copy.Shape.Grid.Height == 4 && copy.Get<IEquipmentRatings>().Suppression == SuppressionLevel.Regular,
        "factory rebuilds the equipped footprint from installed parts");
    Check(shop.Get<ShopItemActions>().TryEject(area, 0, 0) && shop.Storage.GetItem(0, 3) != gun &&
        gun.Shape.Grid.Width == 6 && gun.Shape.Grid.Height == 3, "removing the magazine frees only its own extension");
    mod.Destroy();
    Check(gun.Shape.Grid.Width == 4 && shop.Storage.GetItem(5, 0) == null &&
        gun.Get<IEquipmentRatings>().Suppression == SuppressionLevel.None, "destroying an installed part releases its footprint");
    mag.Destroy();
    var improvised = Item("silencer_makeshift");
    Check(shop.Storage.Place(improvised, 6, 4) && shop.Get<ShopItemActions>().TryDropOn(area, 6, 4, area, 0, 0) && gun.Shape.Grid.Width == 7 &&
        gun.Get<IEquipmentRatings>().Suppression == SuppressionLevel.Makeshift, "makeshift variant exposes its distinct suppression level and footprint");
}
using (var player = Player.CreateNew(content.Perks))
using (var shop = new ShopSession(player, factory))
{
    using var box = factory.Create("example::item/parts_case");
    var trays = box.Get<IItemGridStorage>();
    var gun = Item("heavy_handmade_pistol");
    var magazine = Item("mag_10mm_ext");
    Check(shop.Storage.Place(box, 0, 0) && trays.TryPutItem(gun, 0) && trays.TryPutItem(magazine, 7), "put equipment and magazine in the same case");
    var root = new ShopWindowTarget(ShopArea.Storage, box);
    Check(shop.Get<ShopItemActions>().DropOn(new ShopWindowTarget(root, trays, 7, magazine), new ShopWindowTarget(root, trays, 0, gun)) == ItemDropResult.Accept &&
        gun.Shape.Grid.Height == 4 && trays.GetSlot(24) is ModuleOccupy && trays.GetSlot(7).IsEmpty,
        "nested installation exports through the case and reserves the additional row");
}
using (var player = Player.CreateNew(content.Perks))
using (var shop = new ShopSession(player, factory))
{
    var gun = Item("printed_gun");
    var part = Item("silencer");
    var blocker = Item("flux_agent");
    gun.Shape.Flip.Flipped = true;
    var barrel = gun.Get<IItemSockets>().Sockets.Single(s => s.CanInstall(part));
    Check(barrel.TryInstall(part) && shop.Storage.Place(gun, 0, 0) && shop.Storage.Place(blocker, 0, 1),
        "place another item in the mirrored footprint's empty corner");
    part.Destroy();
    Check(gun.Shape.Grid.Width == 4 && shop.Storage.GetItem(0, 1) == blocker && shop.Storage.GetItem(2, 1) == gun &&
        shop.Storage.GetItem(0, 0) == null, "losing a mirrored attachment preserves the body's occupied position");
}
foreach (bool mirrored in new[] { false, true })
for (int rotation = 0; rotation < 4; rotation++)
{
    using var player = Player.CreateNew(content.Perks);
    using var shop = new ShopSession(player, factory, storageWidth: 12, storageHeight: 12);
    using var equipment = Item("smg");
    var magazine = Item("mag_10mm_smg");
    var rear = Item("stock");
    var sockets = equipment.Get<IItemSockets>().Sockets;
    Check(sockets.Single(s => s.CanInstall(magazine)).TryInstall(magazine) &&
        sockets.Single(s => s.CanInstall(rear)).TryInstall(rear), "install rear and lower extensions together");
    equipment.Shape.Flip.Flipped = mirrored;
    equipment.Shape.Rotation = rotation;
    Check(shop.Storage.Place(equipment, 1, 1), "place the composed footprint");
    var before = equipment.Shape.Grid;
    rear.Destroy();
    var after = equipment.Shape.Grid;
    int advance = mirrored ? 0 : 2;
    var (x, y) = rotation switch { 0 => (advance, 0), 1 => (0, advance), 2 => (2 - advance, 0), _ => (0, 2 - advance) };
    Check(shop.Storage.TryGetPlacement(equipment, out var placement) &&
        placement.OriginIndex == (1 + y) * shop.Storage.Width + 1 + x && after.Width == before.Width - 2 &&
        sockets.Any(s => ReferenceEquals(s.Installed, magazine)), "destroying the rear extension preserves the position of the remaining assembly");
    bool gridMatches = true;
    for (int row = 0; row < before.GetHeight(rotation); row++)
        for (int col = 0; col < before.GetWidth(rotation); col++)
            gridMatches &= (shop.Storage.GetItem(1 + col, 1 + row) == equipment) == after.Contains(col - x, row - y, rotation);
    Check(gridMatches, $"only the lost attachment cells are freed (rotation {rotation}, mirrored {mirrored})");
}
using (var frame = Item("handmade_pistol_frame"))
using (var part = Item("gun_part"))
using (var holder = factory.Create("example::item/frame_bin"))
{
    var bin = holder.Get<IItemGridStorage>();
    Check(bin.TryPutItem(frame, 0) && frame.Get<IItemDropTarget>().OnDropItem.Invoke(part, ItemDropPhase.Use) != ItemDropResult.Accept && bin.GetSlot(0).Item == frame &&
        part.Lifecycle == ItemLifecycle.Alive, "frame assembly honors a host that rejects the finished equipment");
}
using (var machine = Item("printer"))
using (var booster = Item("turbo_booster"))
{
    var trays = machine.Get<IWorkstationAccess>();
    Check(!trays.CanPutItem(booster, PrinterSlots.Input.Start) && trays.FindInput(booster) == -1, "printer rejects the booster tool");
    var module = factory.Create("example::item/test_module");
    module.Get<IModuleAffixes>().TryAddAffix(PrintExtension.Break);
    Insert(machine, module);
    Insert(machine, Item("energy_credit"));
    Insert(machine, factory.Create("example::item/long_chip"));
    var run = machine.Get<IItemProcessor>();
    extension.Quality = -1;
    Check(run.ProcessOnce(night) && module.Lifecycle == ItemLifecycle.Destroyed && extension.Quality == -1, "no product quality issued on start");
    Check(run.ProcessOnce(night) && extension.Quality == 0, "completed batch uses the replacement module's quality");
}
using (var bottlePrinter = Item("bottle_printer"))
using (var chip = Item("printer_chip_box_cutter"))
using (var bottle = Item("bottled_water"))
using (var player = Player.CreateNew(content.Perks))
using (var shop = new ShopSession(player,factory))
{
    string Read(IGameItem item)
    {
        var lines = new ProbablyOverhaul.Rendering.ItemInfoText(ItemInfoView.Details);
        ItemInformation.Write(item, ItemInfoView.Details, lines);
        return lines.ToString();
    }
    var printer = bottlePrinter.Get<IBottlePrinter>();
    var texts = content.Texts.ForSource("ps");
    texts.Register("zh", new Dictionary<string, string> {
        ["item/printer_plastic:name"] = "打印塑料", ["tooltip/print_chip:material_label"] = "材料",
        ["tooltip/liquid:contents"] = "容量", ["machine/bottle_printer:print_small"] = "小瓶耗电 {0}",
        ["machine/bottle_printer:print_normal"] = "中瓶耗电 {0}", ["machine/bottle_printer:print_large"] = "大瓶耗电 {0}",
        ["machine/bottle_printer:upgrade"] = "扩容 {0}/{1}" });
    content.Texts.SetLocale("zh");
    Check(Read(chip).Contains("[材料] 1 × 打印塑料") && Read(bottle).Contains("[容量]"), "current language and registered material name reach item details");
    Check(Read(bottlePrinter).Contains("小瓶耗电 4") && Read(bottlePrinter).Contains("扩容 0/3"), "small printer upgrade preview");
    Check(shop.Storage.Place(bottlePrinter,0,0), "place bottle printer for material drops");
    for (int i = 0; i < 9; i++)
    {
        using var expansion = Item("common_electronic");
        Check(shop.Storage.Place(expansion,6,0) && ShopItemActions.MayDropOn(expansion,bottlePrinter) &&
            shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage,6,0,ShopArea.Storage,0,0) &&
            expansion.Lifecycle == ItemLifecycle.Destroyed && printer.Upgrades == i+1, "expand through the shop and release material slot");
        if (i == 2) Check(Read(bottlePrinter).Contains("中瓶耗电 6") && Read(bottlePrinter).Contains("扩容 0/6"), "second expansion threshold");
    }
    Check(Read(bottlePrinter).Contains("大瓶耗电 11") && !Read(bottlePrinter).Contains("扩容"), "fully upgraded printer hints");
    using var extra = Item("common_electronic");
    Check(shop.Storage.Place(extra,6,0) && !ShopItemActions.MayDropOn(extra,bottlePrinter) &&
        !shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage,6,0,ShopArea.Storage,0,0) && ReferenceEquals(shop.Storage.GetItem(6,0),extra),
        "full bottle printer rejects another material and leaves it available");
    content.Texts.SetLocale("en");
}
using (var equipment = Item("handmade_pistol"))
using (var part = factory.Create("example::item/rating_part"))
{
    var ratings = equipment.Get<IEquipmentRatings>();
    int initial = ratings.Rating(EquipmentRating.Style);
    var socket = equipment.Get<IItemSockets>().Sockets.First(s => s.CanInstall(part));
    Check(socket.TryInstall(part), "install a part with a mutable rating");
    var contribution = (ProbeAttachment)part.Get<IEquipmentAttachment>();
    int baseline = ratings.Rating(EquipmentRating.Style);
    int calls = contribution.Reads;
    for (int i = 0; i < 100; i++) _ = ratings.Rating(EquipmentRating.Accuracy);
    Check(baseline == initial + 3 && calls >= 6 && contribution.Reads == calls, "repeated ratings read the cached slot aggregate");
    contribution.SetBonus(7);
    Check(ratings.Rating(EquipmentRating.Style) == initial + 7 && contribution.Reads == calls + 6,
        "an installed part invalidates all six ratings on change");
    Check(socket.TryRemove(out var removed) && removed == part && ratings.Rating(EquipmentRating.Style) == initial,
        "uninstalling a part removes its rating");
}
StockDirectoryChecks.Run(content, Check);
Console.WriteLine($"Production chains passed ({checks} assertions).");

sealed class PrintExtension : ContentMod
{
    internal PrintExtension() : base("example") { }
    internal static readonly ResourceId Break = ResourceId.Parse("example::module_affix/break");
    internal static readonly ResourceId Observe = ResourceId.Parse("example::module_affix/observe");
    internal int Observed;
    internal long Quality;
    internal int Finished;
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(ModuleAffixes.Definitions, w =>
        {
            var breakdown = new ModuleAffixDefinition(Break);
            var observe = new ModuleAffixDefinition(Observe);
            w.Register(breakdown);
            w.Register(observe);
            w.ReplaceMain(breakdown.OnUse, (s, _) => s.Ruined = true);
            w.ReplaceMain(observe.OnUse, (_, _) => Observed++);
        });
        plan.OnRegister(BuiltInFlows.Items, (w, results) =>
        {
            w.Register(new ItemDefinition(ResourceId.Parse("example::item/rating_part"), ShapeGrid.SingleCell,
                b => b.Add<IEquipmentAttachment>(new ProbeAttachment())));
            w.SetWindowBuilder(ResourceId.Parse("ps::item/plant_analyser"), item =>
                item.Get<IPlantAnalyser>().Sample != null ? new ItemDocumentWindow(ProbablyOverhaul.Resources.ResourceId.Parse("example::document/analysis")) : null);
            w.Register(new ItemDefinition(ResourceId.Parse("example::item/parts_case"), ShapeGrid.SingleCell,
                b => b.Add<IItemGridStorage>(new ItemGridContainer(b.Factory, 8, 5, _ => true))));
            w.Register(new ItemDefinition(ResourceId.Parse("example::item/frame_bin"), ShapeGrid.SingleCell,
                b => b.Add<IItemGridStorage>(new ItemGridContainer(b.Factory, 8, 4, item => item.Definition.Id.Id == "handmade_pistol_frame"))));
            var spent = ResourceId.Parse("example::item/spent");
            var art = new[] { new ShopSpriteReference("Items/items_module", "module_green") };
            var catalog = results.Get(ModuleAffixes.Definitions);
            w.Register(new ItemDefinition(spent, b => UniversalModule.Attach(b, art, default, 1, spent, catalog, ruined: true)));
            w.Register(new ItemDefinition(ResourceId.Parse("example::item/test_module"), b =>
                UniversalModule.Attach(b, art, new ModuleStats(0, 50, 40), 1, spent, catalog)));
            var shape = ShapeGrid.Rectangle(9, 5);
            var oversized = ResourceId.Parse("example::item/large_module");
            w.Register(new ItemDefinition(oversized, shape, b => b.Add<IMachineModule>(new EmptyModule())));
            w.Register(new ItemDefinition(ResourceId.Parse("example::item/oversize_breakdown_module"), b =>
                UniversalModule.Attach(b, art, default, 1, oversized, catalog)));
            w.Register(new ItemDefinition(ResourceId.Parse("example::item/crate"), shape, b => {
                b.Add<IPrintedProduct>(new Printed(this));
            }));
            w.Register(new ItemDefinition(ResourceId.Parse("example::item/chip"), ShapeGrid.SingleCell, b =>
                b.Add<IPrintProgram>(new ExampleProgram(1))));
            w.Register(new ItemDefinition(ResourceId.Parse("example::item/long_chip"), ShapeGrid.SingleCell, b =>
                b.Add<IPrintProgram>(new ExampleProgram(48))));
        });
    }
    private sealed class EmptyModule : IMachineModule
    {
        public ModuleStats BaseStats => default;
        public ModuleStats Contribution => default;
    }
    private sealed class Printed : ItemComponent, IPrintedProduct
    {
        private readonly PrintExtension owner;
        internal Printed(PrintExtension owner) => this.owner = owner;
        public void FinishPrint(int quality)
        {
            if (Owner.IsHeld()) throw new InvalidOperationException("Product was delivered before finishing.");
            owner.Quality = quality;
            owner.Finished++;
        }
    }
    private sealed class ExampleProgram : IPrintProgram, ISharableComponent
    {
        internal ExampleProgram(int work) => Work = work;
        public int Work { get; }
        public IReadOnlyList<PrintMaterial> Materials => Array.Empty<PrintMaterial>();
        public bool AcceptsModules(IReadOnlyList<IPrinterModule> modules) => true;
        public PrintBatch MakeBatch(IReadOnlyList<IGameItem> inputs, IReadOnlyList<IPrinterModule> modules)
        {
            return new PrintBatch(ResourceId.Parse("example::item/crate"), 2);
        }
    }
}

sealed class ProbeAttachment : ItemComponent, IEquipmentAttachment
{
    internal int Reads { get; private set; }
    private int bonus = 3;
    public EquipmentSocketKind Socket => EquipmentSocketKind.Special;
    public ResourceId? ExclusiveGroup => null;
    public bool Fits(IGameItem equipment) => true;
    public int Percent(EquipmentRating stat) => 0;
    public int Flat(EquipmentRating stat) { Reads++; return bonus; }
    internal void SetBonus(int value) { bonus = value; MarkDataChanged(); }
}
