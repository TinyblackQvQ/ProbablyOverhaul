using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Players;

public enum CarrySlot { Backpack, LeftHand, RightHand }

/// <summary>Equipment held by this player across scene changes. Each position holds one live item.</summary>
public sealed class PlayerCarryInventory : ISocketStorage, IItemSlotAdmission, IHostStateComponent, IHostComponentLifetime, IItemPossessionSource, IInventoryTemperatureRoot
{
    string IHostStateComponent.StateKey => "carry";
    JObject IHostStateComponent.SaveState(IItemFactory factory)
    {
        var data = Save(factory);
        return data.HasValues ? data : null;
    }
    void IHostStateComponent.RestoreState(JObject state, IItemFactory factory) => Restore(factory, state);
    void IHostComponentLifetime.OnRemoved() => Destroy();

    public static readonly ResourceId BackpackCategory = new("ps", "category", "backpack");
    private readonly SlotStorage slots;
    private readonly Player owner;
    private int pendingReturns;
    public event Action Changed;
    public bool HasPendingReturns => pendingReturns != 0;
    public int PlacementVersion => slots.Version;
    public bool AwaitsReturn(CarrySlot slot) => (pendingReturns & (1 << Index(slot))) != 0;
    internal void SetAwaitingReturn(CarrySlot slot, bool pending)
    {
        int bit = 1 << Index(slot);
        int next = pending ? pendingReturns | bit : pendingReturns & ~bit;
        if (next == pendingReturns) return;
        pendingReturns = next;
        Changed?.Invoke();
    }

    internal static void Register(Content.RegistrationPlan plan) =>
        plan.OnRegister(PlayerPropertyRegistry.Flow, w =>
        {
            w.OnPlayerCreated(p => p.Set(new PlayerCarryInventory(p)));
            w.OnPlayerMounted(binding =>
            {
                if (!binding.Player.TryGet<PlayerCarryInventory>(out var carry)) return;
                binding.OnRelease(carry.Unmount);
                carry.Mount(binding.Runtime);
            });
        });

    internal PlayerCarryInventory(Player owner)
    {
        this.owner = owner;
        slots = new SlotStorage(new[] { new BasicSlot(), new BasicSlot(), new BasicSlot() }, this);
        slots.LayoutChanged += OnLayoutChanged;
        slots.Start();
    }

    private void OnLayoutChanged()
    {
        // Direct destruction also releases a carried slot, bypassing TryUnequip.
        if (pendingReturns != 0)
            for (int i = 0; i < slots.Count; i++)
                if (slots.GetSlot(i).Item == null) pendingReturns &= ~(1 << i);
        Changed?.Invoke();
    }

    ItemPossession IItemPossessionSource.GetPossession(IGameItem item) => owner.HeldItems;
    private static int Index(CarrySlot slot) => (uint)slot < 3 ? (int)slot : throw new ArgumentOutOfRangeException(nameof(slot));
    public IGameItem this[CarrySlot slot] => slots.GetSlot(Index(slot)).Item;
    public bool CanEquip(CarrySlot slot, IGameItem item) => owner.HasItemFactory && slots.CanPutSingle(item, Index(slot)) &&
        (slot != CarrySlot.Backpack || item.Categories.Contains(BackpackCategory));
    /// <summary>The former holder must export the item before handing it over.</summary>
    public bool TryEquip(CarrySlot slot, IGameItem item)
    {
        owner.RequireAccess();
        return CanEquip(slot, item) && slots.TryPutSingle(item, Index(slot));
    }
    public bool TryUnequip(CarrySlot slot, out IGameItem item)
    {
        owner.RequireAccess();
        return slots.TryExport(Index(slot), out item);
    }
    bool ISocketStorage.IsSocketSlot(int index) => (uint)index < 3;
    bool IItemSlotAdmission.CanPutItem(IGameItem item,int index,int? rotation,string side) =>
        (uint)index < 3 && CanEquip((CarrySlot)index,item);
    int IItemStorageAccess.FindInput(IGameItem item)
    {
        for (int i = 0; i < 3; i++) if (CanEquip((CarrySlot)i,item)) return i;
        return -1;
    }
    int IItemStorageAccess.NextExport()
    {
        for (int i = 0; i < 3; i++) if (this[(CarrySlot)i] != null) return i;
        return -1;
    }
    ISlotBase IItemSlotTransfer.GetSlot(int index) => slots.GetSlot(index);
    bool IItemSlotTransfer.TryPutItem(IGameItem item, int index, int? rotation, string side) =>
        (uint)index < 3 && TryEquip((CarrySlot)index, item);
    bool IItemSlotTransfer.TryExportItem(int index, out IGameItem item, string side)
    {
        item = null;
        return (uint)index < 3 && TryUnequip((CarrySlot)index, out item);
    }
    internal void Mount(ItemRuntimeContext runtime) => slots.Mount(runtime);
    internal void Unmount() => slots.Unmount();
    IComponentHost IInventoryTemperatureRoot.EnvironmentHost => owner;
    ItemTemperatureScope IInventoryTemperatureRoot.TemperatureScope => owner.Inventory?.Session?.Temperatures;
    internal void RefreshTemperatures() => slots.RefreshTemperatures();
    internal void Tick(double seconds) => slots.OnFixedUpdate(seconds);
    internal void Destroy() => slots.DestroyContents();
    internal JObject Save(IItemFactory factory)
    {
        var data = new JObject();
        foreach (var position in slots.Contents)
        {
            var slot = (CarrySlot)position.MainIndex;
            var entry = new JObject { ["item"] = factory.Save(position.Item) };
            if (AwaitsReturn(slot)) entry["returnToShop"] = true;
            data[slot.ToString()] = entry;
        }
        return data;
    }
    internal void Restore(IItemFactory factory, JObject data)
    {
        if (factory == null) throw new ArgumentNullException(nameof(factory));
        foreach (var field in data.Properties())
        {
            if (!Enum.TryParse<CarrySlot>(field.Name, out var slot) || (uint)slot >= 3 ||
                field.Value is not JObject entry || entry["item"] is not JObject document ||
                entry["returnToShop"] is { Type: not JTokenType.Boolean })
                throw new ArgumentException("Invalid carried item position.");
            var item = factory.Restore(document);
            // Preserve equipment when a mod changes the item's categories between saves.
            try
            {
                if (!slots.TryPutSingle(item, Index(slot))) throw new ArgumentException("Duplicate carried item.");
                SetAwaitingReturn(slot, entry.Value<bool>("returnToShop"));
            }
            finally { if (!slots.ContainsItem(item)) item.Destroy(); }
        }
    }
}
