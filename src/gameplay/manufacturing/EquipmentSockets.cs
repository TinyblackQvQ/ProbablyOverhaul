using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Manufacturing;

public enum EquipmentSocketKind { Stock, Rail, Magazine, Underbarrel, Barrel, Special }

public enum SuppressionLevel { None, Makeshift, Regular }

/// <summary>Stable resource identifiers for equipment socket types, mapping built-in <see cref="EquipmentSocketKind"/> values and allowing custom socket types.</summary>
public static class EquipmentSocketTypes
{
    public static readonly ResourceId Stock = Socket("stock");
    public static readonly ResourceId Rail = Socket("rail");
    public static readonly ResourceId Magazine = Socket("magazine");
    public static readonly ResourceId Underbarrel = Socket("underbarrel");
    public static readonly ResourceId Barrel = Socket("barrel");
    public static readonly ResourceId Special = Socket("special");

    private static ResourceId Socket(string id) => new(ResourceId.VanillaSource, "equipment_socket", id);

    public static ResourceId FromKind(EquipmentSocketKind kind) => kind switch
    {
        EquipmentSocketKind.Stock => Stock,
        EquipmentSocketKind.Rail => Rail,
        EquipmentSocketKind.Magazine => Magazine,
        EquipmentSocketKind.Underbarrel => Underbarrel,
        EquipmentSocketKind.Barrel => Barrel,
        EquipmentSocketKind.Special => Special,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static EquipmentSocketKind? ToKind(ResourceId id)
    {
        if (id.Equals(Stock)) return EquipmentSocketKind.Stock;
        if (id.Equals(Rail)) return EquipmentSocketKind.Rail;
        if (id.Equals(Magazine)) return EquipmentSocketKind.Magazine;
        if (id.Equals(Underbarrel)) return EquipmentSocketKind.Underbarrel;
        if (id.Equals(Barrel)) return EquipmentSocketKind.Barrel;
        if (id.Equals(Special)) return EquipmentSocketKind.Special;
        return null;
    }

    public static ResourceId Resolve(IEquipmentAttachment attachment)
    {
        if (attachment == null) throw new ArgumentNullException(nameof(attachment));
        return attachment is IEquipmentSocketAttachment typed ? typed.SocketType : FromKind(attachment.Socket);
    }
}

/// <summary>Structural description of one open socket slot on a piece of equipment, independent of attachment rules.</summary>
public readonly struct EquipmentSlotSpec
{
    public static IReadOnlyList<EquipmentSlotSpec> VanillaDefault { get; } = Array.AsReadOnly(new[]
    {
        new EquipmentSlotSpec(EquipmentSocketTypes.Stock, allowDuplicateDefinition: false, shiftBody: true, layerOrder: -10),
        new EquipmentSlotSpec(EquipmentSocketTypes.Rail, allowDuplicateDefinition: false, layerOrder: 10),
        new EquipmentSlotSpec(EquipmentSocketTypes.Magazine, allowDuplicateDefinition: false, layerOrder: 20),
        new EquipmentSlotSpec(EquipmentSocketTypes.Underbarrel, allowDuplicateDefinition: false, layerOrder: 30),
        new EquipmentSlotSpec(EquipmentSocketTypes.Barrel, allowDuplicateDefinition: false, layerOrder: 40),
        new EquipmentSlotSpec(EquipmentSocketTypes.Special, allowDuplicateDefinition: false, layerOrder: 50),
        new EquipmentSlotSpec(EquipmentSocketTypes.Special, allowDuplicateDefinition: false, layerOrder: 50),
        new EquipmentSlotSpec(EquipmentSocketTypes.Special, allowDuplicateDefinition: false, layerOrder: 50)
    });

    public ResourceId SocketType { get; }
    public IReadOnlyList<ResourceId> AcceptSocketTypes { get; }
    public IReadOnlyList<ResourceId> AcceptCategories { get; }
    public IReadOnlyList<ResourceId> AcceptItems { get; }
    public bool AllowDuplicateDefinition { get; }
    public bool ShiftBody { get; }
    public int LayerOrder { get; }
    public (float X, float Y) Anchor { get; }

    public EquipmentSlotSpec(
        ResourceId socketType,
        bool allowDuplicateDefinition = false,
        bool shiftBody = false,
        int layerOrder = 50,
        (float X, float Y) anchor = default,
        IEnumerable<ResourceId> acceptSocketTypes = null,
        IEnumerable<ResourceId> acceptCategories = null,
        IEnumerable<ResourceId> acceptItems = null)
    {
        if (socketType.Kind != "equipment_socket") throw new ArgumentException("Expected an equipment socket type.", nameof(socketType));
        SocketType = socketType;
        AllowDuplicateDefinition = allowDuplicateDefinition;
        ShiftBody = shiftBody;
        LayerOrder = layerOrder;
        Anchor = anchor;
        AcceptSocketTypes = NormalizeIds(acceptSocketTypes, "equipment_socket");
        AcceptCategories = NormalizeIds(acceptCategories, "category");
        AcceptItems = NormalizeIds(acceptItems, "item");
    }

    public EquipmentSlotSpec(
        EquipmentSocketKind kind,
        bool allowDuplicateDefinition = false,
        bool? shiftBody = null,
        int? layerOrder = null,
        (float X, float Y) anchor = default,
        IEnumerable<ResourceId> acceptSocketTypes = null,
        IEnumerable<ResourceId> acceptCategories = null,
        IEnumerable<ResourceId> acceptItems = null)
        : this(
            EquipmentSocketTypes.FromKind(kind),
            allowDuplicateDefinition,
            shiftBody ?? (kind == EquipmentSocketKind.Stock),
            layerOrder ?? DefaultLayerOrder(kind),
            anchor,
            acceptSocketTypes,
            acceptCategories,
            acceptItems)
    { }

    public EquipmentSlotSpec WithAnchor(float x, float y) =>
        new(SocketType, AllowDuplicateDefinition, ShiftBody, LayerOrder, (x, y), AcceptSocketTypes, AcceptCategories, AcceptItems);

    public EquipmentSlotSpec WithSocketTypes(params ResourceId[] socketTypes) =>
        new(SocketType, AllowDuplicateDefinition, ShiftBody, LayerOrder, Anchor, socketTypes, AcceptCategories, AcceptItems);

    public EquipmentSlotSpec WithCategories(params ResourceId[] categories) =>
        new(SocketType, AllowDuplicateDefinition, ShiftBody, LayerOrder, Anchor, AcceptSocketTypes, categories, AcceptItems);

    public EquipmentSlotSpec WithItems(params ResourceId[] items) =>
        new(SocketType, AllowDuplicateDefinition, ShiftBody, LayerOrder, Anchor, AcceptSocketTypes, AcceptCategories, items);

    public bool AcceptsSocketType(ResourceId socketType)
    {
        if (SocketType.Equals(socketType)) return true;
        if (AcceptSocketTypes == null) return false;
        for (int i = 0; i < AcceptSocketTypes.Count; i++)
            if (AcceptSocketTypes[i].Equals(socketType)) return true;
        return false;
    }

    public bool AcceptsItem(IGameItem item, out IEquipmentAttachment attachment)
    {
        attachment = null;
        if (item == null) return false;
        if (item.TryGet(out attachment) && AcceptsSocketType(EquipmentSocketTypes.Resolve(attachment)))
            return true;
        if (AcceptItems != null)
            for (int i = 0; i < AcceptItems.Count; i++)
                if (AcceptItems[i].Equals(item.Definition.Id)) return true;
        if (AcceptCategories != null)
            for (int i = 0; i < AcceptCategories.Count; i++)
                if (item.Categories.Contains(AcceptCategories[i])) return true;
        return false;
    }

    private static IReadOnlyList<ResourceId> NormalizeIds(IEnumerable<ResourceId> ids, string expectedKind)
    {
        if (ids == null) return Array.Empty<ResourceId>();
        var list = new List<ResourceId>();
        foreach (var id in ids)
        {
            if (id.Kind != expectedKind) throw new ArgumentException($"Expected a {expectedKind} ID: {id}.");
            if (!list.Contains(id)) list.Add(id);
        }
        return list.Count == 0 ? Array.Empty<ResourceId>() : Array.AsReadOnly(list.ToArray());
    }

    private static int DefaultLayerOrder(EquipmentSocketKind kind) => kind switch
    {
        EquipmentSocketKind.Stock => -10,
        EquipmentSocketKind.Rail => 10,
        EquipmentSocketKind.Magazine => 20,
        EquipmentSocketKind.Underbarrel => 30,
        EquipmentSocketKind.Barrel => 40,
        _ => 50
    };
}

/// <summary>Editable socket list for one equipment item before registration publishes and freezes layouts.</summary>
public sealed class EquipmentSocketLayout
{
    private readonly List<EquipmentSlotSpec> slots = new();
    private bool frozen;
    private IReadOnlyList<EquipmentSlotSpec> snapshot;

