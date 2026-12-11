using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

internal static class Rev2M2MachineChecks
{
    internal static void Run(ContentRegistration content, ResourceId irreversibleAffixId, IItemStorageAccess tray, SlotGrid bay, Action<bool, string> check)
    {
        var factory = content.ItemFactory;
        IGameItem Create(string id) => factory.Create("ps::item/" + id);
        ResourceId Affix(string id) => new("ps", "module_affix", id);

        CheckBlenderAutoBlend(Create, factory, check);
        CheckModuleAffixUndoReplace(Create, factory, Affix, irreversibleAffixId, tray, bay, check);
        CheckEquipmentGrowthProbe(Create, check);
    }

    private static void CheckBlenderAutoBlend(Func<string, IGameItem> create, IItemFactory factory, Action<bool, string> check)
    {
        using var blenderItem = create("blender");
        var blender = blenderItem.Get<IBlender>();
        var flush = blenderItem.Get<IAutoFlushStorage>();
        var storage = blenderItem.Storage;
        blender.SetAutoBlend(false);

        var rows = new TooltipRows();
        ItemInformation.Write(blenderItem, ItemInfoView.Details, rows);
        var manualText = rows.Select(r => r.Text).ToArray();
        blender.SetAutoBlend(true);
        rows.Clear();
        ItemInformation.Write(blenderItem, ItemInfoView.Details, rows);
        check(!rows.Select(r => r.Text).SequenceEqual(manualText), "empty blender details reflect the selected mode");
        blender.SetAutoBlend(false);
        rows.Clear();
        ItemInformation.Write(blenderItem, ItemInfoView.Details, rows);
        check(rows.Select(r => r.Text).SequenceEqual(manualText), "selecting manual mode restores its details");

        var bottle = create("bottled_water");
        var liquid = bottle.Get<ILiquidContainer>();
        liquid.SetContents(new GameLiquid(liquid.Contents.Catalog));
        check(storage.TryPutItem(bottle, 0), "insert empty bottle in blender");

        var tab1 = create("water_tablet");
        check(storage.TryPutItem(tab1, 1) && tab1.Lifecycle == ItemLifecycle.Alive,
            "manual blender does not auto-blend on insertion");

        blender.SetAutoBlend(true);
        check(blender.AutoBlend && tab1.Lifecycle != ItemLifecycle.Alive && liquid.Contents.Volume > 0,
            "enabling AutoBlend immediately blends loaded ingredient");
        long volumeAfterFirst = liquid.Contents.Volume;


        var tab2 = create("water_tablet");
        check(storage.TryPutItem(tab2, 1), "insert second tablet while AutoBlend is on");
        check(flush.FlushPending() && tab2.Lifecycle != ItemLifecycle.Alive && liquid.Contents.Volume > volumeAfterFirst,
            "IAutoFlushStorage.FlushPending completes queued auto-blend");

        // Inserting the bottle after the ingredient while AutoBlend is on also schedules auto-blend.
        check(storage.TryExportItem(0, out var pulledBottle), "export bottle from auto blender");
        var tabAfter = create("water_tablet");
        long volumeBeforeBottle = liquid.Contents.Volume;
        check(storage.TryPutItem(tabAfter, 1) && tabAfter.Lifecycle == ItemLifecycle.Alive,
            "ingredient waits when no bottle is installed");
        check(storage.TryPutItem(pulledBottle, 0) && flush.FlushPending() &&
            tabAfter.Lifecycle != ItemLifecycle.Alive && liquid.Contents.Volume > volumeBeforeBottle,
            "inserting bottle after ingredient triggers pending auto-blend");

        var saved = factory.Save(blenderItem);
        using var restored = factory.Restore(saved);
        check(restored.Get<IBlender>().AutoBlend, "AutoBlend=true persists across save/restore");

        // Verify loading a snapshot containing both an input ingredient and AutoBlend=true does not blend during ReadData.
        blender.SetAutoBlend(false);
        var tab3 = create("water_tablet");
        check(storage.TryPutItem(tab3, 1), "insert third tablet while AutoBlend is off");
        var withPending = factory.Save(blenderItem);
        withPending.Descendants().OfType<JProperty>().Single(p => p.Name == "auto").Value = true;
        using var restoredWithIngredient = factory.Restore(withPending);
        check(restoredWithIngredient.Get<IBlender>().AutoBlend &&
            restoredWithIngredient.Storage.GetSlot(1).Item != null,
            "restore suppresses auto-blend while populating slots");
    }

