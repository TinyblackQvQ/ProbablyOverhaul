using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;

namespace ProbablyOverhaul.Salvage;

/// <summary>Three-compartment workstation tray (External, Internal, Cache) enforcing sealed cells, reveal visibility, pinning, and tamper-on-export.</summary>
public class RuinedMachineTrays : Workstation, ISectionGridArrangement
{
    public SlotGrid External { get; }
    public SlotGrid Internal { get; }
    public SlotGrid Cache { get; }
    public int TotalSlots { get; }

    internal RuinedMachineState State { get; set; }

    private readonly bool[] sealedCells;
    private readonly bool[] backdropCells;
    private int visualVersion;

    public int VisualVersion => visualVersion;

    public RuinedMachineTrays(MachineDefinition definition, IItemFactory factory, RuinedMachineTierDefinition tier)
        : base(definition, factory, ComputeTotal(tier), static (_, _) => false, null, BuildGrids(tier), observeContents: true)
    {
        int mainCount = checked(tier.GridWidth * tier.GridHeight);
        External = new SlotGrid(0, tier.GridWidth, tier.GridHeight);
        Internal = new SlotGrid(mainCount, tier.GridWidth, tier.GridHeight);
        Cache = new SlotGrid(mainCount * 2, tier.CacheWidth, tier.GridHeight);
        TotalSlots = ComputeTotal(tier);
        sealedCells = new bool[TotalSlots];
        backdropCells = new bool[TotalSlots];
    }

    private static int ComputeTotal(RuinedMachineTierDefinition tier) =>
        checked(tier.GridWidth * tier.GridHeight * 2 + tier.CacheWidth * tier.GridHeight);

    private static SlotGrid[] BuildGrids(RuinedMachineTierDefinition tier)
    {
        int mainCount = checked(tier.GridWidth * tier.GridHeight);
        return new[]
        {
            new SlotGrid(0, tier.GridWidth, tier.GridHeight),
            new SlotGrid(mainCount, tier.GridWidth, tier.GridHeight),
            new SlotGrid(mainCount * 2, tier.CacheWidth, tier.GridHeight)
        };
    }

    public SlotGrid GetGrid(RuinedMachineSection section) => section switch
    {
        RuinedMachineSection.External => External,
        RuinedMachineSection.Internal => Internal,
        _ => Cache
    };

    public bool TryGetSection(int slotIndex, out RuinedMachineSection section, out SlotGrid grid)
    {
        if (External.ContainsIndex(slotIndex))
        {
            section = RuinedMachineSection.External;
            grid = External;
            return true;
        }
        if (Internal.ContainsIndex(slotIndex))
        {
            section = RuinedMachineSection.Internal;
            grid = Internal;
            return true;
        }
        if (Cache.ContainsIndex(slotIndex))
        {
            section = RuinedMachineSection.Cache;
            grid = Cache;
            return true;
        }
        section = RuinedMachineSection.External;
        grid = default;
        return false;
    }

    public bool IsSectionRevealed(RuinedMachineSection section) => section switch
    {
        RuinedMachineSection.External => true,
        RuinedMachineSection.Internal => State?.IsInternalRevealed == true,
        RuinedMachineSection.Cache => State?.IsCacheRevealed == true,
        _ => false
    };

    public bool IsSealed(int slotIndex) => (uint)slotIndex < (uint)sealedCells.Length && sealedCells[slotIndex];

    public bool IsCellSealed(SlotGrid grid, int x, int y)
    {
        if ((uint)x >= (uint)grid.Width || (uint)y >= (uint)grid.Height) return true;
        return sealedCells[grid.Start + y * grid.Width + x];
    }

    public bool HasBackdropCell(int slotIndex) => (uint)slotIndex < (uint)backdropCells.Length && backdropCells[slotIndex];

    public static bool ShouldStampBackdrop(RuinedPartKind kind) => kind is
        RuinedPartKind.Wire or
        RuinedPartKind.Screw or
        RuinedPartKind.AccessPanel or
        RuinedPartKind.StructuralPanel or
        RuinedPartKind.CardSwiper;