    public bool IsFrozen => frozen;
    public IReadOnlyList<EquipmentSlotSpec> Slots => frozen ? snapshot : slots;

    private void RequireEditable()
    {
        if (frozen) throw new InvalidOperationException("Equipment socket layouts are frozen.");
    }

    public EquipmentSocketLayout Add(EquipmentSlotSpec slot)
    {
        RequireEditable();
        slots.Add(slot);
        return this;
    }

    public EquipmentSocketLayout Add(ResourceId socketType, bool allowDuplicateDefinition = false, bool shiftBody = false,
        int layerOrder = 50, (float X, float Y) anchor = default) =>
        Add(new EquipmentSlotSpec(socketType, allowDuplicateDefinition, shiftBody, layerOrder, anchor));

    public EquipmentSocketLayout Add(EquipmentSocketKind kind, bool allowDuplicateDefinition = false, bool? shiftBody = null,
        int? layerOrder = null, (float X, float Y) anchor = default) =>
        Add(new EquipmentSlotSpec(kind, allowDuplicateDefinition, shiftBody, layerOrder, anchor));

    public EquipmentSocketLayout AddVanillaDefault()
    {
        RequireEditable();
        slots.AddRange(EquipmentSlotSpec.VanillaDefault);
        return this;
    }

    public EquipmentSocketLayout Insert(int index, EquipmentSlotSpec slot)
    {
        RequireEditable();
        slots.Insert(index, slot);
        return this;
    }

