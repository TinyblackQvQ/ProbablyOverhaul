using System;
using System.Collections.Generic;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Salvage;

/// <summary>Procedural External, Internal, and Cache generator mirroring upstream RuinedMachineHelper rules.</summary>
public static partial class RuinedMachineGenerator
{
    private static readonly int[] FeedRunWeights = { 35, 30, 20, 15, 10 };

    private sealed class GuardGroup
    {
        public IGameItem Device;
        public IGameItem Prize;
        public IGameItem Battery;
        public bool DoubleFeed { get; set; }
        public bool OnBus { get; set; }
        public readonly List<IGameItem> Trunk = new();
        public readonly List<IGameItem> FeedRun = new();
        public readonly List<IGameItem> Network = new();
    }

    public static void PopulateExternalGrid(RuinedMachineTrays trays, SlotGrid grid, RuinedMachineLayoutParams rules,
        IItemFactory factory, IItemRegistry registry, Random random = null)
    {
        var rng = random ?? GameplayRandom.Current;
        var panel = factory.Create(StockItem.Item("rm_access_panel"));
        int pw = panel.Shape.Grid.Width;
        int ph = panel.Shape.Grid.Height;
        int cx = (grid.Width - pw) / 2;
        int cy = (grid.Height - ph) / 2;
        if (!trays.TryInsertInternal(panel, grid, cx, cy, 0) && !RuinedMachinePlacement.TryPlacePacked(trays, grid, panel, null, rng))
            panel.Destroy();

        var screwCoords = new (int X, int Y)[]
        {
            (cx - 1, cy + (ph - 1) / 2),
            (cx + pw, cy + (ph - 1) / 2),
            (cx + (pw - 1) / 2, cy - 1),
            (cx + (pw - 1) / 2, cy + ph)
        };
        for (int i = 0; i < screwCoords.Length; i++)
        {
            var screw = factory.Create(StockItem.Item("rm_screw_set"));
            if (!trays.TryInsertInternal(screw, grid, screwCoords[i].X, screwCoords[i].Y, 0))
                screw.Destroy();
        }
        int platingCount = rng.Next(rules.ExternalPlatingMin, rules.ExternalPlatingMax + 1);
        for (int i = 0; i < platingCount; i++)
            RuinedMachinePlacement.PlaceAtRandom(trays, grid, factory.Create(StockItem.Item("rm_structural_panel")), null, null, rng);
        if (Roll(rules.ExternalModuleChance, rng))
        {
            var module = SpawnModuleOrItem(factory, registry, "@random_module", rng);
            if (module != null) RuinedMachinePlacement.PlaceAtRandom(trays, grid, module, null, null, rng);
        }
        trays.SealEmptyCells(grid);
    }