    private void StampBackdropFor(SlotGrid grid, IGameItem item)
    {
        if (grid.Start != External.Start && grid.Start != Internal.Start) return;
        if (!item.TryGet<IPuzzleGridComponent>(out var part) || !ShouldStampBackdrop(part.Kind)) return;
        if (!Storage.TryGetPlacement(item, out var placement) || !grid.ContainsIndex(placement.OriginIndex)) return;
        bool changed = false;
        foreach (var (cx, cy) in RuinedMachineCircuit.OccupiedCells(grid, placement, item))
        {
            int idx = grid.Start + cy * grid.Width + cx;
            if ((uint)idx < (uint)backdropCells.Length && !backdropCells[idx])
            {
                backdropCells[idx] = true;
                changed = true;
            }
        }
        if (changed) visualVersion++;
    }

    private void ClearBackdrop(SlotGrid grid)
    {
        bool changed = false;
        for (int y = 0; y < grid.Height; y++)
            for (int x = 0; x < grid.Width; x++)
            {
                int idx = grid.Start + y * grid.Width + x;
                if (backdropCells[idx]) { backdropCells[idx] = false; changed = true; }
            }
        if (changed) visualVersion++;
    }

    private void RebuildBackdrops()
    {
        Array.Clear(backdropCells, 0, backdropCells.Length);
        foreach (var placement in Storage.Contents)
        {
            var item = placement.Item;
            if (item == null || item.Lifecycle != ItemLifecycle.Alive) continue;
            if (External.ContainsIndex(placement.OriginIndex)) StampBackdropFor(External, item);
            else if (Internal.ContainsIndex(placement.OriginIndex)) StampBackdropFor(Internal, item);
        }
    }

    public void SealCell(SlotGrid grid, int x, int y, bool value = true)
    {
        if ((uint)x >= (uint)grid.Width || (uint)y >= (uint)grid.Height) return;
        int index = grid.Start + y * grid.Width + x;
        if (value && Storage.GetSlot(index) is { IsEmpty: false })
            throw new InvalidOperationException("Cannot seal an occupied Ruined Machine cell.");
        if (sealedCells[index] == value) return;
        sealedCells[index] = value;
        visualVersion++;
    }

    public void ClearSealed(SlotGrid grid)
    {
        for (int y = 0; y < grid.Height; y++)
            for (int x = 0; x < grid.Width; x++)
                sealedCells[grid.Start + y * grid.Width + x] = false;
        visualVersion++;
        RefreshLayout();
    }

