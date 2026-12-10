using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

internal static class PowerSupplyChecks
{
    private sealed class ExactSource : IItemPower
    {
        public int Available { get; set; }
        public Action OnDraw;
        public bool Refuse, Called;
        public bool CanSupply(int amount) => amount <= Available;
        public bool TrySupply(int amount) { Called = true; OnDraw?.Invoke(); return !Refuse && CanSupply(amount); }
        public int TrySupplyUpTo(int maximum) => throw new InvalidOperationException("Partial draws cannot be reversed.");
    }

    internal static void CheckLegacySource(IItemPower battery)
    {
        int before = battery.Available;
        var exact = new ExactSource { Available = before + 1, Refuse = true };
        exact.OnDraw = () =>
        {
            if (battery.Available != before) throw new InvalidOperationException("A legacy draw observed a pending battery debit.");
        };
        var pool = new[] { battery, exact };
        if (PowerSupply.TrySupplyAcross(pool, before + 1) || !exact.Called || battery.Available != before)
            throw new InvalidOperationException("A refused legacy draw must leave the battery available.");
        exact.Refuse = false;
        if (!PowerSupply.TrySupplyAcross(pool, before + 1) || battery.Available != before)
            throw new InvalidOperationException("A single legacy source should cover the whole request.");
        exact.Called = false;
        if (!PowerSupply.TrySupplyAcross(new[] { exact, battery }, before) || !exact.Called || battery.Available != before)
            throw new InvalidOperationException("The first source must retain priority when it covers the request.");
        exact.Available = 1;
        exact.Called = false;
        if (PowerSupply.TrySupplyAcross(pool, before + 1) || exact.Called || battery.Available != before)
            throw new InvalidOperationException("An unreservable partial draw cannot be combined atomically.");
    }

    internal static void CheckSharedAccount(ShopSession shop, IItemFactory factory)
    {
        var account = shop.Get<IShopElectricityAccount>();
        var state = (IHostStateComponent)account;
        var saved = state.SaveState(factory);
        var market = shop.GetMarket();
        var savedMarket = market.Save();
        using var first = factory.Create(ResourceId.Parse("ps::item/current_converter"));
        using var second = factory.Create(first.Definition);
        try
        {
            // The gunsmith opening can draw a blackout on day one. This check exercises billing with power available.
            market.Restore(null, shop.Day, shop.Catalog);
            if (!shop.Counter.PlaceInFirstSpace(first) || !shop.Counter.PlaceInFirstSpace(second))
                throw new InvalidOperationException("Cannot place two converters for a shared bill.");
            account.Settle(true);
            if (!account.TryRecord(1, long.MaxValue - 4)) throw new InvalidOperationException("Cannot prepare the shared bill.");
            var a = first.Get<ICurrentConverter>();
            var b = second.Get<ICurrentConverter>();
            var pool = new[] { a, b };
            if (a.Available != 2 || b.Available != 2 || PowerSupply.TrySupplyAcross(pool, 3) ||
                a.MeteredUnits != 0 || b.MeteredUnits != 0 || account.AmountDue != long.MaxValue - 4)
                throw new InvalidOperationException("The pool counted the same available electricity credit twice.");
            if (!PowerSupply.TrySupplyAcross(pool, 2) || account.AmountDue != long.MaxValue - 1 || a.MeteredUnits != 2 || b.MeteredUnits != 0)
                throw new InvalidOperationException("The affordable draw after rollback did not commit exactly once.");
        }
        finally
        {
            state.RestoreState(saved, factory);
            market.Restore(savedMarket, shop.Day, shop.Catalog);
        }
    }
}
