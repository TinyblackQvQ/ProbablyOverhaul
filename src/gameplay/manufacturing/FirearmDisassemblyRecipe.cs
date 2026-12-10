using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Provides a non-stacking percentage bonus (highest held item in the active scene wins) to firearm refurbishment with Gun Parts.</summary>
public interface IFirearmRefurbishBonus : IItemComponent
{
    int RefurbishBonusPercent { get; }
}

/// <summary>Registration-scoped firearm disassembly recipe published on <see cref="BuiltInFlows.FirearmDisassemblyRecipes"/>.</summary>
public class FirearmDisassemblyRecipe : FunctionDefinition
{
    public static readonly ResourceId ScrapMetalId = StockItem.Item("scrap_metal");
    public static readonly ResourceId MetalIngotId = StockItem.Item("metal_ingot");
    public static int LosslessScrapPerIngot { get; } = 2;

    public ResourceId FirearmId { get; }
    public IReadOnlyList<(ResourceId ItemId, int Count)> BaseYields { get; }
    public ResourceId? LosslessMaterialId { get; }
    public int LosslessExtraCount { get; }
    public int LosslessRecipeCount { get; }
    public HandlerSlot<Action<IGameItem, bool, IList<(ResourceId ItemId, int Count)>>> ResolveYields { get; }

    public FirearmDisassemblyRecipe(
        ResourceId id,
        ResourceId firearmId,
        IReadOnlyList<(ResourceId ItemId, int Count)> baseYields,
        ResourceId? losslessMaterialId = null,
        int losslessExtraCount = 0,
        int losslessRecipeCount = 0,
        Action<IGameItem, bool, IList<(ResourceId ItemId, int Count)>> resolveYields = null)
        : base(id)
    {
        if (id.Kind != "firearm_disassembly")
            throw new ArgumentException("Expected a firearm_disassembly resource ID.", nameof(id));
        if (firearmId.Kind != "item")
            throw new ArgumentException("Expected an item resource ID for FirearmId.", nameof(firearmId));
        if (losslessMaterialId is { } mat && mat.Kind != "item")
            throw new ArgumentException("Expected an item resource ID for LosslessMaterialId.", nameof(losslessMaterialId));
        if (losslessExtraCount < 0) throw new ArgumentOutOfRangeException(nameof(losslessExtraCount));
        if (losslessRecipeCount < 0) throw new ArgumentOutOfRangeException(nameof(losslessRecipeCount));
        FirearmId = firearmId;
        var copy = baseYields == null ? Array.Empty<(ResourceId, int)>() : new (ResourceId, int)[baseYields.Count];
        for (int i = 0; i < copy.Length; i++) copy[i] = baseYields[i];
        BaseYields = Array.AsReadOnly(copy);
        LosslessMaterialId = losslessMaterialId;
        LosslessExtraCount = losslessExtraCount;
        LosslessRecipeCount = losslessRecipeCount;
        ResolveYields = DefineFunction(resolveYields ?? DefaultResolveYields, nameof(ResolveYields));
    }

    public int ComputeLosslessExtra(IGameItem gun)
    {
        if (!LosslessMaterialId.HasValue || LosslessExtraCount <= 0) return 0;
        var matId = LosslessMaterialId.Value;
        if (gun == null || !gun.TryGet<IPrintMaterialRecord>(out var record) || !record.HasRecord)
            return LosslessExtraCount;
        int used = record.GetCount(matId);
        if (matId.Equals(ScrapMetalId))
            used = checked(used + record.GetCount(MetalIngotId) * LosslessScrapPerIngot);
        return Math.Max(0, LosslessExtraCount + used - LosslessRecipeCount);
    }

    private void DefaultResolveYields(IGameItem gun, bool lossless, IList<(ResourceId ItemId, int Count)> output)
    {
        for (int i = 0; i < BaseYields.Count; i++)
            if (BaseYields[i].Count > 0)
                output.Add(BaseYields[i]);
        if (lossless && LosslessMaterialId is { } matId)
        {
            int extra = ComputeLosslessExtra(gun);
            if (extra > 0) output.Add((matId, extra));
        }
    }
}
