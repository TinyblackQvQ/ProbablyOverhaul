using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Recycling;

/// <summary>An item representing one or more discrete packed units of an underlying material (such as compacted scrap metal).</summary>
public interface IMaterialUnitSource : IItemComponent
{
    ResourceId MaterialId { get; }
    int UnitCount { get; }
    int MaxUnits { get; }
    long SingleUnitValue { get; }
    bool TryConsumeUnits(int count);
}

/// <summary>Holds an exact quantity and its value for an atomic operation involving other items.
/// Return null when the units cannot be reserved. Cancelling preserves both count and value.</summary>
public interface IReservableMaterialUnits : IMaterialUnitSource
{
    ItemResourceReservation ReserveUnits(int count, out long value);
}

/// <summary>A stack the compactor can initialize or fill. A deposit holds the space until settlement.</summary>
public interface IWritableMaterialStack : IReservableMaterialUnits
{
    void Initialize(int count, long value);
    ItemResourceReservation ReserveSpace(int count, long value);
}

/// <summary>Unpowered hand tool holding compacted material stacks in a 6x3 interior grid.</summary>
public interface IMaterialCompactor : IItemComponent
{
    ResourceId ToolId { get; }
    SlotStorage InteriorStorage { get; }
    SlotGrid InteriorGrid { get; }
    bool SingleWireMode { get; set; }
    bool TryPackUnit(MaterialCompactorKindDefinition kind, long unitValue);
    bool TryMergeStack(IGameItem compactedStack);
    event Action<IGameItem, int> Packed;
}

/// <summary>Declarative mapping between a compactor hand tool, a loose material, and its 3x3 compacted stack item.</summary>
public class MaterialCompactorKindDefinition : FunctionDefinition
{
    public const string DefaultAtlas = "Items/items_broken_machine";
    public const int DefaultMaxStack = 20;
    public const int CompactedSide = 3;

    public ResourceId ToolId { get; }
    public string ToolSprite { get; }
    public ResourceId MaterialId { get; }
    public long MaterialBaseValue { get; }
    public ResourceId CompactedId { get; }
    public string CompactedSprite { get; }
    private string atlas = DefaultAtlas;
    public string Atlas { get => atlas; set { RequireEditable(); atlas = value; } }
    private int maxStack = DefaultMaxStack;
    public int MaxStack { get => maxStack; set { RequireEditable(); maxStack = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value)); } }
    private bool canAddByHand;
    public bool CanAddByHand { get => canAddByHand; set { RequireEditable(); canAddByHand = value; } }
    private bool usableOnTargets;
    public bool UsableOnTargets { get => usableOnTargets; set { RequireEditable(); usableOnTargets = value; } }
    private int order;
    public int Order { get => order; set { RequireEditable(); order = value; } }
    private IReadOnlyList<ResourceId> extraCompactedCategories = Array.Empty<ResourceId>();
    public IReadOnlyList<ResourceId> ExtraCompactedCategories { get => extraCompactedCategories; set { RequireEditable(); extraCompactedCategories = value == null ? Array.Empty<ResourceId>() : Array.AsReadOnly(new List<ResourceId>(value).ToArray()); } }

    public MaterialCompactorKindDefinition(ResourceId id, ResourceId toolId, string toolSprite,
        ResourceId materialId, long materialBaseValue, ResourceId compactedId, string compactedSprite,
        int maxStack = DefaultMaxStack, bool canAddByHand = false, bool usableOnTargets = false,
        string atlas = DefaultAtlas, int order = 0, IReadOnlyList<ResourceId> extraCompactedCategories = null) : base(id)
    {
        if (id.Kind != "material_compactor_kind")
            throw new ArgumentException("Expected a material_compactor_kind ID.", nameof(id));
        if (toolId.Kind != "item" || materialId.Kind != "item" || compactedId.Kind != "item")
            throw new ArgumentException("Tool, material, and compacted IDs must all be item resource IDs.");
        if (maxStack <= 0) throw new ArgumentOutOfRangeException(nameof(maxStack));
        if (materialBaseValue < 0) throw new ArgumentOutOfRangeException(nameof(materialBaseValue));
        ToolId = toolId;
        ToolSprite = string.IsNullOrWhiteSpace(toolSprite) ? toolId.Id : toolSprite;
        MaterialId = materialId;
        MaterialBaseValue = materialBaseValue;
        CompactedId = compactedId;
        CompactedSprite = string.IsNullOrWhiteSpace(compactedSprite) ? compactedId.Id : compactedSprite;
        MaxStack = maxStack;
        CanAddByHand = canAddByHand;
        UsableOnTargets = usableOnTargets;
        Atlas = string.IsNullOrWhiteSpace(atlas) ? DefaultAtlas : atlas;
        Order = order;
        ExtraCompactedCategories = extraCompactedCategories ?? Array.Empty<ResourceId>();
    }
}