    public static void PopulateInternalGrid(RuinedMachineTrays trays, SlotGrid grid, RuinedMachineLayoutParams rules,
        IItemFactory factory, IItemRegistry registry, Action<string> onCacheLockAssigned = null, Random random = null)
    {
        var rng = random ?? GameplayRandom.Current;
        var reserved = new HashSet<(int X, int Y)>();
        var guards = new List<GuardGroup>();
        bool useBus = rules.Guards >= 2 && Roll(rules.PowerBusChance, rng);
        var hub = new List<IGameItem>();

        for (int i = 0; i < rules.Guards; i++)
        {
            var guard = new GuardGroup { Device = factory.Create(StockItem.Item("rm_anti_tamper_powered")) };
            var otherNetworks = CollectNetworks(guards);
            var avoidForDevice = new List<IGameItem>(otherNetworks);
            for (int g = 0; g < guards.Count; g++)
                if (guards[g].Prize != null) avoidForDevice.Add(guards[g].Prize);

            if (useBus && i == 1)
            {
                hub = BuildWireRun(trays, grid, guards[0].Device, 1 + rng.Next(2), reserved, null, factory, rng);
                var avoidHub = new List<IGameItem> { guards[0].Device };
                if (guards[0].Prize != null) avoidHub.Add(guards[0].Prize);
                if (hub.Count == 0 || !RuinedMachinePlacement.TryPlaceAdjacent(trays, grid, guard.Device, RunTail(guards[0].Device, hub), reserved, avoidHub, rng))
                {
                    guards[0].Trunk.AddRange(hub);
                    guards[0].Network.AddRange(hub);
                    hub.Clear();
                    useBus = false;
                    GiveOwnFeed(trays, grid, guards[0], rules, reserved, factory, rng);
                    RuinedMachinePlacement.PlaceAtRandom(trays, grid, guard.Device, reserved, avoidForDevice, rng);
                }
            }
            else
            {
                RuinedMachinePlacement.PlaceAtRandom(trays, grid, guard.Device, reserved, avoidForDevice, rng);
            }

            if (!trays.Slots.ContainsItem(guard.Device))
            {
                if (guard.Device.Lifecycle == ItemLifecycle.Alive) guard.Device.Destroy();
                break;
            }
            guard.Network.Add(guard.Device);
            int trunkLen = rng.Next(rules.TrunkMin, rules.TrunkMax + 1);
            guard.Trunk.AddRange(BuildWireRun(trays, grid, guard.Device, trunkLen, reserved, otherNetworks, factory, rng));
            guard.Network.AddRange(guard.Trunk);

            var avoidDevices = CollectDevices(guards);
            avoidDevices.Add(guard.Device);
            guard.Prize = SpawnPrize(factory, registry, rules, rng);
            if (guard.Prize != null)
            {
                if (!RuinedMachinePlacement.TryPlaceAgainstTrunk(trays, grid, guard.Prize, guard.Trunk, avoidDevices, reserved, preferTail: true, rng) &&
                    !RuinedMachinePlacement.TryPlaceAdjacent(trays, grid, guard.Prize, guard.Device, reserved, otherNetworks, rng))
                    RuinedMachinePlacement.PlaceAtRandom(trays, grid, guard.Prize, reserved, avoidDevices, rng);
                if (trays.Slots.ContainsItem(guard.Prize) && Roll(75, rng) && guard.Prize.TryGet<IModuleFastening>(out var fastening))
                    fastening.Stuck = true;
                else if (!trays.Slots.ContainsItem(guard.Prize))
                    guard.Prize = null;
            }

            if (useBus)
            {
                guard.OnBus = true;
                guards.Add(guard);
                continue;
            }

            guard.DoubleFeed = Roll(rules.DoubleFeedChance, rng);
            if (guard.DoubleFeed)
            {
                guard.FeedRun.AddRange(BuildWireRun(trays, grid, guard.Device, 1, reserved, otherNetworks, factory, rng));
                if (guard.FeedRun.Count == 0)
                {
                    guard.DoubleFeed = false;
                }
                else if (Roll(50, rng))
                {
                    var avoidNeck = new List<IGameItem>(otherNetworks) { guard.Device };
                    avoidNeck.AddRange(guard.Trunk);
                    guard.FeedRun.AddRange(BuildWireRun(trays, grid, guard.FeedRun[0], 1, reserved, avoidNeck, factory, rng));
                }
            }
            else
            {
                guard.FeedRun.AddRange(BuildWireRun(trays, grid, guard.Device, RollWireRunLength(rules.FeedMax, rng), reserved, otherNetworks, factory, rng));
            }
            guard.Network.AddRange(guard.FeedRun);
            guards.Add(guard);
        }

        if (guards.Count == 0)
        {
            trays.SealEmptyCells(grid);
            return;
        }
        if (useBus && guards.Count < 2)
        {
            useBus = false;
            guards[0].Trunk.AddRange(hub);
            guards[0].Network.AddRange(hub);
            hub.Clear();
            GiveOwnFeed(trays, grid, guards[0], rules, reserved, factory, rng);
        }
        if (useBus)
        {
            for (int i = 0; i < guards.Count; i++) guards[i].Network.AddRange(hub);
            PlacePowerBus(trays, grid, guards, hub, rules, reserved, factory, rng);
        }
        for (int i = 0; i < guards.Count; i++)
        {
            var guard = guards[i];
            if (guard.OnBus) continue;
            var others = CollectNetworks(guards, guard);
            if (guard.DoubleFeed)
            {
                PlaceDoubleFeed(trays, grid, guard, rules, others, reserved, factory, rng);
                continue;
            }
            var tail = RunTail(guard.Device, guard.FeedRun);
            var cell = SpawnPowerCell(factory, rules, rng);
            bool placed = RuinedMachinePlacement.TryPlaceAdjacent(trays, grid, cell, tail, reserved, others, rng) ||
                          (!ReferenceEquals(tail, guard.Device) && RuinedMachinePlacement.TryPlaceAdjacent(trays, grid, cell, guard.Device, reserved, others, rng));
            if (placed)
            {
                guard.Battery = cell;
                guard.Network.Add(cell);
            }
            else cell.Destroy();
        }
        FeedDarkGuards(trays, grid, guards, rules, reserved, factory, rng);

        for (int i = 0; i < guards.Count; i++)
        {
            if (guards[i].Prize == null || !Roll(rules.PlatingChance, rng)) continue;
            int count = rng.Next(1, rules.PlatingMax + 1);
            for (int j = 0; j < count; j++)
            {
                var plate = factory.Create(StockItem.Item("rm_structural_panel"));
                if (!RuinedMachinePlacement.TryPlaceAdjacent(trays, grid, plate, guards[i].Prize, reserved, null, rng))
                    plate.Destroy();
            }
        }

        var cacheParts = new List<IGameItem>();
        if (Roll(rules.CacheChance, rng))
        {
            var allNets = CollectNetworks(guards);
            var cachePanel = factory.Create(StockItem.Item("rm_access_panel_small"));
            RuinedMachinePlacement.PlaceAtRandom(trays, grid, cachePanel, reserved, allNets, rng);
            if (trays.Slots.ContainsItem(cachePanel))
            {
                cacheParts.Add(cachePanel);
                if (Roll(rules.CacheSwiperChance, rng))
                {
                    var avoidSwiper = new List<IGameItem>(allNets);
                    for (int g = 0; g < guards.Count; g++)
                        if (guards[g].Prize != null) avoidSwiper.Add(guards[g].Prize);
                    string lockId = RuinedMachineLocks.RollLockId(rng);
                    var swiper = factory.Create(StockItem.Item("rm_card_swiper"));
                    swiper.Get<IPuzzleCardSwiper>().SetLock(lockId);
                    if (RuinedMachinePlacement.TryPlaceAdjacent(trays, grid, swiper, cachePanel, reserved, avoidSwiper, rng))
                    {
                        cacheParts.Add(swiper);
                        onCacheLockAssigned?.Invoke(lockId);
                    }
                    else swiper.Destroy();
                }
            }
        }

        var avoidReward = CollectDevices(guards);
        avoidReward.AddRange(cacheParts);
        int elecCount = rng.Next(rules.ElectronicsMin, rules.ElectronicsMax + 1);
        for (int i = 0; i < elecCount; i++)
        {
            var reward = factory.Create(StockItem.Item(Roll(20, rng) ? "turbo_booster" : "common_electronic"));
            PlaceReward(trays, grid, reward, guards[rng.Next(guards.Count)], avoidReward, reserved, rng);
        }
        if (Roll(rules.SalvageChance, rng))
            PlaceRewardModule(trays, grid, factory.Create(StockItem.Item("system_module_corrupt")), guards[rng.Next(guards.Count)], avoidReward, reserved, rng);
        if (Roll(rules.SalvageChance, rng))
            PlaceRewardModule(trays, grid, factory.Create(StockItem.Item("system_module_ruined")), guards[rng.Next(guards.Count)], avoidReward, reserved, rng);

        int screws = rng.Next(0, rules.ScrewPairsMax + 1) * 2;
        for (int i = 0; i < screws; i++)
        {
            var g = guards[rng.Next(guards.Count)];
            var anchor = Roll(50, rng) && g.Battery != null ? g.Battery : g.Prize;
            var avoidScrew = CollectNetworks(guards);
            if (anchor != null) avoidScrew.Remove(anchor);
            var screw = factory.Create(StockItem.Item("rm_screw_set"));
            if (anchor == null || !RuinedMachinePlacement.TryPlaceAdjacent(trays, grid, screw, anchor, reserved, avoidScrew, rng))
                RuinedMachinePlacement.PlaceAtRandom(trays, grid, screw, reserved, avoidScrew, rng);
        }

        RuinedMachineCircuit.LatchAllWireLinks(trays.Slots, grid);
        trays.SealEmptyCells(grid, reserved);
    }

