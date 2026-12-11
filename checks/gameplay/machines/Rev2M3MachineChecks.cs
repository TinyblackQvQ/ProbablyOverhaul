using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

static class Rev2M3MachineChecks
{
    public static void Run(ContentRegistration baseContent, Action<bool, string> check)
    {
        CheckU11Repackager(baseContent, check);
        CheckU15ModuleProgrammer(baseContent, check);
    }

    private static void CheckU11Repackager(ContentRegistration content, Action<bool, string> check)
    {
        var factory = content.ItemFactory;
        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, factory);

        var grid = new SlotGrid(0, 10, 10);
        var cells = new ISlotBase[100];
        for (int i = 0; i < cells.Length; i++) cells[i] = new BasicSlot();
        var storage = new SlotStorage(cells);
        storage.Start();
        using var center = factory.Create("ps::item/repackager"); // 3x2
        using var topTouch = factory.Create("ps::item/energy_credit"); // 1x2 -> bottom at (1,1)
        using var sideTouch = factory.Create("ps::item/energy_credit"); // 1x2 -> left edge touches (3,2) and (3,3)
        using var farItem = factory.Create("ps::item/energy_credit");
        check(storage.TryPutGrid(center, grid, 1, 2, 0) &&
              storage.TryPutGrid(topTouch, grid, 1, 0, 0) &&
              storage.TryPutGrid(sideTouch, grid, 4, 2, 0) &&
              storage.TryPutGrid(farItem, grid, 8, 8, 0),
            "place items to measure orthogonal touching sides");
        var counts = new Dictionary<IGameItem, int>(ItemReferenceComparer.Instance);
        storage.CollectTouchingSides(center, counts);
        check(counts.GetValueOrDefault(topTouch) == 1 && counts.GetValueOrDefault(sideTouch) == 2 && !counts.ContainsKey(farItem),
            "CollectTouchingSides counts exact orthogonal shared cell edges");

        var repack = factory.Create("ps::item/repackager");
        var comp = repack.Get<IRepackager>();
        var battery = factory.Create("ps::item/energy_credit");
        var stolen1 = factory.Create("ps::item/processed_meat");
        var stolen2 = factory.Create("ps::item/processed_meat");
        stolen1.Get<IStolenGoods>().SetHeat(10);
        stolen2.Get<IStolenGoods>().SetHeat(50);
        check(shop.Storage.Place(repack, 1, 2) && repack.Storage.TryPutItem(battery, 0),
            "place repackager with battery in storage");

        var proc = repack.Get<IItemProcessor>();
        int startCharge = battery.Get<IItemPower>().Available;
        check(!proc.ProcessOnce(ItemProcessTrigger.Overnight) && battery.Get<IItemPower>().Available == startCharge,
            "repackager draws 0 power with no adjacent stolen neighbors");

        long initialValue = repack.Get<IItemUnitValue>().UnitValue;
        for (int i = 0; i < comp.MaxHeatUpgrades; i++)
        {
            var scrap = factory.Create("ps::item/scrap_metal");
            check(shop.Storage.Place(scrap, 6, 0), "place scrap_metal upgrade " + i);
            check(repack.Get<IMaterialUpgradeTarget>().UseMaterial(scrap, ItemDropPhase.Use) == ItemDropResult.Accept,
                "apply scrap_metal upgrade " + i);
        }
        var extraScrap = factory.Create("ps::item/scrap_metal");
        check(shop.Storage.Place(extraScrap, 6, 0) &&
              repack.Get<IMaterialUpgradeTarget>().UseMaterial(extraScrap, ItemDropPhase.Use) == ItemDropResult.Pass,
            "repackager rejects materials after the last heat upgrade");
        for (int i = 0; i < comp.MaxPowerUpgrades; i++)
        {
            var elec = factory.Create("ps::item/common_electronic");
            check(shop.Storage.Place(elec, 6, 2), "place common_electronic upgrade " + i);
            check(repack.Get<IMaterialUpgradeTarget>().UseMaterial(elec, ItemDropPhase.Use) == ItemDropResult.Accept,
                "apply common_electronic upgrade " + i);
        }
        check(comp.HeatUpgrades == comp.MaxHeatUpgrades && comp.PowerUpgrades == comp.MaxPowerUpgrades && repack.Get<IItemUnitValue>().UnitValue > initialValue,
            "repackager records upgrades and increments unit value");

        var modToken = new object();
        int upgradedPerSide = comp.HeatPerSide.Value;
        comp.HeatPerSide.SetModifier(modToken, 5);
        check(comp.HeatPerSide.Value == upgradedPerSide + 5, "repackager HeatPerSide supports IModifiableProperty modifiers");
        comp.HeatPerSide.RemoveModifier(modToken);

        check(shop.Storage.Place(stolen1, 1, 0) && shop.Storage.Place(stolen2, 4, 2),
            "place two adjacent stolen items touching repackager");
        int expectedDraw = comp.PowerDrawProperty.Value;
        int reducedEvents = 0;
        comp.HeatReduced += (_, _) => reducedEvents++;
        check(proc.ProcessOnce(ItemProcessTrigger.Overnight) &&
              battery.Get<IItemPower>().Available == startCharge - expectedDraw &&
              !stolen1.Get<IStolenGoods>().IsStolen &&
              stolen2.Get<IStolenGoods>().Heat < 50 &&
              reducedEvents == 2,
            "repackager makes one flat power draw covering all adjacent stolen neighbors and clears heat at 0");

