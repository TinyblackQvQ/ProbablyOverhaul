using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Recycling;

/// <summary>One fixed-point yield entry on a recycler recipe (10000 scaled progress pays out one output unit).</summary>
public readonly struct RecycleYieldSpec
{
    public ResourceId OutputId { get; }
    public int Progress { get; }
    public int MaxProgress { get; }

    public RecycleYieldSpec(ResourceId outputId, int progress, int maxProgress)
    {
        if (outputId.Kind != "item") throw new ArgumentException("Expected an item output ID.", nameof(outputId));
        if (progress <= 0) throw new ArgumentOutOfRangeException(nameof(progress));
        if (maxProgress < progress) throw new ArgumentOutOfRangeException(nameof(maxProgress));
        OutputId = outputId;
        Progress = progress;
        MaxProgress = maxProgress;
    }
}

/// <summary>Explicit recycle recipe registered via <see cref="BuiltInFlows.RecycleRecipes"/> (evaluated ahead of dynamic catalog rules).</summary>
public class RecycleRecipeDefinition : FunctionDefinition
{
    private int order;
    public int Order { get => order; set { RequireEditable(); order = value; } }
    public IReadOnlyList<RecycleYieldSpec> Yields { get; }
    public HandlerSlot<Func<IGameItem, bool>> Accepts { get; }
    public HandlerSlot<Func<IGameItem, (int Part, int Whole)>> Portion { get; }

    public RecycleRecipeDefinition(ResourceId id, Func<IGameItem, bool> accepts,
        IReadOnlyList<RecycleYieldSpec> yields, Func<IGameItem, (int Part, int Whole)> portion = null, int order = 0) : base(id)
    {
        if (id.Kind != "recycle_recipe") throw new ArgumentException("Expected a recycle_recipe ID.", nameof(id));
        if (yields == null || yields.Count == 0) throw new ArgumentException("At least one recycle yield is required.", nameof(yields));
        Yields = Array.AsReadOnly(new List<RecycleYieldSpec>(yields).ToArray());
        Order = order;
        Accepts = DefineFunction(accepts ?? throw new ArgumentNullException(nameof(accepts)), nameof(Accepts));
        Portion = DefineFunction(portion ?? (static _ => (1, 1)), nameof(Portion));
    }
}

/// <summary>Maps a 3D-printer input material to recoverable output units for dynamic recycler recipe derivation.</summary>
public class RecycleRecoveryRuleDefinition : FunctionDefinition
{
    public ResourceId InputMaterialId { get; }
    public ResourceId OutputItemId { get; }
    public int ProgressPerUnit { get; }
    private bool reloadChipsOnly;
    public bool ReloadChipsOnly { get => reloadChipsOnly; set { RequireEditable(); reloadChipsOnly = value; } }

    public RecycleRecoveryRuleDefinition(ResourceId id, ResourceId inputMaterialId, ResourceId outputItemId,
        int progressPerUnit, bool reloadChipsOnly = false) : base(id)
    {
        if (id.Kind != "recycle_recovery_rule") throw new ArgumentException("Expected a recycle_recovery_rule ID.", nameof(id));
        if (inputMaterialId.Kind != "item" || outputItemId.Kind != "item")
            throw new ArgumentException("Input and output IDs must be item resource IDs.");
        if (progressPerUnit <= 0) throw new ArgumentOutOfRangeException(nameof(progressPerUnit));
        InputMaterialId = inputMaterialId;
        OutputItemId = outputItemId;
        ProgressPerUnit = progressPerUnit;
        ReloadChipsOnly = reloadChipsOnly;
    }
}

/// <summary>Runtime state contract exposed by a Recycler workstation instance.</summary>
public interface IRecyclerMachine : IItemComponent
{
    int ItemsPerNight { get; }
    int YieldPercent { get; }
    int DisplayedYieldPercent { get; }
    int LastNightCount { get; }
    IReadOnlyDictionary<ResourceId, int> ProgressX100 { get; }
    int GetProgressX100(ResourceId outputId);
    bool CanAcceptInput(IGameItem item);
    event Action<IGameItem, int> Recycled;
}

/// <summary>Runtime state contract exposed by a Deconstructor workstation instance.</summary>
public interface IDeconstructorMachine : IItemComponent
{
    int PartsPerNight { get; }
    int YieldPercent { get; }
    int LastNightParts { get; }
    event Action<IGameItem, int> Deconstructed;
}

/// <summary>Compiled recycler recipe returned by <see cref="RecyclerCatalog.FindRecipe"/>.</summary>
public sealed class RecycleResolvedRecipe
{
    public string Id { get; }
    public IReadOnlyList<RecycleYieldSpec> Yields { get; }
    public Func<IGameItem, bool> Accepts { get; }
    public Func<IGameItem, (int Part, int Whole)> Portion { get; }

    public RecycleResolvedRecipe(string id, IReadOnlyList<RecycleYieldSpec> yields,
        Func<IGameItem, bool> accepts, Func<IGameItem, (int Part, int Whole)> portion = null)
    {
        Id = id;
        Yields = yields;
        Accepts = accepts;
        Portion = portion;
    }
}
