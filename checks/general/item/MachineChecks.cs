using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Upgrades;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using Newtonsoft.Json.Linq;

static class MachineChecks
{
    public static void Run()
    {
        CheckShapesAndSlots();
        CheckRas();
        CheckProcessing();
        CheckRasUnplacedRestore();
        CheckMods();
        CheckDefinitionReplacement();
        CheckMixedRegistrationWrites();
        CheckNonMachineUpgrades();
        CheckFunctionOrder();
        Console.WriteLine("Shape/Slots/RAS/registration core contracts passed; no native API or UI integration.");
    }
    private static void CheckShapesAndSlots()
    {
        var raw = new byte[] { 1, 0, 0, 1, 1, 1 };
        var grid = new ShapeGrid(3, 2, raw); raw[0] = 0;
        Check(grid.Contains(0, 0), "grid owns its immutable input");
        string[] expected = { "100/111", "11/10/10", "111/001", "01/01/11" };
        for (int rotation = 0; rotation < 4; rotation++)
        {
            string text = "";
            for (int y = 0; y < grid.GetHeight(rotation); y++)
            {
                if (y != 0) text += "/";
                for (int x = 0; x < grid.GetWidth(rotation); x++) text += grid.Contains(x, y, rotation) ? "1" : "0";
            }
            Check(text == expected[rotation], "nonrectangular quarter-turn mapping");
        }
        Expect<ArgumentException>(() => new ShapeGrid(1, 1, new byte[] { 2 }));
        Expect<ArgumentOutOfRangeException>(() => grid.GetWidth(4));
        var registry = new ItemRegistry(); var factory = new ItemFactory(registry);
        AddItem(registry, "test::item/l_shape", grid);
        AddItem(registry, "test::item/one", ShapeGrid.Rectangle(1, 1));
        var cells = Cells(12); cells[0] = null; cells[6] = new LockableSlot();
        var storage = new SlotStorage(cells);
        Func<int, bool> usable = index => !(storage.GetSlot(index) is LockableSlot locked) || !locked.IsLocked;
        using var item = factory.Create("test::item/l_shape");
        var area = new SlotGrid(0, 4, 3);
        Check(!storage.TryPutGrid(item, area, 0, 0, 0, usable), "missing slot is not an empty usable slot");
        Check(!storage.TryPutGrid(item, area, 1, 0, 0, usable), "machine policy rejects a locked cell");
        storage.SetLocked(6, false);
        Check(storage.TryPutGrid(item, area, 1, 0, 0, usable), "machine unlock enables placement");
        var main = (BasicSlot)storage.GetSlot(1);
        Check(storage.ItemCount == 1 && storage.GetSlot(5) is ModuleOccupy marker && ReferenceEquals(marker.MainSlot, main), "one real object and linked occupancy");
        using var blocker = factory.Create("test::item/one");
        Check(storage.TryPutSingle(blocker, 10), "blocker placement");
        Check(!storage.TryPutGrid(item, area, 2, 0, 1, usable) && item.Components.Get<IItemShape>().Rotation == 0 &&
            ReferenceEquals(storage.GetSlot(1), main) && ReferenceEquals(main.Item, item), "failed candidate rotation preserves state and placement");
        Check(storage.TryExport(10, out var exportedBlocker) && ReferenceEquals(exportedBlocker, blocker), "export real item");
        Check(storage.TryPutGrid(item, area, 2, 0, 1, usable) && item.Components.Get<IItemShape>().Rotation == 1 && storage.ItemCount == 1,
            "successful move commits rotation without duplication");
        Check(storage.GetSlot(6) is ModuleOccupy { Slot: LockableSlot { IsLocked: false } }, "occupancy retains underlying slot type and state");
        var withHole = Cells(12); withHole[2] = null;
        var identityMap = new int[12]; for (int i = 0; i < 12; i++) identityMap[i] = i;
        Check(!storage.Reconfigure(withHole, identityMap) && storage.GetSlot(2).Item == item, "occupied cell cannot silently replace a missing target slot");
        var noCells = Array.Empty<ISlotBase>(); var removal = new int[12]; Array.Fill(removal, -1);
        Check(!storage.Reconfigure(noCells, removal) && storage.Count == 12, "occupied layout cannot be discarded");
        storage.Start();
        int destroyNotifications = 0;
        item.Destroyed += _ => throw new InvalidOperationException("observer fixture");
        item.Destroyed += _ => destroyNotifications++;
        Expect<AggregateException>(() => item.Destroy());
        Check(storage.ItemCount == 0 && destroyNotifications == 1 && storage.GetSlot(6) is LockableSlot { IsLocked: false },
            "destroy removes all occupied cells and notifies remaining listeners after an observer failure");

        var building = new SlotStorage(Cells(1));
        var deadBeforeStart = factory.Create("test::item/one");
        building.TryPutSingle(deadBeforeStart, 0); deadBeforeStart.Destroy();
        Check(building.ItemCount == 1, "construction does not start subscriptions");
        building.Start();
        Check(building.ItemCount == 0, "initial synchronization removes already destroyed content");
        building.DestroyContents(); storage.DestroyContents();
    }