/// <summary>Published read-only lookup index built from <see cref="BuiltInFlows.MaterialCompactorKinds"/>.</summary>
public sealed class MaterialCompactorCatalog
{
    private readonly List<MaterialCompactorKindDefinition> all;
    private readonly Dictionary<ResourceId, MaterialCompactorKindDefinition> byMaterial = new();
    private readonly Dictionary<ResourceId, MaterialCompactorKindDefinition> byCompacted = new();
    private readonly Dictionary<ResourceId, IReadOnlyList<MaterialCompactorKindDefinition>> byTool = new();

    public IReadOnlyList<MaterialCompactorKindDefinition> Kinds { get; }

    public MaterialCompactorCatalog(IReadOnlyDictionary<ResourceId, MaterialCompactorKindDefinition> entries)
    {
        if (entries == null) throw new ArgumentNullException(nameof(entries));
        all = new List<MaterialCompactorKindDefinition>(entries.Values);
        Kinds = all.AsReadOnly();
        all.Sort(static (a, b) =>
        {
            int byOrder = a.Order.CompareTo(b.Order);
            return byOrder != 0 ? byOrder : string.CompareOrdinal(a.Id.FullId, b.Id.FullId);
        });
        var toolGroups = new Dictionary<ResourceId, List<MaterialCompactorKindDefinition>>();
        for (int i = 0; i < all.Count; i++)
        {
            var kind = all[i];
            byMaterial[kind.MaterialId] = kind;
            byCompacted[kind.CompactedId] = kind;
            if (!toolGroups.TryGetValue(kind.ToolId, out var list))
                toolGroups[kind.ToolId] = list = new List<MaterialCompactorKindDefinition>();
            list.Add(kind);
        }
        foreach (var pair in toolGroups)
            byTool[pair.Key] = pair.Value.AsReadOnly();
    }

    public bool TryGetByMaterial(ResourceId materialId, out MaterialCompactorKindDefinition kind) =>
        byMaterial.TryGetValue(materialId, out kind);

    public bool TryGetByCompacted(ResourceId compactedId, out MaterialCompactorKindDefinition kind) =>
        byCompacted.TryGetValue(compactedId, out kind);

    public bool TryGetByTool(ResourceId toolId, out IReadOnlyList<MaterialCompactorKindDefinition> kinds) =>
        byTool.TryGetValue(toolId, out kinds);

    public bool TryGetForToolAndMaterial(ResourceId toolId, ResourceId materialId, out MaterialCompactorKindDefinition kind)
    {
        if (byTool.TryGetValue(toolId, out var list))
            for (int i = 0; i < list.Count; i++)
                if (list[i].MaterialId.Equals(materialId)) { kind = list[i]; return true; }
        kind = null;
        return false;
    }

    public static ResourceId MaterialIdOf(IGameItem item)
    {
        if (item == null) return default;
        return item.TryGet<IMaterialUnitSource>(out var source) ? source.MaterialId : item.Definition.Id;
    }

    public static int UnitsOf(IGameItem item, ResourceId materialId)
    {
        if (item == null || item.Lifecycle != ItemLifecycle.Alive) return 0;
        if (item.TryGet<IMaterialUnitSource>(out var source))
            return source.MaterialId.Equals(materialId) ? Math.Max(0, source.UnitCount) : 0;
        return item.Definition.Id.Equals(materialId) ? 1 : 0;
    }

    public static bool IsPackable(MaterialCompactorKindDefinition kind, IGameItem material, bool requireOwned = true)
    {
        if (kind == null || material == null || material.Lifecycle != ItemLifecycle.Alive) return false;
        if (!material.Definition.Id.Equals(kind.MaterialId)) return false;
        if (requireOwned && material.Components.Possession?.Owner is not Player) return false;
        if (material.TryGet<IStolenGoods>(out var stolen) && stolen.IsStolen) return false;
        if (material.TryGet<IAppraisalValue>(out var appraisal) && appraisal.TrueValue != 0) return false;
        if (material.TryGet<Gameplay.IItemCondition>(out var condition) && condition.Shabby) return false;
        if (material.UnitValue != material.BaseUnitValue) return false;
        return true;
    }

