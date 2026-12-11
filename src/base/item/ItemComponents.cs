using System;
using System.Collections.Generic;
using System.Threading;
using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Items;

/// <summary>Exact contract lookup; no construction, scanning, reflection or notification during reads.</summary>
public sealed partial class ItemComponents
{
    /// <summary>Published flows from the registry that assembled the item. Standalone factories have no content flows.</summary>
    public ProbablyOverhaul.Content.FlowResults Content { get; internal set; }
    internal bool IsReferenceTarget;
    private readonly Dictionary<Type, IItemComponent> bindings;
    internal IEnumerable<KeyValuePair<Type, IItemComponent>> Contracts => bindings;
    internal IItemComponent[] Instances { get; private set; }
    internal ItemInfoSource[] InfoProviders { get; private set; }
    private ItemInfoSource[] defaultInfoProviders;
    // A slot storage or the inventory retaining a child until it can be placed.
    private object inventoryHolder;
    private Action commitIncomingPlacement;
    internal bool ChangingInventory { get; set; }
    internal object InventoryHolder
    {
        get => inventoryHolder;
        set => SetInventoryHolder(value, committed: false);
    }

    internal void AttachToInventory(object holder) => SetInventoryHolder(holder, committed: true);

    private void SetInventoryHolder(object holder, bool committed)
    {
        bool changed = !ReferenceEquals(inventoryHolder, holder);
        inventoryHolder = holder;
        if (committed && commitIncomingPlacement is { } commit)
        {
            commitIncomingPlacement = null;
            commit();
        }
        if (changed) NotifyHolderChanged();
    }

    internal bool PlaceWithReservation(ItemResourceReservation reservation, Action place)
    {
        if (inventoryHolder != null || commitIncomingPlacement != null)
            throw new InvalidOperationException("Only a detached item can settle a resource reservation on placement.");
        bool committed = false;
        Action notify = null;
        // Settle backing state at attachment so synchronous inventory observers see the final amounts.
        commitIncomingPlacement = () =>
        {
            notify = reservation.Resolve(true);
            committed = true;
        };
        try { place(); return committed; }
        finally
        {
            commitIncomingPlacement = null;
            notify?.Invoke();
        }
    }
    /// <summary>The direct inventory or its owner changed. Inspect the committed placement after the transfer.</summary>
    public event Action HolderChanged;
    private DynamicEffect holderChange;
    internal void NotifyHolderChanged()
    {
        if (HolderChanged != null)
            (holderChange ??= new DynamicEffect(() => HolderChanged?.Invoke(), ItemPossession.AfterTransfer)).Invalidate();
    }
    internal ItemHeatExchange HeatExchange { get; private set; }
    public ItemPossession Possession { get; internal set; }
    internal List<HeldItemEffect> ActiveHeldEffects;
    public IItemStorageAccess Storage { get; private set; }
    public IItemContents Contents { get; private set; }
    internal IItemDestinationRule DestinationRule { get; private set; }
    public int Count => Instances.Length;
    private int informationVersion;
    public int InformationVersion => Volatile.Read(ref informationVersion);
    public event Action InformationChanged;
    /// <summary>Advance the host version for components that cache derived values, such as machine status.</summary>
    public void NotifyInformationChanged()
    {
        Interlocked.Increment(ref informationVersion);
        InformationChanged?.Invoke();
    }

    internal ItemComponents(Dictionary<Type, IItemComponent> bindings, IItemComponent[] instances, ItemInfoSource[] infoProviders)
    {
        this.bindings = bindings;
        if (bindings.TryGetValue(typeof(IItemStorageAccess), out var primary)) Storage = (IItemStorageAccess)primary;
        else
        {
            // Resolve explicitly registered storage subcontracts once when the host is built.
            foreach (var binding in bindings)
                if (binding.Value is IItemStorageAccess && typeof(IItemStorageAccess).IsAssignableFrom(binding.Key))
                {
                    if (Storage != null && !ReferenceEquals(Storage, binding.Value))
                        throw new ArgumentException("Multiple storage instances require an explicit primary IItemStorageAccess binding.");
                    Storage = (IItemStorageAccess)binding.Value;
                }
            if (Storage != null) bindings.Add(typeof(IItemStorageAccess), Storage);
        }
        if (bindings.TryGetValue(typeof(IItemContents), out var contents)) Contents = (IItemContents)contents;
        else if (Storage is IIndependentItemStorage independent)
        {
            Contents = independent;
            bindings.Add(typeof(IItemContents), independent);
        }
        if (TryGet<IItemDestinationRule>(out var rule)) DestinationRule = rule;
        if (TryGet<IItemTemperature>(out var temperature)) HeatExchange = new ItemHeatExchange(temperature);
        Instances = instances;
        InfoProviders = defaultInfoProviders = infoProviders;
    }

    internal void SetInfoBuilder(IItemComponent component, ItemInfoRule rule)
    {
        int index = 0;
        while (index < Instances.Length && !ReferenceEquals(Instances[index], component)) index++;
        if (index == Instances.Length) throw new ArgumentException("The component does not belong to this item.", nameof(component));
        if (rule == null && ReferenceEquals(InfoProviders, defaultInfoProviders)) return;

        ItemInfoSource? next = null;
        if (rule != null) next = new ItemInfoSource(index, component, rule);
        else
            foreach (var source in defaultInfoProviders)
                if (source.ComponentIndex == index) { next = source; break; }

        // Publish a new list only on explicit edits. An in-progress pull keeps its original ordering.
        var sources = new List<ItemInfoSource>(InfoProviders);
        int pos = 0;
        while (pos < sources.Count && sources[pos].ComponentIndex < index) pos++;
        if (pos < sources.Count && sources[pos].ComponentIndex == index) sources.RemoveAt(pos);
        if (next.HasValue) sources.Insert(pos, next.Value);
        InfoProviders = sources.ToArray();
    }

    /// <summary>Returns false for absent capabilities, including after the owning item's destruction.</summary>
    public bool TryGet<T>(out T component) where T : class, IComponent
    {
        if (bindings.TryGetValue(typeof(T), out var found))
        {
            component = (T)(IComponent)found;
            return true;
        }
        component = null;
        return false;
    }

    /// <summary>Missing capabilities throw KeyNotFoundException; a destroyed item's collection is empty.</summary>
    public T Get<T>() where T : class, IComponent =>
        TryGet<T>(out var component) ? component : throw new KeyNotFoundException("Component contract not registered: " + typeof(T));

    internal void Clear()
    {
        valueModifiers?.Release();
        valueModifiers = null;
        ActiveHeldEffects = null;
        var heat = HeatExchange;
        HeatExchange = null;
        DestinationRule = null;
        holderChange?.Dispose();
        holderChange = null;
        HolderChanged = null;
        InventoryHolder = null;
        Storage = null;
        Contents = null;
        bindings.Clear();
        Instances = Array.Empty<IItemComponent>();
        InfoProviders = defaultInfoProviders = Array.Empty<ItemInfoSource>();
        try { heat?.Release(); }
        finally
        {
            try { NotifyInformationChanged(); }
            finally { InformationChanged = null; }
        }
    }
}