    private static void CheckRas()
    {
        var world = new World(false);
        using var owner = world.Factory.Create(RasRules.RasId);
        using var otherOwner = world.Factory.Create(RasRules.RasId);
        var machine = owner.Components.Get<IRasMachine>();
        var upgrades = owner.Components.Get<IUpgradable>();
        var other = otherOwner.Components.Get<IRasMachine>();
        Check(!TurboBoost.IsEligible(owner), "the vanilla RAS is not a turbo target");
        using var feed = world.Factory.Create("test::item/feed");
        using var foodOnly = world.Factory.Create("test::item/food_only");
        using var fry = world.Factory.Create("test::item/fry");
        int tankSlot = other.SlotsDefinition.Tank.Index(0, 0);
        var calories = (TestCalories)feed.Components.Get<IItemCalories>();
        Check(!other.TryPutItem(foodOnly, tankSlot) && !other.TryPutItem(feed, tankSlot),
            "a general food classification or a currently absent calorie value does not qualify");
        calories.Calories = 0;
        Check(other.TryPutItem(feed, tankSlot) && other.TryExportItem(tankSlot, out var released) && ReferenceEquals(released, feed),
            "a present calorie value qualifies independently of food or habitat classification");
        Check(other.TryPutItem(fry, tankSlot) && other.TryExportItem(tankSlot, out _), "a fish group qualifies without calories");
        Check(machine.SlotCount == 40 && machine.SlotsDefinition.Tank.Width == 8 && machine.SlotsDefinition.Tank.Height == 4, "default RAS layout");
        var fish = world.Factory.Create("test::item/fish");
        var filter = world.Factory.Create("test::item/filter");
        var water = world.Factory.Create("ps::item/ras_water_tank");
        Check(machine.TryPutItem(fish, machine.SlotsDefinition.Tank.Index(6, 2)) && machine.TryPutItem(filter, 5) && machine.TryPutItem(water, 1), "RAS role policies and grid placement");
        Check(!machine.TryExportItem(1, out _), "RAS water tank ordinary export policy");
        var oldMain = machine.GetSlot(machine.SlotsDefinition.Tank.Index(6, 2));
        using var scrap = world.Factory.Create("ps::item/scrap_metal");
        using var ingot = world.Factory.Create("ps::item/metal_ingot");
        Check(upgrades.TryUpgrade(owner, RasRules.WidthUpgrade, new[] { scrap }) && upgrades.TryUpgrade(owner, RasRules.HeightUpgrade, new[] { ingot }), "registered default upgrade handlers");
        Check(machine.WidthUpgrades == 1 && machine.HeightUpgrades == 1 && machine.PowerUse == 10 && machine.SlotCount == 53, "upgrade state, current definition and storage agree");
        var index = machine.SlotsDefinition.Tank.Index(6, 2);
        Check(ReferenceEquals(machine.GetSlot(index), oldMain) && ReferenceEquals(machine.GetSlot(index).Item, fish) &&
            machine.GetSlot(index + 1) is ModuleOccupy occupied && ReferenceEquals(occupied.MainSlot, oldMain), "growth preserves slots, items and main-slot links by coordinate");
        Check(other.WidthUpgrades == 0 && other.SlotsDefinition.Tank.Width == 8 && other.SlotCount == 40, "upgrading one instance does not upgrade peers");
        Check(scrap.Lifecycle == ItemLifecycle.Destroyed && ingot.Lifecycle == ItemLifecycle.Destroyed, "successful default callback consumes supplied materials");
        var stateTimer = new Stopwatch();
        long stateBytes = GC.GetAllocatedBytesForCurrentThread(); stateTimer.Start();
        var saved = world.Factory.Save(owner);
        stateTimer.Stop();
        long saveBytes = GC.GetAllocatedBytesForCurrentThread() - stateBytes;
        double saveMs = stateTimer.Elapsed.TotalMilliseconds;
        Check(((JArray)saved["components"]["probablystolen::component/ras"]["contents"]).Count == 3, "save includes each real child once, no duplicate marker");
        stateBytes = GC.GetAllocatedBytesForCurrentThread(); stateTimer.Restart();
        using var restoredOwner = world.Factory.Restore(saved);
        stateTimer.Stop();
        long restoreBytes = GC.GetAllocatedBytesForCurrentThread() - stateBytes;
        Console.WriteLine($"offline {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}: RAS children=3, firstSaveMs={saveMs:F3}, saveBytes={saveBytes}, firstRestoreMs={stateTimer.Elapsed.TotalMilliseconds:F3}, restoreBytes={restoreBytes}");
        var restored = restoredOwner.Components.Get<IRasMachine>();
        var restoredFish = restored.GetSlot(restored.SlotsDefinition.Tank.Index(6, 2)).Item;
        Check(restored.WidthUpgrades == 1 && restored.SlotCount == 53 && restoredFish != null && !ReferenceEquals(restoredFish, fish), "machine and nested item state restore independently");
        owner.Destroy();
        Check(fish.Lifecycle == ItemLifecycle.Destroyed && water.Lifecycle == ItemLifecycle.Destroyed && filter.Lifecycle == ItemLifecycle.Destroyed &&
            restoredFish.Lifecycle == ItemLifecycle.Alive, "destroy owns only its contained instances");
        var restoredWater = restored.GetSlot(1).Item;
        restoredWater.Destroy();
        Check(restored.GetSlot(1).IsEmpty, "destroy notification removes even a normally non-exportable child");

        using var fullOwner = world.Factory.Create(RasRules.RasId);
        var full = fullOwner.Components.Get<IRasMachine>();
        Check(full.TrySetUpgradeLevels(4, 4, 11), "explicit full size upgrade state");
        var fullUpgrades = fullOwner.Components.Get<IUpgradable>();
        using var electronics = world.Factory.Create("ps::item/common_electronic");
        Check(fullUpgrades.TryUpgrade(fullOwner, RasRules.PowerUpgrade, new[] { electronics }) &&
            full.PowerUpgrades == 12 && electronics.Lifecycle == ItemLifecycle.Destroyed, "last efficiency level consumes the material");
        foreach (var (rule, material) in new[] { (RasRules.WidthUpgrade, "scrap_metal"),
            (RasRules.HeightUpgrade, "metal_ingot"), (RasRules.PowerUpgrade, "common_electronic") })
        {
            using var extra = world.Factory.Create("ps::item/" + material);
            Check(!fullUpgrades.TryUpgrade(fullOwner, rule, new[] { extra }) && extra.Lifecycle == ItemLifecycle.Alive,
                "a capped RAS upgrade preserves the offered material");
        }
        for (int y = 0; y < 8; y++) for (int x = 0; x < 12; x++)
            Check(full.TryPutItem(world.Factory.Create("test::item/fish_one"), full.SlotsDefinition.Tank.Index(x, y)), "fill all 96 grid cells");
        const int sweeps = 1000, expectedCells = 96;
        for (int warm = 0; warm < 8; warm++) _ = ReadOccupiedSlots(full, sweeps);
        long start = Stopwatch.GetTimestamp();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        int mainItems = ReadOccupiedSlots(full, sweeps);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
        double elapsedMs = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
        Check(mainItems == sweeps * expectedCells, $"Full RAS: expected {sweeps * expectedCells} occupied cells across sweeps, observed {mainItems}.");
        Check(allocated == 0, $"Full RAS read sweeps: expected 0 allocated bytes, observed {allocated}.");
        var infoRows = new ProbablyOverhaul.Unity.ShopItemInfoRows();
        bytes = GC.GetAllocatedBytesForCurrentThread();
        infoRows.Read(fullOwner, ItemInfoView.Summary);
        long firstInfoBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 1; frame <= 59; frame++) infoRows.Read(fullOwner, ItemInfoView.Summary);
        long warmInfoBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Check(warmInfoBytes == 0, "Reading the full RAS's component-owned status repeatedly allocates no memory.");
        Console.WriteLine($"Offline tooltip on a 96-cell full RAS: first read {firstInfoBytes} B, 59 subsequent queries {warmInfoBytes} B.");
        Console.WriteLine($"offline {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}: fullRAS=96 occupied cells, entries={full.SlotCount}, sweeps={sweeps}, reads={sweeps * full.SlotCount}, ms={elapsedMs:F3}, bytes={allocated}");
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int ReadOccupiedSlots(IRasMachine machine, int sweeps)
    {
        int occupied = 0;
        for (int pass = 0; pass < sweeps; pass++)
            for (int slot = 0; slot < machine.SlotCount; slot++)
                if (machine.GetSlot(slot)?.Item != null) occupied++;
        return occupied;
    }

