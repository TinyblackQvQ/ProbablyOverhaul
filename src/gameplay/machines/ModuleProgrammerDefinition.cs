using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Machines;

/// <summary>Registration-scoped configuration for a module programmer tier published on <see cref="BuiltInFlows.ModuleProgrammerDefinitions"/>.</summary>
public class ModuleProgrammerDefinition : FunctionDefinition
{
    public static readonly ResourceId StandardId = new(ResourceId.VanillaSource, "module_programmer", "standard");
    public static readonly ResourceId HypertechId = new(ResourceId.VanillaSource, "module_programmer", "hypertech");

    public static IReadOnlyList<ResourceId> DefaultProgrammableModuleIds { get; } = Array.AsReadOnly(Array.ConvertAll(new[]
    {
        "system_module_performance",
        "system_module_efficiancy",
        "system_module_quality",
        "system_module_overclock",
        "system_module_eco",
        "system_module_fineness",
        "system_module_streamlining"
    }, StockItem.Item));

    public ResourceId ItemId { get; }
    public string DefaultName { get; set; }
    public string DefaultDescription { get; set; }
    public ShapeGrid BodyShape { get; set; }
    public int BaseUnitValue { get; set; }
    public bool IsHypertech { get; set; }
    public int RewriteCost { get; set; } = 24;
    public int BaseNightlyRate { get; set; } = 24;
    public int UpgradeRateIncrement { get; set; } = 24;
    public int MaxCharges { get; set; } = 6;
    public int MaxTraitSlots { get; set; } = 2;
    public string Atlas { get; set; } = "Items/items_tool3";
    public string BaseSprite { get; set; }
    public string TopSprite { get; set; }
    public float SlotCenterY { get; set; } = 22.5f;
    public bool AttachShabbyCondition { get; set; }

    public int MaxEnergy => IsHypertech ? int.MaxValue : checked(Math.Max(1, MaxCharges) * Math.Max(1, RewriteCost));

    public HandlerSlot<Func<IGameItem, bool>> CanProgramModule { get; }
    public HandlerSlot<Func<IGameItem, int, IReadOnlyList<ResourceId>, Random, ResourceId>> PickReplacementAffix { get; }

    public ModuleProgrammerDefinition(
        ResourceId id,
        ResourceId itemId,
        Func<IGameItem, bool> canProgramModule = null,
        Func<IGameItem, int, IReadOnlyList<ResourceId>, Random, ResourceId> pickReplacementAffix = null)
        : base(id)
    {
        if (id.Kind != "module_programmer")
            throw new ArgumentException("Expected a module_programmer resource ID.", nameof(id));
        if (itemId.Kind != "item")
            throw new ArgumentException("Expected an item resource ID.", nameof(itemId));
        ItemId = itemId;
        CanProgramModule = DefineFunction(canProgramModule ?? DefaultCanProgramModule, nameof(CanProgramModule));
        PickReplacementAffix = DefineFunction(pickReplacementAffix ?? DefaultPickReplacementAffix, nameof(PickReplacementAffix));
    }

    public static bool DefaultCanProgramModule(IGameItem module)
    {
        if (module == null || module.Lifecycle != ItemLifecycle.Alive || !module.TryGet<IModuleAffixes>(out _))
            return false;
        var id = module.Definition.Id;
        for (int i = 0; i < DefaultProgrammableModuleIds.Count; i++)
            if (DefaultProgrammableModuleIds[i].Equals(id)) return true;
        return false;
    }

    public static ResourceId DefaultPickReplacementAffix(IGameItem module, int slotIndex, IReadOnlyList<ResourceId> candidates, Random random) =>
        candidates[(random ?? GameplayRandom.Current).Next(candidates.Count)];
}