    private static void CheckModuleAffixUndoReplace(
        Func<string, IGameItem> create,
        IItemFactory factory,
        Func<string, ResourceId> affix,
        ResourceId irreversibleAffixId,
        IItemStorageAccess tray,
        SlotGrid bay,
        Action<bool, string> check)
    {
        using var mod = create("system_module_performance");
        var affixes = mod.Get<IModuleAffixes>();
        var stats = mod.Get<IMachineModule>();
        var original = stats.BaseStats;
        long originalValue = TradeValue.Of(mod);

        check(affixes.TryAddAffix(affix("premium")), "add premium affix");
        check(!stats.BaseStats.Equals(original) && TradeValue.Of(mod) != originalValue && affixes.CanRemoveAffix(affix("premium")),
            "premium alters base stats and unit value and is reversible");
        check(affixes.TryRemoveAffix(affix("premium")) && affixes.Count == 0 &&
            stats.BaseStats.Equals(original) && TradeValue.Of(mod) == originalValue,
            "removing premium restores original base stats and unit value");

        check(affixes.TryAddAffix(affix("premium")) && affixes.TryAddAffix(affix("receiver")), "add premium + receiver");
        check(!affixes.TryReplaceAffix(affix("receiver"), affix("inferior")) && affixes.Count == 2 &&
            affixes.GetAffix(0).Id.Equals(affix("premium")) && affixes.GetAffix(1).Id.Equals(affix("receiver")),
            "TryReplaceAffix rejects replacement conflicting with sibling affix without mutating");
        check(affixes.TryRemoveAffix(affix("receiver")), "remove receiver sibling");

        check(affixes.TryReplaceAffix(affix("premium"), affix("inferior")) && affixes.Count == 1 &&
            affixes.GetAffix(0).Id.Equals(affix("inferior")) && stats.BaseStats.Equals(original.Scale(0.8f)),
            "TryReplaceAffix swaps premium with inferior atomically");
        check(affixes.TryRemoveAffix(affix("inferior")) && stats.BaseStats.Equals(original) && TradeValue.Of(mod) == originalValue,
            "removing inferior restores original base stats and unit value");

        // Removing a mounted layout-watching affix immediately drops its neighbour modifier.
        using (var recv = create("system_module_performance"))
        {
            recv.Get<IConfigurableModuleStats>().SetBaseStats(new ModuleStats(50, 0, 0));
            check(recv.Get<IModuleAffixes>().TryAddAffix(affix("receiver")), "add receiver to mounted module");
            check(tray.TryPutItem(recv, bay.Index(1, 0)), "place receiver next to node");
            check(recv.Get<IMachineModule>().Contribution.Performance == 55, "mounted receiver applies +10% node bonus");
            check(recv.Get<IModuleAffixes>().TryRemoveAffix(affix("receiver")) &&
                recv.Get<IMachineModule>().Contribution.Performance == 50,
                "removing mounted receiver immediately withdraws positional modifier");
            check(tray.TryExportItem(bay.Index(1, 0), out _), "export receiver after affix removal");
        }

        using (var learner = create("system_module_overclock"))
        {
            var cfg = learner.Get<IConfigurableModuleStats>();
            cfg.SetBaseStats(new ModuleStats(20, -10, 0));
            var lAffix = learner.Get<IModuleAffixes>();
            check(lAffix.TryAddAffix(affix("learning_algorithm")), "add learning_algorithm");
            learner.Get<IModuleOnUse>().AfterMachineRun(default);
            check(learner.Get<IMachineModule>().BaseStats.Equals(new ModuleStats(1, -9, 0)),
                "learning_algorithm advances positive and negative stats toward per-axis limit");
            check(lAffix.TryRemoveAffix(affix("learning_algorithm")) && lAffix.Count == 0, "remove learning_algorithm");
            var restoredStats = learner.Get<IMachineModule>().BaseStats;
            check(restoredStats.Equals(new ModuleStats(20, -9, 0)),
                $"removing learning_algorithm restores positive limit/2 and keeps un-tagged negative axis ({restoredStats.Performance}, {restoredStats.Efficiency}, {restoredStats.Quality})");
            using var reloaded = factory.Restore(factory.Save(learner));
            check(reloaded.Get<IModuleAffixes>().Count == 0 && reloaded.Get<IMachineModule>().BaseStats.Equals(new ModuleStats(20, -9, 0)),
                "removed learning_algorithm stays removed across save/restore");
        }

        using (var custom = create("system_module_performance"))
        {
            var cAffix = custom.Get<IModuleAffixes>();
            var before = custom.Get<IMachineModule>().BaseStats;
            check(cAffix.TryAddAffix(irreversibleAffixId), "add irreversible external affix");
            check(!cAffix.CanRemoveAffix(irreversibleAffixId), "external affix without Remove handler is not reversible");
            check(!cAffix.TryRemoveAffix(irreversibleAffixId) && !cAffix.TryReplaceAffix(irreversibleAffixId, affix("premium")),
                "remove/replace reject irreversible affix without mutation");
            check(cAffix.Count == 1 && cAffix.GetAffix(0).Id.Equals(irreversibleAffixId) &&
                custom.Get<IMachineModule>().BaseStats.Equals(before),
                "rejected remove/replace preserves original affix and stats");
        }
    }

