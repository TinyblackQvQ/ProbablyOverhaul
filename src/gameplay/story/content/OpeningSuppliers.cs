using ProbablyOverhaul.Agriculture;
using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using static ProbablyOverhaul.Gameplay.StockItem;

namespace ProbablyOverhaul.Story.Content;

internal static class OpeningSuppliers
{
    internal static readonly string[] Pool = { "miner", "shadyPharma", "lowerLevelChemist", "farmer_standard" };

    internal static void Configure(RegistrationPlan plan)
    {
        Register("miner", "Miner", "name_miner", new[] { "dialog_miner_greet_*", "dialog_miner_offer_*", "dialog_miner_substance" },
            "substance", 65, 75, true, CustomerPortraits.Miner, shop =>
            {
                int count = Range(3, 4);
                foreach (int day in new[] { 15, 30, 45, 60 }) if (shop.Day >= day && Range(0, 1) == 1) count += day == 30 ? 2 : 1;
                Offer(shop, "common_ore", count);
            });
        Register("shadyPharma", "Upper Levels Pharmacist", "name_upper_levels_pharmacist", new[] { "dialog_shady_pharma_1", "dialog_shady_pharma_2" },
            null, 0, 0, false, CustomerPortraits.Scientist, shop =>
            {
                var flags = shop.Player.Get<StoryFlags>();
                void Stolen(string id,int count,Action<IGameItem> prepare = null)
                {
                    for (int i=0;i<count;i++)
                        shop.OfferCounterItem(Item(id), item => {
                            prepare?.Invoke(item);
                            if (flags.Get<bool>("tutorial.stolenIntroduced")) item.Get<IStolenGoods>().SetStolen(true);
                        });
                }
                Stolen("topical_bandage_item",2);
                if (flags.Get<bool>(InspectionSupplies.InjectorsIntroduced) &&
                    !OutOfStockSign.IsInspectableKindTurnedAway(shop, OutOfStockSign.InspectableInjector) && Range(0,1) == 1)
                    Stolen("large_purple_injector",shop.Day >= 20 ? 2 : 1,Immunivax.RandomOffer);
                else
                    Stolen("pink_injector",2 + (shop.Day >= 20 ? 1 : 0) + (shop.Day >= 40 ? 1 : 0) + (Range(1,100) <= 25 ? 1 : 0));
            });
        Register("lowerLevelChemist", "Lower Level Chemist", "name_lower_level_chemist", new[] { "dialog_ll_chemist_1_b", "dialog_ll_chemist_2", "dialog_ll_chemist_3" },
            "chemical_supplies", 75, 75, true, CustomerPortraits.Scientist, shop =>
            {
                int later = (shop.Day >= 20 ? 1 : 0) + (shop.Day >= 40 ? 1 : 0);
                if ((bool?)shop.CurrentVisit.Data["carryContraband"] != false && Range(0, 1) == 1) Offer(shop, "dream_dust", 2 + later);
                else Offer(shop, "salve", shop.Day >= 40 ? 2 : 1);
                Offer(shop, "caffeine_pill", 2 + later);
            }, budgetConversion:125);
        Register("farmer_standard", "Hydroponic Farmer", "name_hydroponic_farmer", new[] { "dialog_farmer_greet_*", "dialog_farmer_harvest_*", "dialog_farmer_seed" },
            "seed", 80, 150, false, CustomerPortraits.Farmer, shop =>
            {
                if (shop.Offers(static access => access.Wine.Value))
                {
                    Offer(shop, "wine_berry", Range(5, 6)); Offer(shop, "nutrifruit", Range(4, 5));
                }
                else Offer(shop, "nutrifruit", Range(5, 9));
            });

        void Register(string id, string title, string speaker, string[] lines, string category, int low, int high,
            bool randomDiscount, Action<ShopVisit> portrait, Action<ShopSession> stock, int budgetConversion = 50)
        {
            var accepted = category == null ? default : Category(category);
            var trade = category == null ? new CustomerTrade() : new CustomerTrade(
                (_, item) => item.Categories.Contains(accepted) ? Trading.TradeValue.Of(item) : (long?)null,
                _ => low == high ? low : Range(low, high), budgetConversionPercent: budgetConversion);
            new StoryVisit("supplier/" + id, id, title, null, (shop, _, key) =>
            {
                int index = int.Parse(key) - 1;
                string line = lines[index];
                if (line.EndsWith("*", StringComparison.Ordinal))
                    line = line.Substring(0, line.Length - 1) + shop.CurrentVisit.Data["line" + index];
                bool last = index + 1 == lines.Length;
                return new DialogueLine(StoryVisit.Name(speaker), StoryVisit.Text(line), last ? null : (index + 2).ToString(),
                    last ? () => stock(shop) : null);
            }, trade: trade, dismissable: true, recurring: true, assemble: visit =>
            {
                for (int index = 0; index < lines.Length; index++)
                    if (lines[index].EndsWith("*", StringComparison.Ordinal)) visit.Data["line" + index] ??= Range(1, 5);
                visit.Data["discount"] ??= randomDiscount ? Range(15, 25) : 15;
                visit.Set<IWholesaleOffer>(new WholesaleOffer((int)visit.Data["discount"]));
            }).Register(plan, portrait);
        }
    }
    private static int Range(int low, int high) => GameplayRandom.Current.Next(low, high + 1);
    private static void Offer(ShopSession shop, string id, int count)
    {
        for (int i = 0; i < count; i++) shop.OfferCounterItem(Item(id));
    }
}
