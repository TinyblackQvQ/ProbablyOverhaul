using System;
using System.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Shop;

internal static class PelletPortionChecks
{
    internal static void Run(ContentRegistration content, Action<bool, string> check)
    {
        var factory = content.ItemFactory;
        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, factory);
        using var pellet = factory.Create("ps::item/gutterflow_pellet");
        check(shop.Storage.Place(pellet, 0, 0), "Place a pellet owned by the player.");
        var portions = (IPelletPortions)pellet.Get<IPortionedFishFeed>();
        int initial = portions.MinimumSplitCalories + 1;
        portions.SetCalories(initial);
        check(shop.Get<ShopItemActions>().TryActivate(ShopArea.Storage, 0, 0), "Split a pellet through inventory activation.");
        var piece = shop.Storage.Placed.Single(x => x.Item != pellet && x.Item.Definition == pellet.Definition).Item;
        var other = (IPelletPortions)piece.Get<IPortionedFishFeed>();
        check(portions.Calories == initial - initial / 2 && other.Calories == initial / 2 && player.HeldItems.Contains(piece),
            "Odd calorie totals stay with the same player across the two physical items.");
        using var restored = factory.Restore(factory.Save(piece));
        check(((IPelletPortions)restored.Get<IPortionedFishFeed>()).Calories == other.Calories, "A split portion retains its calories across save and restore.");
        check(!pellet.Get<IItemTargetTool>().CanUseOn(restored), "An unowned pellet is unavailable for merging.");
        other.SetCalories(other.MaxCalories);
        check(!shop.Get<ShopItemActions>().TryUseOn(pellet, piece) && portions.Calories == initial - initial / 2, "An over-capacity merge preserves both items.");
        other.SetCalories(initial / 2);
        int available = portions.Calories.Value;
        using (var competing = other.TryReserveCalories(-1))
            check(competing != null && !shop.Get<ShopItemActions>().TryUseOn(piece, pellet) && portions.Calories == available && other.Calories == initial / 2,
                "A reserved source refuses the transfer and releases the destination unchanged.");
        check(shop.Get<ShopItemActions>().TryUseOn(piece, pellet) && piece.Lifecycle == ItemLifecycle.Destroyed && portions.Calories == initial,
            "Targeting a second pellet combines calories and consumes exactly one item.");
        portions.SetCalories(portions.MinimumSplitCalories - 1);
        check(!shop.Get<ShopItemActions>().TryActivate(ShopArea.Storage, 0, 0), "A sub-threshold pellet remains intact.");
    }
}