    public EquipmentSocketLayout Replace(int index, EquipmentSlotSpec slot)
    {
        RequireEditable();
        slots[index] = slot;
        return this;
    }

    public EquipmentSocketLayout RemoveAt(int index)
    {
        RequireEditable();
        slots.RemoveAt(index);
        return this;
    }

    public EquipmentSocketLayout SetAnchor(int index, float x, float y)
    {
        RequireEditable();
        slots[index] = slots[index].WithAnchor(x, y);
        return this;
    }

    public EquipmentSocketLayout SetAnchor(ResourceId socketType, float x, float y)
    {
        RequireEditable();
        if (socketType.Kind != "equipment_socket") throw new ArgumentException("Expected an equipment socket type.", nameof(socketType));
        for (int i = 0; i < slots.Count; i++)
            if (slots[i].SocketType.Equals(socketType))
                slots[i] = slots[i].WithAnchor(x, y);
        return this;
    }

    public EquipmentSocketLayout SetAnchor(EquipmentSocketKind kind, float x, float y) =>
        SetAnchor(EquipmentSocketTypes.FromKind(kind), x, y);

    internal IReadOnlyList<EquipmentSlotSpec> Freeze()
    {
        if (!frozen)
        {
            snapshot = Array.AsReadOnly(slots.ToArray());
            frozen = true;
        }
        return snapshot;
    }
}

/// <summary>Writer for declaring and extending open equipment socket tables during registration.</summary>
public sealed class EquipmentSocketLayoutWriter
{
    private readonly Dictionary<ResourceId, EquipmentSocketLayout> entries = new();
    private bool frozen;

    private void RequireEditable()
    {
        if (frozen) throw new InvalidOperationException("Equipment socket layout registration has closed.");
    }

    private static void ValidateEquipmentId(ResourceId equipmentId)
    {
        if (equipmentId.Kind != "item") throw new ArgumentException("Expected an item ID.", nameof(equipmentId));
    }

    public EquipmentSocketLayout Define(ResourceId equipmentId, Action<EquipmentSocketLayout> configure = null)
    {
        RequireEditable();
        ValidateEquipmentId(equipmentId);
        var layout = new EquipmentSocketLayout();
        entries[equipmentId] = layout;
        configure?.Invoke(layout);
        return layout;
    }

    public EquipmentSocketLayout DefineVanilla(ResourceId equipmentId, Action<EquipmentSocketLayout> configure = null) =>
        Define(equipmentId, layout =>
        {
            layout.AddVanillaDefault();
            configure?.Invoke(layout);
        });

