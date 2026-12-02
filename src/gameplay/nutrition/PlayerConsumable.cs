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
    internal static bool HasAddiction(Player player,IGameItem _) =>
        player.TryGet<TreatableAddictions>(out var addictions) && addictions.Count > 0;
    internal static bool Synaprest(Player player, IGameItem item)
    {
        if (!player.TryGet<TreatableAddictions>(out var addictions) || !addictions.TryTreat(GameplayRandom.Current)) return false;
        item.Destroy(); return true;
    }
}

public enum InjectorCondition { Genuine, Expired, Counterfeit, Unusable }
public interface IImmunivax : IItemComponent { InjectorCondition Condition { get; } void SetCondition(InjectorCondition condition); }
