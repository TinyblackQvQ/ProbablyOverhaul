using System;
using System.Globalization;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class WeeklySupplier
{
    internal static void Register(RegistrationPlan plan)
    {
        RegisterVisit("supplierIntro", "name_supplier", "dialog_supplier_intro_", 3, day => day == 7);
        RegisterVisit("supplier", "name_supply_runner", "dialog_supplier_", 2, day => day > 7 && day % 7 == 0);

        void RegisterVisit(string id, string name, string lines, int count, Predicate<int> due)
        {
            var trade = new CustomerTrade(supplierMarkupPercent: shop => (int)decimal.Round(50m * (shop.Difficulty?.SupplierMarkupMultiplier ?? 1m), MidpointRounding.ToEven));
            new StoryVisit("supply_runner/" + id, id, "Supplier", (shop, _) => due(shop.Day),
                StoryVisit.Lines(name, lines, count), onEnd: (shop, _) => OfferStock(shop),
                trade: trade, dismissable: true, recurring: true).Register(plan, CustomerPortraits.Fixed("merchant"));
        }
    }

    private static void OfferStock(ShopSession shop)
    {
        void Offer(string id, int count = 1, Action<IGameItem> prepare = null)
        {
            var item = StockItem.Item(id);
            for (int i = 0; i < count; i++) shop.OfferCounterItem(item, prepare);
        }
        void Box(string id, int count, string contents, int units) =>
            Offer(id, count, box => StockItem.Fill(shop.ItemFactory, box.Storage, contents, units));

        Offer("bandage_item", 2);
        Offer("energy_credit");
        Offer("module_extractor");
        if (shop.Offers(static access => access.Water.Value))
        {
            Box("water_test_container", 2, "water_test_strip", 10);
            Box("water_tablet_container", 2, "water_tablet", 9);
            Box("nutrient_tablet_container", 2, "nutrient_tablet", 9);
            Offer("water_pitcher");
            Offer("water_filter", 2);
        }
        if (shop.Offers(static access => access.Wine.Value))
        {
            Offer("wine_bottle", 3);
            Offer("wine_yeast", 2);
        }
        if (shop.Offers(static access => access.Crops.Value))
        {
            Offer("fillerweed_seed", 2);
            Offer("kotton_seed", 2);
            Box("nutrifruit_seed_packet", 1, "nutrifruit_seed", 9);
        }
        Offer("flux_agent", 4);
        if (shop.Offers(static access => access.Reagents.Value))
        {
            Offer("50ml_cylinder");
            Offer("mini_bottle");
        }
        Offer("printer_plastic", 4);
        Offer("kotton_fabric");
        Offer("large_bottled_water", prepare: bottle => WaterStock.Fill(bottle, 2));

        var random = GameplayRandom.Current;
        void Tape(string suffix) => Offer("cassette" + random.Next(1, 15).ToString(CultureInfo.InvariantCulture) + suffix);
        Tape("d");
        if (random.Next(100) < shop.Day) Tape("l");
        if (random.Next(100) < shop.Day - 20) Tape("");
        CassetteCatalog.RollUnownedCassetteForSale(shop, CassetteCatalog.SupplierUnownedDamagedChance, CassetteCatalog.StateDamaged, random);
        CassetteCatalog.RollUnownedCassetteForSale(shop, CassetteCatalog.SupplierUnownedPristineChance, CassetteCatalog.StatePristine, random);
    }
}
