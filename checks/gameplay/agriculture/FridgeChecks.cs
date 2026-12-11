using System;
using System.Diagnostics;
using System.Collections.Generic;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;
using ProbablyOverhaul.Upgrades;

internal static class FridgeChecks
{
    internal sealed class PoweredUpgradeMod : ContentMod
    {
        internal PoweredUpgradeMod() : base("powered_upgrade", "ps") { }
        public override void ConfigureRegistration(RegistrationPlan plan) =>
            plan.OnPostRegister(BuiltInFlows.Items, w =>
            {
                var upgrades = w.Items.GetShared<IUpgradable>(ResourceId.Parse("ps::item/fridge"));
                w.Edit(upgrades.CanUpgrade).RegBefore(BlockPowered);
                w.Edit(upgrades.TryUpgrade).RegBefore(BlockPowered);
            });

        private static void BlockPowered<T>(ref FunctionCall<UpgradeInput<T>, bool> call)
        {
            var battery = call.Arguments.Target.Get<IWorkstationAccess>().GetSlot(0).Item;
            if (battery?.TryGet<IItemPower>(out var power) == true && power.CanSupply(1)) call.Return(false);
        }
    }

    internal static void CheckUpgradeHooks(ContentRegistration registration, Action<bool, string> check)
    {
        using var fridge = registration.ItemFactory.Create("ps::item/fridge");
        using var battery = registration.ItemFactory.Create("ps::item/energy_credit");
        using var scrap = registration.ItemFactory.Create("ps::item/scrap_metal");
        var upgrades = fridge.Get<IUpgradable>();
        var storage = fridge.Get<IWorkstationAccess>();
        var drop = fridge.Get<IItemDropTarget>().OnDropItem;
        var expansion = ResourceId.Parse("ps::upgrade/fridge/storage");
        check(storage.TryPutItem(battery, 0) && drop.Invoke(scrap, ItemDropPhase.Preview) != ItemDropResult.Accept &&
            drop.Invoke(scrap, ItemDropPhase.Use) != ItemDropResult.Accept &&
            !upgrades.TryUpgrade(fridge, expansion, new[] { scrap }) && scrap.Lifecycle == ItemLifecycle.Alive &&
            fridge.Get<IRefrigerator>().Zone(RefrigeratorZone.Chill).Height == 2,
            "addon vetoes both the powered fridge preview and direct execution without consuming the material");
        check(storage.TryExportItem(0, out _) && drop.Invoke(scrap, ItemDropPhase.Preview) == ItemDropResult.Accept &&
            drop.Invoke(scrap, ItemDropPhase.Use) == ItemDropResult.Accept && scrap.Lifecycle == ItemLifecycle.Destroyed &&
            fridge.Get<IRefrigerator>().Zone(RefrigeratorZone.Chill).Height == 3,
            "the same registered fridge dispatch runs the original expansion after power is removed");
    }

