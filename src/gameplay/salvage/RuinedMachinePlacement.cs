using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Salvage;

/// <summary>Grid placement, adjacency search, and constraint-checking helpers shared by RuinedMachineGenerator.</summary>
internal static class RuinedMachinePlacement
{
    internal static IGameItem PlaceCellOnAny(RuinedMachineTrays trays, SlotGrid grid, List<IGameItem> anchors,
        List<IGameItem> avoid, RuinedMachineLayoutParams rules, HashSet<(int X, int Y)> reserved,
        Func<IGameItem> spawnCell, Random rng)
    {
        if (anchors.Count == 0) return null;
        var cell = spawnCell();
        for (int i = 0; i < anchors.Count; i++)
            if (TryPlaceAdjacent(trays, grid, cell, anchors[i], reserved, avoid, rng))
                return cell;
        cell.Destroy();
        return null;
    }

    internal static bool TryPlaceAgainstTrunk(RuinedMachineTrays trays, SlotGrid grid, IGameItem item, List<IGameItem> trunk,
        List<IGameItem> avoid, HashSet<(int X, int Y)> reserved, bool preferTail, Random rng)
    {
        var pool = new List<IGameItem>(trunk);
        if (preferTail && pool.Count > 0)
        {
            var tail = pool[^1];
            if (TryPlaceAdjacent(trays, grid, item, tail, reserved, avoid, rng)) return true;
            pool.RemoveAt(pool.Count - 1);
        }
        while (pool.Count > 0)
        {
            int idx = rng.Next(pool.Count);
            var target = pool[idx];
            pool.RemoveAt(idx);
            if (TryPlaceAdjacent(trays, grid, item, target, reserved, avoid, rng)) return true;
        }
        return false;
    }

    internal static void PlaceAtRandom(RuinedMachineTrays trays, SlotGrid grid, IGameItem item,
        HashSet<(int X, int Y)> reserved, List<IGameItem> avoid, Random rng, bool latchWires = true)
    {
        var rotations = GetRotations(item, rng);
        for (int attempt = 0; attempt < 40; attempt++)
        {
            int rot = rotations[rng.Next(rotations.Count)];
            int maxX = grid.Width - item.Shape.Grid.GetWidth(rot);
            int maxY = grid.Height - item.Shape.Grid.GetHeight(rot);
            if (maxX < 0 || maxY < 0) continue;
            int x = rng.Next(maxX + 1);
            int y = rng.Next(maxY + 1);
            if (CanPlaceWithConstraints(trays, grid, item, x, y, rot, reserved, avoid) &&
                trays.TryInsertInternal(item, grid, x, y, rot, latchWires))
                return;
        }
        bool placed = (avoid != null && avoid.Count > 0 && TryPlacePacked(trays, grid, item, reserved, rng, latchWires, avoid)) ||
                      TryPlacePacked(trays, grid, item, reserved, rng, latchWires, FilterRequiredAvoid(avoid));
        if (!placed && item.Lifecycle == ItemLifecycle.Alive)
            item.Destroy();
    }

    internal static bool TryPlacePacked(RuinedMachineTrays trays, SlotGrid grid, IGameItem item,
        HashSet<(int X, int Y)> reserved, Random rng, bool latchWires = true, List<IGameItem> avoid = null)
    {
        var rotations = GetRotations(item, rng);
        for (int r = 0; r < rotations.Count; r++)
        {
            int rot = rotations[r];
            int maxX = grid.Width - item.Shape.Grid.GetWidth(rot);
            int maxY = grid.Height - item.Shape.Grid.GetHeight(rot);
            for (int y = 0; y <= maxY; y++)
                for (int x = 0; x <= maxX; x++)
                    if (CanPlaceWithConstraints(trays, grid, item, x, y, rot, reserved, avoid) &&
                        trays.TryInsertInternal(item, grid, x, y, rot, latchWires))
                        return true;
        }
        return false;
    }