    /// <summary>Seals every unoccupied, non-reserved cell on the target grid as solid filler plating.</summary>
    public void SealEmptyCells(SlotGrid grid, ICollection<(int X, int Y)> reserved = null)
    {
        var occupied = RuinedMachineCircuit.BuildCellMap(Storage, grid);
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                if (occupied.ContainsKey((x, y))) continue;
                if (reserved != null && reserved.Contains((x, y))) continue;
                sealedCells[grid.Start + y * grid.Width + x] = true;
            }
        }
        visualVersion++;
        RefreshLayout();
    }

    public bool IsCellOccupiedOrSealed(SlotGrid grid, int x, int y)
    {
        if (IsCellSealed(grid, x, y)) return true;
        var slot = Storage.GetSlot(grid.Start + y * grid.Width + x);
        return slot != null && !slot.IsEmpty;
    }

    public bool TryInsertInternal(IGameItem item, SlotGrid grid, int x, int y, int rotation, bool latchWires = true)
    {
        if (item == null || item.Lifecycle != ItemLifecycle.Alive || item == Owner) return false;
        if (item.TryGet<IRuinedMachine>(out _)) return false;
        if ((uint)x >= (uint)grid.Width || (uint)y >= (uint)grid.Height) return false;
        int normalizedRot = (rotation % 4 + 4) % 4;
        if (Owner != null) ItemPossession.Transfer(item, Owner.Components.Possession);
        bool placed = Storage.TryPutGrid(item, grid, x, y, normalizedRot, idx => !IsSealed(idx));
        if (placed && (grid.Start == External.Start || grid.Start == Internal.Start))
        {
            StampBackdropFor(grid, item);
            if (latchWires)
                RuinedMachineCircuit.LatchWireLinksFor(Storage, grid, item);
        }
        return placed;
    }

    public void ClearGridInternal(SlotGrid grid)
    {
        var toDestroy = new List<IGameItem>();
        foreach (var p in Storage.Contents)
            if (grid.ContainsIndex(p.OriginIndex))
                toDestroy.Add(p.Item);
        Action clear = () =>
        {
            for (int i = 0; i < toDestroy.Count; i++)
                if (toDestroy[i].Lifecycle == ItemLifecycle.Alive)
                    toDestroy[i].Destroy();
            ClearSealed(grid);
            ClearBackdrop(grid);
        };
        if (State != null) State.RunWithoutTamper(clear);
        else clear();
    }

    public IGameItem ResolveSlotItem(int index)
    {
        if ((uint)index >= (uint)Storage.Count) return null;
        var slot = Storage.GetSlot(index);
        return slot is ModuleOccupy marker ? marker.MainSlot.Item : slot?.Item;
    }

    protected override bool IsSlotUsable(int index) =>
        !IsSealed(index) && (Busy || (TryGetSection(index, out var section, out _) && IsSectionRevealed(section)));

    public override ISlotBase GetSlot(int index) => IsSlotUsable(index) ? base.GetSlot(index) : null;

    public override bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null)
    {
        if (side != null || item == null || item == Owner || item.Lifecycle != ItemLifecycle.Alive) return false;
        if (item.TryGet<IRuinedMachine>(out _)) return false;
        if (!TryGetSection(index, out var section, out var grid) || !IsSectionRevealed(section) || IsSealed(index)) return false;
        if (item.TryGet<IPuzzleGridComponent>(out _)) return false;
        if (!Storage.ContainsItem(item)) return false;
        if (Storage.TryGetPlacement(item, out var existing) && !CanExport(existing.MainIndex, null)) return false;
        int offset = index - grid.Start;
        return Storage.CanPutGrid(item, grid, offset % grid.Width, offset / grid.Width, rotation ?? item.Shape.Rotation, SlotUsable);
    }

    bool ISectionGridArrangement.TryRearrange(SlotGrid region, IReadOnlyList<GridMove> moves) => false;

    public override bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null)
    {
        RequireRuntimeMutation();
        if (!CanPutItem(item, index, rotation, side)) return false;
        RuinedMachineSection srcSection = default;
        SlotGrid srcGrid = default;
        bool hadSource = Storage.TryGetPlacement(item, out var sourcePlacement) &&
                         TryGetSection(sourcePlacement.OriginIndex, out srcSection, out srcGrid);
        TryGetSection(index, out var dstSection, out var dstGrid);
        bool resolving = State?.IsResolvingTamper == true;
        bool fromPuzzle = hadSource && srcSection != RuinedMachineSection.Cache;
        bool toPuzzle = dstSection != RuinedMachineSection.Cache;
        List<IGameItem> triggered = null;
        if (!resolving && fromPuzzle)
            triggered = RuinedMachineCircuit.GetTriggeredAntiTampers(Storage, srcGrid, item);
        int offset = index - dstGrid.Start;
        bool moved = Storage.TryPutGrid(item, dstGrid, offset % dstGrid.Width, offset / dstGrid.Width, rotation ?? item.Shape.Rotation, SlotUsable);
        if (!moved) return false;
        if (!resolving) State?.MarkTampered();
        if (!resolving && fromPuzzle && triggered != null && triggered.Count > 0 &&
            RuinedMachineCircuit.FireAntiTampers(State, Storage, srcGrid, triggered))
        {
            if (item.Lifecycle == ItemLifecycle.Alive) item.Destroy();
            RuinedMachineCircuit.RefreshHazards(Storage, srcGrid);
            if (toPuzzle && dstGrid.Start != srcGrid.Start)
                RuinedMachineCircuit.RefreshHazards(Storage, dstGrid);
            return false;
        }
        if (toPuzzle && item.Lifecycle == ItemLifecycle.Alive)
            RuinedMachineCircuit.LatchWireLinksFor(Storage, dstGrid, item);
        if (fromPuzzle) RuinedMachineCircuit.RefreshHazards(Storage, srcGrid);
        if (toPuzzle && (!fromPuzzle || dstGrid.Start != srcGrid.Start))
            RuinedMachineCircuit.RefreshHazards(Storage, dstGrid);
        return true;
    }

    protected override bool AcceptsStoredItem(IGameItem item, int index) =>
        item != null && item != Owner && !item.TryGet<IRuinedMachine>(out _) && !IsSealed(index);

    protected override bool CanExport(int index, string side)
    {
        if (side != null || !base.CanExport(index, null)) return false;
        if (!TryGetSection(index, out var section, out var grid) || !IsSectionRevealed(section)) return false;
        var item = ResolveSlotItem(index);
        if (item == null || item.Lifecycle != ItemLifecycle.Alive) return false;
        if (item.TryGet<IPuzzleGridComponent>(out _)) return false;
        if (item.TryGet<IModuleFastening>(out var fastening) && fastening.Stuck) return false;
        if (section != RuinedMachineSection.Cache && RuinedMachineCircuit.IsPinnedInPlace(Storage, grid, item))
            return false;
        return true;
    }

    public override bool TryExportItem(int index, out IGameItem item, string side = null)
    {
        RequireRuntimeMutation();
        item = null;
        if (Owner?.Lifecycle != ItemLifecycle.Alive || !CanExport(index, side)) return false;
        TryGetSection(index, out var section, out var grid);
        var target = ResolveSlotItem(index);
        bool puzzleSection = section != RuinedMachineSection.Cache;
        bool resolving = State?.IsResolvingTamper == true;
        List<IGameItem> triggered = null;
        if (!resolving && puzzleSection)
            triggered = RuinedMachineCircuit.GetTriggeredAntiTampers(Storage, grid, target);
        if (!base.TryExportItem(index, out item, side)) return false;
        if (!resolving) State?.MarkTampered();
        if (!resolving && puzzleSection && triggered != null && triggered.Count > 0 &&
            RuinedMachineCircuit.FireAntiTampers(State, Storage, grid, triggered))
        {
            if (item != null && item.Lifecycle == ItemLifecycle.Alive)
                item.Destroy();
            item = null;
            RuinedMachineCircuit.RefreshHazards(Storage, grid);
            return false;
        }
        if (puzzleSection) RuinedMachineCircuit.RefreshHazards(Storage, grid);
        return true;
    }

    internal bool TryExtractForAutoStrip(IGameItem item)
    {
        if (item == null || !Storage.TryGetPlacement(item, out var placement)) return false;
        return Storage.TryExport(placement.MainIndex, out _);
    }

    public override JObject SaveData(IItemFactory operation)
    {
        var data = base.SaveData(operation);
        var chars = new char[sealedCells.Length];
        bool anySealed = false;
        for (int i = 0; i < sealedCells.Length; i++)
        {
            chars[i] = sealedCells[i] ? '1' : '0';
            if (sealedCells[i]) anySealed = true;
        }
        if (anySealed) data["sealed"] = new string(chars);
        bool anyBackdrop = false;
        for (int i = 0; i < backdropCells.Length; i++)
        {
            chars[i] = backdropCells[i] ? '1' : '0';
            if (backdropCells[i]) anyBackdrop = true;
        }
        if (anyBackdrop) data["backdrop"] = new string(chars);
        return data;
    }

    public override void ReadData(JObject data, int version, IItemFactory operation)
    {
        var previousSealed = (bool[])sealedCells.Clone();
        var previousBackdrop = (bool[])backdropCells.Clone();
        try
        {
            var sealedToken = data?["sealed"];
            if (sealedToken != null && sealedToken.Type != JTokenType.Null && sealedToken.Type != JTokenType.String)
                throw new ArgumentException("Invalid ruined machine sealed cell mask token.");
            string saved = sealedToken?.Type == JTokenType.String ? (string)sealedToken : null;
            if (!string.IsNullOrEmpty(saved) && saved.Length != sealedCells.Length)
                throw new ArgumentException("Invalid ruined machine sealed cell mask length.");

            var backdropToken = data?["backdrop"];
            if (backdropToken != null && backdropToken.Type != JTokenType.Null && backdropToken.Type != JTokenType.String)
                throw new ArgumentException("Invalid ruined machine backdrop cell mask token.");
            string savedBackdrop = backdropToken?.Type == JTokenType.String ? (string)backdropToken : null;
            bool hasSavedBackdrop = !string.IsNullOrEmpty(savedBackdrop);
            if (hasSavedBackdrop && savedBackdrop.Length != backdropCells.Length)
                throw new ArgumentException("Invalid ruined machine backdrop cell mask length.");

            Array.Clear(sealedCells, 0, sealedCells.Length);
            if (!string.IsNullOrEmpty(saved))
                for (int i = 0; i < saved.Length; i++)
                    sealedCells[i] = saved[i] == '1';

            Array.Clear(backdropCells, 0, backdropCells.Length);
            if (hasSavedBackdrop)
                for (int i = 0; i < savedBackdrop.Length; i++)
                    backdropCells[i] = savedBackdrop[i] == '1';

            base.ReadData(data, version, operation);
            if (!hasSavedBackdrop) RebuildBackdrops();
            visualVersion++;
        }
        catch
        {
            Array.Copy(previousSealed, sealedCells, sealedCells.Length);
            Array.Copy(previousBackdrop, backdropCells, backdropCells.Length);
            throw;
        }
    }
}