    public static bool TryDetachFromHolder(IGameItem item)
    {
        if (item == null || !item.IsHeld()) return true;
        if (item.ImmediateHolder() is ShopGrid shopGrid) return shopGrid.Export(item);
        if (item.Components.InventoryHolder is SlotStorage storage && storage.TryGetPlacement(item, out var pos))
            return storage.TryExport(pos.OriginIndex, out _);
        return !item.IsHeld();
    }

    public static bool TryDeliverToShop(ShopGrid shopGrid, ShopSession fallbackSession, IGameItem item)
    {
        if (item == null || item.Lifecycle != ItemLifecycle.Alive || item.IsMounted || item.Components.InventoryHolder != null)
            return false;
        var session = shopGrid?.Session ?? fallbackSession;
        var previousPossession = item.Components.Possession;
        if (shopGrid != null && session != null && ((IItemOverflowDestination)shopGrid).TryPlaceOverflow(item))
            return true;
        if (session == null && shopGrid == null) return false;
        using var transfer = ItemPossession.BeginTransfer();
        if (previousPossession != null) ItemPossession.Transfer(item, null);
        try
        {
            if (session != null) session.RestoreItem(item);
            else shopGrid.RestoreDetached(item);
        }
        catch
        {
            if (previousPossession != null && item.Lifecycle == ItemLifecycle.Alive && !item.IsHeld())
                ItemPossession.Transfer(item, previousPossession);
            throw;
        }
        if (item.IsHeld() || shopGrid?.Owns(item) == true) return true;
        if (previousPossession != null) ItemPossession.Transfer(item, previousPossession);
        return false;
    }

    public static long UnitValueOf(IGameItem item) =>
        item == null ? 0 : Math.Max(0, item.BaseUnitValue);

    public static bool HasFreeBlock(SlotStorage storage, SlotGrid grid, int width, int height, IGameItem ignored = null)
    {
        if (storage == null || width <= 0 || height <= 0 || width > grid.Width || height > grid.Height) return false;
        var occupied = new bool[grid.Width * grid.Height];
        foreach (var placement in storage.Contents)
        {
            if (ReferenceEquals(placement.Item, ignored)) continue;
            if (!grid.ContainsIndex(placement.OriginIndex)) continue;
            int ox = (placement.OriginIndex - grid.Start) % grid.Width;
            int oy = (placement.OriginIndex - grid.Start) / grid.Width;
            var shape = placement.Item.Shape.Grid;
            int rotation = placement.Item.Shape.Rotation;
            int sw = shape.GetWidth(rotation);
            int sh = shape.GetHeight(rotation);
            for (int y = 0; y < sh; y++)
                for (int x = 0; x < sw; x++)
                    if (shape.Contains(x, y, rotation))
                    {
                        int gx = ox + x, gy = oy + y;
                        if ((uint)gx < (uint)grid.Width && (uint)gy < (uint)grid.Height)
                            occupied[gy * grid.Width + gx] = true;
                    }
        }
        for (int y = 0; y + height <= grid.Height; y++)
            for (int x = 0; x + width <= grid.Width; x++)
            {
                bool clear = true;
                for (int dy = 0; dy < height && clear; dy++)
                    for (int dx = 0; dx < width && clear; dx++)
                    {
                        int index = grid.Start + (y + dy) * grid.Width + (x + dx);
                        if (occupied[(y + dy) * grid.Width + (x + dx)] || storage.GetSlot(index) == null)
                            clear = false;
                    }
                if (clear) return true;
            }
        return false;
    }

    public static bool TryFindPartialStack(SlotStorage storage, SlotGrid grid, MaterialCompactorKindDefinition kind,
        out CompactedMaterialStack stack, IGameItem ignored = null, bool requireOwned = false)
    {
        foreach (var item in Reloading.ReloadComponent.ItemsInGridOrder(storage, grid))
        {
            if (ReferenceEquals(item, ignored) || !item.Definition.Id.Equals(kind.CompactedId)) continue;
            if (requireOwned && item.Components.Possession?.Owner is not Player) continue;
            if (item.TryGet<CompactedMaterialStack>(out var candidate) && candidate.UnitCount < candidate.MaxUnits)
            {
                stack = candidate;
                return true;
            }
        }
        stack = null;
        return false;
    }