    internal static bool TryPlaceAdjacent(RuinedMachineTrays trays, SlotGrid grid, IGameItem item, IGameItem target,
        HashSet<(int X, int Y)> reserved, List<IGameItem> avoid, Random rng)
    {
        if (target == null || !trays.Slots.TryGetPlacement(target, out var placement) || !grid.ContainsIndex(placement.OriginIndex))
            return false;
        var freeAdj = new List<(int X, int Y)>();
        var seen = new HashSet<(int X, int Y)>();
        int[] dx = { 1, -1, 0, 0 };
        int[] dy = { 0, 0, 1, -1 };
        foreach (var (cx, cy) in RuinedMachineCircuit.OccupiedCells(grid, placement, target))
        {
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + dx[d], ny = cy + dy[d];
                if (nx >= 0 && ny >= 0 && nx < grid.Width && ny < grid.Height &&
                    seen.Add((nx, ny)) && !trays.IsCellOccupiedOrSealed(grid, nx, ny))
                    freeAdj.Add((nx, ny));
            }
        }
        var rotations = GetRotations(item, rng);
        while (freeAdj.Count > 0)
        {
            int pick = rng.Next(freeAdj.Count);
            var (fx, fy) = freeAdj[pick];
            freeAdj.RemoveAt(pick);
            for (int r = 0; r < rotations.Count; r++)
            {
                int rot = rotations[r];
                var shape = item.Shape.Grid;
                int w = shape.GetWidth(rot), h = shape.GetHeight(rot);
                for (int sy = 0; sy < h; sy++)
                    for (int sx = 0; sx < w; sx++)
                        if (shape.Contains(sx, sy, rot))
                        {
                            int ox = fx - sx, oy = fy - sy;
                            if (CanPlaceWithConstraints(trays, grid, item, ox, oy, rot, reserved, avoid) &&
                                trays.TryInsertInternal(item, grid, ox, oy, rot))
                                return true;
                        }
            }
        }
        return false;
    }

    internal static bool CanPlaceWithConstraints(RuinedMachineTrays trays, SlotGrid grid, IGameItem item, int x, int y,
        int rot, HashSet<(int X, int Y)> reserved, List<IGameItem> avoid)
    {
        var shape = item.Shape.Grid;
        int w = shape.GetWidth(rot), h = shape.GetHeight(rot);
        if (x < 0 || y < 0 || x + w > grid.Width || y + h > grid.Height) return false;
        HashSet<(int X, int Y)> avoidCells = null;
        if (avoid != null && avoid.Count > 0)
        {
            avoidCells = new HashSet<(int X, int Y)>();
            for (int i = 0; i < avoid.Count; i++)
            {
                var other = avoid[i];
                if (other == null || other.Lifecycle != ItemLifecycle.Alive) continue;
                if (!trays.Slots.TryGetPlacement(other, out var p) || !grid.ContainsIndex(p.OriginIndex)) continue;
                foreach (var c in RuinedMachineCircuit.OccupiedCells(grid, p, other))
                    avoidCells.Add(c);
            }
        }
        for (int sy = 0; sy < h; sy++)
        {
            for (int sx = 0; sx < w; sx++)
            {
                if (!shape.Contains(sx, sy, rot)) continue;
                int gx = x + sx, gy = y + sy;
                if (reserved != null && reserved.Contains((gx, gy))) return false;
                if (trays.IsCellOccupiedOrSealed(grid, gx, gy)) return false;
                if (avoidCells != null && (avoidCells.Contains((gx - 1, gy)) || avoidCells.Contains((gx + 1, gy)) ||
                                           avoidCells.Contains((gx, gy - 1)) || avoidCells.Contains((gx, gy + 1))))
                    return false;
            }
        }
        return true;
    }

    private static List<IGameItem> FilterRequiredAvoid(List<IGameItem> avoid)
    {
        if (avoid == null || avoid.Count == 0) return null;
        List<IGameItem> swipers = null;
        for (int i = 0; i < avoid.Count; i++)
            if (RuinedMachineCircuit.IsPart(avoid[i], RuinedPartKind.CardSwiper))
                (swipers ??= new List<IGameItem>()).Add(avoid[i]);
        return swipers;
    }

    private static List<int> GetRotations(IGameItem item, Random rng)
    {
        var shape = item.Shape.Grid;
        if (shape.Width == 1 && shape.Height == 1) return new List<int> { 0 };
        var rest = new List<int> { 1, 2, 3 };
        var list = new List<int>(4) { 0 };
        while (rest.Count > 0)
        {
            int idx = rng.Next(rest.Count);
            list.Add(rest[idx]);
            rest.RemoveAt(idx);
        }
        return list;
    }
}