    private static IGameItem SpawnPrize(IItemFactory factory, IItemRegistry registry, RuinedMachineLayoutParams rules, Random rng) =>
        Roll(rules.PrizeModuleChance, rng)
            ? SpawnModuleOrItem(factory, registry, "@random_module", rng)
            : factory.Create(StockItem.Item(Roll(50, rng) ? "system_module_corrupt" : "system_module_ruined"));

    private static IGameItem SpawnPowerCell(IItemFactory factory, RuinedMachineLayoutParams rules, Random rng)
    {
        var cell = factory.Create(StockItem.Item(Roll(rules.ExtendedCellChance, rng) ? "energy_credit_ext" : "energy_credit"));
        SetCellChargePercent(cell, rng.Next(rules.ChargePercentMin, rules.ChargePercentMax + 1));
        return cell;
    }

    private static int RollWireRunLength(int max, Random rng)
    {
        int capped = Math.Clamp(max, 0, FeedRunWeights.Length - 1);
        int total = 0;
        for (int i = 0; i <= capped; i++) total += FeedRunWeights[i];
        int roll = rng.Next(total);
        for (int i = 0; i <= capped; i++)
        {
            if (roll < FeedRunWeights[i]) return i;
            roll -= FeedRunWeights[i];
        }
        return capped;
    }