    public EquipmentSocketLayout Edit(ResourceId equipmentId, Action<EquipmentSocketLayout> edit)
    {
        RequireEditable();
        ValidateEquipmentId(equipmentId);
        if (edit == null) throw new ArgumentNullException(nameof(edit));
        if (!entries.TryGetValue(equipmentId, out var layout))
            throw new KeyNotFoundException("Unknown equipment socket layout: " + equipmentId);
        edit(layout);
        return layout;
    }

    public EquipmentSocketLayout GetOrDefineVanilla(ResourceId equipmentId, Action<EquipmentSocketLayout> configure = null)
    {
        RequireEditable();
        ValidateEquipmentId(equipmentId);
        if (!entries.TryGetValue(equipmentId, out var layout))
        {
            layout = new EquipmentSocketLayout().AddVanillaDefault();
            entries.Add(equipmentId, layout);
        }
        configure?.Invoke(layout);
        return layout;
    }

    public bool TryGet(ResourceId equipmentId, out EquipmentSocketLayout layout) =>
        entries.TryGetValue(equipmentId, out layout);

    internal EquipmentSocketCatalog Freeze()
    {
        RequireEditable();
        frozen = true;
        var built = new Dictionary<ResourceId, IReadOnlyList<EquipmentSlotSpec>>(entries.Count);
        foreach (var pair in entries) built.Add(pair.Key, pair.Value.Freeze());
        return new EquipmentSocketCatalog(built);
    }
}

/// <summary>Published read-only registry of open equipment socket tables.</summary>
public sealed class EquipmentSocketCatalog
{
    private readonly Dictionary<ResourceId, IReadOnlyList<EquipmentSlotSpec>> layouts;

    internal EquipmentSocketCatalog(Dictionary<ResourceId, IReadOnlyList<EquipmentSlotSpec>> layouts) =>
        this.layouts = layouts;

    public bool TryGet(ResourceId equipmentId, out IReadOnlyList<EquipmentSlotSpec> slots) =>
        layouts.TryGetValue(equipmentId, out slots);

    public IReadOnlyList<EquipmentSlotSpec> Get(ResourceId equipmentId) =>
        TryGet(equipmentId, out var slots) ? slots : throw new KeyNotFoundException("Unknown equipment socket layout: " + equipmentId);

