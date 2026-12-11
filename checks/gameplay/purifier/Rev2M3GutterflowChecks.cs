using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Purifier;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

static class Rev2M3GutterflowChecks
{
    private sealed class CustomByproductProbe : ItemComponent, IPurifierByproductAttachment
    {
        public int BeginCount { get; private set; }
        public int RemovedOrganic { get; private set; }
        public bool IsInstalled => true;
        public bool UsesByproductTray => true;
        public int AddedUnitValue => 0;
        public bool AcceptsOutputItem(IGameItem item) => true;
        public void OnBeginCycle(PurifierMachine purifier, ItemProcessTrigger trigger) => BeginCount++;
        public void OnChemicalsRemoved(PurifierMachine purifier, IReadOnlyDictionary<ResourceId, int> removedByChemical, ItemProcessTrigger trigger)
        {
            if (removedByChemical.TryGetValue(GutterflowPressAttachment.OrganicWasteId, out int amount))
                RemovedOrganic += amount;
        }
    }

    public static void Run(Action<bool, string> check)
    {
        using var events = new EventBus(error => throw error);
        var content = new ContentRegistration(new ItemRegistry(), events);
        content.Load(new[] { new BaseGameContent(_ => { }) });
        var factory = content.ItemFactory;
        var water = content.Chemicals.Get(ResourceId.Parse("ps::chemical/water"));
        var organic = content.Chemicals.Get(GutterflowPressAttachment.OrganicWasteId);

        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, factory);

        var purifierItem = factory.Create(PurifierRules.PurifierId);
        var purifier = (PurifierMachine)purifierItem.Get<IPurifierMachine>();
        var press1 = factory.Create("ps::item/gutterflow_press");
        var press2 = factory.Create("ps::item/gutterflow_press");
        var tool1 = press1.Get<IItemDropSource>();
        check(!tool1.CanUseOn(purifierItem), "gutterflow_press refuses install on unowned purifier");

        check(shop.Storage.Place(purifierItem, 0, 0) && shop.Storage.Place(press1, 5, 0) && shop.Storage.Place(press2, 5, 3),
            "place purifier and two gutterflow presses");
        long toolValue = ProbablyOverhaul.Trading.TradeValue.Of(press1);
        long baseValue = purifierItem.Get<IItemUnitValue>().UnitValue;
        check(!purifier.HasActiveByproductTray && tool1.CanUseOn(purifierItem) && tool1.TryUseOn(purifierItem),
            "gutterflow_press installs onto owned water_purifier");
        check(press1.Lifecycle == ItemLifecycle.Destroyed && purifier.HasActiveByproductTray &&
              purifierItem.Get<IItemUnitValue>().UnitValue == baseValue + toolValue,
            "installed press destroys tool, activates output tray, and adds unit value");
        check(!press2.Get<IItemDropSource>().CanUseOn(purifierItem), "duplicate gutterflow_press install rejected");

        var probe = new CustomByproductProbe();
        purifier.AttachByproduct(probe);
        var attachment = purifierItem.Get<GutterflowPressAttachment>();
        var battery = factory.Create("ps::item/energy_credit_hyp");
        var jug = factory.Create("ps::item/large_bottled_water");
        var jugLiquid = jug.Get<ILiquidContainer>();
        jugLiquid.SetContents(new GameLiquid(content.Chemicals, components: new[]
        {
            new ChemicalAmount(water, 900_000),
            new ChemicalAmount(organic, 100_000)
        }));
        check(purifier.TryPutItem(battery, PurifierDefinition.BatteryIndex) &&
              purifier.TryPutItem(jug, PurifierDefinition.ContainerIndex),
            "load purifier with battery and organic-waste water");

        // Run cycles until organic waste removed yields pellets.
        int producedTotal = 0;
        attachment.PelletsProduced += kcal => producedTotal += kcal;
        for (int i = 0; i < 4; i++)
            purifierItem.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight);
        check(probe.RemovedOrganic > 0 && producedTotal > 0,
            "custom IPurifierByproductAttachment receives RemovedByChemical and gutterflow press emits pellets");

        int stackCap = attachment.PelletCapKcal.Value;
        attachment.OnChemicalsRemoved(purifier, new Dictionary<ResourceId, int>
        {
            [GutterflowPressAttachment.OrganicWasteId] = checked((stackCap / attachment.KcalStep.Value + 1) * attachment.MicrolitresPerStep.Value)
        }, ItemProcessTrigger.Overnight);
        var pellets = purifierItem.Get<IItemContents>().ContainedItems
            .Where(i => i.Definition.Id.Equals(GutterflowPressAttachment.PelletId))
            .ToArray();
        check(pellets.Length >= 2 && pellets.Any(p => p.Get<IItemCalories>().Calories == stackCap),
            "gutterflow press fills existing pellet stack to the registered cap before spawning another chunk");

        using (var restored = factory.Restore(factory.Save(purifierItem)))
        {
            var rPurifier = (PurifierMachine)restored.Get<IPurifierMachine>();
            var rPellets = restored.Get<IItemContents>().ContainedItems
                .Count(i => i.Definition.Id.Equals(GutterflowPressAttachment.PelletId));
            check(rPurifier.HasActiveByproductTray && rPellets == pellets.Length,
                "installed press state and stored byproduct pellets persist in the output slots across save/restore");
        }

        // Next Overnight cycle resets LastNightKcal even when unpowered.
        IGameItem removedBattery = null;
        check(attachment.LastNightKcal > 0 && purifier.TryExportItem(PurifierDefinition.BatteryIndex, out removedBattery),
            "remove battery before unpowered overnight check");
        removedBattery.Destroy();
        purifierItem.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight);
        check(attachment.LastNightKcal == 0, "unpowered overnight cycle resets LastNightKcal to 0");
    }
}