    internal static void Run(ContentRegistration content, ItemRuntimeContext runtime, Action<bool,string> check)
    {
        var factory = content.ItemFactory;
        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, factory);
        shop.Mount(runtime);
        using var fridge = factory.Create("ps::item/fridge");
        var machine = fridge.Get<IRefrigerator>();
        var slots = fridge.Get<IWorkstationAccess>();
        var layout = ((ItemInventoryWindow)ItemWindows.Build(fridge)).Layout;
        check(shop.Storage.Place(fridge, 0, 0) && fridge.UnitValue == 100 && layout.SectionCount == 3 &&
            layout.Region(1).Height == 2 && layout.Region(2).Width == 3, "stock fridge has battery, chill and freeze sections");
        using var dessert = factory.Create("ps::item/beis_icecream");
        using var premium = factory.Create("ps::item/bottled_water_premium");
        check(premium.UnitValue == 325 && !premium.TryGet<ILiquidContainer>(out _) &&
            slots.TryPutItem(premium, 7, 1), "sealed premium water fits across the chill zone in its four-cell bottle");
        using var soda = factory.Create("ps::item/soda_red");
        using var wine = factory.Create("ps::item/wine_bottle");
        check(!slots.CanPutItem(wine, 1) && slots.TryPutItem(soda, 1) && slots.TryPutItem(dessert, 46), "fridge accepts the actual drink and dessert");
        var chill = layout.Region(1);
        var arrange = (ISectionGridArrangement)slots;
        int upright = soda.Shape.Rotation;
        check(arrange.TryRearrange(chill, new[] { new GridMove(soda, 2, 1, false) }) &&
            !arrange.TryRearrange(chill, new[] { new GridMove(soda, chill.Start + chill.Width * chill.Height, soda.Shape.Rotation, false) }) &&
            arrange.TryRearrange(chill, new[] { new GridMove(soda, 1, upright, false) }),
            "an unexpanded fridge can rearrange its visible tray and rejects a destination in its locked rows");
        var modifier = new object();
        var price = dessert.UnitPrice;
        price.SetModifier(modifier, 10);
        shop.Get<IShopNightCycle>().ProcessNight();
        check(dessert.UnitValue == 44 && soda.UnitValue == 15, "unpowered night preserves only the independent contribution");
        using var battery = factory.Create("ps::item/energy_credit");
        check(slots.TryPutItem(battery, 0), "power the refrigerator");
        shop.Get<IShopNightCycle>().ProcessNight();
        check(premium.UnitValue == 390 && soda.UnitValue == 18 && dessert.UnitValue == 54 && TradeValue.Of(dessert) == 54 &&
            TradeValue.Estimate(dessert).Basis == 40, "frozen and external percentages add on the original base for both item and trade");
        var priceTimer = new Stopwatch();
        long total = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        priceTimer.Start();
        for (int i = 0; i < 100_000; i++) total += dessert.UnitValue + TradeValue.Of(soda);
        priceTimer.Stop();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        check(total == 7_200_000, "repeated item and trade reads retain independent contributions");
        Console.WriteLine($"Refrigeration prices (offline .NET): 100000 item/trade pairs, {priceTimer.Elapsed.TotalMilliseconds:F3} ms / {allocated} B.");
        var custom = (IItemValueOverride)dessert;
        custom.CustomUnitValue = 80;
        check(price.Value == 108 && dessert.UnitValue == price.Value && TradeValue.Estimate(dessert) == (108L,80L), "active effects follow a changed base without re-registration");
        custom.CustomUnitValue = null;
        using (var restored = factory.Restore(factory.Save(dessert)))
            check(restored.UnitValue == 50 && restored.Get<IRefrigeratedProduct>().Condition == ColdCondition.Frozen,
                "a product restores just its own durable cold effect");
        price.RemoveModifier(modifier);
        check(dessert.UnitValue == 50 && slots.TryExportItem(46, out _) && shop.Counter.Place(dessert, 0, 0), "withdraw just the addon and take dessert to the counter");
        shop.Get<IShopNightCycle>().ProcessNight();
        check(dessert.UnitValue == 40 && TradeValue.Of(dessert) == 40 && soda.UnitValue == 18, "next night expires only the ambient product's cold price");

        using var bottle = factory.Create("ps::item/small_bottled_water");
        var liquid = bottle.Get<ILiquidContainer>();
        var water = content.Chemicals.Get(ResourceId.Parse("ps::chemical/water"));
        liquid.SetContents(new GameLiquid(content.Chemicals, 20, new[] { new ChemicalAmount(water, 100_000) }));
        check(slots.TryPutItem(bottle, 46, 1), "a bottle fits the empty freezer horizontally");
        fridge.OnFixedUpdate(.5);
        check(liquid.Contents.Temperature == 20, "fraction of a second does not cool");
        fridge.OnFixedUpdate(.5);
        check(Math.Abs(liquid.Contents.Temperature - 19) < .001, "nonempty liquid cools one degree in a freezer second");
        fridge.OnFixedUpdate(100);
        check(Math.Abs(liquid.Contents.Temperature + 18) < .001, "freezer settles at its target without overshoot");

        CheckHeatTransfers(content, runtime, shop, slots, battery, bottle, check);
        MeasureLoadedFridge(content, runtime, check);

