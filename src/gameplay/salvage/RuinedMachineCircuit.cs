using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;

namespace ProbablyOverhaul.Salvage;

/// <summary>Pure graph, power-flow, pinning, wire-latching, and tamper detonation rules over a Ruined Machine sub-grid.</summary>
public static class RuinedMachineCircuit
{
    private static readonly (int Dx, int Dy, int Bit, int Opposite)[] Directions =
    {
        (0, -1, RuinedWireBits.Up, RuinedWireBits.Down),
        (0, 1, RuinedWireBits.Down, RuinedWireBits.Up),
        (-1, 0, RuinedWireBits.Left, RuinedWireBits.Right),
        (1, 0, RuinedWireBits.Right, RuinedWireBits.Left)
    };

    public static bool IsRemoved(IGameItem item) =>
        item != null && item.TryGet<IPuzzleGridComponent>(out var part) && part.IsRemoved;

    public static bool IsPart(IGameItem item, RuinedPartKind kind) =>
        item != null && item.TryGet<IPuzzleGridComponent>(out var part) && part.Kind == kind;

    public static bool IsInstalledScrew(IGameItem item) =>
        item != null && item.Lifecycle == ItemLifecycle.Alive &&
        item.TryGet<IPuzzleGridComponent>(out var part) && part.Kind == RuinedPartKind.Screw && !part.IsRemoved;

    public static bool IsLockedSwiper(IGameItem item) =>
        item != null && item.Lifecycle == ItemLifecycle.Alive &&
        item.TryGet<IPuzzleCardSwiper>(out var swiper) && swiper.IsLocked;

    public static bool IsWireLinkable(IGameItem item)
    {
        if (item == null || item.Lifecycle != ItemLifecycle.Alive) return false;
        if (item.TryGet<IPuzzleGridComponent>(out var part))
            return !part.IsRemoved && part.Kind != RuinedPartKind.ReinforcedPanel;
        return true;
    }

    public static bool IsPowerCell(IGameItem item) =>
        item != null && item.Lifecycle == ItemLifecycle.Alive && item.TryGet<IItemPower>(out _);

    public static bool IsLivePowerCell(IGameItem item) =>
        item != null && item.Lifecycle == ItemLifecycle.Alive &&
        item.TryGet<IItemPower>(out var power) && power.CanSupply(1);

    /// <summary>Returns true when both items belong to the same non-null possession index.</summary>
    public static bool SharesOwnership(IGameItem first, IGameItem second) =>
        first != null && second != null &&
        first.Components.Possession is { } holder && holder.Contains(second);

    /// <summary>Returns true when <paramref name="candidate"/> equals <paramref name="container"/> or is nested inside it.</summary>
    public static bool IsInside(IGameItem candidate, IGameItem container)
    {
        if (candidate == null || container == null) return false;
        if (ReferenceEquals(candidate, container)) return true;
        var current = candidate;
        for (int depth = 0; depth < 64 && current != null; depth++)
        {
            if (current.ImmediateHolder() is not ItemComponent ownerComponent) return false;
            var parent = ownerComponent.Owner;
            if (ReferenceEquals(parent, container)) return true;
            current = parent;
        }
        return false;
    }

    /// <summary>Notifies all anti-tamper hazards on <paramref name="grid"/> whose armed visual state has changed.</summary>
    public static void RefreshHazards(SlotStorage storage, SlotGrid grid)
    {
        if (storage == null) return;
        foreach (var placement in storage.Contents)
        {
            if (!grid.ContainsIndex(placement.OriginIndex)) continue;
            if (placement.Item is { Lifecycle: ItemLifecycle.Alive } item &&
                item.TryGet<IPuzzleHazard>(out var hazard) && hazard is RuinedAntiTamper antiTamper)
                antiTamper.RefreshVisual();
        }
    }

    public static bool TryFindHost(IGameItem item, out RuinedMachineState machine, out SlotGrid grid, out RuinedMachineSection section)
    {
        machine = null;
        grid = default;
        section = RuinedMachineSection.External;
        if (item?.ImmediateHolder() is not RuinedMachineTrays trays || trays.State == null) return false;
        if (!trays.Slots.TryGetPlacement(item, out var placement)) return false;
        if (!trays.TryGetSection(placement.OriginIndex, out section, out grid)) return false;
        machine = trays.State;
        return true;
    }

