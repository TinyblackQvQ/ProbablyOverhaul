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
    private string defaultName;
    public string DefaultName { get => defaultName; set { RequireEditable(); defaultName = value; } }
    private string defaultDescription;
    public string DefaultDescription { get => defaultDescription; set { RequireEditable(); defaultDescription = value; } }
    private ShapeGrid bodyShape;
    public ShapeGrid BodyShape { get => bodyShape; set { RequireEditable(); bodyShape = value; } }
    private int baseUnitValue;
    public int BaseUnitValue { get => baseUnitValue; set { RequireEditable(); baseUnitValue = value; } }
    private bool isHypertech;
    public bool IsHypertech { get => isHypertech; set { RequireEditable(); isHypertech = value; } }
    private int rewriteCost = 24;
    public int RewriteCost { get => rewriteCost; set { RequireEditable(); rewriteCost = value; } }
    private int baseNightlyRate = 24;
    public int BaseNightlyRate { get => baseNightlyRate; set { RequireEditable(); baseNightlyRate = value; } }
    private int upgradeRateIncrement = 24;
    public int UpgradeRateIncrement { get => upgradeRateIncrement; set { RequireEditable(); upgradeRateIncrement = value; } }
    private int maxCharges = 6;
    public int MaxCharges { get => maxCharges; set { RequireEditable(); maxCharges = value; } }
    private int maxTraitSlots = 2;
    public int MaxTraitSlots { get => maxTraitSlots; set { RequireEditable(); maxTraitSlots = value; } }
    private string atlas = "Items/items_tool3";
    public string Atlas { get => atlas; set { RequireEditable(); atlas = value; } }
    private string baseSprite;
    public string BaseSprite { get => baseSprite; set { RequireEditable(); baseSprite = value; } }
    private string topSprite;
    public string TopSprite { get => topSprite; set { RequireEditable(); topSprite = value; } }
    private float slotCenterY = 22.5f;
    public float SlotCenterY { get => slotCenterY; set { RequireEditable(); slotCenterY = value; } }
    private bool attachShabbyCondition;
    public bool AttachShabbyCondition { get => attachShabbyCondition; set { RequireEditable(); attachShabbyCondition = value; } }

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
