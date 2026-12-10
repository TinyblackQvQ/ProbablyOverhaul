using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Shop;

/// <summary>Single-socket plate holder attached to armor plate carriers such as <c>armor_vest_edc</c>.</summary>
public class ArmorPlateCarrier : ItemComponent, IArmorCarrier, IItemSocket, IItemContents, Trading.ITradeContents,
    ISocketStorage, ISocketInventoryPanel, IItemStorageAccess, ISlotStorageOwner,
    IItemDocumentStateComponent, IItemRuntimeLifecycle, IFixedUpdatable
{
    public static ShopSpriteReference DefaultBackdrop { get; } = new("Items/items_armor", "titan_armor");
    public static string DefaultSectionTitleKey { get; } = "mech_armor_vest_label_plate";

    private readonly SlotStorage slot;
    private readonly IItemFactory factory;
    private readonly ShopSpriteReference backdrop;
    private readonly string sectionTitleKey;
    private IGameItem observedPlate;

    public IGameItem Installed => slot.GetSlot(0).Item;
    public IGameItem InstalledPlate => Installed;
    public IArmorCondition InstalledArmor => Installed != null && Installed.TryGet<IArmorCondition>(out var armor) ? armor : null;
    public IEnumerable<IGameItem> PhysicalChildren => ContainedItems;
    public IEnumerable<IGameItem> ContainedItems => slot.Items;
    public string StateKey => "ps::component/armor_plate_carrier";
    public int SchemaVersion => 1;
    public event Action PlateChanged;

    public ArmorPlateCarrier(IItemFactory factory, ShopSpriteReference backdrop = null, string sectionTitleKey = null)
    {
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        this.backdrop = backdrop ?? DefaultBackdrop;
        this.sectionTitleKey = string.IsNullOrEmpty(sectionTitleKey) ? DefaultSectionTitleKey : sectionTitleKey;
        slot = new SlotStorage(new[] { new BasicSlot() }, this, OnSlotChanged);
    }

    public ShopSpriteReference SocketBackdrop(int section) => backdrop;
    public int SectionCount => 1;
    public int Revision => slot.Version;
    public SlotGrid Region(int section) => new(0, 1, 1);
    public int VisibleWidth(int section) => 1;
    public string SectionTitleKey(int section) => sectionTitleKey;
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

    public bool CanInstallPlate(IGameItem plate) => CanInstall(plate);
    public bool TryInstallPlate(IGameItem plate) => TryInstall(plate);
    public bool TryRemovePlate(out IGameItem plate) => TryRemove(out plate);

    public bool CanInstall(IGameItem item) => Installed == null && Fits(item);

    private bool Fits(IGameItem item)
    {
        if (item?.Lifecycle != ItemLifecycle.Alive || ReferenceEquals(item, Owner) || !item.TryGet<IArmorPlate>(out _))
            return false;
        return !SlotStorage.ContainsInTree(item, Owner);
    }

    public bool TryInstall(IGameItem item) => CanInstall(item) && slot.TryPutSingle(item, 0);
    public bool TryRemove(out IGameItem item) => slot.TryExport(0, out item);

    private void OnSlotChanged()
    {
        RebindObservedPlate(Installed);
        MarkDataChanged();
        Owner?.Components.NotifyInformationChanged();
        PlateChanged?.Invoke();
    }

    private void RebindObservedPlate(IGameItem current)
    {
        if (ReferenceEquals(observedPlate, current)) return;
        if (observedPlate != null) observedPlate.Components.InformationChanged -= OnPlateInfoChanged;
        observedPlate = current;
        if (observedPlate != null) observedPlate.Components.InformationChanged += OnPlateInfoChanged;
    }

    private void OnPlateInfoChanged() => Owner?.Components.NotifyInformationChanged();

    protected override void OnCreated() => slot.Start();
    public void OnMount(ItemRuntimeContext context) => slot.Mount(context);
    public void OnUnmount() => slot.Unmount();
    public void OnFixedUpdate(double elapsedSeconds) => slot.OnFixedUpdate(elapsedSeconds);

    protected override void OnDestroyed()
    {
        RebindObservedPlate(null);
        slot.DestroyContents();
    }

    public JObject SaveData() => SaveData(factory);
    public JObject SaveData(IItemFactory operation) =>
        new() { ["plate"] = Installed == null ? JValue.CreateNull() : operation.Save(Installed) };
    public void ReadData(JObject data, int version) => ReadData(data, version, factory);

    public void ReadData(JObject data, int version, IItemFactory operation)
    {
        if (version != 1 || data?["plate"] is not JToken value || (value.Type != JTokenType.Null && value.Type != JTokenType.Object))
            throw new ArgumentException("Invalid armor plate carrier snapshot.", nameof(data));
        var replacement = value is JObject child ? operation.Restore(child) : null;
        IGameItem previous = null;
        try
        {
            if (replacement != null && !Fits(replacement))
                throw new ArgumentException("Saved item cannot fit armor plate slot.", nameof(data));
            if (Installed != null) slot.TryExport(0, out previous);
            if (Owner?.Lifecycle == ItemLifecycle.Alive) slot.Start();
            if (replacement != null && !TryInstall(replacement))
                throw new InvalidOperationException("Saved armor plate could not be installed.");
            previous?.Destroy();
        }
        catch
        {
            if (previous != null && previous.Lifecycle == ItemLifecycle.Alive && Installed == null)
                slot.TryPutSingle(previous, 0);
            throw;
        }
        finally
        {
            if (replacement != null && !ReferenceEquals(replacement, Installed))
                replacement.Destroy();
        }
    }
}
