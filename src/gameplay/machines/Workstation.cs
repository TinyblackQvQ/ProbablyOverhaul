using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Machines;

public readonly struct WorkstationInputCheck
{
    public IGameItem Item { get; }
    public int Slot { get; }
    public bool AcceptedByWorkstation { get; }

    public WorkstationInputCheck(IGameItem item, int slot, bool acceptedByWorkstation)
    {
        Item = item;
        Slot = slot;
        AcceptedByWorkstation = acceptedByWorkstation;
    }
}

public readonly struct WorkstationExportCheck
{
    public IGameItem Item { get; }
    public int Slot { get; }
    public string Side { get; }
    public bool AllowedByWorkstation { get; }

    public WorkstationExportCheck(IGameItem item, int slot, string side, bool allowedByWorkstation)
    {
        Item = item;
        Slot = slot;
        Side = side;
        AllowedByWorkstation = allowedByWorkstation;
    }
}

public static class WorkstationSlots
{
    public static int FindInput(IItemMachine machine, IGameItem item)
    {
        for (int i = 0; i < machine.SlotCount; i++) if (machine.CanPutItem(item, i)) return i;
        return -1;
    }
    public static int NextExport(SlotStorage storage, SlotGrid preferred)
    {
        int other = -1;
        foreach (var p in storage.Contents)
        {
            if (preferred.ContainsIndex(p.MainIndex)) return p.MainIndex;
            if (other < 0 || p.MainIndex < other) other = p.MainIndex;
        }
        return other;
    }
}

public class WorkstationDefinition : MachineDefinition
{
    private readonly Action<ItemBuilder, WorkstationDefinition> assemble;
    public ProbablyOverhaul.Content.HandlerSlot<Func<WorkstationInputCheck, bool>> AcceptsInputHandler { get; }
    public ProbablyOverhaul.Content.HandlerSlot<Func<WorkstationExportCheck, bool>> CanExportHandler { get; }

    public WorkstationDefinition(ResourceId id, ShapeGrid body, Action<ItemBuilder, WorkstationDefinition> assemble)
        : base(id, body)
    {
        this.assemble = assemble ?? throw new ArgumentNullException(nameof(assemble));
        AcceptsInputHandler = CreateHandler<Func<WorkstationInputCheck, bool>>(
            "workstation/accepts_input", static check => check.AcceptedByWorkstation);
        CanExportHandler = CreateHandler<Func<WorkstationExportCheck, bool>>(
            "workstation/can_export", static check => check.AllowedByWorkstation);
    }

    protected override void AssembleComponents(ItemBuilder builder)
    {
        builder.Add<IItemShape>(new ItemShape(BodyShape));
        assemble(builder, this);
    }
}

/// <summary>Workstations with individual sockets and rectangular trays. Recipes own the processing rules.</summary>
public class Workstation : ItemMachine, IItemDocumentStateComponent, IWorkstationAccess, ISlotItemCompatibility
{
    private readonly IItemFactory factory;
    private readonly SlotGrid[] grids;
    private readonly Func<int, bool> present;
    private readonly bool observeContents;
    private readonly Func<IGameItem, int, bool> accepts;
    public Func<int, bool> Locked { get; set; }
    public bool Busy { get; protected internal set; }
    public SlotGrid? PreferredOutput { get; set; }
    public SlotStorage Slots => Storage;
    public override string StateKey => "probablystolen::component/workstation_slots";
    public override int SchemaVersion => 1;
    public Workstation(MachineDefinition def, IItemFactory factory, int count, Func<IGameItem,int,bool> accepts,
        params SlotGrid[] grids) : this(def, factory, count, accepts, null, grids) { }
    protected Workstation(MachineDefinition def, IItemFactory factory, int count, Func<IGameItem,int,bool> accepts,
        Func<int,bool> present, params SlotGrid[] grids) : this(def,factory,count,accepts,present,grids,false) { }
    protected Workstation(MachineDefinition def, IItemFactory factory, int count, Func<IGameItem,int,bool> accepts,
        Func<int,bool> present, SlotGrid[] grids, bool observeContents) : base(def, Cells(count, present), observeContents)
    { this.factory = factory; this.grids = grids; this.accepts = accepts; this.present = present; this.observeContents = observeContents; }

