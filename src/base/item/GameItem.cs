using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Items;

public sealed class GameItem : IGameItem, IItemValueOverride
{
    private IItemComponentLifecycle[] lifecycleComponents;
    private IFixedUpdatable[] fixedComponents;
    private IItemRuntimeLifecycle[] runtimeComponents;
    private int runtimeBindingCount;
    private IItemUnitValue unitValueSource;
    private string customName, customDescription;
    public int InstanceId { get; }
    public ItemDefinition Definition { get; }
    public ResourceId? OwnerId { get; private set; }
    public void TransferOwnership(ResourceId? ownerId)
    {
        Runtime?.RequireMainThread();
        if (Lifecycle == ItemLifecycle.Destroyed) throw new ObjectDisposedException(nameof(GameItem));
        if (ownerId is { Kind: not "owner" }) throw new ArgumentException("Expected an owner ID.", nameof(ownerId));
        if (Nullable.Equals(OwnerId, ownerId)) return;
        OwnerId = ownerId;
        ItemPossession.AfterTransfer(Components.NotifyInformationChanged);
    }
    private long? customUnitValue;
    public long? CustomUnitValue
    {
        get => customUnitValue;
        set
        {
            Runtime?.RequireMainThread();
            if (Lifecycle == ItemLifecycle.Destroyed) throw new ObjectDisposedException(nameof(GameItem));
            if (customUnitValue == value) return;
            customUnitValue = value;
            Components.NotifyInformationChanged();
        }
    }
    public long BaseUnitValue => CustomUnitValue ?? unitValueSource?.UnitValue ?? Definition.DefaultUnitValue;
    public long UnitValue => Components.ApplyValueModifiers(BaseUnitValue);
    public IModifiableProperty<long, int> UnitPrice => Components.GetUnitPrice(this);
    public string DisplayName => customName ?? Definition.NameSource?.Invoke(this) ?? Definition.DefaultName ?? Definition.Id.Id;
    public string Description => customDescription ?? Definition.DescriptionSource?.Invoke(this) ?? Definition.DefaultDescription;
    public string CustomName { get => customName; set => SetText(ref customName, value); }
    public string CustomDescription { get => customDescription; set => SetText(ref customDescription, value); }
    public IItemShape Shape { get; private set; }
    public IItemStorageAccess Storage => Components.Storage;
    public ItemCategories Categories { get; }
    public ItemComponents Components { get; }
    public T Get<T>() where T : class, IComponent => Components.Get<T>();
    public bool TryGet<T>(out T component) where T : class, IComponent => Components.TryGet(out component);
    public ItemLifecycle Lifecycle { get; private set; } = ItemLifecycle.Constructing;
    public ItemMountState MountState { get; private set; }
    public ItemRuntimeContext Runtime { get; private set; }
    public bool IsMounted => MountState == ItemMountState.Mounted;
    public event Action<IGameItem> Destroyed;

    internal GameItem(ItemDefinition definition, int instanceId, CategoryRegistry categories,
        Dictionary<Type, IItemComponent> bindings, IItemComponent[] components, ItemInfoSource[] infoProviders, Content.FlowResults content)
    {
        InstanceId = instanceId;
        Definition = definition;
        Components = new ItemComponents(bindings, components, infoProviders) { Content = content };
        Components.TryGet<IItemTemperature>(out var temperature);
        int updateCount = 0, lifecycleCount = 0, runtimeCount = 0;
        foreach (var component in components)
        {
            if (component is IFixedUpdatable || ReferenceEquals(component, temperature)) updateCount++;
            if (component is IItemComponentLifecycle) lifecycleCount++;
            if (component is IItemRuntimeLifecycle) runtimeCount++;
        }
        fixedComponents = updateCount == 0 ? Array.Empty<IFixedUpdatable>() : new IFixedUpdatable[updateCount];
        lifecycleComponents = lifecycleCount == 0 ? Array.Empty<IItemComponentLifecycle>() : new IItemComponentLifecycle[lifecycleCount];
        runtimeComponents = runtimeCount == 0 ? Array.Empty<IItemRuntimeLifecycle>() : new IItemRuntimeLifecycle[runtimeCount];
        int updateIndex = 0, lifecycleIndex = 0, runtimeIndex = 0;
        foreach (var component in components)
        {
            if (ReferenceEquals(component, temperature)) fixedComponents[updateIndex++] = Components.HeatExchange;
            else if (component is IFixedUpdatable update) fixedComponents[updateIndex++] = update;
            if (component is IItemComponentLifecycle lifecycle) lifecycleComponents[lifecycleIndex++] = lifecycle;
            if (component is IItemRuntimeLifecycle runtime) runtimeComponents[runtimeIndex++] = runtime;
        }
        Shape = Components.Get<IItemShape>();
        Components.TryGet(out unitValueSource);
        Categories = new ItemCategories(this, categories);
        try
        {
            foreach (var component in components)
                if (component is ItemComponent owned) owned.Attach(this);
        }
        catch (Exception constructionError)
        {
            try { Destroy(); }
            catch (Exception cleanupError) { throw new AggregateException(constructionError, cleanupError); }
            throw;
        }
    }

