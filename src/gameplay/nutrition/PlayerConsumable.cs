using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

internal sealed class PlayerConsumable : ItemComponent, IPlayerItemUse
{
    internal static readonly DialogueText UseLabel = ItemActionText.Use;
    internal static readonly DialogueText ConsumeLabel = ItemActionText.Consume;
    private readonly Func<Player, IGameItem, bool> use;
    private readonly Func<Player, IGameItem, bool> available;
    internal PlayerConsumable(Func<Player, IGameItem, bool> available,Func<Player, IGameItem, bool> use)
    { this.available = available; this.use = use; }
    public bool CanUse(Player player) => player.HeldItems.Contains(Owner) && available(player,Owner);
    public DialogueText ActionName => PlayerConsumable.UseLabel;
    public bool TryUse(Player player) => CanUse(player) && use(player,Owner);
    internal static bool DrinkWine(Player player, IGameItem item)
    {
        if (!item.Get<IDrinkableAlcohol>().TryDrink(out int level)) return false;
        ShopPlayerProperties.SetAlcoholDays(player,-level);
        return true;
    }
    internal static bool Nicotine(Player player, IGameItem item)
    {
        ShopPlayerProperties.SetWithdrawal(player, ShopPlayerProperties.DaysSinceNicotineUse, -3);
        item.Destroy(); return true;
    }
    private static bool Addiction(ResourceId id) => id.Source == ResourceId.VanillaSource &&
        id.Id is "alcohol_addiction" or "nicotine_addiction" or "narcotic_addiction" or "gambling_addiction";
    internal static bool HasAddiction(Player player,IGameItem _)
    {
        foreach (var perk in player.Perks) if (Addiction(perk.Id)) return true;
        return false;
    }
    internal static bool Synaprest(Player player, IGameItem item)
    {
        var candidates = new List<ResourceId>(4);
        foreach (var perk in player.Perks)
            if (Addiction(perk.Id))
                candidates.Add(perk.Id);
        if (candidates.Count == 0 || !player.TryRemovePerk(candidates[GameplayRandom.Current.Next(candidates.Count)])) return false;
        item.Destroy(); return true;
    }
}

public enum InjectorCondition { Genuine, Expired, Counterfeit, Unusable }
public interface IImmunivax : IItemComponent { InjectorCondition Condition { get; } void SetCondition(InjectorCondition condition); }