    public static List<(int X, int Y)> OccupiedCells(SlotGrid grid, SlotPlacement placement, IGameItem item)
    {
        var cells = new List<(int X, int Y)>();
        int offset = placement.OriginIndex - grid.Start;
        int originX = offset % grid.Width;
        int originY = offset / grid.Width;
        var shape = item.Shape.Grid;
        int rotation = item.Shape.Rotation;
        int width = shape.GetWidth(rotation);
        int height = shape.GetHeight(rotation);
        for (int dy = 0; dy < height; dy++)
            for (int dx = 0; dx < width; dx++)
                if (shape.Contains(dx, dy, rotation))
                    cells.Add((originX + dx, originY + dy));
        return cells;
    }

    public static Dictionary<(int X, int Y), IGameItem> BuildCellMap(SlotStorage storage, SlotGrid grid)
    {
        var map = new Dictionary<(int X, int Y), IGameItem>();
        foreach (var placement in storage.Contents)
        {
            if (!grid.ContainsIndex(placement.OriginIndex)) continue;
            var item = placement.Item;
            if (item == null || item.Lifecycle != ItemLifecycle.Alive) continue;
            foreach (var cell in OccupiedCells(grid, placement, item))
                map[cell] = item;
        }
        return map;
    }

    public static List<IGameItem> GetAdjacentItems(SlotStorage storage, SlotGrid grid, IGameItem target,
        Dictionary<(int X, int Y), IGameItem> cellMap = null)
    {
        var result = new List<IGameItem>();
        if (target == null || !storage.TryGetPlacement(target, out var placement) || !grid.ContainsIndex(placement.OriginIndex))
            return result;
        cellMap ??= BuildCellMap(storage, grid);
        var seen = new HashSet<IGameItem> { target };
        foreach (var (x, y) in OccupiedCells(grid, placement, target))
        {
            for (int i = 0; i < Directions.Length; i++)
            {
                var (dx, dy, _, _) = Directions[i];
                if (cellMap.TryGetValue((x + dx, y + dy), out var neighbor) && seen.Add(neighbor))
                    result.Add(neighbor);
            }
        }
        return result;
    }