    private static void CheckEquipmentGrowthProbe(Func<string, IGameItem> create, Action<bool, string> check)
    {
        var grid = new SlotGrid(0, 8, 4);
        var storage = new SlotStorage(Enumerable.Range(0, grid.Width * grid.Height).Select(_ => (ISlotBase)new BasicSlot()));
        using var gun = create("glock_receiver");
        using var silencer = create("silencer");
        using var blocker = create("water_tablet");
        var probe = gun.Get<IEquipmentGrowthProbe>();
        var blocked = new List<(int X, int Y)>();

        // Glock placed at (1, 1); silencer extends rightward beyond the barrel.
        check(storage.TryPutGrid(gun, grid, 1, 1, 0), "place glock_receiver on grid");
        int gunWidth = gun.Shape.Grid.GetWidth(gun.Shape.Rotation);
        int extX = 1 + gunWidth;
        check(storage.TryPutGrid(blocker, grid, extX, 1, 0), "place blocker at barrel extension cell");
        check(probe.TryGetRefusedGrowthCells(silencer, blocked) && blocked.Contains((extX, 1)),
            "probe reports obstructing barrel growth coordinate");

        check(storage.TryExport(grid.Index(extX, 1), out _), "remove blocker");
        check(storage.TryPutGrid(silencer, grid, extX, 1, 0), "place silencer itself in vacating extension cell");
        check(!probe.TryGetRefusedGrowthCells(silencer, blocked) && blocked.Count == 0,
            "probe treats the attaching silencer's own cell as vacating");

        check(storage.TryExport(grid.Index(extX, 1), out _), "export silencer");
        check(storage.TryExport(grid.Index(1, 1), out _), "export glock");
        check(storage.TryPutGrid(gun, grid, 8 - gunWidth, 1, 0), "place glock flush with right grid edge");
        check(probe.TryGetRefusedGrowthCells(silencer, blocked) && blocked.Any(c => c.X >= 8),
            "probe reports out-of-bounds growth coordinate at grid edge");

        // Null/non-BasicSlot cell inside a grid is reported as blocking via Available() instead of throwing.
        var sparseCells = Enumerable.Range(0, 8 * 4).Select(_ => (ISlotBase)new BasicSlot()).ToArray();
        sparseCells[grid.Index(extX, 1)] = null;
        var sparseStorage = new SlotStorage(sparseCells);
        check(storage.TryExport(grid.Index(8 - gunWidth, 1), out _), "export glock for sparse grid test");
        check(sparseStorage.TryPutGrid(gun, grid, 1, 1, 0), "place glock on sparse grid");
        check(probe.TryGetRefusedGrowthCells(silencer, blocked) && blocked.Contains((extX, 1)),
            "probe reports null grid slot as refused growth coordinate");
    }
}
