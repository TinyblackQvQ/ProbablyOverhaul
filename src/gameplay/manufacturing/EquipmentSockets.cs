using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Manufacturing;

public enum EquipmentSocketKind { Stock, Rail, Magazine, Underbarrel, Barrel, Special }

public enum SuppressionLevel { None, Makeshift, Regular }

/// <summary>Mount geometry uses the unrotated inventory grid. A missing mount rejects parts that require it.</summary>
public interface IEquipmentMounts : IItemComponent
{
    (int X, int Y)? BarrelAnchor { get; }
    ResourceId? MagazineType { get; }
    bool StockMount { get; }
    int ForegripX { get; }
}

public sealed class EquipmentMounts : IEquipmentMounts, ISharableComponent
{
    public (int X, int Y)? BarrelAnchor { get; }
    public ResourceId? MagazineType { get; }
    public bool StockMount { get; }
    public int ForegripX { get; }
    public EquipmentMounts((int X, int Y)? barrelAnchor = null, ResourceId? magazineType = null, bool stockMount = false, int foregripX = 0)
    {
        if (barrelAnchor is { } point && (point.X < 0 || point.Y < 0)) throw new ArgumentOutOfRangeException(nameof(barrelAnchor));
        if (magazineType.HasValue && magazineType.Value.Kind != "magazine_type") throw new ArgumentException("Expected a magazine type.", nameof(magazineType));
        BarrelAnchor = barrelAnchor;
        if (foregripX < 0) throw new ArgumentOutOfRangeException(nameof(foregripX));
        MagazineType = magazineType;
        StockMount = stockMount;
        ForegripX = foregripX;
    }
}

/// <summary>Add this part’s occupied cells to the unrotated, unmirrored footprint, retaining the body at (0, 0).</summary>
public interface IEquipmentFootprint : IItemComponent
{
    ShapeGrid Apply(IGameItem equipment, IGameItem part, ShapeGrid body);
}

/// <summary>Optional sound suppression contributed by an installed attachment.</summary>
public sealed class EquipmentSuppressor : ISharableComponent
{
    public SuppressionLevel Level { get; }
    public EquipmentSuppressor(SuppressionLevel level) => Level = level;
}

public interface IEquipmentAttachment : IItemComponent
{
    EquipmentSocketKind Socket { get; }
    ResourceId? ExclusiveGroup { get; }
    bool Fits(IGameItem equipment);
    int Percent(EquipmentRating rating);
    int Flat(EquipmentRating rating);
}

/// <summary>A holder may limit work on its direct item or on equipment inside that item.
/// A removal identifies the exact installed part through <c>removing</c>.</summary>
public interface IEquipmentWorkPolicy
{
    bool AllowsEquipmentWork(IGameItem heldItem, IGameItem equipment, IGameItem supply, IGameItem removing);
}

public static class EquipmentWork
{
    /// <summary>Checked on an equipment operation. Only the direct chain of enclosing holders is visited.</summary>
    public static bool IsAllowed(IGameItem equipment, IGameItem supply, IGameItem removing = null)
    {
        if (equipment?.Lifecycle != ItemLifecycle.Alive) return false;
        for (var item = equipment; item != null;)
        {
            var holder = item.ImmediateHolder();
            if (holder is IEquipmentWorkPolicy policy && !policy.AllowsEquipmentWork(item, equipment, supply, removing)) return false;
            item = (holder as IItemOwnedComponent)?.Owner;
        }
        return true;
    }
}