    private static void CheckRasUnplacedRestore()
    {
        var world = new World(false);
        using var machineItem = world.Factory.Create(RasRules.RasId);
        var machine = machineItem.Components.Get<IRasMachine>();
        int origin = machine.SlotsDefinition.Tank.Index(0, 0);
        for (int x = 0; x < 3; x++)
            Check(machine.TryPutItem(world.Factory.Create("test::item/fish_one"), machine.SlotsDefinition.Tank.Index(x, 0), x),
                "three saved fish occupy distinct cells and have distinct rotations");

        var snapshot = world.Factory.Save(machineItem);
        var contents = (JArray)snapshot["components"]["probablystolen::component/ras"]["contents"];
        contents[1]["x"] = 0;
        contents[2]["x"] = -1;
        using var restoredItem = world.Factory.Restore(snapshot);
        var restored = restoredItem.Components.Get<IRasMachine>();
        Check(restored.UnplacedItemCount == 2 && restored.GetSlot(origin).Item.Components.Get<IItemShape>().Rotation == 0,
            "overlap and invalid coordinates keep two recoverable fish and preserve the first valid placement");

        var savedAgain = world.Factory.Save(restoredItem);
        Check(JToken.DeepEquals(contents, savedAgain["components"]["probablystolen::component/ras"]["contents"]),
            "saving preserves every fish, its original coordinates and its component data");
        var unavailable = (JObject)savedAgain.DeepClone();
        unavailable["components"]["probablystolen::component/ras"]["contents"][2]["item"]["itemID"] = "absent::item/fish";
        Expect<KeyNotFoundException>(() => world.Factory.ApplyData(restoredItem, unavailable));
        Check(JToken.DeepEquals(savedAgain, world.Factory.Save(restoredItem)), "unavailable fish leave occupied and pending slots intact");
        using var reloadedItem = world.Factory.Restore(savedAgain);
        var reloaded = reloadedItem.Components.Get<IRasMachine>();
        Check(reloaded.UnplacedItemCount == 2, "repeated restore preserves both unplaced fish");
        Check(reloaded.RestoreUnplacedItems() == 0 && reloaded.UnplacedItemCount == 2,
            "retry leaves both fish pending while neither position fits");
        Check(reloaded.TryExportItem(origin, out var exported), "the occupied item can still be exported");
        using var reopenedItem = world.Factory.Restore(world.Factory.Save(reloadedItem));
        var reopened = reopenedItem.Components.Get<IRasMachine>();
        Check(reopened.UnplacedItemCount == 1 && reopened.GetSlot(origin).Item.Components.Get<IItemShape>().Rotation == 1,
            "a later restore reuses the original cell when it is available");
        Check(reopened.TryTakeUnplacedItem(0, out var recovered), "an unreachable saved position has an explicit recovery path");
        Check(recovered.Lifecycle == ItemLifecycle.Alive && recovered.Components.Get<IItemShape>().Rotation == 2 &&
            reopened.UnplacedItemCount == 0 && reopened.TryPutItem(recovered, origin + 1),
            "the same recovered instance remains usable with its saved component state");

        reloadedItem.Mount(new ItemRuntimeContext(world.Registration.Events));
        Check(reloaded.RestoreUnplacedItems() == 1 && reloaded.UnplacedItemCount == 1 &&
            reloaded.GetSlot(origin).Item is { IsMounted: true } placed && placed.Components.Get<IItemShape>().Rotation == 1,
            "retry after a committed removal mounts the fish in the running machine");
        Check(reloaded.RestoreUnplacedItems() == 0 && reloaded.UnplacedItemCount == 1,
            "repeated retry does not duplicate the fish or remove the unplaceable entry");
        exported.Destroy();
    }

