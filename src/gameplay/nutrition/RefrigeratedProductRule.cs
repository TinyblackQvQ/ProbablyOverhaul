using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Nutrition;

/// <summary>Open rule binding items or categories to refrigerated storage behaviour and price bonuses.</summary>
public sealed class RefrigeratedProductRule : FunctionDefinition
{
    public ResourceId? TargetItemId { get; }
    public ResourceId? TargetCategoryId { get; }
    private ColdCondition chillCondition;
    public ColdCondition ChillCondition { get => chillCondition; set { RequireEditable(); chillCondition = value; } }
    private ColdCondition freezeCondition;
    public ColdCondition FreezeCondition { get => freezeCondition; set { RequireEditable(); freezeCondition = value; } }
    public HandlerSlot<Func<ItemDefinition, CategoryRegistry, int>> MatchSpecificityHandler { get; }
    public HandlerSlot<Func<ColdCondition, int>> PriceBonusHandler { get; }

    public RefrigeratedProductRule(ResourceId id, ResourceId? targetItemId = null, ResourceId? targetCategoryId = null,
        ColdCondition chillCondition = ColdCondition.Chilled, ColdCondition freezeCondition = ColdCondition.Chilled,
        Func<ColdCondition, int> priceBonus = null, Func<ItemDefinition, bool> matcher = null)
        : base(id)
    {
        if (id.Kind != "refrigerated_product")
            throw new ArgumentException("Expected refrigerated_product resource ID.", nameof(id));
        if (!targetItemId.HasValue && !targetCategoryId.HasValue && matcher == null)
            throw new ArgumentException("Specify a target item, category, or matcher predicate.");
        TargetItemId = targetItemId;
        TargetCategoryId = targetCategoryId;
        ChillCondition = chillCondition;
        FreezeCondition = freezeCondition;
        MatchSpecificityHandler = DefineFunction<Func<ItemDefinition, CategoryRegistry, int>>(
            (definition, categories) => DefaultMatchSpecificity(definition, categories, matcher),
            nameof(MatchSpecificityHandler));
        PriceBonusHandler = DefineFunction<Func<ColdCondition, int>>(
            priceBonus ?? DefaultPriceBonus, nameof(PriceBonusHandler));
    }

    public static int DefaultPriceBonus(ColdCondition state) =>
        state switch { ColdCondition.Ambient => 0, ColdCondition.Chilled => 20, _ => 25 };

    private int DefaultMatchSpecificity(ItemDefinition definition, CategoryRegistry categories, Func<ItemDefinition, bool> matcher)
    {
        if (definition == null) return 0;
        if (TargetItemId.HasValue) return definition.Id.Equals(TargetItemId.Value) ? 3 : 0;
        if (TargetCategoryId.HasValue)
            return categories.TryGet(TargetCategoryId.Value, out var category) && definition.HasCategory(category) ? 2 : 0;
        return matcher != null && matcher(definition) ? 1 : 0;
    }

    internal bool TryMatch(ItemDefinition definition, CategoryRegistry categories, out int specificity)
    {
        specificity = MatchSpecificityHandler.Value(definition, categories);
        return specificity > 0;
    }
}