internal sealed class EquipmentSockets : ItemComponent, IItemSockets, Trading.ITradeContents, ISlotStorageOwner,
    IItemDocumentStateComponent, IItemRuntimeLifecycle, IFixedUpdatable, IDynamicItemShape, IItemFlip
{
    private static readonly EquipmentSocketKind[] Layout = {
        EquipmentSocketKind.Stock, EquipmentSocketKind.Rail, EquipmentSocketKind.Magazine, EquipmentSocketKind.Underbarrel,
        EquipmentSocketKind.Barrel, EquipmentSocketKind.Special, EquipmentSocketKind.Special, EquipmentSocketKind.Special };
    private readonly IItemFactory factory;
    private SlotStorage storage;
    private readonly ShapeGrid body;
    private ShapeGrid assembled;
    private int rotation;
    public int Rotation { get => rotation; set { ShapeGrid.ValidateRotation(value); rotation = value; } }
    public bool Flipped { get; set; }
    public IItemFlip Flip => this;
    public ShapeGrid Grid => Flipped ? assembled.Mirrored() : assembled;
    internal SuppressionLevel Suppression
    {
        get
        {
            var level = SuppressionLevel.None;
            foreach (var part in storage.Items)
            {
                if (part.TryGet<EquipmentSuppressor>(out var suppressor) && suppressor.Level > level) level = suppressor.Level;
            }
            return level;
        }
    }
    public IReadOnlyList<IItemSocket> Sockets { get; }
    public IEnumerable<IGameItem> PhysicalChildren => ContainedItems;
    public IEnumerable<IGameItem> ContainedItems => storage.Items;
    internal EquipmentSockets(IItemFactory factory, ShapeGrid body)
    {
        this.factory = factory;
        this.body = assembled = body;
        storage = new SlotStorage(Layout.Select(_ => new BasicSlot()), this);
        Sockets = Array.AsReadOnly<IItemSocket>(Enumerable.Range(0, Layout.Length).Select(i => new Socket(this, i)).ToArray());
    }
    private sealed class Socket : IItemSocket
    {
        private readonly EquipmentSockets host;
        private readonly int index;
        internal Socket(EquipmentSockets host, int index) { this.host = host; this.index = index; }
        public IGameItem Installed => host.storage.GetSlot(index).Item;
        public bool CanInstall(IGameItem item) => Installed == null && EquipmentWork.IsAllowed(host.Owner, item) && host.Fits(host.storage, index, item) &&
            host.CanResize(host.Project(host.storage, index, item), item);
        public bool TryInstall(IGameItem item) => item != null && host.Change(index, item, out _);
        public bool TryRemove(out IGameItem item) => host.Change(index, null, out item);
    }

    private ShapeGrid Project(SlotStorage layout, int changedIndex = -1, IGameItem replacement = null)
    {
        var shape = body;
        // Compose the rear mount last, since it can move the body to the right.
        for (int step = 1; step <= Layout.Length; step++)
        {
            int i = step == Layout.Length ? 0 : step;
            var part = i == changedIndex ? replacement : layout.GetSlot(i).Item;
            if (part?.Lifecycle == ItemLifecycle.Alive && part.TryGet<IEquipmentFootprint>(out var modifier))
                shape = modifier.Apply(Owner, part, shape) ?? throw new InvalidOperationException("Missing equipment footprint.");
        }
        return shape;
    }

    private bool CanResize(ShapeGrid shape, IGameItem vacating = null) =>
        Owner.CanChangeShape(Flipped ? shape.Mirrored() : shape, Rotation, vacating);

    private bool Change(int index, IGameItem next, out IGameItem removed)
    {
        removed = null;
        var previous = storage.GetSlot(index).Item;
        if (!EquipmentWork.IsAllowed(Owner, next, next == null ? previous : null)) return false;
        if (next == null ? previous == null : previous != null || !Fits(storage, index, next)) return false;
        var shape = Project(storage, index, next);
        if (!CanResize(shape)) return false;
        var original = assembled;
        var previousPossession = previous?.Components.Possession;
        bool committed = false;
        try
        {
            if (next != null ? !storage.TryPutSingle(next, index) : !storage.TryExport(index, out _)) return false;
            if (!Owner.TryChangeShape(Flipped ? shape.Mirrored() : shape, Rotation, () => assembled = shape)) return false;
            if (next != null) next.Destroyed += OnPartDestroyed;
            else previous.Destroyed -= OnPartDestroyed;
            removed = previous;
            return committed = true;
        }
        finally
        {
            if (!committed)
            {
                assembled = original;
                if (next != null && storage.ContainsItem(next)) storage.TryExport(index, out _);
                if (previous != null && !storage.ContainsItem(previous))
                {
                    if (!storage.TryPutSingle(previous, index)) throw new InvalidOperationException("Could not restore installed attachment.");
                    ItemPossession.Transfer(previous, previousPossession);
                }
            }
        }
    }

    private void OnPartDestroyed(IGameItem part)
    {
        if (Owner?.Lifecycle != ItemLifecycle.Alive) return;
        var shape = Project(storage);
        if (!Owner.TryShrinkShape(Flipped ? shape.Mirrored() : shape, () => assembled = shape))
            throw new InvalidOperationException("Removing this attachment produced an incompatible footprint.");
    }

    private bool Fits(SlotStorage layout, int index, IGameItem item)
    {
        if (item?.Lifecycle != ItemLifecycle.Alive || !item.TryGet<IEquipmentAttachment>(out var part) ||
            part.Socket != Layout[index] || !part.Fits(Owner) || ContainsOwner(item)) return false;
        foreach (var other in layout.Items)
        {
            if (part.Socket == EquipmentSocketKind.Special && item.Definition.Id.Equals(other.Definition.Id)) return false;
            if (part.ExclusiveGroup != null && part.ExclusiveGroup.Equals(other.Get<IEquipmentAttachment>().ExclusiveGroup)) return false;
        }
        return true;
    }
    private bool ContainsOwner(IGameItem item) => ReferenceEquals(item, Owner) ||
        (item.Components.Contents?.PhysicalChildren is { } held && held.Any(ContainsOwner));
    internal void Modifiers(EquipmentRating rating, out long percent, out long flat)
    {
        percent = flat = 0;
        for (int i = 0; i < Layout.Length; i++)
        {
            var item = storage.GetSlot(i).Item;
            if (item == null) continue;
            var mod = item.Get<IEquipmentAttachment>();
            percent += mod.Percent(rating);
            flat += mod.Flat(rating);
        }
    }
    protected override void OnCreated() => storage.Start();
    protected override void OnDestroyed() => storage.DestroyContents();
    public void OnMount(ItemRuntimeContext context) => storage.Mount(context);
    public void OnUnmount() => storage.Unmount();
    public void OnFixedUpdate(double elapsedSeconds) => storage.OnFixedUpdate(elapsedSeconds);
    public string StateKey => "probablystolen::component/equipment_sockets";
    public int SchemaVersion => 1;
    public JObject SaveData() => SaveData(factory);
    public JObject SaveData(IItemFactory operation) => new JObject { ["rotation"] = Rotation, ["flipped"] = Flipped, ["parts"] = new JArray(storage.Contents.Select(
        placement => new JObject { ["slot"] = placement.MainIndex, ["item"] = operation.Save(placement.Item) })) };
    public void ReadData(JObject data, int version) => ReadData(data, version, factory);
    public void ReadData(JObject data, int version, IItemFactory operation)
    {
        using var possessionTransfer = ItemPossession.BeginTransfer();
        if (version != 1 || data?["parts"] is not JArray parts || parts.Count > Layout.Length)
            throw new ArgumentException("Invalid equipment slots.");
        int nextRotation = (int)data["rotation"];
        ShapeGrid.ValidateRotation(nextRotation);
        bool nextFlip = (bool)data["flipped"];
        var incoming = new SlotStorage(Layout.Select(_ => new BasicSlot()));
        try
        {
            foreach (var entry in parts)
            {
                int at = (int)entry["slot"];
                if ((uint)at >= Layout.Length) throw new ArgumentException("Unknown equipment slot.");
                var part = operation.Restore((JObject)entry["item"]);
                bool installed = false;
                try { installed = Fits(incoming, at, part) && incoming.TryPutSingle(part, at); }
                finally { if (!installed) part.Destroy(); }
                if (!installed) throw new ArgumentException("Incompatible saved attachment.");
            }
            var shape = Project(incoming);
            if (!Owner.CanChangeShape(nextFlip ? shape.Mirrored() : shape, nextRotation))
                throw new ArgumentException("Restored attachments do not fit the enclosing grid.");
            incoming.Holder = this;
            if (Owner.Lifecycle == ItemLifecycle.Alive) incoming.Start();
            if (Owner.Runtime != null) incoming.Mount(Owner.Runtime);
            var previous = storage;
            if (!Owner.TryChangeShape(nextFlip ? shape.Mirrored() : shape, nextRotation, () =>
                { assembled = shape; Rotation = nextRotation; Flipped = nextFlip; }))
                throw new ArgumentException("The enclosing grid rejected restored attachments.");
            storage = incoming;
            incoming = null;
            foreach (var part in previous.Items) part.Destroyed -= OnPartDestroyed;
            foreach (var part in storage.Items) part.Destroyed += OnPartDestroyed;
            previous.Holder = null;
            previous.DestroyContents();
            MarkDataChanged();
        }
        finally { incoming?.DestroyContents(); }
    }
}
