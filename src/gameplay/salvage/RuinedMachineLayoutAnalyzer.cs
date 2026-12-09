using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Salvage;

/// <summary>Offline solvability and constraint checker mirroring upstream RuinedMachineLayoutAnalysis.</summary>
public static class RuinedMachineLayoutAnalyzer
{
    public enum PartKind
    {
        Screw,
        AccessPanel,
        CachePanel,
        Swiper,
        Wire,
        Plating,
        Device,
        Cell,
        Module,
        Loot,
        Unsupported
    }

    public class AnalyzedPart
    {
        public IGameItem Item { get; set; }
        public PartKind Kind { get; set; }
        public int MinX { get; set; }
        public int MinY { get; set; }
        public List<(int X, int Y)> Cells { get; } = new();
        public HashSet<int> Adjacent { get; } = new();
        public string Where() => $"[{MinX + 1},{MinY + 1}]";
    }

    public class AnalysisReport
    {
        public int Size { get; set; }
        public bool IsInternal { get; set; }
        public bool Solvable { get; set; } = true;
        public Dictionary<string, int> Counts { get; } = new();
        public List<string> Errors { get; } = new();
        public List<string> Warnings { get; } = new();
        public List<string> Solution { get; } = new();
    }

    public const string MetricAccessPanel = "Access panel";
    public const string MetricDevices = "Anti-tamper devices";
    public const string MetricCells = "Power cells";
    public const string MetricWires = "Wires";
    public const string MetricScrews = "Screws";
    public const string MetricPlating = "Plating";
    public const string MetricModules = "Modules";
    public const string MetricLoot = "Other loot";
    public const string MetricCache = "Cache panel";
    public const string MetricSwiper = "Card swiper";
    public const string MetricSteps = "Solution steps";
    public const string MetricCellsUsed = "Cells used";

    public static string[] MetricNames(bool isInternal) => isInternal
        ? new[] { MetricDevices, MetricCells, MetricWires, MetricScrews, MetricPlating, MetricModules, MetricLoot, MetricCache, MetricSwiper, MetricSteps, MetricCellsUsed }
        : new[] { MetricAccessPanel, MetricScrews, MetricPlating, MetricModules, MetricLoot, MetricCellsUsed };

    public static List<AnalyzedPart> ReadParts(SlotStorage storage, SlotGrid grid, bool isInternal)
    {
        var parts = new List<AnalyzedPart>();
        var cellOwner = new Dictionary<(int X, int Y), int>();
        foreach (var placement in storage.Contents)
        {
            if (!grid.ContainsIndex(placement.OriginIndex)) continue;
            var item = placement.Item;
            if (item == null || item.Lifecycle != ItemLifecycle.Alive || RuinedMachineCircuit.IsRemoved(item)) continue;
            int offset = placement.OriginIndex - grid.Start;
            var part = new AnalyzedPart
            {
                Item = item,
                Kind = Classify(item, isInternal),
                MinX = offset % grid.Width,
                MinY = offset / grid.Width
            };
            foreach (var cell in RuinedMachineCircuit.OccupiedCells(grid, placement, item))
            {
                part.Cells.Add(cell);
                cellOwner[cell] = parts.Count;
            }
            parts.Add(part);
        }
        int[] dx = { 1, -1, 0, 0 };
        int[] dy = { 0, 0, 1, -1 };
        for (int i = 0; i < parts.Count; i++)
        {
            foreach (var (x, y) in parts[i].Cells)
                for (int d = 0; d < 4; d++)
                    if (cellOwner.TryGetValue((x + dx[d], y + dy[d]), out int other) && other != i)
                        parts[i].Adjacent.Add(other);
        }
        return parts;
    }

