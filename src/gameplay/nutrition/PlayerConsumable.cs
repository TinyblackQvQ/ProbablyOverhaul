using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

internal abstract class PlayerConsumable : ItemComponent, IPlayerItemUse
{
    public DialogueText ActionName => ItemActionText.Use;
    public bool CanUse(Player player) => player.HeldItems.Contains(Owner) && Available(player);
    public bool TryUse(Player player) => CanUse(player) && Consume(player);
    protected abstract bool Available(Player player);
    protected abstract bool Consume(Player player);
}

internal sealed class DrinkWine : PlayerConsumable
{
    protected override bool Available(Player player) =>
        player.Properties.Get(ShopPlayerProperties.AlcoholDependence) && Owner.Get<Machines.IWineBottle>().AlcoholStrength > 0;
    protected override bool Consume(Player player)
    {
        if (!Owner.Get<IDrinkableAlcohol>().TryDrink(out int level)) return false;
        player.Properties.Set(ShopPlayerProperties.DaysSinceAlcoholUse, -level);
        return true;
    }
}

internal sealed class UseNicotine : PlayerConsumable
{
    protected override bool Available(Player player) => player.Properties.Get(ShopPlayerProperties.NicotineDependence);
    protected override bool Consume(Player player)
    {
        player.Properties.Set(ShopPlayerProperties.DaysSinceNicotineUse, -3);
        Owner.Destroy();
        return true;
    }
}

internal sealed class UseSynaprest : PlayerConsumable
{
    protected override bool Available(Player player) =>
        player.TryGet<TreatableAddictions>(out var addictions) && addictions.Count > 0;
    protected override bool Consume(Player player)
    {
        if (!player.Get<TreatableAddictions>().TryTreat(GameplayRandom.Current)) return false;
        Owner.Destroy();
        return true;
    }
}

public enum InjectorCondition { Genuine, Expired, Counterfeit, Unusable }
public interface IImmunivax : IItemComponent { InjectorCondition Condition { get; } void SetCondition(InjectorCondition condition); }
