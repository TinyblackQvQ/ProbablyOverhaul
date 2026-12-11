using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

public abstract class PlayerConsumable : ItemComponent, IPlayerItemUse
{
    public virtual DialogueText ActionName => ItemActionText.Use;
    public virtual bool CanUse(Player player) => player.HeldItems.Contains(Owner) && Available(player);
    public virtual bool TryUse(Player player) => CanUse(player) && Consume(player);
    protected abstract bool Available(Player player);
    protected abstract bool Consume(Player player);
}

public class DrinkWine : PlayerConsumable
{
    protected override bool Available(Player player) =>
        player.Get<PlayerProperties>().Get(ShopPlayerProperties.AlcoholDependence) && Owner.Get<Machines.IWineBottle>().AlcoholStrength > 0;
    protected override bool Consume(Player player)
    {
        if (!Owner.Get<IDrinkableAlcohol>().TryDrink(out int level)) return false;
        player.Get<PlayerProperties>().Set(ShopPlayerProperties.DaysSinceAlcoholUse, -level);
        return true;
    }
}

public class UseNicotine : PlayerConsumable
{
    private readonly int reliefDays;
    public UseNicotine(int reliefDays = 3) => this.reliefDays = reliefDays;
    protected override bool Available(Player player) => player.Get<PlayerProperties>().Get(ShopPlayerProperties.NicotineDependence);
    protected override bool Consume(Player player)
    {
        player.Get<PlayerProperties>().Set(ShopPlayerProperties.DaysSinceNicotineUse, -reliefDays);
        Owner.Destroy();
        return true;
    }
}

public class UseSynaprest : PlayerConsumable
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