        using var scrap = factory.Create("ps::item/scrap_metal");
        long scrapValue = scrap.UnitValue;
        check(shop.Counter.Place(scrap, 5, 0) && shop.Get<ShopItemActions>().TryDropOn(ShopArea.Counter, 5, 0, ShopArea.Storage, 1, 1) &&
            machine.StorageUpgrades == 1 && machine.PowerCost == 4 && layout.Region(1).Height == 3 &&
            layout.Region(2).Height == 3 && fridge.UnitValue == 100 + scrapValue && scrap.Lifecycle == ItemLifecycle.Destroyed,
            "drop upgrade expands both displayed and placeable zones and adjusts value and cost");
        using var ration = factory.Create("ps::item/water_ration_small");
        int bottom = machine.Zone(RefrigeratorZone.Chill).Index(0,2);
        check(slots.TryPutItem(ration, bottom, 1), "new bottom row is a real inventory destination");
        using var parts = factory.Create("ps::item/common_electronic");
        check(shop.Counter.Place(parts, 5, 0) && shop.Get<ShopItemActions>().TryDropOn(ShopArea.Counter, 5, 0, ShopArea.Storage, 1, 1) &&
            machine.PowerCost == 2, "efficiency upgrade removes the extra power draw");
        var tinkerer = ResourceId.Parse("ps::perk/tinkerer");
        check(player.Get<PlayerPerks>().TryAdd(tinkerer) && player.Get<PlayerProperties>().Get(UpgradeMaterial.RetentionPercent) == 20,
            "Tinkerer grants the owning player its REV13 retention percentage");
        var guarantee = new object();
        player.Get<PlayerProperties>().SetModifier(UpgradeMaterial.RetentionPercent, guarantee, 80);
        using var reusable = factory.Create("ps::item/scrap_metal");
        check(shop.Counter.Place(reusable, 5, 0) && shop.Get<ShopItemActions>().TryDropOn(ShopArea.Counter, 5, 0, ShopArea.Storage, 1, 1) &&
            shop.Counter.GetItem(5, 0) == reusable && machine.StorageUpgrades == 2,
            "a retained upgrade part stays in the original player's handoff cell");
        player.Get<PlayerProperties>().RemoveModifier(UpgradeMaterial.RetentionPercent, guarantee);
        check(player.Get<PlayerPerks>().TryRemove(tinkerer) && player.Get<PlayerProperties>().Get(UpgradeMaterial.RetentionPercent) == 0 &&
            shop.Get<ShopItemActions>().TryDropOn(ShopArea.Counter, 5, 0, ShopArea.Storage, 1, 1) && reusable.Lifecycle == ItemLifecycle.Destroyed &&
            machine.StorageUpgrades == 3, "removing retention consumes that same instance on the next upgrade");

