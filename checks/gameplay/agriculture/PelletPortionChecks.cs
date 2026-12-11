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
        FullInventory(content, check);
    }

    private static void FullInventory(ContentRegistration content, Action<bool, string> check)
    {
        var factory = content.ItemFactory;
        using var player = Player.CreateNew(content.Perks);
        using var pellet = factory.Create("ps::item/gutterflow_pellet");
        int width = pellet.Shape.Grid.GetWidth(pellet.Shape.Rotation);
        int height = pellet.Shape.Grid.GetHeight(pellet.Shape.Rotation);
        using var shop = new ShopSession(player, factory, storageWidth: width, storageHeight: height, counterWidth: width, counterHeight: height);
        check(shop.Storage.Place(pellet, 0, 0), "Fill storage with one pellet.");
        var portions = (IPelletPortions)pellet.Get<IPortionedFishFeed>();
        portions.SetCalories(4000);
        foreach (var area in new[] { ShopArea.Counter, ShopArea.FrontCounter, ShopArea.DisplayCase })
        {
            var grid = shop.GetGrid(area);
            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                    check(grid.Place(factory.Create("ps::item/tiny_fish_fillet"), x, y), "Fill every pellet overflow cell.");
        }
        bool activated = shop.Get<ShopItemActions>().TryActivate(ShopArea.Storage, 0, 0);
        check(!activated && portions.Calories == 4000, $"A full shop refuses the split and keeps 4000 kcal (activated={activated}, kcal={portions.Calories}).");

        foreach (var filler in shop.Counter.Placed.ToArray()) filler.Item.Destroy();
        int? observedCalories = null;
        void ReadPlacement()
        {
            var incoming = shop.Counter.GetItem(0, 0);
            if (incoming != null) observedCalories = portions.Calories + ((IPelletPortions)incoming.Get<IPortionedFishFeed>()).Calories;
        }
        shop.Counter.LayoutChanged += ReadPlacement;
        try { check(shop.Get<ShopItemActions>().TryActivate(ShopArea.Storage, 0, 0), "Split into the freed overflow cell."); }
        finally { shop.Counter.LayoutChanged -= ReadPlacement; }
        var result = shop.Counter.GetItem(0, 0);
        check(observedCalories == 4000, $"A synchronous placement observer sees both settled halves (kcal={observedCalories}).");
        check(player.HeldItems.Contains(result) && portions.Calories == 2000 && ((IPelletPortions)result.Get<IPortionedFishFeed>()).Calories == 2000,
            "A successful overflow split delivers both halves with the original total.");

        check(shop.Get<ShopItemActions>().TryUseOn(result, pellet), "Recombine both halves before testing placement exceptions.");
        var error = new InvalidOperationException("pellet placement test");
        shop.Counter.GroundAdmission = _ => throw error;
        try { CheckReportedFailure(); }
        finally { shop.Counter.GroundAdmission = null; }
        check(portions.Calories == 4000 && shop.Counter.GetItem(0, 0) == null, "A rejection before attachment releases the calorie reservation.");

        void FailedObserver() => throw error;
        shop.Counter.LayoutChanged += FailedObserver;
        try { CheckReportedFailure(); }
        finally { shop.Counter.LayoutChanged -= FailedObserver; }
        var attached = shop.Counter.GetItem(0, 0);
        check(portions.Calories == 2000 && player.HeldItems.Contains(attached) && ((IPelletPortions)attached.Get<IPortionedFishFeed>()).Calories == 2000,
            "An observer failure after attachment retains both settled portions.");

        void CheckReportedFailure()
        {
            try { shop.Get<ShopItemActions>().TryActivate(ShopArea.Storage, 0, 0); }
            catch (InvalidOperationException reported) when (ReferenceEquals(reported, error)) { return; }
            throw new InvalidOperationException("The placement exception was not reported.");
        }
    }
}