    private static IGameItem RunTail(IGameItem start, List<IGameItem> run) => run.Count > 0 ? run[^1] : start;

    private static List<IGameItem> CollectDevices(List<GuardGroup> guards)
    {
        var list = new List<IGameItem>(guards.Count);
        for (int i = 0; i < guards.Count; i++) list.Add(guards[i].Device);
        return list;
    }

    private static List<IGameItem> CollectNetworks(List<GuardGroup> guards, GuardGroup except = null)
    {
        var list = new List<IGameItem>();
        for (int i = 0; i < guards.Count; i++)
            if (!ReferenceEquals(guards[i], except))
                list.AddRange(guards[i].Network);
        return list;
    }

    private static List<IGameItem> BuildWireRun(RuinedMachineTrays trays, SlotGrid grid, IGameItem start, int length,
        HashSet<(int X, int Y)> reserved, List<IGameItem> avoid, IItemFactory factory, Random rng)
    {
        var run = new List<IGameItem>();
        var current = start;
        for (int i = 0; i < length; i++)
        {
            var wire = factory.Create(StockItem.Item("rm_wire_set"));
            if (!RuinedMachinePlacement.TryPlaceAdjacent(trays, grid, wire, current, reserved, avoid, rng))
            {
                wire.Destroy();
                break;
            }
            run.Add(wire);
            current = wire;
        }
        return run;
    }

    private static void GiveOwnFeed(RuinedMachineTrays trays, SlotGrid grid, GuardGroup guard, RuinedMachineLayoutParams rules,
        HashSet<(int X, int Y)> reserved, IItemFactory factory, Random rng)
    {
        guard.OnBus = false;
        guard.DoubleFeed = false;
        guard.FeedRun.Clear();
        guard.FeedRun.AddRange(BuildWireRun(trays, grid, guard.Device, RollWireRunLength(rules.FeedMax, rng), reserved, null, factory, rng));
        guard.Network.AddRange(guard.FeedRun);
    }

    private static void PlacePowerBus(RuinedMachineTrays trays, SlotGrid grid, List<GuardGroup> guards, List<IGameItem> hub,
        RuinedMachineLayoutParams rules, HashSet<(int X, int Y)> reserved, IItemFactory factory, Random rng)
    {
        var avoidNeck = new List<IGameItem>();
        for (int i = 0; i < guards.Count; i++)
        {
            avoidNeck.Add(guards[i].Device);
            avoidNeck.AddRange(guards[i].Trunk);
        }
        var avoidBranch = new List<IGameItem>(avoidNeck);
        avoidBranch.AddRange(hub);
        var neck = factory.Create(StockItem.Item("rm_wire_set"));
        if (!RuinedMachinePlacement.TryPlaceAdjacent(trays, grid, neck, hub[rng.Next(hub.Count)], reserved, avoidNeck, rng))
        {
            neck.Destroy();
            return;
        }
        var busItems = new List<IGameItem> { neck };
        if (Roll(50, rng))
            busItems.AddRange(BuildWireRun(trays, grid, neck, 1, reserved, avoidBranch, factory, rng));
        var start = busItems[^1];
        int cellCount = 2 + rng.Next(2);
        for (int i = 0; i < cellCount; i++)
        {
            var spur = BuildWireRun(trays, grid, start, rng.Next(2), reserved, avoidBranch, factory, rng);
            busItems.AddRange(spur);
            var cell = SpawnPowerCell(factory, rules, rng);
            if (RuinedMachinePlacement.TryPlaceAdjacent(trays, grid, cell, RunTail(start, spur), reserved, avoidBranch, rng))
            {
                busItems.Add(cell);
                for (int g = 0; g < guards.Count; g++)
                    guards[g].Battery ??= cell;
            }
            else cell.Destroy();
        }
        for (int g = 0; g < guards.Count; g++) guards[g].Network.AddRange(busItems);
    }