    private static void CheckMods()
    {
        var world = new World(true);
        Check(world.Registration.Conflicts.Count == 1 && world.ListenerOne == 1 && world.ListenerTwo == 1 &&
            world.Registration.Conflicts[0].WinningSource == "mod_b", "later replacements and duplicate IDs warn but registration and listeners continue");
        using var owner = world.Factory.Create(RasRules.RasId);
        using var peerOwner = world.Factory.Create(RasRules.RasId);
        var machine = owner.Components.Get<IRasMachine>();
        var upgrades = owner.Components.Get<IUpgradable>();
        var peer = peerOwner.Components.Get<IRasMachine>();
        Check(machine.SlotsDefinition.FilterCount == 6 && machine.SlotsDefinition.Tank.Width == 10 && machine.SlotCount == 50, "pre-registration Mod data changes configure new instances");
        var filter = world.Factory.Create("test::item/filter");
        var fish = world.Factory.Create("test::item/fish");
        Check(machine.TryPutItem(filter, machine.SlotsDefinition.Index(RasSlotRole.Filter, 5)) &&
            machine.TryPutItem(fish, machine.SlotsDefinition.Tank.Index(6, 2)), "sixth filter and expanded grid use public machine operations");
        using var junk = world.Factory.Create("ps::item/junk");
        var candidates = new List<Upgrade>(8);
        var firstQueryTimer = new Stopwatch();
        long firstQueryBytes = GC.GetAllocatedBytesForCurrentThread(); firstQueryTimer.Start();
        upgrades.CollectUpgrades(junk, candidates);
        firstQueryTimer.Stop(); firstQueryBytes = GC.GetAllocatedBytesForCurrentThread() - firstQueryBytes;
        Console.WriteLine($"offline {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}: firstCandidateQueryMs={firstQueryTimer.Elapsed.TotalMilliseconds:F4}, bytes={firstQueryBytes}, results={candidates.Count}");
        Check(candidates.Count == 3 && world.FirstHandlerCalls == 0 && world.FinalHandlerCalls == 0 && world.DuplicateHandlerCalls == 0,
            "separate upgrades coexist as candidates without invoking any executor");
        var before = machine.SlotsDefinition;
        Check(!upgrades.TryUpgrade(owner, RasRules.HeightUpgrade, new[] { junk }) && ReferenceEquals(before, machine.SlotsDefinition) &&
            machine.HeightUpgrades == 0 && junk.Lifecycle == ItemLifecycle.Alive && world.FirstHandlerCalls == 0 && world.FinalHandlerCalls == 1,
            "actual external callback rejects low purity without consumption or state changes");
        junk.Components.Get<ICheckPurity>().Value = 0.99f;
        Check(upgrades.TryUpgrade(owner, RasRules.HeightUpgrade, new[] { junk }) && machine.HeightUpgrades == 2 &&
            machine.SlotsDefinition.Tank.Height == 6 && junk.Lifecycle == ItemLifecycle.Destroyed, "callback changes effect based on purity and consumes the newly accepted material");
        Check(peer.HeightUpgrades == 0 && peer.SlotsDefinition.Tank.Height == 4, "custom effects remain instance-local");
        using var electronics = world.Factory.Create("ps::item/common_electronic");
        upgrades.CollectUpgrades(electronics, candidates);
        Check(!candidates.Exists(upgrade => upgrade.Id.Equals(RasRules.PowerUpgrade)) &&
            !upgrades.TryUpgrade(owner, RasRules.PowerUpgrade, new[] { electronics }) && machine.PowerUpgrades == 0 && electronics.Lifecycle == ItemLifecycle.Alive &&
            upgrades.GetUpgrade(RasRules.PowerUpgrade).OnUpgrade != null, "disabled operation is absent from UI candidates and cannot execute, original handler retained");
        using var material = world.Factory.Create("ps::item/scrap_metal");
        var oldMain = machine.GetSlot(machine.SlotsDefinition.Tank.Index(6, 2));
        Check(upgrades.TryUpgrade(owner, World.ExtraFilterId, new[] { material }) && machine.SlotsDefinition.FilterCount == 7 &&
            ReferenceEquals(machine.GetSlot(machine.SlotsDefinition.Tank.Index(6, 2)), oldMain), "independent category-triggered Mod operation can change the current slots definition");
        Check(ReferenceEquals(machine.GetSlot(machine.SlotsDefinition.Index(RasSlotRole.Filter, 5)).Item, filter), "role remap retains sixth filter when auxiliary region grows");
        using var probe = world.Factory.Create("ps::item/junk");
        Check(upgrades.TryUpgrade(owner, World.DuplicateId, new[] { probe }) && world.DuplicateHandlerCalls == 1 && world.ReplacedDuplicateCalls == 0,
            "later duplicate registration is the sole effective implementation");
        using var restoredOwner = world.Factory.Restore(world.Factory.SaveToString(owner));
        var restored = restoredOwner.Components.Get<IRasMachine>();
        Check(restored.SlotsDefinition.FilterCount == 7 && restored.SlotsDefinition.Tank.Height == 6 && restored.HeightUpgrades == 2,
            "custom slots effects persist without replaying upgrade callbacks");
        Check(world.FinalHandlerCalls == 2 && world.DuplicateHandlerCalls == 1, "restore never executes upgrade side effects");

        var timer = new Stopwatch();
        for (int i = 0; i < 1000; i++) upgrades.CollectUpgrades(probe, candidates);
        long bytes = GC.GetAllocatedBytesForCurrentThread(); timer.Start();
        for (int i = 0; i < 200000; i++)
        {
            upgrades.CollectUpgrades(probe, candidates);
            _ = machine.GetSlot(i % machine.SlotCount);
            _ = peer.GetSlot(i % peer.SlotCount);
            _ = world.FishShape.Contains(i & 1, 0, i & 3);
            _ = machine.CanPutItem(fish, machine.SlotsDefinition.Tank.Index(8, 1), i & 3);
        }
        timer.Stop();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Check(allocated == 0, "repeated candidates, cross-instance reads and geometry allocate no memory");
        Console.WriteLine($"offline {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}: mixedQueries=200000, upgrades={upgrades.Count}, entries={machine.SlotCount}/{peer.SlotCount}, ms={timer.Elapsed.TotalMilliseconds:F3}, bytes={allocated}");
        Expect<InvalidOperationException>(() => world.Registration.Load(Array.Empty<ContentMod>()));
    }