        using var restored = factory.Restore(factory.Save(repack));
        var rComp = restored.Get<IRepackager>();
        check(rComp.HeatUpgrades == comp.HeatUpgrades && rComp.PowerUpgrades == comp.PowerUpgrades, "repackager upgrade counts persist across save/restore");
    }

    private static void CheckU15ModuleProgrammer(ContentRegistration content, Action<bool, string> check)
    {
        var factory = content.ItemFactory;
        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, factory);

        var std = factory.Create("ps::item/module_programmer");
        var stdComp = std.Get<IModuleProgrammer>();
        var stdBattery = factory.Create("ps::item/energy_credit");
        check(shop.Storage.Place(std, 0, 0) && std.Storage.TryPutItem(stdBattery, ModuleProgrammer.BatterySlot),
            "place standard module programmer with power");
        var stdProc = std.Get<IItemProcessor>();
        int nightsToFill = (stdComp.MaxEnergy + stdComp.NightlyRate.Value - 1) / stdComp.NightlyRate.Value;
        for (int i = 0; i < nightsToFill; i++)
        {
            stdBattery.Get<IRechargeablePower>().Recharge(stdBattery.Get<IStoredItemPower>().Capacity);
            check(stdProc.ProcessOnce(ItemProcessTrigger.Overnight), "charge standard programmer night " + (i + 1));
        }
        int chargeAtCap = stdBattery.Get<IItemPower>().Available;
        check(stdComp.Charges == stdComp.MaxCharges && stdComp.Energy == stdComp.MaxEnergy && !stdProc.ProcessOnce(ItemProcessTrigger.Overnight) &&
              stdBattery.Get<IItemPower>().Available == chargeAtCap,
            "the standard programmer stops drawing power at its registered capacity");

        // Rewrite module trait via IModuleAffixes.
        var module = factory.Create("ps::item/system_module_performance");
        var affixes = module.Get<IModuleAffixes>();
        var initialAffix = new ResourceId("ps", "module_affix", "top_mount");
        check(affixes.TryAddAffix(initialAffix) && std.Storage.TryPutItem(module, ModuleProgrammer.ModuleSlot),
            "insert module with top_mount affix into standard programmer");
        int rewrittenEvents = 0;
        stdComp.TraitRewritten += (_, _, _) => rewrittenEvents++;
        check(stdComp.CanRewrite(0) && stdComp.TryRewrite(0, new Random(42)) &&
              stdComp.Charges == stdComp.MaxCharges - 1 && rewrittenEvents == 1 && !affixes.GetAffix(0).Id.Equals(initialAffix),
            "rewriting module trait spends 1 charge, fires event, and replaces affix");

        // Hypertech unit banks beyond 6 charges and refuses absorbing a non-empty standard unit.
        var hyper = factory.Create("ps::item/module_programmer_hypertech");
        var hyperComp = hyper.Get<IModuleProgrammer>();
        var hyperBattery = factory.Create("ps::item/energy_credit");
        check(shop.Storage.Place(hyper, 4, 0) && hyper.Storage.TryPutItem(hyperBattery, ModuleProgrammer.BatterySlot),
            "place hypertech module programmer with power");
        var hyperProc = hyper.Get<IItemProcessor>();
        int nights = (stdComp.MaxCharges + 2) * hyperComp.RewriteCost / hyperComp.NightlyRate.Value + 1;
        for (int i = 0; i < nights; i++)
        {
            hyperBattery.Get<IRechargeablePower>().Recharge(hyperBattery.Get<IStoredItemPower>().Capacity);
            check(hyperProc.ProcessOnce(ItemProcessTrigger.Overnight), "charge hypertech programmer night " + (i + 1));
        }
        int banked = hyperComp.Charges;
        check(banked > stdComp.MaxCharges, "hypertech programmer banks charges past the standard cap");

        check(!hyperComp.CanAbsorbStandard(std) && !hyperComp.TryAbsorbStandard(std),
            "hypertech programmer rejects absorbing a standard programmer that still holds items");

        IGameItem bOut = null, mOut = null;
        check(std.Storage.TryExportItem(ModuleProgrammer.BatterySlot, out bOut) &&
              std.Storage.TryExportItem(ModuleProgrammer.ModuleSlot, out mOut),
            "empty standard programmer before absorption");
        bOut.Destroy();
        mOut.Destroy();
        int rateBefore = hyperComp.NightlyRate.Value;
        check(hyperComp.CanAbsorbStandard(std) && hyperComp.TryAbsorbStandard(std) &&
              std.Lifecycle == ItemLifecycle.Destroyed && hyperComp.NightlyRate.Value > rateBefore,
            "absorbing empty standard programmer permanently increases the nightly rate and destroys donor");

        using var restored = factory.Restore(factory.Save(hyper));
        var rHyper = restored.Get<IModuleProgrammer>();
        check(rHyper.Charges == banked && rHyper.NightlyRate.Value == hyperComp.NightlyRate.Value,
            "hypertech charge bank and upgraded NightlyRate persist across save/restore");
    }
}