    /// <summary>BFS traversal across orthogonally adjacent items, propagating transitively only through wire nodes.</summary>
    public static HashSet<IGameItem> GetConnectedComponents(SlotStorage storage, SlotGrid grid, IGameItem start)
    {
        var visited = new HashSet<IGameItem>();
        if (start == null || !storage.TryGetPlacement(start, out var placement) || !grid.ContainsIndex(placement.OriginIndex))
            return visited;
        var cellMap = BuildCellMap(storage, grid);
        var queue = new Queue<IGameItem>();
        visited.Add(start);
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!ReferenceEquals(current, start) && !IsPart(current, RuinedPartKind.Wire))
                continue;
            foreach (var neighbor in GetAdjacentItems(storage, grid, current, cellMap))
            {
                if (neighbor.Lifecycle == ItemLifecycle.Alive && !IsRemoved(neighbor) && visited.Add(neighbor))
                    queue.Enqueue(neighbor);
            }
        }
        visited.Remove(start);
        return visited;
    }

    /// <summary>Returns the connected cluster of wire tiles containing <paramref name="start"/> (used by the wire spooler).</summary>
    public static List<IGameItem> GetWireRun(SlotStorage storage, SlotGrid grid, IGameItem start)
    {
        var run = new List<IGameItem>();
        if (start == null || start.Lifecycle != ItemLifecycle.Alive || !IsPart(start, RuinedPartKind.Wire))
            return run;
        if (!storage.TryGetPlacement(start, out var placement) || !grid.ContainsIndex(placement.OriginIndex))
            return run;
        var cellMap = BuildCellMap(storage, grid);
        var seen = new HashSet<IGameItem> { start };
        run.Add(start);
        for (int i = 0; i < run.Count; i++)
        {
            foreach (var neighbor in GetAdjacentItems(storage, grid, run[i], cellMap))
            {
                if (IsPart(neighbor, RuinedPartKind.Wire) && !IsRemoved(neighbor) && seen.Add(neighbor))
                    run.Add(neighbor);
            }
        }
        return run;
    }

    public static bool IsReceivingPower(SlotStorage storage, SlotGrid grid, IGameItem item)
    {
        foreach (var connected in GetConnectedComponents(storage, grid, item))
            if (IsLivePowerCell(connected))
                return true;
        return false;
    }

    public static int CountPowerSources(SlotStorage storage, SlotGrid grid, IGameItem item)
    {
        int count = 0;
        foreach (var connected in GetConnectedComponents(storage, grid, item))
            if (IsLivePowerCell(connected))
                count++;
        return count;
    }

    public static bool IsAntiTamperArmed(SlotStorage storage, SlotGrid grid, IGameItem device)
    {
        if (device == null || device.Lifecycle != ItemLifecycle.Alive) return false;
        if (!storage.TryGetPlacement(device, out var placement) || !grid.ContainsIndex(placement.OriginIndex)) return false;
        if (!device.TryGet<IPuzzleHazard>(out var hazard) || hazard.IsDisarmed) return false;
        return IsReceivingPower(storage, grid, device);
    }

    public static bool IsClampEngaged(SlotStorage storage, SlotGrid grid, IGameItem clamp)
    {
        if (clamp == null || clamp.Lifecycle != ItemLifecycle.Alive) return false;
        if (!clamp.TryGet<IPuzzleGridComponent>(out var part) || part.IsRemoved) return false;
        if (clamp.TryGet<IPuzzleHazard>(out var hazard) && hazard.IsDisarmed) return false;
        if (part.Kind == RuinedPartKind.Clamp)
            return IsReceivingPower(storage, grid, clamp);
        if (part.Kind == RuinedPartKind.ReverseClamp)
            return !IsReceivingPower(storage, grid, clamp);
        return false;
    }

    /// <summary>Disarms every hazard reachable from <paramref name="source"/> on its circuit.</summary>
    public static int SendDisarmSignal(SlotStorage storage, SlotGrid grid, IGameItem source)
    {
        int count = 0;
        foreach (var connected in GetConnectedComponents(storage, grid, source))
        {
            if (connected.TryGet<IPuzzleHazard>(out var hazard) && !hazard.IsDisarmed)
            {
                hazard.Disarm();
                count++;
            }
        }
        return count;
    }

    /// <summary>Returns true when an installed screw or locked card swiper orthogonally touches <paramref name="item"/>.</summary>
    public static bool IsFrozenInPlace(SlotStorage storage, SlotGrid grid, IGameItem item, out bool byScrew, out bool bySwiper)
    {
        byScrew = false;
        bySwiper = false;
        foreach (var neighbor in GetAdjacentItems(storage, grid, item))
        {
            if (IsInstalledScrew(neighbor)) byScrew = true;
            else if (IsLockedSwiper(neighbor)) bySwiper = true;
        }
        return byScrew || bySwiper;
    }

    public static bool IsFrozenInPlace(SlotStorage storage, SlotGrid grid, IGameItem item) =>
        IsFrozenInPlace(storage, grid, item, out _, out _);

    /// <summary>Returns true when <paramref name="item"/> is frozen or held by an orthogonally adjacent engaged clamp.</summary>
    public static bool IsPinnedInPlace(SlotStorage storage, SlotGrid grid, IGameItem item)
    {
        foreach (var neighbor in GetAdjacentItems(storage, grid, item))
        {
            if (IsInstalledScrew(neighbor) || IsLockedSwiper(neighbor) || IsClampEngaged(storage, grid, neighbor))
                return true;
        }
        return false;
    }

    public static List<IGameItem> GetTriggeredAntiTampers(SlotStorage storage, SlotGrid grid, IGameItem component)
    {
        var triggered = new List<IGameItem>();
        foreach (var connected in GetConnectedComponents(storage, grid, component))
            if (IsAntiTamperArmed(storage, grid, connected))
                triggered.Add(connected);
        return triggered;
    }

    /// <summary>Re-evaluates each candidate hazard against the current grid state and destroys every live connected non-reinforced, non-removed item.</summary>
    public static bool FireAntiTampers(RuinedMachineState machine, SlotStorage storage, SlotGrid grid, IReadOnlyList<IGameItem> devices)
    {
        if (machine == null || machine.IsResolvingTamper || devices == null || devices.Count == 0)
            return false;
        var doomed = new HashSet<IGameItem>();
        for (int i = 0; i < devices.Count; i++)
        {
            var device = devices[i];
            if (!IsAntiTamperArmed(storage, grid, device))
                continue;
            foreach (var connected in GetConnectedComponents(storage, grid, device))
            {
                if (!IsPart(connected, RuinedPartKind.ReinforcedPanel) && !IsRemoved(connected))
                    doomed.Add(connected);
            }
            doomed.Add(device);
        }
        if (doomed.Count == 0) return false;
        machine.RunWithoutTamper(() =>
        {
            foreach (var item in doomed)
                if (item.Lifecycle == ItemLifecycle.Alive)
                    item.Destroy();
        });
        return true;
    }

    public static bool TryTamper(RuinedMachineState machine, SlotStorage storage, SlotGrid grid, IGameItem component)
    {
        var triggered = GetTriggeredAntiTampers(storage, grid, component);
        return FireAntiTampers(machine, storage, grid, triggered);
    }

    /// <summary>Permanently latches orthogonal wire link bits for every live wire against linkable neighbors on the grid.</summary>
    public static void LatchAllWireLinks(SlotStorage storage, SlotGrid grid)
    {
        var cellMap = BuildCellMap(storage, grid);
        foreach (var placement in storage.Contents)
        {
            if (!grid.ContainsIndex(placement.OriginIndex)) continue;
            var item = placement.Item;
            if (!IsPart(item, RuinedPartKind.Wire) || !IsWireLinkable(item)) continue;
            var wirePart = item.Get<IPuzzleGridComponent>();
            int mask = 0;
            foreach (var (x, y) in OccupiedCells(grid, placement, item))
            {
                for (int i = 0; i < Directions.Length; i++)
                {
                    var (dx, dy, bit, _) = Directions[i];
                    if (cellMap.TryGetValue((x + dx, y + dy), out var neighbor) &&
                        !ReferenceEquals(neighbor, item) && IsWireLinkable(neighbor))
                        mask |= bit;
                }
            }
            if (mask != 0) wirePart.LatchWireLinks(mask);
        }
    }

    public static void LatchWireLinksFor(SlotStorage storage, SlotGrid grid, IGameItem placed)
    {
        if (!IsWireLinkable(placed) || !storage.TryGetPlacement(placed, out var placement) || !grid.ContainsIndex(placement.OriginIndex))
            return;
        var cellMap = BuildCellMap(storage, grid);
        bool placedIsWire = placed.TryGet<IPuzzleGridComponent>(out var placedPart) && placedPart.Kind == RuinedPartKind.Wire;
        int placedMask = 0;
        foreach (var (x, y) in OccupiedCells(grid, placement, placed))
        {
            for (int i = 0; i < Directions.Length; i++)
            {
                var (dx, dy, bit, opposite) = Directions[i];
                if (!cellMap.TryGetValue((x + dx, y + dy), out var neighbor) ||
                    ReferenceEquals(neighbor, placed) || !IsWireLinkable(neighbor))
                    continue;
                if (placedIsWire) placedMask |= bit;
                if (neighbor.TryGet<IPuzzleGridComponent>(out var neighborPart) && neighborPart.Kind == RuinedPartKind.Wire)
                    neighborPart.LatchWireLinks(opposite);
            }
        }
        if (placedIsWire && placedMask != 0) placedPart.LatchWireLinks(placedMask);
    }

    public static string SelectWireSprite(int links) => links switch
    {
        RuinedWireBits.Up => "rm_wire_vertical_upper",
        RuinedWireBits.Down => "rm_wire_vertical_lower",
        RuinedWireBits.Up | RuinedWireBits.Down => "rm_wire_vertical",
        RuinedWireBits.Left => "rm_wire_horizontal_left",
        RuinedWireBits.Right => "rm_wire_horizontal_right",
        RuinedWireBits.Left | RuinedWireBits.Right => "rm_wire_horizontal",
        RuinedWireBits.Left | RuinedWireBits.Up => "rm_wire_left_upper",
        RuinedWireBits.Right | RuinedWireBits.Up => "rm_wire_right_upper",
        RuinedWireBits.Left | RuinedWireBits.Down => "rm_wire_left_lower",
        RuinedWireBits.Right | RuinedWireBits.Down => "rm_wire_right_lower",
        RuinedWireBits.Up | RuinedWireBits.Down | RuinedWireBits.Left => "rm_wire_vertical",
        RuinedWireBits.Up | RuinedWireBits.Down | RuinedWireBits.Right => "rm_wire_vertical",
        RuinedWireBits.Up | RuinedWireBits.Down | RuinedWireBits.Left | RuinedWireBits.Right => "rm_wire_vertical",
        _ => (links & (RuinedWireBits.Up | RuinedWireBits.Down)) != 0 && (links & (RuinedWireBits.Left | RuinedWireBits.Right)) == 0
            ? "rm_wire_vertical"
            : "rm_wire_horizontal"
    };
}