    private static void CheckDefinitionReplacement()
    {
        var items = new ItemRegistry(); var factory = new ItemFactory(items);
        using var events = new EventBus(error => throw error);
        var registration = new ContentRegistration(items, events);
        var first = RasRules.CreateRas(ShapeGrid.Rectangle(1, 1));
        var last = RasRules.CreateRas(ShapeGrid.Rectangle(1, 1));
        last.TankBaseWidth = 12;
        IUpgradable replaced = null;
        registration.Load(new ContentMod[] {
            new TestMod("ps") { CategoriesAction = RegisterCategories, ItemsAction = c => {
                c.Register(first);
                replaced = c.Items.GetShared<IUpgradable>(first.Id);
                replaced.ReplaceHandler(c, RasRules.WidthUpgrade, (_, _, _) => false);
            } },
            new TestMod("last") { ItemsAction = c => {
                c.Register(last);
                Expect<InvalidOperationException>(() => replaced.SetDisabled(c, RasRules.WidthUpgrade, true));
                var current = c.Items.GetShared<IUpgradable>(last.Id);
                current.ReplaceHandler(c, RasRules.WidthUpgrade, (_, _, _) => true);
            } }
        });
        using var instance = factory.Create(RasRules.RasId);
        Check(instance.Components.Get<IRasMachine>().SlotsDefinition.Tank.Width == 12 && registration.Conflicts.Count == 0,
            "first replacement is silent and the later definition wins");
        Check(!replaced.TryUpgrade(instance, RasRules.WidthUpgrade, null) &&
            instance.Components.Get<IUpgradable>().TryUpgrade(instance, RasRules.WidthUpgrade, null),
            "only the new definition's capability can apply upgrades to this instance");
    }

    private static void CheckMixedRegistrationWrites()
    {
        for (int mode = 0; mode < 2; mode++)
        {
            var items = new ItemRegistry(); var factory = new ItemFactory(items);
            using var events = new EventBus(error => throw error);
            var registration = new ContentRegistration(items, events);
            var definition = RasRules.CreateRas(ShapeGrid.Rectangle(1, 1));
            int winnerCalls = 0;
            UpgradeHandler final = (rule, owner, input) => { winnerCalls++; return true; };
            registration.Load(new ContentMod[] {
                new TestMod("ps") { CategoriesAction = RegisterCategories, ItemsAction = c => c.Register(definition) },
                new TestMod("mod_a") { SetupAction = c => {
                    var upgrades = c.Items.GetShared<IUpgradable>(definition.Id);
                    if (mode == 0) upgrades.ReplaceHandler(c, RasRules.HeightUpgrade, (rule, owner, input) => false);
                    else upgrades.Register(c, new UpgradeDefinition(RasRules.HeightUpgrade, (rule, owner, input) => false));
                } },
                new TestMod("mod_b", "mod_a") { SetupAction = c => {
                    var upgrades = c.Items.GetShared<IUpgradable>(definition.Id);
                    if (mode == 0) upgrades.Register(c, new UpgradeDefinition(RasRules.HeightUpgrade, final));
                    else upgrades.ReplaceHandler(c, RasRules.HeightUpgrade, final);
                } }
            });
            var conflict = registration.Conflicts[registration.Conflicts.Count - 1];
            Check(conflict.PreviousSource == "mod_a" && conflict.WinningSource == "mod_b", "whole-upgrade/handler edits share actual provenance");
            using var machine = factory.Create(RasRules.RasId);
            Check(machine.Components.Get<IUpgradable>().TryUpgrade(machine, RasRules.HeightUpgrade, Array.Empty<IGameItem>()) && winnerCalls == 1,
                "mixed writes execute only the final callback");
        }
    }

    private sealed class ToolboxDefinition : ItemDefinition, IDeclaresSharedComponents
    {
        internal static readonly ResourceId Scrap = ResourceId.Parse("ps::item/scrap_metal");
        internal static readonly ResourceId Unlock = ResourceId.Parse("tools::upgrade/unlock_slot");
        internal ToolboxDefinition() : base(ResourceId.Parse("tools::item/toolbox"), ShapeGrid.SingleCell, b => b.Add<ToolboxSlots>(new ToolboxSlots())) { }
        public void DeclareComponents(SharedItemComponents components)
        {
            var unlock = new UpgradeDefinition(Unlock, (rule, target, materials) => {
                var slots = target.Components.Get<ToolboxSlots>();
                if (materials?.Length != 1 || !rule.Matches(materials[0]) || slots.Unlocked == 9) return false;
                slots.Unlocked++;
                materials[0].Destroy();
                return true;
            });
            unlock.UseItems.Add(Scrap);
            components.Add<IUpgradable>(new Upgradable(components, unlock));
        }
    }
    private sealed class ToolboxSlots : ItemComponent, IItemStateComponent
    {
        internal int Unlocked = 3;
        public string StateKey => "tools::component/toolbox_slots";
        public int SchemaVersion => 1;
        public JObject SaveData() => new JObject { ["unlocked"] = Unlocked };
        public void ReadData(JObject data, int schemaVersion) => Unlocked = data.Value<int>("unlocked");
    }
    private static void CheckNonMachineUpgrades()
    {
        using var events = new EventBus(error => throw error);
        var toolbox = new ToolboxDefinition();
        var material = new ItemDefinition(ToolboxDefinition.Scrap, ShapeGrid.SingleCell);
        var provider = new TestMod("tools") { ItemsAction = c => c.Register(toolbox) };
        var vanilla = new TestMod("ps") { ItemsAction = c => c.Register(material) };
        int calls = 0;
        ContentContext retained = null;
        var dependent = new TestMod("addon", "tools") { ItemsAction = c => {
            var capability = c.Items.GetShared<IUpgradable>(toolbox.Id);
            var previous = capability.GetUpgrade(ToolboxDefinition.Unlock).OnUpgrade;
            capability.ReplaceHandler(c, ToolboxDefinition.Unlock, (rule, target, inputs) => {
                calls++;
                return previous(rule, target, inputs);
            });
            retained = c;
        } };
        var registration = new ContentRegistration(new ItemRegistry(), events);
        registration.Load(new ContentMod[] { dependent, provider, vanilla });
        var factory = registration.ItemFactory;
        using var box = factory.Create(toolbox);
        using var peer = factory.Create(toolbox);
        var upgrades = box.Components.Get<IUpgradable>();
        Check(!box.Components.TryGet<IItemMachine>(out _) && ReferenceEquals(upgrades, peer.Components.Get<IUpgradable>()),
            "an ordinary item opts in and its instances share the declared rules");
        Expect<InvalidOperationException>(() => upgrades.Remove(retained, ToolboxDefinition.Unlock));
        for (int unlocked = 3; unlocked < 9; unlocked++)
        {
            using var scrap = factory.Create(material);
            Check(upgrades.TryUpgrade(box, ToolboxDefinition.Unlock, new[] { scrap }) && scrap.Lifecycle == ItemLifecycle.Destroyed &&
                box.Components.Get<ToolboxSlots>().Unlocked == unlocked + 1, "one scrap unlocks one slot on the target toolbox");
        }
        using var spare = factory.Create(material);
        Check(!upgrades.TryUpgrade(box, ToolboxDefinition.Unlock, new[] { spare }) && spare.Lifecycle == ItemLifecycle.Alive &&
            calls == 7 && peer.Components.Get<ToolboxSlots>().Unlocked == 3, "cap, consumption and peer state are independent");
        using var restored = factory.Restore(factory.Save(box));
        Check(restored.Components.Get<ToolboxSlots>().Unlocked == 9 && calls == 7, "restore reads slot state without executing an upgrade");

        var otherBatch = new ContentRegistration(new ItemRegistry(), events);
        otherBatch.Load(new ContentMod[] { provider, vanilla });
        using var otherBox = otherBatch.ItemFactory.Create(toolbox);
        using var otherScrap = otherBatch.ItemFactory.Create(material);
        var otherUpgrades = otherBox.Components.Get<IUpgradable>();
        Check(!ReferenceEquals(upgrades, otherUpgrades) && !upgrades.TryUpgrade(otherBox, ToolboxDefinition.Unlock, new[] { spare }) &&
            otherUpgrades.TryUpgrade(otherBox, ToolboxDefinition.Unlock, new[] { otherScrap }) && calls == 7,
            "the same definition registered in a separate batch gets its own default capability and handler");
    }