    public IReadOnlyList<EquipmentSlotSpec> GetOrDefault(ResourceId equipmentId) =>
        TryGet(equipmentId, out var slots) ? slots : EquipmentSlotSpec.VanillaDefault;
}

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

/// <summary>Expand the unrotated, unmirrored grid and report where its previous origin lies in the result.</summary>
public interface IEquipmentFootprint : IItemComponent
{
    ShapeGrid Apply(IGameItem equipment, IGameItem part, ShapeGrid body, out (int X, int Y) inputOffset);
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

/// <summary>Optional attachment extension declaring an open socket type by <see cref="ResourceId"/>.</summary>
public interface IEquipmentSocketAttachment : IEquipmentAttachment
{
    ResourceId SocketType { get; }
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

/// <summary>Reports parent-grid coordinates preventing an equipment item from growing when fitting an attachment.</summary>
public interface IEquipmentGrowthProbe : IItemComponent
{
    bool TryGetRefusedGrowthCells(IGameItem attachment, IList<(int X, int Y)> blockedCells);
}

public class EquipmentSockets : ItemComponent, IItemSockets, IEquipmentGrowthProbe, Trading.ITradeContents, ISlotStorageOwner,
    IItemDocumentStateComponent, IItemRuntimeLifecycle, IFixedUpdatable, IDynamicItemShape, IItemFlip
{
    public static readonly ContentFlow<EquipmentSocketLayoutWriter, EquipmentSocketCatalog> Layouts =
        new(new ResourceId(ResourceId.VanillaSource, "flow", "equipment_socket_layouts"));

    internal static FlowOrdering DefineFlow(RegistrationPlan plan)
    {
        var writer = new EquipmentSocketLayoutWriter();
        return plan.Define(Layouts,
            _ => writer,
            () => writer.Freeze());
    }

    private readonly EquipmentSlotSpec[] layout;
    private readonly IItemFactory factory;
    private readonly GunModPlacementRegistry placements;
    private SlotStorage storage;
    private readonly ShapeGrid body;
    private (ShapeGrid Grid, int BodyX, int BodyY) assembled;
    private int rotation;
    public int Rotation { get => rotation; set { ShapeGrid.ValidateRotation(value); rotation = value; } }
    public bool Flipped { get; set; }
    public IItemFlip Flip => this;
    public ShapeGrid Grid => Flipped ? assembled.Grid.Mirrored() : assembled.Grid;
    public ShapeGrid BodyShape => body;
    public (int X, int Y) BodyCellOffset => (assembled.BodyX, assembled.BodyY);
    public GunModPlacementRegistry Placements => placements;
    public IReadOnlyList<EquipmentSlotSpec> Layout { get; }
    private readonly long[] percentages = new long[(int)EquipmentRating.Accuracy + 1];
    private readonly long[] flatBonuses = new long[(int)EquipmentRating.Accuracy + 1];
    private int ratedVersion;
    private bool ratingsDirty = true;
    private SuppressionLevel suppression;
    public SuppressionLevel Suppression { get { RefreshRatings(); return suppression; } }
    public IReadOnlyList<IItemSocket> Sockets { get; }
    public IEnumerable<IGameItem> PhysicalChildren => ContainedItems;
    public IEnumerable<IGameItem> ContainedItems => storage.Items;
    public EquipmentSockets(IItemFactory factory, ShapeGrid body, IReadOnlyList<EquipmentSlotSpec> slots = null, GunModPlacementRegistry placements = null)
    {
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        this.body = body ?? throw new ArgumentNullException(nameof(body));
        this.placements = placements;
        var source = slots ?? EquipmentSlotSpec.VanillaDefault;
        layout = new EquipmentSlotSpec[source.Count];
        for (int i = 0; i < layout.Length; i++) layout[i] = source[i];
        Layout = Array.AsReadOnly(layout);
        assembled = (body, 0, 0);
        storage = CreateStorage(this);
        Sockets = Array.AsReadOnly<IItemSocket>(Enumerable.Range(0, layout.Length).Select(i => new Socket(this, i)).ToArray());
    }
    private SlotStorage CreateStorage(ISlotStorageOwner holder)
    {
        SlotStorage created = null;
        created = new SlotStorage(layout.Select(_ => new BasicSlot()), holder, () =>
        {
            if (ReferenceEquals(storage, created)) PartChanged();
        });
        return created;
    }

    private sealed class Socket : IItemSocket
    {
        private readonly EquipmentSockets host;
        private readonly int index;
        internal Socket(EquipmentSockets host, int index) { this.host = host; this.index = index; }
        public IGameItem Installed => host.storage.GetSlot(index).Item;
        public bool CanInstall(IGameItem item) => Installed == null && EquipmentWork.IsAllowed(host.Owner, item) && host.Fits(host.storage, index, item) &&
            host.CanResize(host.Project(host.storage, index, item).Grid, item);
        public bool TryInstall(IGameItem item) => item != null && host.Change(index, item, out _);
        public bool TryRemove(out IGameItem item) => host.Change(index, null, out item);
    }

    private (ShapeGrid Grid, int BodyX, int BodyY) Project(SlotStorage slots, int changedIndex = -1, IGameItem replacement = null)
    {
        var shape = body;
        int bodyX = 0, bodyY = 0;
        // Apply body-shifting rear mounts after standard mounts so offsets compose cleanly.
        ApplyProjectPass(slots, shiftBody: false, changedIndex, replacement, ref shape, ref bodyX, ref bodyY);
        ApplyProjectPass(slots, shiftBody: true, changedIndex, replacement, ref shape, ref bodyX, ref bodyY);
        return (shape, bodyX, bodyY);
    }

    private void ApplyProjectPass(SlotStorage slots, bool shiftBody, int changedIndex, IGameItem replacement,
        ref ShapeGrid shape, ref int bodyX, ref int bodyY)
    {
        for (int i = 0; i < layout.Length; i++)
        {
            var part = i == changedIndex ? replacement : slots.GetSlot(i).Item;
            if (part?.Lifecycle != ItemLifecycle.Alive) continue;
            var row = placements != null && Owner != null ? placements.Find(GunModPlacementCodec.FormatItemKey(Owner.Definition.Id), GunModPlacementCodec.FormatItemKey(part.Definition.Id)) : null;
            bool shiftsOrigin = row != null ? row.HasFootprint && (row.CellsX < 0 || row.CellsY < 0) : layout[i].ShiftBody;
            if (shiftsOrigin != shiftBody) continue;
            if (row != null)
            {
                if (!row.HasFootprint) continue;
                var expanded = GunModPlacementRegistry.ApplyPlacementFootprint(shape, row.CellsW, row.CellsH, bodyX + row.CellsX, bodyY + row.CellsY, out var delta);
                bodyX += delta.X;
                bodyY += delta.Y;
                shape = expanded;
                continue;
            }
            if (!part.TryGet<IEquipmentFootprint>(out var modifier)) continue;
            var next = modifier.Apply(Owner, part, shape, out var offset) ?? throw new InvalidOperationException("Missing equipment footprint.");
            if (offset.X < 0 || offset.X > next.Width - shape.Width || offset.Y < 0 || offset.Y > next.Height - shape.Height)
                throw new InvalidOperationException("The attachment footprint must contain its input at the declared offset.");
            bodyX += offset.X;
            bodyY += offset.Y;
            shape = next;
        }
    }

    private bool CanResize(ShapeGrid shape, IGameItem vacating = null) =>
        Owner.CanChangeShape(Flipped ? shape.Mirrored() : shape, Rotation, vacating);

    /// <summary>When <paramref name="attachment"/> matches an empty socket on this equipment but expanding the parent footprint is blocked, fills <paramref name="blockedCells"/> with the obstructing coordinates in the host grid.</summary>
    public bool TryGetRefusedGrowthCells(IGameItem attachment, IList<(int X, int Y)> blockedCells)
    {
        if (blockedCells == null) throw new ArgumentNullException(nameof(blockedCells));
        blockedCells.Clear();
        if (attachment == null || Owner == null || !EquipmentWork.IsAllowed(Owner, attachment)) return false;
        bool hasBlocked = false;
        for (int i = 0; i < layout.Length; i++)
        {
            if (storage.GetSlot(i).Item != null || !Fits(storage, i, attachment)) continue;
            var projected = Project(storage, i, attachment).Grid;
            var oriented = Flipped ? projected.Mirrored() : projected;
            if (Owner.CanChangeShape(oriented, Rotation, attachment))
            {
                blockedCells.Clear();
                return false;
            }
            if (!hasBlocked && Owner.TryCollectRefusedGrowth(oriented, Rotation, blockedCells, attachment))
                hasBlocked = true;
        }
        return hasBlocked;
    }

    private bool Change(int index, IGameItem next, out IGameItem removed)
    {
        removed = null;
        var previous = storage.GetSlot(index).Item;
        if (!EquipmentWork.IsAllowed(Owner, next, next == null ? previous : null)) return false;
        if (next == null ? previous == null : previous != null || !Fits(storage, index, next)) return false;
        var shape = Project(storage, index, next);
        if (!CanResize(shape.Grid, next)) return false;
        var original = assembled;
        var previousPossession = previous?.Components.Possession;
        bool committed = false;
        try
        {
            if (next != null ? !storage.TryPutSingle(next, index) : !storage.TryExport(index, out _)) return false;
            if (!Owner.TryChangeShape(Flipped ? shape.Grid.Mirrored() : shape.Grid, Rotation, () => assembled = shape)) return false;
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
        var offset = (assembled.BodyX - shape.BodyX, assembled.BodyY - shape.BodyY);
        if (!Owner.TryShrinkShape(Flipped ? shape.Grid.Mirrored() : shape.Grid, () => assembled = shape, offset))
            throw new InvalidOperationException("Removing this attachment produced an incompatible footprint.");
    }

    protected SlotStorage Slots => storage;

    private bool Fits(SlotStorage slots, int index, IGameItem item) => FitsSlot(slots, index, item);

    /// <summary>Recomputes the firearm footprint from current placement rules (for live editor updates or mod reloads).</summary>
    public bool RevalidateShape()
    {
        if (Owner?.Lifecycle != ItemLifecycle.Alive) return false;
        var next = Project(storage);
        var oriented = Flipped ? next.Grid.Mirrored() : next.Grid;
        if (!assembled.Grid.Equals(next.Grid) || assembled.BodyX != next.BodyX || assembled.BodyY != next.BodyY)
        {
            if (!Owner.CanChangeShape(oriented, Rotation) || !Owner.TryChangeShape(oriented, Rotation, () => assembled = next))
                return false;
        }
        Owner.Components.NotifyInformationChanged();
        return true;
    }

    private void OnPlacementsChanged() => RevalidateShape();

    protected virtual bool FitsSlot(SlotStorage slots, int index, IGameItem item)
    {
        if (item?.Lifecycle != ItemLifecycle.Alive || !layout[index].AcceptsItem(item, out var part) || ContainsOwner(item)) return false;
        var tableFit = placements != null && Owner != null ? placements.GetFit(GunModPlacementCodec.FormatItemKey(Owner.Definition.Id), GunModPlacementCodec.FormatItemKey(item.Definition.Id)) : GunModFit.Unknown;
        if (tableFit == GunModFit.No) return false;
        if (tableFit == GunModFit.Unknown && part != null && !part.Fits(Owner)) return false;
        bool checkDuplicate = !layout[index].AllowDuplicateDefinition;
        foreach (var other in slots.Items)
        {
            if (checkDuplicate && item.Definition.Id.Equals(other.Definition.Id)) return false;
            if (part?.ExclusiveGroup != null && other.TryGet<IEquipmentAttachment>(out var otherPart) &&
                part.ExclusiveGroup.Equals(otherPart.ExclusiveGroup))
                return false;
        }
        return true;
    }
    private bool ContainsOwner(IGameItem item) => ReferenceEquals(item, Owner) ||
        (item.Components.Contents?.PhysicalChildren is { } held && held.Any(ContainsOwner));
    public void Modifiers(EquipmentRating rating, out long percent, out long flat)
    {
        RefreshRatings();
        percent = percentages[(int)rating];
        flat = flatBonuses[(int)rating];
    }
    private void PartChanged()
    {
        ratingsDirty = true;
        MarkDataChanged();
    }
    private void RefreshRatings()
    {
        if (!ratingsDirty && ratedVersion == storage.Version) return;
        Array.Clear(percentages, 0, percentages.Length);
        Array.Clear(flatBonuses, 0, flatBonuses.Length);
        suppression = SuppressionLevel.None;
        for (int slot = 0; slot < layout.Length; slot++)
        {
            var item = storage.GetSlot(slot).Item;
            if (item == null || item.Lifecycle != ItemLifecycle.Alive) continue;
            if (item.TryGet<EquipmentSuppressor>(out var sound) && sound.Level > suppression) suppression = sound.Level;
            if (!item.TryGet<IEquipmentAttachment>(out var part)) continue;
            for (int i = 0; i < percentages.Length; i++)
            {
                percentages[i] += part.Percent((EquipmentRating)i);
                flatBonuses[i] += part.Flat((EquipmentRating)i);
            }
        }
        ratedVersion = storage.Version;
        ratingsDirty = false;
    }
    protected override void OnCreated()
    {
        storage.Start();
        if (placements != null) placements.Changed += OnPlacementsChanged;
    }
    protected override void OnDestroyed()
    {
        if (placements != null) placements.Changed -= OnPlacementsChanged;
        storage.DestroyContents();
    }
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
        if (version != 1 || data?["parts"] is not JArray parts || parts.Count > layout.Length)
            throw new ArgumentException("Invalid equipment slots.");
        int nextRotation = (int)data["rotation"];
        ShapeGrid.ValidateRotation(nextRotation);
        bool nextFlip = (bool)data["flipped"];
        var incoming = CreateStorage(null);
        try
        {
            foreach (var entry in parts)
            {
                int at = (int)entry["slot"];
                if ((uint)at >= (uint)layout.Length) throw new ArgumentException("Unknown equipment slot.");
                var part = operation.Restore((JObject)entry["item"]);
                bool installed = false;
                try { installed = Fits(incoming, at, part) && incoming.TryPutSingle(part, at); }
                finally { if (!installed) part.Destroy(); }
                if (!installed) throw new ArgumentException("Incompatible saved attachment.");
            }
            var shape = Project(incoming);
            if (!Owner.CanChangeShape(nextFlip ? shape.Grid.Mirrored() : shape.Grid, nextRotation))
                throw new ArgumentException("Restored attachments do not fit the enclosing grid.");
            incoming.Holder = this;
            if (Owner.Lifecycle == ItemLifecycle.Alive) incoming.Start();
            if (Owner.Runtime != null) incoming.Mount(Owner.Runtime);
            var previous = storage;
            if (!Owner.TryChangeShape(nextFlip ? shape.Grid.Mirrored() : shape.Grid, nextRotation, () =>
                { assembled = shape; Rotation = nextRotation; Flipped = nextFlip; }))
                throw new ArgumentException("The enclosing grid rejected restored attachments.");
            ratingsDirty = true;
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