        using var cycle = factory.Create("ps::item/fridge");
        using var pack = factory.Create("ps::item/energy_credit");
        using var spirit = factory.Create("ps::item/nudka");
        var compartment = cycle.Get<IWorkstationAccess>();
        check(compartment.TryPutItem(pack, 0) && compartment.TryPutItem(spirit, 1, 1) &&
            cycle.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight) && spirit.UnitValue == 102,
            "spirit laid across the chill zone gets the ordinary chill premium");
        for (int i = 0; i < 2; i++) cycle.Get<IItemDropTarget>().OnDropItem.Invoke(factory.Create("ps::item/scrap_metal"), ItemDropPhase.Use);
        check(compartment.TryExportItem(1, out _) && compartment.TryPutItem(spirit, 46, 0) &&
            cycle.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight) && spirit.UnitValue == 106 &&
            spirit.Get<IRefrigeratedProduct>().Condition == ColdCondition.IceCold,
            "a large spirit moved to the expanded freezer replaces its chill contribution once");
        using var boxedDrink = factory.Create("ps::item/soda_red");
        using var boxedSweet = factory.Create("ps::item/beis_icecream");
        using var boxedSpirit = factory.Create("ps::item/nudka");
        var package = new Pack(boxedDrink, boxedSweet, boxedSpirit);
        using var carton = factory.Create(new ItemDefinition(ResourceId.Parse("addon::item/chilled_pack"), ShapeGrid.Rectangle(1, 1), b =>
        {
            b.Add<IRefrigeratedProduct>(package); b.Add<IItemContents>(package);
        }));
        check(compartment.TryPutItem(carton, 1) && cycle.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight) &&
            boxedDrink.UnitValue == 18 && boxedSweet.UnitValue == 40, "a mod pack passes its cold condition only to eligible contents");
        check(compartment.TryExportItem(46, out _) && compartment.TryExportItem(1, out _) && compartment.TryPutItem(carton, 46) &&
            cycle.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight) && boxedDrink.UnitValue == 18 && boxedSweet.UnitValue == 50 &&
            boxedSpirit.Get<IRefrigeratedProduct>().Condition == ColdCondition.IceCold,
            "contents use their freezer-specific condition even if the outer package reports chilled");
        using var copy = factory.Restore(factory.Save(fridge));
        check(copy.Get<IRefrigerator>().StorageUpgrades == 3 && copy.Get<IRefrigerator>().PowerCost == 6 &&
            copy.Get<IItemMachine>().GetSlot(bottom).Item?.Definition.Id.Equals(ration.Definition.Id) == true,
            "factory restores the enlarged real slots and both upgrade levels before admitting their items");
    }

    private static void CheckHeatTransfers(ContentRegistration content, ItemRuntimeContext runtime, ShopSession shop,
        IWorkstationAccess fridge, IGameItem battery, IGameItem bottle, Action<bool,string> check)
    {
        var factory = content.ItemFactory;
        var liquid = bottle.Get<ILiquidContainer>();
        var thermal = bottle.Get<IItemTemperature>();
        bool Near(double a, double b) => Math.Abs(a - b) < 1e-8;
        check(ReferenceEquals(liquid, thermal), "temperature and chemical energy belong to the same sample");
        check(fridge.TryExportItem(46, out _) && shop.Counter.Place(bottle, 10, 0), "transfer the cold bottle into the room");
        shop.OnFixedUpdate(60);
        double warmed = 26 + (-18 - 26) * Math.Exp(-6.25 * 60 / (Math.Sqrt(100_000) + 11));
        check(Near(thermal.Temperature, warmed) && liquid.Contents.EnergyMillijoules ==
            LiquidThermodynamics.QuantizeMillijoules(liquid.Contents.HeatCapacityMillijoulesPerKelvin * warmed),
            "100 mL warms in air for sixty seconds and conserves the temperature/energy relation");

        check(shop.Counter.Export(bottle) && fridge.TryPutItem(bottle, 46, 1), "return bottle to powered freezer");
        var power = (ItemPower)battery.Get<IItemPower>();
        int charge = power.Charge;
        shop.OnFixedUpdate(1);
        check(power.Charge == charge && Near(thermal.Temperature, warmed - 1), "freezer overrides the room exactly once");
        check(fridge.TryPutItem(bottle, 2, 1), "move directly between zones with the same holder");
        shop.OnFixedUpdate(1);
        check(Near(thermal.Temperature, warmed - 1.5), "same-holder handoff binds the chill rate");
        check(fridge.TryExportItem(0, out _), "remove battery with bottle still in place");
        double before = thermal.Temperature;
        shop.OnFixedUpdate(1);
        check(thermal.Temperature > before, "power loss switches a stationary bottle to ambient air");
        check(fridge.TryPutItem(battery, 0) && fridge.TryExportItem(2, out _), "restore power and export the liquid");

        using var solid = factory.Create(new ItemDefinition(ResourceId.Parse("addon::item/thermal_solid"), ShapeGrid.SingleCell,
            b =>
            {
                b.Add<IItemTemperature>(new ItemTemperature(23, 1));
                b.Add<IWineIngredient>(new WineIngredient(1));
            }));
        var solidTemp = solid.Get<IItemTemperature>();
        check(!solid.TryGet<ILiquidContainer>(out _) && fridge.TryPutItem(solid, 46), "an addon solid fits the freezer by temperature capability");
        shop.OnFixedUpdate(1);
        check(solidTemp.Temperature == 22 && fridge.TryExportItem(46, out _), "a plain solid uses the freezer rate");
        check(shop.Player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.RightHand, solid), "equip the solid directly");
        var warmHand = new AmbientTemperature(34);
        shop.Player.Set<IEnvironmentTemperature>(warmHand);
        shop.OnFixedUpdate(1);
        check(solidTemp.Temperature == 28 && shop.Player.Remove<IEnvironmentTemperature>(warmHand), "a live holder override applies to its slot");
        shop.OnFixedUpdate(1);
        check(solidTemp.Temperature == 27 && shop.Player.Get<PlayerCarryInventory>().TryUnequip(CarrySlot.RightHand, out _),
            "removing the override wakes the body into session ambient without moving it");
        solidTemp.SetTemperature(22);
        using var bag = factory.Create("ps::item/kids_backpack");
        check(bag.Get<IItemGridStorage>().TryPutItem(solid, 0) && shop.Player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.Backpack, bag),
            "a prefilled bag acquires the session environment on equipping");
        shop.EnvironmentTemperature = new AmbientTemperature(30);
        shop.OnFixedUpdate(1);
        check(solidTemp.Temperature == 26, "a nested solid follows the current session ambient");
        using var visitor = Player.CreateNew(content.Perks);
        using var other = new ShopSession(visitor, factory);
        other.EnvironmentTemperature = new AmbientTemperature(10);
        other.Mount(runtime);
        check(shop.Player.Get<PlayerCarryInventory>().TryUnequip(CarrySlot.Backpack, out _) && other.Storage.Place(bag, 0, 0),
            "transfer the filled bag between two shops sharing the runtime");
        shop.Get<IShopNightCycle>().ProcessNight();
        check(solidTemp.Temperature == 26, "the former shop releases its overnight registration");
        other.OnFixedUpdate(1);
        check(solidTemp.Temperature == 18, "the new shop supplies its own ambient");
        other.Get<IShopNightCycle>().ProcessNight();
        check(solidTemp.Temperature == 10, "overnight exchange also advances ordinary items");

        using var wine = factory.Create("ps::item/wine_bottle");
        check(bag.Get<IItemGridStorage>().TryExportItem(0, out _) && wine.Get<IWineBottle>().TryPutIngredient(solid, 0, 0) &&
            other.Storage.Export(bag) && other.Storage.Place(wine, 0, 0), "place a thermal ingredient inside the bottle");
        other.EnvironmentTemperature = new AmbientTemperature(20);
        other.OnFixedUpdate(1);
        check(solidTemp.Temperature == 15, "ingredient slots advance their contained item's ambient exchange");

        var chemistry = new ChemicalScheduler(content.Chemicals);
        var water = content.Chemicals.Get(ResourceId.Parse("ps::chemical/water"));
        double reactedAt = double.NaN;
        chemistry.Register(new ChemicalRecipe(ResourceId.Parse("addon::chemical_recipe/thermal_probe"), 0, new[] { water },
            sample => { reactedAt = sample.Temperature; sample.SetAmount(water, 0); },
            new ChemicalRecipeEntryTemperature(NumberRelation.MoreOrEqual, 11)));
        chemistry.CompleteRegistration();
        using var probe = factory.Create(new ItemDefinition(ResourceId.Parse("addon::item/thermal_probe"), ShapeGrid.SingleCell, b =>
            new LiquidContainer(chemistry, new GameLiquid(content.Chemicals, -18,
                new[] { new ChemicalAmount(water, 100_000) })).Register(b)));
        shop.EnvironmentTemperature = new AmbientTemperature(26);
        check(shop.Counter.Place(probe, 10, 0), "place the reactive sample on the counter");
        shop.Get<IShopNightCycle>().ProcessNight();
        check(reactedAt >= 11 && reactedAt < 11.4 && probe.Get<ILiquidContainer>().Contents.Volume == 0,
            "a warming sample reacts on its first threshold crossing during the 360-second night");
    }

    private static void MeasureLoadedFridge(ContentRegistration content, ItemRuntimeContext runtime, Action<bool,string> check)
    {
        var factory = content.ItemFactory;
        using var owner = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(owner, factory);
        shop.Mount(runtime);
        using var fridge = factory.Create("ps::item/fridge");
        var slots = fridge.Get<IWorkstationAccess>();
        check(shop.Storage.Place(fridge, 0, 0) && slots.TryPutItem(factory.Create("ps::item/energy_credit"), 0),
            "place a powered refrigerator for the full-load sample");
        for (int upgrade = 0; upgrade < 7; upgrade++)
            check(fridge.Get<IItemDropTarget>().OnDropItem.Invoke(factory.Create("ps::item/scrap_metal"), ItemDropPhase.Use) == ItemDropResult.Accept, "expand the fixture by one row");
        var water = content.Chemicals.Get(ResourceId.Parse("ps::chemical/water"));
        var definition = new ItemDefinition(ResourceId.Parse("addon::item/sample_vial"), ShapeGrid.SingleCell, b =>
            new LiquidContainer(content.Chemistry, new GameLiquid(content.Chemicals, 26,
                new[] { new ChemicalAmount(water, 100_000) })).Register(b));
        using (var roomVial = factory.Create(definition))
        {
            var liquid = roomVial.Get<ILiquidContainer>();
            int writes = 0;
            liquid.Changed += _ => writes++;
            check(shop.Counter.Place(roomVial,0,0),"place a settled vial at room temperature");
            roomVial.Get<IItemTemperature>().SetTemperature(-18);
            for (int i = 0; i < 4000; i++) roomVial.OnFixedUpdate(1);
            check(writes > 0 && roomVial.Get<IItemTemperature>().Temperature == 26,"a formerly frozen vial reaches exact room equilibrium");
            writes = 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) roomVial.OnFixedUpdate(1);
            long allocations = GC.GetAllocatedBytesForCurrentThread() - before;
            check(roomVial.Get<IItemTemperature>().Temperature == 26 && writes == 0 && allocations == 0,
                "an equilibrated room-temperature vial stays quiet over a thousand updates");
        }
        int changes = 0;
        Action<ILiquidContainer> changed = _ => changes++;
        for (int slot = 1; slot <= 72; slot++)
        {
            var vial = factory.Create(definition);
            vial.Get<ILiquidContainer>().Changed += changed;
            check(slots.TryPutItem(vial, slot), "each full-load sample has a physical cell");
        }
        var timer = new Stopwatch();
        long start = GC.GetAllocatedBytesForCurrentThread();
        timer.Start();
        shop.OnFixedUpdate(1);
        timer.Stop();
        long firstBytes = GC.GetAllocatedBytesForCurrentThread() - start;
        double firstMs = timer.Elapsed.TotalMilliseconds;
        check(changes == 72, "each vial advances once in the live holder path");
        changes = 0;
        start = GC.GetAllocatedBytesForCurrentThread();
        timer.Restart();
        shop.Get<IShopNightCycle>().ProcessNight();
        timer.Stop();
        long nightBytes = GC.GetAllocatedBytesForCurrentThread() - start;
        check(changes == 45 * 45 + 27 * 43, "each stocked zone reaches its target with no duplicate writes at equilibrium");
        Console.WriteLine($"Thermal full load (offline .NET): 72 vials with listeners, first second {firstMs:F3} ms / {firstBytes} B; full night {timer.Elapsed.TotalMilliseconds:F3} ms / {nightBytes} B / {changes} writes.");
    }

    private sealed class Pack : IRefrigeratedProduct, IItemContents
    {
        public IEnumerable<IGameItem> PhysicalChildren => ContainedItems;
        public IEnumerable<IGameItem> ContainedItems { get; }
        public Pack(params IGameItem[] contents) => ContainedItems = contents;
        public ColdCondition Condition { get; private set; }
        public ColdCondition KeepCold(RefrigeratorZone zone) => Condition = ColdCondition.Chilled;
    }
}