    public static bool TryFindWritableStack(SlotStorage storage, SlotGrid grid, MaterialCompactorKindDefinition kind,
        out IWritableMaterialStack stack, IGameItem ignored = null, bool requireOwned = false)
    {
        foreach (var item in Reloading.ReloadComponent.ItemsInGridOrder(storage, grid))
        {
            if (ReferenceEquals(item, ignored) || !item.Definition.Id.Equals(kind.CompactedId)) continue;
            if (requireOwned && item.Components.Possession?.Owner is not Player) continue;
            if (item.TryGet<IWritableMaterialStack>(out var candidate) && candidate.MaterialId.Equals(kind.MaterialId) &&
                candidate.UnitCount < candidate.MaxUnits)
            {
                stack = candidate;
                return true;
            }
        }
        stack = null;
        return false;
    }

    internal static bool TryTransferUnits(IReservableMaterialUnits source, IWritableMaterialStack target)
    {
        if (ReferenceEquals(source, target) || !source.MaterialId.Equals(target.MaterialId)) return false;
        int amount = Math.Min(source.UnitCount, target.MaxUnits - target.UnitCount);
        if (amount <= 0) return false;
        using var debit = source.ReserveUnits(amount, out long value);
        if (debit?.Amount != amount) return false;
        using var credit = target.ReserveSpace(amount, value);
        if (credit?.Amount != amount) return false;
        var afterDebit = debit.Resolve(true);
        var afterCredit = credit.Resolve(true);
        try { afterDebit?.Invoke(); }
        finally { afterCredit?.Invoke(); }
        return true;
    }

    public static bool HasRoom(SlotStorage storage, SlotGrid grid, MaterialCompactorKindDefinition kind, IGameItem leaving = null, bool requireOwned = false) =>
        TryFindWritableStack(storage, grid, kind, out _, leaving, requireOwned) ||
        HasFreeBlock(storage, grid, MaterialCompactorKindDefinition.CompactedSide, MaterialCompactorKindDefinition.CompactedSide, leaving);

    public static bool TryPackUnitInto(SlotStorage storage, SlotGrid grid, IItemFactory factory,
        MaterialCompactorKindDefinition kind, long unitValue, ItemPossession possession = null, bool? requireOwnedStack = null) =>
        TryPackUnitInto(storage, grid, factory, kind, unitValue, possession, requireOwnedStack, null);

    internal static bool TryPackUnitInto(SlotStorage storage, SlotGrid grid, IItemFactory factory,
        MaterialCompactorKindDefinition kind, long unitValue, ItemPossession possession, bool? requireOwnedStack, IGameItem loose)
    {
        if (storage == null || factory == null || kind == null) return false;
        bool ownedOnly = requireOwnedStack ?? possession?.Owner is Player;
        long clampedValue = Math.Max(0, unitValue);
        if (TryFindWritableStack(storage, grid, kind, out var existing, requireOwned: ownedOnly))
        {
            using var credit = existing.ReserveSpace(1, clampedValue);
            if (credit?.Amount != 1) return false;
            var notify = credit.Resolve(true);
            try { loose?.Destroy(); }
            finally { notify?.Invoke(); }
            return true;
        }
        if (!HasFreeBlock(storage, grid, MaterialCompactorKindDefinition.CompactedSide, MaterialCompactorKindDefinition.CompactedSide))
            return false;
        using var transfer = ItemPossession.BeginTransfer();
        var created = factory.Create(kind.CompactedId);
        bool placed = false;
        try
        {
            if (!created.TryGet<IWritableMaterialStack>(out var stack) || !stack.MaterialId.Equals(kind.MaterialId))
                return false;
            stack.Initialize(1, clampedValue);
            if (possession != null) ItemPossession.Transfer(created, possession);
            var region = new Gameplay.InventoryRegion(storage, grid);
            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                {
                    if (!region.TryPlaceAt(created, x, y, 0)) continue;
                    placed = true;
                    return true;
                }
            return false;
        }
        finally
        {
            if (placed || created.IsHeld()) loose?.Destroy();
            else if (created.Lifecycle == ItemLifecycle.Alive) created.Destroy();
        }
    }
}
