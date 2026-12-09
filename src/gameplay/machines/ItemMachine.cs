using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Machines;

public abstract class MachineDefinition : ItemDefinition
{
    public ShapeGrid BodyShape { get; }
    protected MachineDefinition(ResourceId id, ShapeGrid bodyShape) : base(id)
    {
        BodyShape = bodyShape ?? throw new ArgumentNullException(nameof(bodyShape));
    }
}

/// <summary>The holder identifies the cells in which positional module effects apply.</summary>
public interface IModuleLayoutHost : ISlotStorageOwner
{
    bool AcceptsLayoutEffect(int index);
}

public abstract class ItemMachine : ItemComponent, IItemMachine, IItemSlotAdmission, IItemSlotRestore, IItemExportPolicy, IItemShapePolicy, IItemContents, IModuleLayoutHost, IItemStateComponent, IFixedUpdatable, IItemRuntimeLifecycle, ISectionGridArrangement
{
    private static readonly ResourceId BatteryInsert = new("ps", "sound", "battery_insert");
    private static readonly ResourceId BatteryRemove = new("ps", "sound", "battery_removed");
    protected virtual bool IsBatterySocket(int index) => false;
    public bool AcceptsLayoutEffect(int index) => IsModuleSocket(index);
    protected virtual bool IsModuleSocket(int index) => ModuleBay?.Contains(index) == true;
    private void PlaySlotSound(int index, bool inserted)
    {
        if (IsBatterySocket(index)) Gameplay.ItemSound.Play(Owner, inserted ? BatteryInsert : BatteryRemove);
        else if (IsModuleSocket(index)) Gameplay.ItemSound.Play(Owner, inserted ? Gameplay.GameAudio.ModuleInsert : Gameplay.GameAudio.ModuleRemove);
    }
    protected bool CompleteInsertion(int index, bool inserted)
    {
        if (inserted) PlaySlotSound(index, true);
        return inserted;
    }
    protected SlotStorage Storage { get; private protected set; }
    protected Func<int, bool> SlotUsable { get; }
    public MachineDefinition Definition { get; }
    internal MachineModuleBay ModuleBay { get; private set; }
    public IExpandableModuleBay ExpandableModuleBay => ModuleBay;
    protected internal void BindModuleBay(ItemBuilder builder, SlotGrid grid)
    {
        ModuleBay = new MachineModuleBay(this, grid);
        builder.Add<IExpandableModuleBay>(ModuleBay);
    }
    protected internal void RefreshLayout() => Storage.NotifyHolderChanged();
    public int SlotCount => Storage.Count;
    public IEnumerable<IGameItem> PhysicalChildren => ContainedItems;
    public IEnumerable<IGameItem> ContainedItems => Storage.Items;
    public abstract string StateKey { get; }
    public abstract int SchemaVersion { get; }
    protected ItemMachine(MachineDefinition definition, IEnumerable<ISlotBase> slots, bool observeContents = false)
    {
        Definition = definition ?? throw new ArgumentNullException(nameof(definition));
        Storage = new SlotStorage(slots, this, observeContents ? MarkDataChanged : null);
        SlotUsable = IsSlotUsable;
    }
    public virtual ISlotBase GetSlot(int index) => ModuleBay?.Usable(index, ModuleBay.ExpansionLevel) == false ? null : Storage.GetSlot(index);
    public abstract bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null);
    public abstract bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null);
    public virtual bool TryExportItem(int index, out IGameItem item, string side = null)
    {
        RequireRuntimeMutation();
        item = null;
        if (Owner?.Lifecycle != ItemLifecycle.Alive || !CanExport(index, side) || !Storage.TryExport(index, out item)) return false;
        PlaySlotSound(index, false);
        return true;
    }
    public bool CanExportItem(IGameItem item) => item != null && Storage.TryGetPlacement(item, out var at) && CanExport(at.MainIndex, null);
    bool IItemSlotRestore.TryRestoreItem(IGameItem item, SlotPlacement placement, SlotGrid region)
    {
        RequireRuntimeMutation();
        if (item?.Lifecycle != ItemLifecycle.Alive || Owner?.Lifecycle != ItemLifecycle.Alive || item.IsHeld())
            return false;
        if (placement.IsGrid)
        {
            if (region.Width <= 0 || !region.ContainsIndex(placement.OriginIndex)) return false;
            int offset = placement.OriginIndex - region.Start;
            return Storage.TryPutGrid(item, region, offset % region.Width, offset / region.Width, item.Shape.Rotation, SlotUsable);
        }
        return IsSlotUsable(placement.OriginIndex) && Storage.TryPutSingle(item, placement.OriginIndex);
    }
    bool ISectionGridArrangement.TryRearrange(SlotGrid region, IReadOnlyList<GridMove> moves)
    {
        RequireRuntimeMutation();
        return Storage.TryRearrange(moves, region);
    }
    bool IItemShapePolicy.CanChangeItemShape(IGameItem item) => CanExportItem(item);
    protected virtual bool CanExport(int index, string side) => (uint)index < Storage.Count;
    protected bool CanRemoveInstalledModule(int index)
    {
        if ((uint)index >= Storage.Count) return false;
        var slot = Storage.GetSlot(index);
        var item = slot is ModuleOccupy marker ? marker.MainSlot.Item : slot?.Item;
        return item?.TryGet<IModuleFastening>(out var fastening) != true || !fastening.Stuck;
    }
    protected virtual bool IsSlotUsable(int index) => ModuleBay?.Usable(index, ModuleBay.ExpansionLevel) != false;
    protected void RequireRuntimeMutation()
    {
        Owner?.Runtime?.RequireMainThread();
        if (Owner != null && (Owner.MountState == ItemMountState.Mounting || Owner.MountState == ItemMountState.Unmounting))
            throw new InvalidOperationException("Modify machine data outside runtime binding transitions.");
    }
    public virtual void OnFixedUpdate(double elapsedSeconds) => Storage.OnFixedUpdate(elapsedSeconds);
    public virtual void OnMount(ItemRuntimeContext context) => Storage.Mount(context);
    public virtual void OnUnmount() => Storage.Unmount();
    protected override void OnCreated() => Storage.Start();
    protected override void OnDestroyed() => Storage.DestroyContents();
    public abstract JObject SaveData();
    public abstract void ReadData(JObject data, int schemaVersion);
}