    private static IEnumerable<ISlotBase> Cells(int count, Func<int,bool> present)
    { for (int i = 0; i < count; i++) yield return present?.Invoke(i) == false ? null : new BasicSlot(); }
    private bool Place(SlotStorage slots, IGameItem item, int index, int rotation, bool commit)
    {
        if (index < 0 || index >= SlotCount) return false;
        foreach (var grid in grids)
        {
            if (!grid.ContainsIndex(index)) continue;
            int offset = index - grid.Start, x = offset % grid.Width, y = offset / grid.Width;
            return commit ? slots.TryPutGrid(item, grid, x, y, rotation, SlotUsable) :
                slots.CanPutGrid(item, grid, x, y, rotation, SlotUsable);
        }
        return commit ? slots.TryPutSingle(item, index, SlotUsable) : slots.CanPutSingle(item, index, SlotUsable);
    }
    protected override bool CanExport(int index, string side)
    {
        bool allowed = base.CanExport(index, side) && !Busy && Locked?.Invoke(index) != true;
        return Definition is WorkstationDefinition workstation
            ? workstation.CanExportHandler.Value(new WorkstationExportCheck(GetSlot(index)?.Item, index, side, allowed))
            : allowed;
    }
    protected virtual int InputPriority(IGameItem item, int slot) => 0;
    public int FindInput(IGameItem item)
    {
        int best = -1, priority = int.MinValue;
        for (int index = 0; index < SlotCount; index++)
        {
            int candidate = InputPriority(item, index);
            if (candidate <= priority || !CanPutItem(item, index)) continue;
            best = index; priority = candidate;
        }
        return best;
    }
    public int NextExport()
    {
        int first = -1;
        foreach (var p in Storage.Contents)
        {
            if (!CanExport(p.MainIndex, null)) continue;
            if (PreferredOutput?.ContainsIndex(p.MainIndex) == true) return p.MainIndex;
            if (first < 0 || p.MainIndex < first) first = p.MainIndex;
        }
        return first;
    }
    protected bool AdmitsItem(IGameItem item, int index, string side)
    {
        if ((uint)index >= (uint)SlotCount || Owner?.Lifecycle != ItemLifecycle.Alive || item?.Lifecycle != ItemLifecycle.Alive || item == Owner)
            return false;
        if (!CanExport(index, side) || (Storage.TryGetPlacement(item, out var old) && !CanExport(old.MainIndex, side)))
            return false;
        bool accepted = accepts == null || accepts(item, index);
        return Definition is WorkstationDefinition workstation
            ? workstation.AcceptsInputHandler.Value(new WorkstationInputCheck(item, index, accepted))
            : accepted;
    }
    public virtual bool AcceptsSlotItem(IGameItem item, int index) => AdmitsItem(item, index, null);
    public override bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null) =>
        AdmitsItem(item, index, side) && Place(Storage, item, index, rotation ?? item.Shape.Rotation, false);
    public override bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null)
    {
        RequireRuntimeMutation();
        return CanPutItem(item, index, rotation, side) &&
            CompleteInsertion(index, Place(Storage, item, index, rotation ?? item.Shape.Rotation, true));
    }
    protected virtual IEnumerable<SlotPlacement> StoredPlacements => Storage.Contents;
    public override JObject SaveData() => SaveData(factory);
    public virtual JObject SaveData(IItemFactory operation)
    {
        var contents = new JArray();
        foreach (var p in StoredPlacements)
            contents.Add(new JObject { ["slot"] = p.OriginIndex, ["item"] = operation.Save(p.Item) });
        var data = new JObject { ["contents"] = contents };
        ModuleBay?.Save(data);
        return data;
    }
    public override void ReadData(JObject data, int version) => ReadData(data, version, factory);
    public virtual void ReadData(JObject data, int version, IItemFactory operation)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        RequireRuntimeMutation();
        if (Busy || version != 1 || data?["contents"] is not JArray contents) throw new ArgumentException("Invalid workstation inventory.");
        int level = ModuleBay == null ? 0 : MachineModuleBay.Read(data);
        int previousLevel = ModuleBay?.ExpansionLevel ?? 0;
        SlotStorage observed = null;
        void ChildChanged() { if (ReferenceEquals(Storage, observed)) MarkDataChanged(); }
        var staged = new SlotStorage(Cells(SlotCount, present), null, observeContents ? ChildChanged : null);
        observed = staged;
        Busy = true;
        ModuleBay?.Restore(level);
        try
        {
            foreach (var entry in contents)
            {
                if (entry["slot"]?.Type != JTokenType.Integer || entry["item"] is not JObject saved)
                    throw new ArgumentException("Invalid workstation placement.");
                int at = (int)entry["slot"];
                var item = operation.Restore(saved);
                try
                {
                    if ((uint)at >= (uint)SlotCount || !AcceptsStoredItem(item, at) ||
                        !Place(staged, item, at, item.Shape.Rotation, true))
                        throw new ArgumentException("Overlapping or invalid workstation placement.");
                }
                finally { if (!staged.ContainsItem(item)) item.Destroy(); }
            }
            staged.Holder = this;
            if (Owner?.Lifecycle == ItemLifecycle.Alive) staged.Start();
            if (Owner?.Runtime != null) staged.Mount(Owner.Runtime);
            var previous = Storage;
            staged.ContinueRevision(previous.Version);
            Storage = staged;
            staged = null;
            previous.Holder = null;
            try { MarkDataChanged(); }
            finally { previous.DestroyContents(); }
        }
        finally
        {
            if (staged != null) ModuleBay?.Restore(previousLevel);
            try
            {
                if (staged != null) { staged.Holder = null; staged.DestroyContents(); }
            }
            finally { Busy = false; }
        }
    }

    protected virtual bool AcceptsStoredItem(IGameItem item, int index)
    {
        bool accepted = accepts == null || accepts(item, index);
        return Definition is WorkstationDefinition workstation
            ? workstation.AcceptsInputHandler.Value(new WorkstationInputCheck(item, index, accepted))
            : accepted;
    }
}
