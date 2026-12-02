using System;
using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Items;

/// <summary>Public capability interfaces inherit this marker.</summary>
public interface IItemComponent : IComponent { }

public interface IItemOwnedComponent : IItemComponent
{
    IGameItem Owner { get; }
}

/// <summary>No item-instance persistent state. Definition/resource references may be shared as data.</summary>
public interface IStatelessComponent : IItemComponent { }

/// <summary>May be reused across hosts. No owner, per-item lifetime, state serialization or periodic update.</summary>
public interface ISharableComponent : IStatelessComponent { }

/// <summary>Private initial state for a newly constructed item. Restoring an item skips this callback.</summary>
public interface IItemNewInstanceInitializer : IItemOwnedComponent
{
    /// <summary>Called once after assembly and before definition initializers, only for newly created items.</summary>
    void InitializeNew();
}

/// <summary>Optional private-data initialization/cleanup. Does not require or supply an owner.</summary>
public interface IItemComponentLifecycle : IItemComponent
{
    void OnCreated();
    void OnDestroyed();
}

/// <summary>Optional external runtime/Unity connections. Called only by main-thread Mount/Unmount.</summary>
public interface IItemRuntimeLifecycle : IItemComponent
{
    void OnMount(ProbablyOverhaul.Runtime.ItemRuntimeContext context);
    void OnUnmount();
}

/// <summary>A component has one owner and one lifetime, even with several capability bindings.</summary>
public abstract class ItemComponent : IItemOwnedComponent, IItemComponentLifecycle
{
    private bool wasAttached;
    public IGameItem Owner { get; private set; }
    internal bool WasAttached => wasAttached;

    /// <summary>Publish a committed data change to readers of this item.</summary>
    protected void MarkDataChanged() => Owner?.Components.NotifyInformationChanged();

    internal void Attach(IGameItem owner)
    {
        if (wasAttached) throw new InvalidOperationException("A component instance cannot be shared or reused.");
        wasAttached = true;
        Owner = owner;
    }

    internal void Start() => OnCreated();
    void IItemComponentLifecycle.OnCreated() => Start();
    void IItemComponentLifecycle.OnDestroyed() => Release();

    internal void Release()
    {
        try { OnDestroyed(); }
        finally { Owner = null; }
    }

    /// <summary>Private data is ready. Internal subscriptions/synchronization may run on a worker during batch creation; no Unity/global-bus access.</summary>
    protected virtual void OnCreated() { }

    /// <summary>Release owned data/subscriptions, also after failed assembly (Owner may still be null). Unpublished data cleanup may run on a worker.</summary>
    protected virtual void OnDestroyed() { }
}
