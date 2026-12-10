using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Perks;

/// <summary>Registration-scoped hooks governing candidate eligibility, weighted selection, and consumption reporting for the Night Eating perk.</summary>
public class NightEatingPolicyDefinition : FunctionDefinition
{
    public static readonly ResourceId DefaultId = new(ResourceId.VanillaSource, "night_eating_policy", "default");

    public HandlerSlot<Func<ShopSession, IGameItem, bool>> IsItemEligible { get; }
    public HandlerSlot<Func<ShopSession, IReadOnlyList<(IGameItem Item, int Kcal)>, Random, (IGameItem Item, int Kcal)>> SelectTarget { get; }
    public HandlerSlot<Action<ShopSession, IGameItem, int>> OnItemConsumed { get; }

    public NightEatingPolicyDefinition(
        ResourceId id,
        Func<ShopSession, IGameItem, bool> isItemEligible,
        Func<ShopSession, IReadOnlyList<(IGameItem Item, int Kcal)>, Random, (IGameItem Item, int Kcal)> selectTarget,
        Action<ShopSession, IGameItem, int> onItemConsumed)
        : base(id)
    {
        if (id.Kind != "night_eating_policy")
            throw new ArgumentException("Expected a night_eating_policy resource ID.", nameof(id));
        IsItemEligible = DefineFunction(isItemEligible ?? throw new ArgumentNullException(nameof(isItemEligible)), nameof(IsItemEligible));
        SelectTarget = DefineFunction(selectTarget ?? throw new ArgumentNullException(nameof(selectTarget)), nameof(SelectTarget));
        OnItemConsumed = DefineFunction(onItemConsumed ?? throw new ArgumentNullException(nameof(onItemConsumed)), nameof(OnItemConsumed));
    }
}
