using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Items;

/// <summary>Per-instance assembly. Register every public capability explicitly.</summary>
public sealed class ItemBuilder
{
    public IItemFactory Factory { get; }
    public ItemBuilder(IItemFactory factory = null) { Factory = factory; }
    private Dictionary<Type, IItemComponent> bindings = new Dictionary<Type, IItemComponent>();
    private List<IItemComponent> components = new List<IItemComponent>();
    private List<(IItemComponent Target, IItemInfoProvider Source)> infoDefaults;

    internal void AddDefaultInfo(IItemComponent target, IItemInfoProvider source) =>
        (infoDefaults ??= new List<(IItemComponent, IItemInfoProvider)>()).Add((target, source));

    public void Add<T>(IItemComponent component) where T : class, IComponent => Bind<T>(component, false);

    /// <summary>Install or replace one contract during assembly. Other bindings keep their implementations.</summary>
    public void Set<T>(IItemComponent component) where T : class, IComponent => Bind<T>(component, true);

    private void Bind<T>(IItemComponent component, bool replace) where T : class, IComponent
    {
        EnsureOpen();
        if (component == null) throw new ArgumentNullException(nameof(component));
        if (!(component is T)) throw new ArgumentException("Component does not implement the registered contract.", nameof(component));
        // Static and dynamic declarations both fill the same required shape slot.
        var contract = typeof(T) == typeof(IDynamicItemShape) ? typeof(IItemShape) : typeof(T);
        if (component is ItemComponent owned && owned.WasAttached)
            throw new InvalidOperationException("Owned components cannot be reused.");
        if (component is IStatelessComponent && component is IItemStateComponent)
            throw new ArgumentException("Stateless components cannot declare item-instance persistence.", nameof(component));
        if (component is ISharableComponent &&
            (component is IItemOwnedComponent || component is IItemComponentLifecycle || component is IItemRuntimeLifecycle ||
             component is IUpdatable || component is IFixedUpdatable || component is ILateUpdatable))
            throw new ArgumentException("Shared components cannot have an owner or per-item lifecycle/update callbacks.", nameof(component));
        if (bindings.TryGetValue(contract, out var previous))
        {
            if (!replace) throw new InvalidOperationException("Component contract already registered: " + contract);
            if (ReferenceEquals(previous, component)) return;
            if (contract == typeof(IItemShape)) Remove<IItemShape>();
            else Remove<T>();
        }
        bindings.Add(contract, component);
        if (contract == typeof(IItemShape) && component is IDynamicItemShape)
            bindings.Add(typeof(IDynamicItemShape), component);
        if (!ContainsReference(component)) components.Add(component);
    }

    public bool TryGet<T>(out T component) where T : class, IComponent
    {
        EnsureOpen();
        if (bindings.TryGetValue(typeof(T), out var found))
        {
            component = (T)(IComponent)found;
            return true;
        }
        component = null;
        return false;
    }

    /// <summary>Remove one contract. Both shape interfaces refer to the same slot.
    /// A component with other bindings remains in the assembly.</summary>
    public bool Remove<T>() where T : class, IComponent
    {
        EnsureOpen();
        if (!bindings.TryGetValue(typeof(T), out var component)) return false;
        bindings.Remove(typeof(T));
        if (typeof(T) == typeof(IItemShape)) bindings.Remove(typeof(IDynamicItemShape));
        else if (typeof(T) == typeof(IDynamicItemShape)) bindings.Remove(typeof(IItemShape));
        foreach (var entry in bindings)
            if (ReferenceEquals(entry.Value, component)) return true;
        for (int i = 0; i < components.Count; i++)
            if (ReferenceEquals(components[i], component)) { components.RemoveAt(i); break; }
        return true;
    }

    internal GameItem Build(ItemDefinition definition, int instanceId, ItemInfoRule[] registeredInfo, CategoryRegistry registry)
    {
        EnsureOpen();
        if (!bindings.ContainsKey(typeof(IItemShape)))
            throw new InvalidOperationException("Item definition did not assemble a shape: " + definition.Id.FullId);
        var itemBindings = bindings;
        var itemComponents = components.ToArray();
        var info = ItemInformation.Bind(itemComponents, registeredInfo, infoDefaults);
        bindings = null;
        components = null;
        infoDefaults = null;
        return new GameItem(definition, instanceId, registry, itemBindings, itemComponents, info);
    }
    internal void Abort()
    {
        if (components == null) return; // Build has already transferred ownership.
        var abandoned = components;
        components = null; bindings = null;
        List<Exception> errors = null;
        for (int i = abandoned.Count - 1; i >= 0; i--)
            try
            {
                // Reentrant assembly may have attached this owned object elsewhere after Add.
                if (abandoned[i] is ItemComponent owned && owned.WasAttached) continue;
                if (abandoned[i] is IItemComponentLifecycle lifecycle) lifecycle.OnDestroyed();
            }
            catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
        if (errors != null) throw new AggregateException("Item assembly cleanup failed.", errors);
    }

    private bool ContainsReference(IItemComponent component)
    {
        foreach (var existing in components)
            if (ReferenceEquals(existing, component)) return true;
        return false;
    }

    private void EnsureOpen()
    {
        if (bindings == null) throw new InvalidOperationException("Item assembly has already completed.");
    }
}
