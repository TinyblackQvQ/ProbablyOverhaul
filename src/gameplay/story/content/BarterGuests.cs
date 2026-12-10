using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class BarterGuests
{
    private static readonly ResourceId FoodCategory = StockItem.Category("food");
    private static readonly ResourceId NarcoticCategory = StockItem.Category("narcotic");
    private static readonly ResourceId PinkInjector = StockItem.Item("pink_injector");

    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.BarterStock, RegisterStock);
        RegisterRecurringFood(plan);
        RegisterRecurringAddict(plan);
        RegisterTutorialFood(plan);
        RegisterOpeningAddict(plan);
    }

    private static void RegisterRecurringFood(RegistrationPlan plan)
    {
        var id = OpeningSchedule.Customer("normalFoodBarter");
        RegisterVisit(plan, "barter/normalFoodBarter", "normalFoodBarter", "Scavenger", introCount: 3, recurring: true,
            buildLine: (shop, n) => new DialogueLine(
                shop.Texts.Bind(id, "name"),
                shop.Texts.Bind(id, "line_" + n),
                n == 3 ? null : (n + 1).ToString()),
            speaker: shop => shop.Texts.Bind(id, "name"),
            prompt: shop => shop.Texts.Bind(id, "request").Format(shop.Texts.Bind(FoodCategory, "name").Value),
            condition: it => it.Categories.Contains(FoodCategory),
            acceptedReaction: null,
            completionLines: shop => new DialogueText[]
            {
                shop.Texts.Bind(id, "accepted"),
                StoryVisit.Text("dialog_barter_food_normal_done")
            });
    }

    private static void RegisterRecurringAddict(RegistrationPlan plan)
    {
        var id = OpeningSchedule.Customer("addictGeneralBarter");
        RegisterVisit(plan, "barter/addictGeneralBarter", "addictGeneralBarter", "Scavenger", introCount: 4, recurring: true,
            buildLine: (shop, n) => new DialogueLine(
                shop.Texts.Bind(id, "name"),
                shop.Texts.Bind(id, "line_" + n),
                n == 4 ? null : (n + 1).ToString()),
            speaker: shop => shop.Texts.Bind(id, "name"),
            prompt: shop => shop.Texts.Bind(id, "request").Format(shop.Texts.Bind(NarcoticCategory, "name").Value),
            condition: it => it.Categories.Contains(NarcoticCategory) &&
                (!it.TryGet<IFinishedChemical>(out var product) || product.EffectiveGrade <= 4),
            acceptedReaction: StoryVisit.Text("dialog_barter_addict_blood_yes"),
            completionLines: _ => new DialogueText[]
            {
                StoryVisit.Text("dialog_barter_addict_gen_accept"),
                StoryVisit.Text("dialog_barter_addict_gen_done")
            });
    }

    private static void RegisterTutorialFood(RegistrationPlan plan)
    {
        var speaker = StoryVisit.Name("name_poor_scav");
        RegisterVisit(plan, "barter/storyFoodBarter", "storyFoodBarter", "Poor Scavenger", introCount: 4, recurring: false,
            buildLine: (_, n) => new DialogueLine(
                speaker,
                StoryVisit.Text("dialog_barter_food_tutorial_" + n),
                n == 4 ? null : (n + 1).ToString()),
            speaker: _ => speaker,
            prompt: shop => FormatBarterFor(shop, shop.Texts.Bind(FoodCategory, "name").Value),
            condition: it => it.Categories.Contains(FoodCategory),
            acceptedReaction: null,
            completionLines: _ => new DialogueText[]
            {
                StoryVisit.Text("dialog_barter_food_tutorial_accept"),
                StoryVisit.Text("dialog_barter_food_tutorial_done")
            });
    }

    private static void RegisterOpeningAddict(RegistrationPlan plan)
    {
        var speaker = StoryVisit.Name("name_scav_addict");
        RegisterVisit(plan, "barter/addictBarter", "addictBarter", "Scavenger Addict", introCount: 2, recurring: false,
            buildLine: (_, n) => new DialogueLine(
                speaker,
                StoryVisit.Text("dialog_barter_addict_" + n),
                n == 2 ? null : (n + 1).ToString()),
            speaker: _ => speaker,
            prompt: shop => FormatBarterFor(shop, shop.Texts.Bind(PinkInjector, "name").Value),
            condition: it => it.Definition.Id.Equals(PinkInjector),
            acceptedReaction: StoryVisit.Text("dialog_barter_addict_blood_yes"),
            completionLines: _ => new DialogueText[]
            {
                StoryVisit.Text("dialog_barter_addict_accept"),
                StoryVisit.Text("dialog_barter_addict_done")
            });
    }

    private static void RegisterVisit(
        RegistrationPlan plan,
        string storyId,
        string customerId,
        string fallbackName,
        int introCount,
        bool recurring,
        Func<ShopSession, int, DialogueLine> buildLine,
        Func<ShopSession, DialogueText> speaker,
        Func<ShopSession, string> prompt,
        Predicate<IGameItem> condition,
        DialogueText acceptedReaction,
        Func<ShopSession, IReadOnlyList<DialogueText>> completionLines)
    {
        new StoryVisit(
            storyId,
            customerId,
            fallbackName,
            due: null,
            build: (shop, _, cursor) =>
            {
                int n = int.TryParse(cursor, out int parsed) ? Math.Clamp(parsed, 1, introCount) : introCount;
                return buildLine(shop, n);
            },
            onEnd: (shop, _) =>
            {
                if (shop.CurrentVisit?.TryGet<ICounterBarter>(out var barter) == true && barter is ICounterBarterOffer offer)
                    offer.InstantiateOffer();
            },
            trade: new CustomerTrade { AllowsBargaining = false },
            dismissable: true,
            recurring: recurring)
            .Register(plan, CustomerPortraits.Scavenger, (shop, visit) =>
            {
                var stock = shop.Catalog.Results.Get(BuiltInFlows.BarterStock);
                if (visit.Data["packs"] is not JArray packs)
                {
                    packs = RollStock(shop, stock.ForCustomer(visit.Customer));
                    visit.Data["packs"] = packs;
                }
                var bundles = BuildBundles(packs, stock);
                visit.TryGet<ICounterItemObserver>(out var innerObserver);
                visit.TryGet<ITradeConversation>(out var innerConversation);
                var barter = new CounterBarter(
                    shop,
                    visit,
                    speaker(shop),
                    () => prompt(shop),
                    bundles,
                    new[] { condition },
                    acceptedReaction: acceptedReaction,
                    completionLines: () => completionLines(shop),
                    innerObserver: innerObserver,
                    innerConversation: innerConversation);
                barter.Attach();
            });
    }

    private static string FormatBarterFor(ShopSession shop, string targetName) =>
        new DialogueText("Dialogue", "dialog_barter_for", targetName) { Fallback = "Barter for: {0}" }
            .ResolveIn(shop.Texts, shop.Text);

    private static void RegisterStock(DefinitionWriter<BarterStockOption> writer)
    {
        void Add(string customer, string name, int order, string goods, int chance = 100,
            Func<ShopSession, IReadOnlyList<ResourceId>> chooseItems = null,
            Func<ShopSession, JObject> state = null, Action<IGameItem, JObject> configure = null)
        {
            var fixedItems = goods?.Split(' ').Select(StockItem.Item);
            writer.Register(new BarterStockOption(new ResourceId("ps", "barter_stock", customer + "/" + name),
                OpeningSchedule.Customer(customer), order, chance, fixedItems, chooseItems, state, configure));
        }

        foreach (var customer in new[] { "normalFoodBarter", "storyFoodBarter" })
        {
            Add(customer, "blood", 10, "blood_bag blood_bag");
            Add(customer, "metal", 20, "scrap_metal scrap_metal scrap_metal");
            Add(customer, "tickets", 30, "scratcher scratcher");
        }

        const string opening = "addictBarter";
        Add(opening, "wire", 10, "wire wire wire wire");
        Add(opening, "blood", 20, "blood_bag blood_bag blood_bag");
        Add(opening, "meal", 30, "processed_meat processed_meat soda_red");
        Add(opening, "c4", 40, "c4", 5);
        Add(opening, "tampons", 50, "box_tampon", 15);
        Add(opening, "knife", 60, "combat_knife", 15);

        const string recurring = "addictGeneralBarter";
        Add(recurring, "wire", 10, "wire wire wire");
        Add(recurring, "blood", 20, "blood_bag blood_bag");
        Add(recurring, "weapons", 30, "glass_shard_shiv pipe_weapon box_cutter");
        Add(recurring, "pills", 40, "birth_control_pill birth_control_pill birth_control_pill", 8);
        Add(recurring, "packed_food", 50, null, 8, chooseItems: shop =>
        {
            var foods = new ResourceId[3];
            for (int i = 0; i < foods.Length; i++)
            {
                using var food = shop.Catalog.Results.Get(ShopLoot.Tables)[ShopLoot.PackedFood].Roll(CrateLoot.Context(shop));
                foods[i] = food.Definition.Id;
            }
            return foods;
        });
        Add(recurring, "energy", 60, "energy_credit", 7,
            state: _ => new JObject { ["charge"] = GameplayRandom.Current.Next(50, 101) },
            configure: ApplySavedCondition);
        Add(recurring, "tools", 70, "wire_cutter screwdriver", 5);
        Add(recurring, "tampons", 80, "box_tampon", 5);
        Add(recurring, "c4", 90, "c4", 5);
        Add(recurring, "fabric", 100, "kotton_fabric kotton_fabric", 8);
        Add(recurring, "efficiency", 110, "system_module_efficiancy", 6);
        Add(recurring, "performance", 120, "system_module_performance", 6);
        Add(recurring, "quality", 130, "system_module_quality", 6);
        Add(recurring, "overclock", 140, "system_module_overclock", 3);
        Add(recurring, "eco", 150, "system_module_eco", 3);
        Add(recurring, "fineness", 160, "system_module_fineness", 3);
        Add(recurring, "expired_injector", 170, "large_purple_injector", 10,
            state: _ => new JObject { ["condition"] = "expired" }, configure: ApplySavedCondition);
        Add(recurring, "genuine_injector", 180, "large_purple_injector", 2,
            state: _ => new JObject { ["condition"] = "genuine" }, configure: ApplySavedCondition);
        Add(recurring, "neural_core", 190, "system_capped_neural_core", 1);
        Add(recurring, "flux", 200, "advanced_flux_agent", 1);
        Add(recurring, "breeder", 210, "energy_credit_breeder", 1);
        Add(recurring, "medicine", 220, "common_medical common_medical", 8);
        Add(recurring, "chemicals", 230, "common_chemical common_chemical", 8);
        Add(recurring, "knife", 240, "combat_knife", 8);
    }

    private static JArray RollStock(ShopSession shop, IReadOnlyList<BarterStockOption> choices)
    {
        var packs = new JArray();
        foreach (var option in choices)
        {
            int chance = option.ChancePercent;
            if (chance == 0 || chance < 100 && GameplayRandom.Current.Next(100) >= chance) continue;
            var items = option.ChooseItems.Value(shop);
            if (items == null || items.Count == 0) continue;
            var pack = new JObject { ["option"] = option.Id.FullId, ["goods"] = new JArray(items.Select(i => i.FullId)) };
            if (option.DrawState.Value(shop) is { } state) pack["state"] = state.DeepClone();
            packs.Add(pack);
        }
        return packs;
    }

    private static void ApplySavedCondition(IGameItem item, JObject state)
    {
        if (state?.Value<int?>("charge") is int energy && energy < 100)
            item.Get<IItemPower>().TrySupply(100 - energy);
        if (state?.Value<string>("condition") is string condition)
            item.Get<IImmunivax>().SetCondition(condition == "expired" ? InjectorCondition.Expired : InjectorCondition.Genuine);
    }

    private static List<CounterBarterBundle> BuildBundles(JArray packs, BarterStockCatalog stock)
    {
        var bundles = new List<CounterBarterBundle>(packs.Count);
        foreach (JObject pack in packs)
        {
            var goods = ((JArray)pack["goods"]).Values<string>().Select(ResourceId.Parse).ToArray();
            var option = pack.Value<string>("option") is string id ? stock.Get(ResourceId.Parse(id)) : null;
            var state = option != null ? pack["state"] as JObject : pack;
            bundles.Add(new CounterBarterBundle((shop, output) =>
            {
                foreach (var resource in goods)
                {
                    var item = shop.ItemFactory.Create(resource);
                    output.Add(item);
                    if (option == null) ApplySavedCondition(item, state);
                    else option.ConfigureItem.Value(item, (JObject)state?.DeepClone());
                }
            }));
        }
        return bundles;
    }
}
