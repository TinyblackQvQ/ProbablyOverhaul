using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Gameplay;

public interface IWaterFilterSocket : IItemComponent
{
    IWaterFilter Filter { get; }
}

public sealed class WaterFilterSocket : ItemComponent, IWaterFilterSocket, IItemSocket, IItemContents, ISocketStorage, Shop.ISocketInventoryPanel,
    ISlotStorageOwner, IItemDocumentStateComponent, IItemRuntimeLifecycle, IFixedUpdatable
{
    private readonly SlotStorage slot;
    private readonly IItemFactory factory;
    public IGameItem Installed => slot.GetSlot(0).Item;
    public IWaterFilter Filter => Installed != null && Installed.TryGet<IInletWaterFilter>(out var filter) ? filter : null;
    public IEnumerable<IGameItem> PhysicalChildren => ContainedItems;
    public IEnumerable<IGameItem> ContainedItems => slot.Items;
    public string StateKey => "probablystolen::component/water_filter_socket";
    public int SchemaVersion => 1;

    public WaterFilterSocket(IItemFactory factory)
    {
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        slot = new SlotStorage(new[] { new BasicSlot() }, this, MarkDataChanged);
    }

    private static readonly Shop.ShopSpriteReference EmptyFilter = new("Items/items_amenities", "water_filter");
    public Shop.ShopSpriteReference SocketBackdrop(int section) => EmptyFilter;
    public int SectionCount => 1;
    public int Revision => Installed?.InstanceId ?? -1;
    public SlotGrid Region(int section) => new SlotGrid(0, 1, 1);
    public int VisibleWidth(int section) => 1;
    public string SectionTitleKey(int section) => null;
    public bool TryGetPlacement(IGameItem item, out SlotPlacement placement) => slot.TryGetPlacement(item, out placement);
    public bool IsSocketSlot(int index) => index == 0;
    public ISlotBase GetSlot(int index) => slot.GetSlot(index);
    public int FindInput(IGameItem item) => CanInstall(item) ? 0 : -1;
    public int NextExport() => Installed == null ? -1 : 0;
    public bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null) => index == 0 && TryInstall(item);
    public bool TryExportItem(int index, out IGameItem item, string side = null)
    {
        item = null;
        return index == 0 && TryRemove(out item);
    }
    public bool CanInstall(IGameItem item) => Installed == null && Fits(item);
    private bool Fits(IGameItem item)
    {
        if (item?.Lifecycle != ItemLifecycle.Alive || ReferenceEquals(item, Owner) ||
            !item.TryGet<IInletWaterFilter>(out _)) return false;
        // A mod cartridge may itself own items. Keep every holder tree acyclic.
        return !SlotStorage.ContainsInTree(item, Owner);
    }

    public bool TryInstall(IGameItem item) => CanInstall(item) && slot.TryPutSingle(item, 0);
    public bool TryRemove(out IGameItem item) => slot.TryExport(0, out item);
    protected override void OnCreated() => slot.Start();
    public void OnMount(ItemRuntimeContext context) => slot.Mount(context);
    public void OnUnmount() => slot.Unmount();
    public void OnFixedUpdate(double elapsedSeconds) => slot.OnFixedUpdate(elapsedSeconds);
    protected override void OnDestroyed() => slot.DestroyContents();
    public JObject SaveData() => SaveData(factory);
    public JObject SaveData(IItemFactory operation) => new JObject { ["filter"] = Installed == null ? JValue.CreateNull() : operation.Save(Installed) };
    public void ReadData(JObject data, int version) => ReadData(data, version, factory);
    public void ReadData(JObject data, int version, IItemFactory operation)
    {
        if (version != 1 || data?["filter"] is not JToken value || (value.Type != JTokenType.Null && value.Type != JTokenType.Object))
            throw new ArgumentException("Invalid filter socket snapshot.", nameof(data));
        var replacement = value is JObject child ? operation.Restore(child) : null;
        try
        {
            if (replacement != null && !Fits(replacement)) throw new ArgumentException("Saved cartridge cannot fit this socket.", nameof(data));
            slot.DestroyContents();
            if (Owner?.Lifecycle == ItemLifecycle.Alive) slot.Start();
            if (replacement != null && !TryInstall(replacement)) throw new InvalidOperationException("Saved filter could not be installed.");
        }
        finally { if (replacement != null && !ReferenceEquals(replacement, Installed)) replacement.Destroy(); }
    }
}