    public static AnalysisReport Analyze(SlotStorage storage, SlotGrid grid, int size, bool isInternal)
    {
        var report = new AnalysisReport { Size = size, IsInternal = isInternal };
        foreach (var metric in MetricNames(isInternal)) report.Counts[metric] = 0;
        var parts = ReadParts(storage, grid, isInternal);
        var rules = RuinedMachineLayoutParams.ForSize(size);
        var devices = new List<int>();
        var cachePanels = new List<int>();
        var swipers = new List<int>();
        int cellsUsed = 0;

        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            cellsUsed += part.Cells.Count;
            switch (part.Kind)
            {
                case PartKind.Screw: Increment(report, MetricScrews); break;
                case PartKind.AccessPanel: Increment(report, MetricAccessPanel); break;
                case PartKind.CachePanel: Increment(report, MetricCache); cachePanels.Add(i); break;
                case PartKind.Swiper: Increment(report, MetricSwiper); swipers.Add(i); break;
                case PartKind.Wire: Increment(report, MetricWires); break;
                case PartKind.Plating: Increment(report, MetricPlating); break;
                case PartKind.Device: Increment(report, MetricDevices); devices.Add(i); break;
                case PartKind.Cell: Increment(report, MetricCells); break;
                case PartKind.Module: Increment(report, MetricModules); break;
                case PartKind.Loot: Increment(report, MetricLoot); break;
            }
        }
        report.Counts[MetricCellsUsed] = cellsUsed;
        if (isInternal)
        {
            Solve(parts, devices, report);
            report.Counts[MetricSteps] = report.Solution.Count;
            CheckInternal(parts, devices, cachePanels, swipers, rules, report);
        }
        else
        {
            CheckExternal(grid, parts, report);
        }
        return report;
    }

    private static PartKind Classify(IGameItem item, bool isInternal)
    {
        if (item.TryGet<IPuzzleGridComponent>(out var part))
        {
            return part.Kind switch
            {
                RuinedPartKind.Screw => PartKind.Screw,
                RuinedPartKind.AccessPanel => isInternal ? PartKind.CachePanel : PartKind.AccessPanel,
                RuinedPartKind.CardSwiper => PartKind.Swiper,
                RuinedPartKind.Wire => PartKind.Wire,
                RuinedPartKind.StructuralPanel => PartKind.Plating,
                RuinedPartKind.AntiTamper => PartKind.Device,
                _ => PartKind.Unsupported
            };
        }
        if (RuinedMachineCircuit.IsPowerCell(item)) return PartKind.Cell;
        if (item.TryGet<Machines.IMachineModule>(out _)) return PartKind.Module;
        return PartKind.Loot;
    }

    private static HashSet<int> Circuit(List<AnalyzedPart> parts, int start, bool[] removed)
    {
        var visited = new HashSet<int> { start };
        var queue = new Queue<int>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            int cur = queue.Dequeue();
            if (cur != start && parts[cur].Kind != PartKind.Wire) continue;
            foreach (int adj in parts[cur].Adjacent)
                if (!removed[adj] && visited.Add(adj))
                    queue.Enqueue(adj);
        }
        visited.Remove(start);
        return visited;
    }

    private static bool IsArmed(List<AnalyzedPart> parts, int device, bool[] removed)
    {
        if (removed[device]) return false;
        foreach (int other in Circuit(parts, device, removed))
            if (parts[other].Kind == PartKind.Cell)
                return true;
        return false;
    }

    private static List<int> ArmedDevicesOn(List<AnalyzedPart> parts, List<int> devices, int index, bool[] removed)
    {
        var list = new List<int>();
        foreach (int device in devices)
            if (device != index && IsArmed(parts, device, removed) && Circuit(parts, device, removed).Contains(index))
                list.Add(device);
        return list;
    }

    private static bool TryRemove(List<AnalyzedPart> parts, List<int> devices, int index, bool[] removed)
    {
        var armed = ArmedDevicesOn(parts, devices, index, removed);
        removed[index] = true;
        foreach (int device in armed)
        {
            if (IsArmed(parts, device, removed))
            {
                removed[index] = false;
                return false;
            }
        }
        return true;
    }

    private static bool IsPinned(List<AnalyzedPart> parts, int index, bool[] removed)
    {
        foreach (int adj in parts[index].Adjacent)
            if (!removed[adj] && (parts[adj].Kind == PartKind.Screw || parts[adj].Kind == PartKind.Swiper))
                return true;
        return false;
    }

    private static void Solve(List<AnalyzedPart> parts, List<int> devices, AnalysisReport report)
    {
        var removed = new bool[parts.Count];
        int budget = parts.Count * 2 + 8;
        while (budget-- > 0)
        {
            bool anyArmed = false;
            foreach (int d in devices) anyArmed |= IsArmed(parts, d, removed);
            if (!anyArmed) break;
            bool progressed = false;
            for (int i = 0; i < parts.Count && !progressed; i++)
            {
                if (!removed[i] && parts[i].Kind == PartKind.Cell && !IsPinned(parts, i, removed) &&
                    ArmedDevicesOn(parts, devices, i, removed).Count > 0 && TryRemove(parts, devices, i, removed))
                {
                    report.Solution.Add("Pull the cell at " + parts[i].Where());
                    progressed = true;
                }
            }
            for (int i = 0; i < parts.Count && !progressed; i++)
            {
                if (removed[i] || parts[i].Kind != PartKind.Screw) continue;
                bool holdsLiveCell = false;
                foreach (int adj in parts[i].Adjacent)
                    if (!removed[adj] && parts[adj].Kind == PartKind.Cell && ArmedDevicesOn(parts, devices, adj, removed).Count > 0)
                        holdsLiveCell = true;
                if (holdsLiveCell && ArmedDevicesOn(parts, devices, i, removed).Count == 0)
                {
                    removed[i] = true;
                    report.Solution.Add("Unscrew " + parts[i].Where());
                    progressed = true;
                }
            }
            for (int i = 0; i < parts.Count && !progressed; i++)
            {
                if (!removed[i] && parts[i].Kind == PartKind.Wire &&
                    ArmedDevicesOn(parts, devices, i, removed).Count > 0 && TryRemove(parts, devices, i, removed))
                {
                    report.Solution.Add("Cut the wire at " + parts[i].Where());
                    progressed = true;
                }
            }
            if (!progressed) break;
        }
        foreach (int device in devices)
        {
            if (!IsArmed(parts, device, removed)) continue;
            report.Solvable = false;
            int cellCount = 0;
            foreach (int other in Circuit(parts, device, removed))
                if (parts[other].Kind == PartKind.Cell) cellCount++;
            report.Errors.Add($"No clean solution: anti-tamper device at {parts[device].Where()} remains fed by {cellCount} cell(s).");
        }
    }

    private static bool Touches(List<AnalyzedPart> parts, int index, PartKind a, PartKind? b = null, PartKind? c = null)
    {
        foreach (int adj in parts[index].Adjacent)
        {
            var kind = parts[adj].Kind;
            if (kind == a || kind == b || kind == c) return true;
        }
        return false;
    }

    private static void CheckInternal(List<AnalyzedPart> parts, List<int> devices, List<int> cachePanels,
        List<int> swipers, RuinedMachineLayoutParams rules, AnalysisReport report)
    {
        var removed = new bool[parts.Count];
        if (devices.Count == 0) report.Warnings.Add("No anti-tamper device guards this internal section.");
        if (cachePanels.Count > 1) report.Errors.Add("More than one cache panel present.");
        if (swipers.Count > 1) report.Errors.Add("More than one card swiper present.");
        var seenCells = new HashSet<int>();
        bool sharedBus = false;
        foreach (int device in devices)
        {
            int cellCount = 0;
            foreach (int other in Circuit(parts, device, removed))
                if (parts[other].Kind == PartKind.Cell)
                {
                    cellCount++;
                    if (!seenCells.Add(other)) sharedBus = true;
                }
            if (cellCount == 0) report.Warnings.Add($"Device at {parts[device].Where()} has no connected cell.");
            if (cellCount >= 2 && !sharedBus && rules.DoubleFeedChance == 0)
                report.Warnings.Add($"Double feed at {parts[device].Where()} exceeds tier rules.");
        }
        if (sharedBus && rules.PowerBusChance == 0)
            report.Warnings.Add("Shared power bus exceeds tier rules.");
        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i].Kind == PartKind.Swiper && Touches(parts, i, PartKind.Cell, PartKind.Module, PartKind.Loot))
                report.Errors.Add($"Card swiper at {parts[i].Where()} pins loot or a power cell.");
            else if (parts[i].Kind == PartKind.Swiper && !Touches(parts, i, PartKind.CachePanel))
                report.Warnings.Add($"Card swiper at {parts[i].Where()} does not touch a cache panel.");
            else if (parts[i].Kind == PartKind.Screw && Touches(parts, i, PartKind.Wire, PartKind.Device))
                report.Warnings.Add($"Screw at {parts[i].Where()} touches a wire or device.");
        }
    }

    private static void CheckExternal(SlotGrid grid, List<AnalyzedPart> parts, AnalysisReport report)
    {
        var panels = new List<int>();
        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i].Kind == PartKind.AccessPanel) panels.Add(i);
            else if (parts[i].Kind is PartKind.Wire or PartKind.Device or PartKind.Cell or PartKind.Swiper)
                report.Warnings.Add($"Unexpected part at {parts[i].Where()} in external section.");
        }
        if (panels.Count == 0) { report.Errors.Add("No access panel in external section."); return; }
        if (panels.Count > 1) report.Errors.Add("More than one access panel in external section.");
        var main = parts[panels[0]];
        int expectedX = (grid.Width - main.Item.Shape.Grid.GetWidth(main.Item.Shape.Rotation)) / 2;
        int expectedY = (grid.Height - main.Item.Shape.Grid.GetHeight(main.Item.Shape.Rotation)) / 2;
        if (main.MinX != expectedX || main.MinY != expectedY)
            report.Warnings.Add($"Access panel at {main.Where()} is off center.");
    }

    private static void Increment(AnalysisReport report, string key)
    {
        if (report.Counts.TryGetValue(key, out int count)) report.Counts[key] = count + 1;
    }
}