    private sealed class TestMod : ContentMod
    {
        public Action<CategoryWriter> CategoriesAction;
        public Action<ItemWriter> ItemsAction;
        public Action<ContentContext> SetupAction;
        public TestMod(string source, params string[] dependencies) : base(source, dependencies) { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Categories, RegisterCategories);
            plan.OnRegister(BuiltInFlows.Items, RegisterItems);
        }

        private void RegisterCategories(CategoryWriter context) => CategoriesAction?.Invoke(context);
        private void RegisterItems(ItemWriter context) => ItemsAction?.Invoke(context);
        public override void PostSetupContent(ContentContext context) => SetupAction?.Invoke(context);
    }

    private sealed class CounterRule : ItemDefinition
    {
        internal readonly HandlerSlot<Func<int, int>> Count;
        internal CounterRule(string name, Func<int, int> main = null) : base(new ResourceId("ps", "item", name), ShapeGrid.SingleCell)
        { Count = CreateHandler<Func<int, int>>("count", main ?? (value => value + 1)); }
    }

    private interface IStamp : IItemComponent { }
    private sealed class Stamp : IStamp, ISharableComponent { }

    private static void CheckFunctionOrder()
    {
        using var events = new EventBus(error => throw error);
        var catalog = new ContentRegistration(new ItemRegistry(), events);
        var rule = new CounterRule("ordered");
        int mainCalls = 0;
        Func<int,int> replacement = value => { mainCalls++; return value * 10; };
        var plain = new CounterRule("plain", replacement);
        var direct = plain.Count.Value;
        var stamp = new Stamp();
        FunctionRegistration<int, int> retained = null;
        var stock = new TestMod("ps") { ItemsAction = w => { w.Register(rule); w.Register(plain); } };
        var first = new TestMod("observer") { ItemsAction = w =>
        {
            retained = w.Edit(rule.Count);
            retained.RegAfter((ref FunctionCall<int, int> c) => c.Result *= 2);
            retained.RegBefore((ref FunctionCall<int, int> c) => c.Arguments += 3);
            w.SetSharedComponent<IStamp>(rule, stamp);
            rule.Extend(b => {
                Check(b.TryGet<IStamp>(out var current) && ReferenceEquals(current, stamp), "later assembly edit sees earlier shared binding");
                b.Remove<IStamp>();
            });
            w.SetSharedComponent<IStamp>(plain, stamp);
        } };
        var second = new TestMod("later", "observer") { ItemsAction = w =>
        {
            var edit = w.Edit(rule.Count);
            edit.Reg((ref FunctionCall<int, int> c) => { if (c.Arguments < 0) c.Return(-1); }, int.MinValue);
            edit.Reg((ref FunctionCall<int, int> c) => c.Result += 1, int.MaxValue);
            edit.Replace(replacement);
            Check(w.RemoveSharedComponent<IStamp>(plain) && !w.Items.TryGetShared<IStamp>(plain.Id, out _) &&
                !w.RemoveSharedComponent<IStamp>(plain), "shared removal is visible to later registration reads");
        } };
        catalog.Load(new ContentMod[] { second, first, stock });
        Check(rule.Count.Value(1) == 81 && mainCalls == 1 && rule.Count.Value(-1) == -1 && mainCalls == 1,
            "signed order, observing and changing results, replacement and early return use one frozen function");
        Expect<InvalidOperationException>(() => retained.RegAfter((ref FunctionCall<int, int> c) => c.Result++));
        Check(ReferenceEquals(plain.Count.Value, direct), "an untouched slot keeps the original delegate");
        using var item = catalog.ItemFactory.Create(rule);
        using var restored = catalog.ItemFactory.Restore(catalog.ItemFactory.Save(item));
        Check(!item.TryGet<IStamp>(out _) && !restored.TryGet<IStamp>(out _), "a later removal wins on both create and restore");

        foreach (var entry in new[] { plain.Count, rule.Count })
        {
            var timer = new Stopwatch();
            var invoke = entry.Value;
            int value = invoke(1);
            timer.Start();
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200_000; i++) value += invoke(1);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
            timer.Stop();
            Check(allocated == 0 && value == 200_001 * invoke(1), "published function dispatch allocates no managed memory");
            Console.WriteLine($"Ordered functions (offline .NET): {entry.Key} hooks={(ReferenceEquals(entry, plain.Count) ? 0 : 4)}, 200000 calls, {timer.Elapsed.TotalMilliseconds:F3} ms / {allocated} B.");
        }
    }
    private static void RegisterCategories(CategoryWriter context)
    {
        foreach (string id in new[] { "power_source", "water_filter", "feed_dispenser", "auto_butcher", "container", "fish", "fish_group", "food", "material" })
            context.RegisterCategory(id);
    }
    private sealed class World
    {
        public static readonly ResourceId ExtraFilterId = ResourceId.Parse("mod_a::machine_upgrade/ras/extra_filter");
        public static readonly ResourceId DuplicateId = ResourceId.Parse("mod_a::machine_upgrade/ras/duplicate_probe");
        public readonly ItemRegistry Items = new ItemRegistry();
        public readonly ItemFactory Factory;
        public readonly ContentRegistration Registration;
        public readonly RasDefinition Definition;
        public readonly ShapeGrid FishShape = ShapeGrid.Rectangle(2, 1);
        public int FirstHandlerCalls, FinalHandlerCalls, DuplicateHandlerCalls, ReplacedDuplicateCalls, ListenerOne, ListenerTwo;
        public World(bool modded)
        {
            Factory = new ItemFactory(Items);
            Registration = new ContentRegistration(Items, new EventBus(error => throw error));
            Registration.ConflictDetected += conflict => { _ = Items.Get(RasRules.RasId); ListenerOne++; };
            Registration.ConflictDetected += _ => ListenerTwo++;
            Definition = RasRules.CreateRas(ShapeGrid.Rectangle(1, 1));
            var vanilla = new TestMod("probablystolen") {
                CategoriesAction = RegisterCategories,
                ItemsAction = c => {
                    c.Register(new ItemDefinition(ResourceId.Parse("test::item/feed"), builder => {
                        builder.Add<IItemShape>(new ItemShape(ShapeGrid.Rectangle(1, 1)));
                        builder.Add<IItemCalories>(new TestCalories());
                    }));
                    AddRegisteredItem(c, "test::item/food_only", ShapeGrid.Rectangle(1, 1), "food");
                    AddRegisteredItem(c, "test::item/fry", ShapeGrid.Rectangle(1, 1), "fish_group");
                    AddRegisteredItem(c, "test::item/fish", FishShape, "fish");
                    AddRegisteredItem(c, "test::item/fish_one", ShapeGrid.Rectangle(1, 1), "fish");
                    AddRegisteredItem(c, "test::item/filter", ShapeGrid.Rectangle(2, 3), "water_filter");
                    AddRegisteredItem(c, "ps::item/ras_water_tank", ShapeGrid.Rectangle(2, 2), "container");
                    foreach (string id in new[] { "scrap_metal", "metal_ingot", "junk", "common_electronic" })
                        AddRegisteredItem(c, "ps::item/" + id, ShapeGrid.Rectangle(1, 1), "material");
                    c.Register(Definition);
                }
            };
            if (!modded) { Registration.Load(new[] { vanilla }); return; }
            var modA = new TestMod("mod_a") { SetupAction = c => {
                Definition.FilterSlotCount = 6; Definition.TankBaseWidth = 10;
                var upgrades = c.Items.GetShared<IUpgradable>(Definition.Id);
                upgrades.SetMaterials(c, RasRules.HeightUpgrade, new[] { ResourceId.Parse("ps::item/junk") }, Array.Empty<ResourceId>());
                upgrades.ReplaceHandler(c, RasRules.HeightUpgrade, (rule, machine, inputs) => { FirstHandlerCalls++; return false; });
                var extra = new UpgradeDefinition(ExtraFilterId, (rule, owner, inputs) => {
                    var machine = owner.Components.Get<IRasMachine>(); var slots = machine.SlotsDefinition;
                    if (!machine.TryApplySlotsDefinition(new RasSlotsDefinition(slots.FilterCount + 1, slots.Tank.Width, slots.Tank.Height))) return false;
                    inputs[0].Destroy(); return true;
                });
                extra.UseCategories.Add(ResourceId.Parse("ps::category/material"));
                upgrades.Register(c, extra);
                var duplicate = new UpgradeDefinition(DuplicateId, (rule, owner, inputs) => { ReplacedDuplicateCalls++; return false; });
                duplicate.UseItems.Add(ResourceId.Parse("ps::item/junk"));
                upgrades.Register(c, duplicate);
            } };
            var modB = new TestMod("mod_b", "mod_a") { SetupAction = c => {
                var upgrades = c.Items.GetShared<IUpgradable>(Definition.Id);
                Check(c.Items.Get<RasDefinition>(RasRules.RasId).FilterSlotCount == 6, "later Mod observes previous setup edits immediately");
                upgrades.ReplaceHandler(c, RasRules.HeightUpgrade, (rule, owner, inputs) => {
                    FinalHandlerCalls++;
                    var machine = owner.Components.Get<IRasMachine>();
                    if (inputs == null || inputs.Length != 1 || !rule.Matches(inputs[0])) return false;
                    float purity = inputs[0].Components.Get<ICheckPurity>().Value;
                    if (purity < 0.8f) return false;
                    int gain = purity >= 0.95f ? 2 : 1;
                    if (!machine.TrySetUpgradeLevels(machine.WidthUpgrades, machine.HeightUpgrades + gain, machine.PowerUpgrades)) return false;
                    inputs[0].Destroy(); return true;
                });
                upgrades.SetDisabled(c, RasRules.PowerUpgrade, true);
                var duplicate = new UpgradeDefinition(DuplicateId, (rule, owner, inputs) => { DuplicateHandlerCalls++; return true; });
                duplicate.UseItems.Add(ResourceId.Parse("ps::item/junk"));
                upgrades.Register(c, duplicate);
            } };
            Registration.Load(new ContentMod[] { modB, modA, vanilla });
        }
    }
    private sealed class TestCalories : IItemCalories
    {
        public int? Calories { get; set; }
    }

    private sealed class CycleProbe : IEarlyItemProcessor, IItemProcessor, ILateNightProcessor, ITurboBoostTarget
    {
        private readonly string name;
        private readonly List<string> calls;
        public bool Ready { get; set; } = true;
        internal CycleProbe(string name, List<string> calls) { this.name = name; this.calls = calls; }
        public void ProcessEarly(ItemProcessTrigger trigger) => calls.Add($"{name}.early.{trigger}");
        public bool ProcessOnce(ItemProcessTrigger trigger)
        {
            if (!Ready) return false;
            if (trigger == ItemProcessTrigger.TurboBoost) ProcessEarly(trigger);
            calls.Add($"{name}.normal.{trigger}");
            return true;
        }
        public void ProcessLateNight() => calls.Add($"{name}.late");
    }

    private static void CheckProcessing()
    {
        var calls = new List<string>();
        var items = new ItemRegistry();
        var factory = new ItemFactory(items);
        int count = 0;
        var id = ResourceId.Parse("test::item/processor");
        items.Register(new ItemDefinition(id, ShapeGrid.SingleCell, builder => {
            var probe = new CycleProbe((++count).ToString(), calls);
            builder.Add<IEarlyItemProcessor>(probe);
            builder.Add<IItemProcessor>(probe);
            builder.Add<ILateNightProcessor>(probe);
            builder.Add<ITurboBoostTarget>(probe);
        }));
        using var first = factory.Create(id);
        using var second = factory.Create(id);
        var both = new[] { first, second };
        NightItemProcessing.RunEarly(both);
        NightItemProcessing.RunNormal(both);
        NightItemProcessing.RunLate(new[] { second });
        Check(string.Join(",", calls) == "1.early.Overnight,2.early.Overnight,1.normal.Overnight,2.normal.Overnight,2.late",
            "global passes run in order and use the supplied owned items for each phase");
        calls.Clear();
        var target = (CycleProbe)first.Components.Get<IItemProcessor>();
        target.Ready = false;
        Check(!TurboBoost.TryProcessTarget(second, first, _ => true, _ => true) && calls.Count == 0,
            "a declined boost cannot spend anything in a separate early callback");
        target.Ready = true;
        Check(!TurboBoost.TryProcessTarget(second, first, i => i != second, _ => true) &&
            !TurboBoost.TryProcessTarget(second, first, i => i != first, _ => true) &&
            !TurboBoost.TryProcessTarget(second, first, _ => true, _ => false) && calls.Count == 0,
            "tool ownership, target ownership and special-source availability gate turbo before any processing");
        Check(TurboBoost.TryProcessTarget(second, first, _ => true, _ => true) &&
            string.Join(",", calls) == "1.early.TurboBoost,1.normal.TurboBoost", "turbo runs early and normal on one target");
        var idleId = ResourceId.Parse("test::item/idle_boost_target");
        items.Register(new ItemDefinition(idleId, ShapeGrid.SingleCell, b => {
            var probe = new CycleProbe("idle", calls);
            b.Add<ITurboBoostTarget>(probe);
            b.Add<IEarlyItemProcessor>(probe);
            b.Add<ILateNightProcessor>(probe);
        }));
        using var idle = factory.Create(idleId);
        Check(!TurboBoost.IsEligible(idle) && !TurboBoost.TryProcessTarget(first, idle, _ => true, _ => true) && calls.Count == 2,
            "a target with only early and late phases cannot start a boost");

        int fuel = 1, previews = 0, executions = 0;
        var checkedId = ResourceId.Parse("test::item/checked_target");
        items.Register(new ItemDefinition(checkedId, ShapeGrid.SingleCell, b => {
            b.Add<ITurboBoostTarget>(new CycleProbe("checked", calls));
            b.AddCheckedProcessor((trigger, mode) => {
                if (mode == ItemProcessMode.Preview) previews++; else executions++;
                if (fuel == 0) return ProcessCheck.Blocked("Out of fuel.");
                if (mode == ItemProcessMode.Execute) fuel--;
                return ProcessCheck.Ready();
            });
        }));
        using var checkedItem = factory.Create(checkedId);
        Check(TurboBoost.CheckTarget(first, checkedItem, _ => true, _ => true).CanRun && fuel == 1, "Preview does not consume.");
        fuel = 0;
        Check(!TurboBoost.ProcessTarget(first, checkedItem, _ => true, _ => true).CanRun, "Execution reads the current fuel.");
        fuel = 1;
        NightItemProcessing.RunNormal(new[] { checkedItem });
        Check(fuel == 0 && previews == 1 && executions == 2, "Each request invokes the same mod rule exactly once.");
    }

    private static void AddRegisteredItem(ItemWriter context, string id, ShapeGrid shape, string category)
    {
        var definition = new ItemDefinition(ResourceId.Parse(id), builder => {
            builder.Add<IItemShape>(new ItemShape(shape));
            builder.Add<ICheckPurity>(new CheckPurity());
        });
        definition.AddCategory(context.Categories.Get(new ResourceId(ResourceId.VanillaSource, "category", category)));
        context.Register(definition);
    }
    private static void AddItem(ItemRegistry registry, string id, ShapeGrid shape)
    {
        registry.Register(new ItemDefinition(ResourceId.Parse(id), builder => {
            builder.Add<IItemShape>(new ItemShape(shape));
            builder.Add<ICheckPurity>(new CheckPurity());
        }));
    }
    private static ISlotBase[] Cells(int count)
    {
        var cells = new ISlotBase[count]; for (int i = 0; i < count; i++) cells[i] = new BasicSlot(); return cells;
    }
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }
    private interface ICheckPurity : IItemComponent { float Value { get; set; } }
    private sealed class CheckPurity : ItemComponent, ICheckPurity, IItemStateComponent
    {
        public float Value { get; set; } = 0.5f;
        public string StateKey => "test::component/purity";
        public int SchemaVersion => 1;
        public JObject SaveData() => new JObject { ["value"] = Value };
        public void ReadData(JObject data, int schemaVersion) => Value = data.Value<float>("value");
    }
}
