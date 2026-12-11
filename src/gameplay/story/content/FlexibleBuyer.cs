using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class FlexibleBuyer
{
    internal static void Register(RegistrationPlan plan)
    {
        var ids = new[] { "material", "medical", "food", "household_good" };
        plan.OnRegister(BuiltInFlows.Categories, w => { w.RegisterCategory("material"); w.RegisterCategory("container").ShowInTooltip = false; });
        ItemCategoryDefinition[] kinds = null;
        ItemCategoryDefinition container = null;
        CustomerInterests[] interests = null;
        plan.OnRegister(BuiltInFlows.Customers, (_, results) =>
        {
            var categories = results.Get(BuiltInFlows.Categories);
            kinds = ids.Select(s => categories.Get(new ResourceId("ps", "category", s))).ToArray();
            interests = kinds.Select(category => new CustomerInterests(new[] { category })).ToArray();
            container = categories.Get(ResourceId.Parse("ps::category/container"));
        });

        void SelectDemand(ShopSession shop)
        {
            // Only when leaving the opening line. No inventory walk when drawing or quoting a trade.
            var totals = new Dictionary<ItemCategoryDefinition, decimal>();
            var inventory = shop.OwnedItems();
            bool Eligible(IGameItem item) => !item.Categories.Contains(container) && !item.TryGet<IItemMachine>(out _);
            foreach (var item in inventory)
            {
                if (!Eligible(item)) continue;
                foreach (var kind in kinds)
                    if (item.Categories.Contains(kind))
                    {
                        totals.TryGetValue(kind, out var sum);
                        totals[kind] = sum + Trading.TradeValue.Of(item);
                    }
            }
            var chosen = totals.Count == 0 ? kinds[2] : totals.OrderByDescending(pair => pair.Value).First().Key;
            shop.CurrentVisit.Data["kind"] = chosen.Id.Id;
            shop.CurrentVisit.Set<ICustomerInterests>(interests[Array.IndexOf(kinds, chosen)]);
            shop.CurrentVisit.Data["emptyStock"] = totals.Count == 0;
            if (GameplayRandom.Current.Next(100) < 66)
                shop.CurrentVisit.Get<VisitTrading>().RequireVariety = inventory.Where(i => Eligible(i) && i.Categories.Contains(chosen))
                    .Select(i => i.Definition.Id).Distinct().Take(4).Count() == 4;
        }

        var terms = new CustomerTrade((visit, item) =>
        {
            int selected = Array.IndexOf(ids, (string)visit.Data["kind"]);
            return selected >= 0 && item.Categories.Contains(kinds[selected]) ? Trading.TradeValue.Of(item) : (long?)null;
        }, shop => 90L + GameplayRandom.Current.Next(21) + shop.Day, acceptsRetailMarkup: true);
        var name = StoryVisit.Name("name_lower_level_citizen");
        new StoryVisit("opening/flexible_buyer", "lower_level_flexi_buyer", "Lower Levels Citizen", null, (shop, _, key) =>
        {
            if (key == "1") return new DialogueLine(name, StoryVisit.Text("dialog_flexi_buyer_1"), "demand", () => SelectDemand(shop));
            return new DialogueLine(name, (bool)shop.CurrentVisit.Data["emptyStock"] ? StoryVisit.Text("dialog_flexi_buyer_food") :
                StoryVisit.Text("dialog_flexi_buyer_type", shop.CurrentVisit.Get<ICustomerInterests>().WantedCategories[0].DisplayName));
        }, trade: terms, dismissable: true, recurring: true, assemble: visit =>
        {
            int i = Array.IndexOf(ids, (string)visit.Data["kind"]);
            if (i >= 0) visit.Set<ICustomerInterests>(interests[i]);
        }).Register(plan, CustomerPortraits.Citizen);
    }
}
