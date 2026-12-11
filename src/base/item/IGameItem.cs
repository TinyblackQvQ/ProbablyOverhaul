using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Items;

/// <summary>An item instance. Rendering, placement and simulation are separate systems.</summary>
public interface IGameItem : IComponentHost, IDisposable, IFixedUpdatable
{
    int InstanceId { get; }
    ItemDefinition Definition { get; }
    /// <summary>Persistent title of this individual item. Null denotes an unowned item.</summary>
    ResourceId? OwnerId { get; }
    /// <summary>Assign this item's title. Its inventory, contents and active possession index are independent.</summary>
    void TransferOwnership(ResourceId? ownerId);
    /// <summary>The current intrinsic or overridden unit value before percentage contributions.</summary>
    long BaseUnitValue { get; }
    /// <summary>The current unit value including active price contributions.</summary>
    long UnitValue { get; }
    /// <summary>Contribute percentage points to this item's dynamic unit price.</summary>
    IModifiableProperty<long, int> UnitPrice { get; }
    string DisplayName { get; }
    string Description { get; }
    /// <summary>Instance text. Assign null to inherit the definition again.</summary>
    string CustomName { get; set; }
    string CustomDescription { get; set; }
    /// <summary>Required on a live item. The factory binds the shape supplied by the definition before publishing the instance.</summary>
    IItemShape Shape { get; }
    /// <summary>The assembled storage instance, or null when this item has no storage.</summary>
    IItemStorageAccess Storage { get; }
    ItemCategories Categories { get; }
    ItemComponents Components { get; }
    ItemLifecycle Lifecycle { get; }
    ItemMountState MountState { get; }
    ItemRuntimeContext Runtime { get; }
    bool IsMounted { get; }
    void Mount(ItemRuntimeContext context);
    void Unmount();
    /// <summary>Delivered synchronously on the caller of Destroy, including workers cleaning unpublished private items.</summary>
    event Action<IGameItem> Destroyed;
    void Destroy();
}

/// <summary>An item that accepts a per-instance unit value. Null restores the item's calculated value.</summary>
public interface IItemValueOverride
{
    long? CustomUnitValue { get; set; }
}

public enum ItemLifecycle { Constructing, Alive, Destroyed }
public enum ItemMountState { Unmounted, Mounting, Mounted, Unmounting, Faulted }