    internal void CompleteCreation()
    {
        if (Lifecycle != ItemLifecycle.Constructing)
            throw new InvalidOperationException("Item is no longer being constructed.");
        foreach (var component in lifecycleComponents)
        {
            component.OnCreated();
            if (Lifecycle == ItemLifecycle.Destroyed)
                throw new InvalidOperationException("Item was destroyed during construction.");
        }
        if (Shape.Grid == null) throw new InvalidOperationException("Item shape has no footprint: " + Definition.Id.FullId);
        Lifecycle = ItemLifecycle.Alive;
    }

    private void SetText(ref string field, string value)
    {
        Runtime?.RequireMainThread();
        if (Lifecycle == ItemLifecycle.Destroyed) throw new ObjectDisposedException(nameof(GameItem));
        if (field == value) return;
        field = value;
        Components.NotifyInformationChanged();
    }

    public void Mount(ItemRuntimeContext context)
    {
        if (context == null) throw new ArgumentNullException(nameof(context));
        context.RequireMainThread();
        if (Lifecycle != ItemLifecycle.Alive) throw new InvalidOperationException("Only initialized, live data can be mounted.");
        if (MountState == ItemMountState.Mounted && ReferenceEquals(Runtime, context)) return;
        if (MountState != ItemMountState.Unmounted) throw new InvalidOperationException("Unmount existing or incomplete bindings before mounting.");
        Runtime = context; MountState = ItemMountState.Mounting;
        try
        {
            while (runtimeBindingCount < runtimeComponents.Length)
                runtimeComponents[runtimeBindingCount++].OnMount(context);
            MountState = ItemMountState.Mounted;
        }
        catch (Exception mountError)
        {
            try { ReleaseRuntimeBindings(); }
            catch (Exception cleanupError) { throw new AggregateException(mountError, cleanupError); }
            throw;
        }
    }

    public void Unmount()
    {
        if (Runtime == null) return;
        Runtime.RequireMainThread();
        if (MountState == ItemMountState.Mounting || MountState == ItemMountState.Unmounting)
            throw new InvalidOperationException("Runtime binding transitions cannot be reentered.");
        ReleaseRuntimeBindings();
    }
    private void ReleaseRuntimeBindings()
    {
        MountState = ItemMountState.Unmounting;
        try
        {
            while (runtimeBindingCount > 0)
            {
                runtimeComponents[runtimeBindingCount - 1].OnUnmount();
                runtimeBindingCount--;
            }
            Runtime = null; MountState = ItemMountState.Unmounted;
        }
        catch { MountState = ItemMountState.Faulted; throw; } // retain the thread restriction until external cleanup succeeds
    }

    /// <summary>The logical holder calls this once; views and incidental references do not drive it.</summary>
    public void OnFixedUpdate(double elapsedSeconds)
    {
        if (Lifecycle != ItemLifecycle.Alive) return;
        Runtime?.RequireMainThread();
        if (double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds) || elapsedSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(elapsedSeconds));
        var updates = fixedComponents;
        for (int i = 0; i < updates.Length && Lifecycle == ItemLifecycle.Alive; i++)
            updates[i].OnFixedUpdate(elapsedSeconds);
    }

    public void Destroy()
    {
        if (Lifecycle == ItemLifecycle.Destroyed) return;
        using var transfer = ItemPossession.BeginTransfer();
        if (Runtime != null) Unmount();
        ItemPossession.Transfer(this, null);
        Lifecycle = ItemLifecycle.Destroyed;
        List<Exception> errors = null;
        for (int i = lifecycleComponents.Length - 1; i >= 0; i--)
        {
            try
            {
                if (lifecycleComponents[i] is ItemComponent owned && owned.WasAttached && !ReferenceEquals(owned.Owner, this)) continue;
                lifecycleComponents[i].OnDestroyed();
            }
            catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
        }
        lifecycleComponents = Array.Empty<IItemComponentLifecycle>();
        fixedComponents = Array.Empty<IFixedUpdatable>();
        runtimeComponents = Array.Empty<IItemRuntimeLifecycle>();
        try { Components.Clear(); }
        catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
        Shape = null;
        unitValueSource = null;
        Categories.Clear();
        var listeners = Destroyed;
        Destroyed = null;
        if (listeners != null)
            foreach (Action<IGameItem> listener in listeners.GetInvocationList())
            {
                try { listener(this); }
                catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
            }
        if (errors != null) throw new AggregateException("Component cleanup failed.", errors);
    }

    public void Dispose() => Destroy();
}
