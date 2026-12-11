using System;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Salvage;

/// <summary>Parses handcrafted Ruined Machine layout JSON payloads, evaluates mirroring transforms, and stamps entries onto trays.</summary>
public static class RuinedMachineLayoutLoader
{
    public const string ResourceFolder = "RuinedMachineLayouts";

    public static RuinedMachineLayoutDefinition ParseJson(ResourceId id, string json, string fallbackLayoutId = null)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new ArgumentException("Layout JSON must not be empty.", nameof(json));
        var obj = JObject.Parse(json);
        string layoutId = obj.Value<string>("id");
        if (string.IsNullOrWhiteSpace(layoutId)) layoutId = fallbackLayoutId ?? id.Id;
        int size = obj.Value<int?>("size") ?? 0;
        string section = obj.Value<string>("section") ?? "internal";
        int weight = obj.Value<int?>("weight") ?? 1;
        bool enabled = obj.Value<bool?>("enabled") ?? true;
        int intro = obj.Value<int?>("intro") ?? 0;
        string note = obj.Value<string>("note") ?? "";
        var entries = new List<RuinedMachineLayoutEntry>();
        if (obj["items"] is JArray array)
        {
            for (int i = 0; i < array.Count; i++)
            {
                if (array[i] is not JObject row) continue;
                entries.Add(new RuinedMachineLayoutEntry
                {
                    Id = row.Value<string>("id") ?? "",
                    X = row.Value<int?>("x") ?? 0,
                    Y = row.Value<int?>("y") ?? 0,
                    Orientation = row.Value<int?>("o") ?? 0,
                    Flipped = row.Value<bool?>("f") ?? false,
                    Opt = row.Value<string>("opt") ?? "",
                    Shape = row.Value<string>("shape") ?? ""
                });
            }
        }
        return new RuinedMachineLayoutDefinition(id, layoutId, size, section, weight, enabled, intro, note, entries);
    }

    public static int IntroStepCount(PublishedDefinitions<RuinedMachineLayoutDefinition> layouts)
    {
        if (layouts == null) return 0;
        int max = 0;
        foreach (var layout in layouts)
            if (layout.Size == 0 && layout.Enabled && layout.Intro > max)
                max = layout.Intro;
        return max;
    }

    public static RuinedMachineLayoutDefinition FindIntro(PublishedDefinitions<RuinedMachineLayoutDefinition> layouts, int step, bool isInternal)
    {
        if (layouts == null || step <= 0) return null;
        foreach (var layout in layouts)
            if (layout.Size == 0 && layout.Enabled && layout.Intro == step && layout.IsInternal == isInternal)
                return layout;
        return null;
    }

    public static RuinedMachineLayoutDefinition PickRandom(
        PublishedDefinitions<RuinedMachineLayoutDefinition> layouts,
        int size,
        bool isInternal,
        IItemFactory factory,
        IItemRegistry registry,
        Random random = null)
    {
        if (layouts == null) return null;
        var pool = new List<RuinedMachineLayoutDefinition>();
        int totalWeight = 0;
        foreach (var layout in layouts)
        {
            if (!layout.Enabled || layout.Intro > 0 || layout.Weight <= 0) continue;
            if (layout.Size != size || layout.IsInternal != isInternal) continue;
            if (!IsBuildable(layout, factory, registry)) continue;
            pool.Add(layout);
            totalWeight += layout.Weight;
        }
        if (pool.Count == 0 || totalWeight <= 0) return null;
        int roll = (random ?? GameplayRandom.Current).Next(totalWeight);
        for (int i = 0; i < pool.Count; i++)
        {
            if (roll < pool[i].Weight) return pool[i];
            roll -= pool[i].Weight;
        }
        return pool[^1];
    }

    public static bool IsBuildable(RuinedMachineLayoutDefinition layout, IItemFactory factory, IItemRegistry registry)
    {
        if (layout == null) return false;
        if (layout.BuildCheck != 0) return layout.BuildCheck > 0;
        var trays = CreateScratch(layout.Size, factory);
        var grid = layout.IsInternal ? trays.Internal : trays.External;
        try
        {
            int skipped = Apply(trays, grid, layout, layout.Size, factory, registry, resolve: false, seal: false, mirrorX: false, mirrorY: false);
            layout.BuildCheck = skipped == 0 ? 1 : -1;
            return layout.BuildCheck > 0;
        }
        finally { trays.ClearGridInternal(grid); }
    }

    internal static RuinedMachineTrays CreateScratch(int size, IItemFactory factory)
    {
        int w = 9 + Math.Max(0, size);
        int h = 7 + Math.Max(0, size);
        var tier = new RuinedMachineTierDefinition(
            new ResourceId(ResourceId.VanillaSource, "ruined_machine_tier", "scratch"),
            size, StockItem.Item("ruined_machine_small"), w, h, 1, 0, 0f,
            ShapeGrid.SingleCell, new[] { "ruined_machine_small" }, "mech_rm_size_small", "Small");
        var scratchDef = new WorkstationDefinition(new ResourceId(ResourceId.VanillaSource, "item", "rm_scratch"),
            ShapeGrid.SingleCell, static (_, _) => { });
        return new RuinedMachineTrays(scratchDef, factory, tier);
    }

    public static string ShapeKey(IGameItem item)
    {
        var shape = item.Shape.Grid;
        var sb = new StringBuilder();
        sb.Append(shape.Width).Append('x').Append(shape.Height).Append(':');
        for (int y = 0; y < shape.Height; y++)
            for (int x = 0; x < shape.Width; x++)
                sb.Append(shape.Contains(x, y, 0) ? '1' : '0');
        return sb.ToString();
    }

    public static int Apply(
        RuinedMachineTrays trays,
        SlotGrid grid,
        RuinedMachineLayoutDefinition layout,
        int size,
        IItemFactory factory,
        IItemRegistry registry,
        bool resolve = true,
        bool seal = true,
        Action<string> onCacheLockAssigned = null,
        Random random = null)
    {
        var rng = random ?? GameplayRandom.Current;
        bool mirrorX = resolve && RuinedMachineGenerator.Roll(50, rng);
        bool mirrorY = resolve && RuinedMachineGenerator.Roll(50, rng);
        return Apply(trays, grid, layout, size, factory, registry, resolve, seal, mirrorX, mirrorY, onCacheLockAssigned, rng);
    }

    public static int Apply(
        RuinedMachineTrays trays,
        SlotGrid grid,
        RuinedMachineLayoutDefinition layout,
        int size,
        IItemFactory factory,
        IItemRegistry registry,
        bool resolve,
        bool seal,
        bool mirrorX,
        bool mirrorY,
        Action<string> onCacheLockAssigned = null,
        Random random = null)
    {
        return ApplyEntries(trays, grid, layout, size, factory, registry, resolve, seal, mirrorX, mirrorY,
            onCacheLockAssigned, random ?? GameplayRandom.Current, null);
    }

    internal static int ApplyEntries(RuinedMachineTrays trays, SlotGrid grid, RuinedMachineLayoutDefinition layout,
        int size, IItemFactory factory, IItemRegistry registry, bool resolve, bool seal, bool mirrorX, bool mirrorY,
        Action<string> onCacheLockAssigned, Random rng, Action<IGameItem, RuinedMachineLayoutEntry> placed)
    {
        int skipped = 0;
        for (int i = 0; i < layout.Items.Count; i++)
        {
            var entry = layout.Items[i];
            var item = CreateItem(entry, size, layout.IsInternal, resolve, factory, registry, rng);
            if (item == null) { skipped++; continue; }
            var (x, y, rot, flipped) = MirroredPlacement(grid, item, entry, mirrorX, mirrorY);
            if (item.Shape.Flip != null) item.Shape.Flip.Flipped = flipped;
            if (!trays.TryInsertInternal(item, grid, x, y, rot))
            {
                item.Destroy();
                skipped++;
            }
            else placed?.Invoke(item, entry);
        }
        RuinedMachineCircuit.LatchAllWireLinks(trays.Slots, grid);
        if (resolve && layout.IsInternal && onCacheLockAssigned != null)
        {
            foreach (var p in trays.Slots.Contents)
            {
                if (!grid.ContainsIndex(p.OriginIndex)) continue;
                if (!p.Item.TryGet<IPuzzleCardSwiper>(out var swiper)) continue;
                bool touchesPanel = false;
                foreach (var adj in RuinedMachineCircuit.GetAdjacentItems(trays.Slots, grid, p.Item))
                    if (RuinedMachineCircuit.IsPart(adj, RuinedPartKind.AccessPanel)) { touchesPanel = true; break; }
                if (touchesPanel)
                {
                    onCacheLockAssigned(swiper.LockId);
                    break;
                }
            }
        }
        if (seal) trays.SealEmptyCells(grid);
        return skipped;
    }

    public static (int X, int Y, int Orientation, bool Flipped) MirroredPlacement(
        SlotGrid grid, IGameItem item, RuinedMachineLayoutEntry entry, bool mirrorX, bool mirrorY)
    {
        int baseRot = (entry.Orientation % 4 + 4) % 4;
        if (!mirrorX && !mirrorY) return (entry.X, entry.Y, baseRot, entry.Flipped);
        var originalGrid = GetUnflippedGrid(item);
        var target = new HashSet<(int X, int Y)>();
        int minX = int.MaxValue, minY = int.MaxValue;
        foreach (var (cx, cy) in TransformedCells(originalGrid, entry.X, entry.Y, baseRot, entry.Flipped))
        {
            int mx = mirrorX ? grid.Width - 1 - cx : cx;
            int my = mirrorY ? grid.Height - 1 - cy : cy;
            target.Add((mx, my));
            if (mx < minX) minX = mx;
            if (my < minY) minY = my;
        }
        if (target.Count == 0) return (entry.X, entry.Y, baseRot, entry.Flipped);
        bool canFlip = item.Shape.Flip != null;
        var candidates = new List<(int Rot, bool Flip)> { (baseRot, canFlip && entry.Flipped) };
        for (int r = 0; r < 4; r++)
        {
            candidates.Add((r, false));
            if (canFlip) candidates.Add((r, true));
        }
        for (int i = 0; i < candidates.Count; i++)
        {
            var (rot, flip) = candidates[i];
            if (target.SetEquals(TransformedCells(originalGrid, minX, minY, rot, flip)))
                return (minX, minY, rot, flip);
        }
        return (entry.X, entry.Y, baseRot, entry.Flipped);
    }

    private static IGameItem CreateItem(RuinedMachineLayoutEntry entry, int size, bool isInternal, bool resolve,
        IItemFactory factory, IItemRegistry registry, Random rng)
    {
        if (entry == null || string.IsNullOrEmpty(entry.Id)) return null;
        IGameItem item = null;
        for (int attempt = 0; attempt < 80; attempt++)
        {
            item?.Destroy();
            item = RuinedMachineGenerator.SpawnModuleOrItem(factory, registry, entry.Id, rng);
            if (item == null) return null;
            if (string.IsNullOrEmpty(entry.Shape) || string.Equals(entry.Shape, ShapeKey(item), StringComparison.Ordinal))
                break;
        }
        if (item == null) return null;
        string opt = entry.Opt ?? "";
        if (!resolve)
        {
            if (item.TryGet<IPuzzleCardSwiper>(out var previewSwiper) && opt.Length > 0)
                previewSwiper.SetLock(opt);
            if (RuinedMachineCircuit.IsPowerCell(item) && int.TryParse(opt, out int previewPct))
                RuinedMachineGenerator.SetCellChargePercent(item, previewPct);
            return item;
        }
        if (item.TryGet<IModuleFastening>(out var fastening))
        {
            if (string.Equals(opt, "stuck", StringComparison.Ordinal) ||
                (opt.Length == 0 && isInternal && RuinedMachineGenerator.Roll(75, rng)))
                fastening.Stuck = true;
        }
        else if (RuinedMachineCircuit.IsPowerCell(item))
        {
            if (int.TryParse(opt, out int pct)) RuinedMachineGenerator.SetCellChargePercent(item, pct);
            else RuinedMachineGenerator.RollCellCharge(item, size, rng);
        }
        else if (item.TryGet<IPuzzleCardSwiper>(out var swiper))
        {
            swiper.SetLock(opt.Length > 0 ? opt : RuinedMachineLocks.RollLockId(rng));
        }
        return item;
    }

    private static ShapeGrid GetUnflippedGrid(IGameItem item) =>
        item.Shape.Flip?.Flipped == true ? item.Shape.Grid.Mirrored() : item.Shape.Grid;

    private static List<(int X, int Y)> TransformedCells(ShapeGrid unflipped, int originX, int originY, int rotation, bool flipped)
    {
        var grid = flipped ? unflipped.Mirrored() : unflipped;
        int w = grid.GetWidth(rotation);
        int h = grid.GetHeight(rotation);
        var cells = new List<(int X, int Y)>();
        for (int dy = 0; dy < h; dy++)
            for (int dx = 0; dx < w; dx++)
                if (grid.Contains(dx, dy, rotation))
                    cells.Add((originX + dx, originY + dy));
        return cells;
    }
}