    private static void PlaceDoubleFeed(RuinedMachineTrays trays, SlotGrid grid, GuardGroup guard, RuinedMachineLayoutParams rules,
        List<IGameItem> others, HashSet<(int X, int Y)> reserved, IItemFactory factory, Random rng)
    {
        var avoid = new List<IGameItem>(others) { guard.Device };
        avoid.AddRange(guard.Trunk);
        var start = RunTail(guard.Device, guard.FeedRun);
        int placedCount = 0;
        for (int i = 0; i < 2; i++)
        {
            var spur = BuildWireRun(trays, grid, start, rng.Next(2), reserved, avoid, factory, rng);
            guard.Network.AddRange(spur);
            var cell = SpawnPowerCell(factory, rules, rng);
            if (RuinedMachinePlacement.TryPlaceAdjacent(trays, grid, cell, RunTail(start, spur), reserved, avoid, rng))
            {
                guard.Network.Add(cell);
                guard.Battery ??= cell;
                placedCount++;
            }
            else cell.Destroy();
        }
        guard.DoubleFeed = placedCount == 2;
    }

    private static void FeedDarkGuards(RuinedMachineTrays trays, SlotGrid grid, List<GuardGroup> guards,
        RuinedMachineLayoutParams rules, HashSet<(int X, int Y)> reserved, IItemFactory factory, Random rng)
    {
        for (int i = 0; i < guards.Count; i++)
        {
            var guard = guards[i];
            if (RuinedMachineCircuit.IsReceivingPower(trays.Slots, grid, guard.Device)) continue;
            if (guard.OnBus)
            {
                var busWires = new List<IGameItem>();
                for (int k = guard.Network.Count - 1; k >= 0; k--)
                    if (RuinedMachineCircuit.IsPart(guard.Network[k], RuinedPartKind.Wire) && !guard.Trunk.Contains(guard.Network[k]))
                        busWires.Add(guard.Network[k]);
                var avoidNonBus = new List<IGameItem>();
                for (int g = 0; g < guards.Count; g++)
                    if (!guards[g].OnBus) avoidNonBus.AddRange(guards[g].Network);
                var busCell = RuinedMachinePlacement.PlaceCellOnAny(trays, grid, busWires, avoidNonBus, rules, reserved, () => SpawnPowerCell(factory, rules, rng), rng);
                if (busCell != null)
                {
                    for (int g = 0; g < guards.Count; g++)
                        if (guards[g].OnBus)
                        {
                            guards[g].Network.Add(busCell);
                            guards[g].Battery ??= busCell;
                        }
                    continue;
                }
            }
            var anchors = new List<IGameItem>();
            for (int k = guard.FeedRun.Count - 1; k >= 0; k--) anchors.Add(guard.FeedRun[k]);
            anchors.Add(guard.Device);
            for (int k = guard.Trunk.Count - 1; k >= 0; k--) anchors.Add(guard.Trunk[k]);
            var fallbackCell = RuinedMachinePlacement.PlaceCellOnAny(trays, grid, anchors, CollectNetworks(guards, guard), rules, reserved, () => SpawnPowerCell(factory, rules, rng), rng);
            if (fallbackCell != null)
            {
                guard.Network.Add(fallbackCell);
                guard.Battery ??= fallbackCell;
                guard.DoubleFeed = false;
            }
        }
    }

    private static void PlaceReward(RuinedMachineTrays trays, SlotGrid grid, IGameItem reward, GuardGroup guard,
        List<IGameItem> avoid, HashSet<(int X, int Y)> reserved, Random rng)
    {
        if ((!Roll(75, rng) || !RuinedMachinePlacement.TryPlaceAgainstTrunk(trays, grid, reward, guard.Trunk, avoid, reserved, preferTail: false, rng)) &&
            (guard.Prize == null || !RuinedMachinePlacement.TryPlaceAdjacent(trays, grid, reward, guard.Prize, reserved, avoid, rng)))
            RuinedMachinePlacement.PlaceAtRandom(trays, grid, reward, reserved, avoid, rng);
    }

    private static void PlaceRewardModule(RuinedMachineTrays trays, SlotGrid grid, IGameItem module, GuardGroup guard,
        List<IGameItem> avoid, HashSet<(int X, int Y)> reserved, Random rng)
    {
        PlaceReward(trays, grid, module, guard, avoid, reserved, rng);
        if (trays.Slots.ContainsItem(module) && Roll(75, rng) && module.TryGet<IModuleFastening>(out var fastening))
            fastening.Stuck = true;
    }
}
