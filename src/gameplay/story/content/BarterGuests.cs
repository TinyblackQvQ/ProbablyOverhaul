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

    private static readonly (int Chance, string Pack)[] AddictExtrasBeforeFood =
    {
        (8, "birth_control_pill birth_control_pill birth_control_pill")
    };

    private static readonly (int Chance, string Pack)[] AddictExtrasBeforeInjectors =
    {
        (5, "wire_cutter screwdriver"), (5, "box_tampon"), (5, "c4"),
        (8, "kotton_fabric kotton_fabric"),
        (6, "system_module_efficiancy"), (6, "system_module_performance"), (6, "system_module_quality"),
        (3, "system_module_overclock"), (3, "system_module_eco"), (3, "system_module_fineness")
    };

    private static readonly (int Chance, string Pack)[] AddictExtrasAfterInjectors =
    {
        (1, "system_capped_neural_core"), (1, "advanced_flux_agent"), (1, "energy_credit_breeder"),
        (8, "common_medical common_medical"), (8, "common_chemical common_chemical"), (8, "combat_knife")
    };

    internal static void Register(RegistrationPlan plan)
    {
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
            rollPacks: RollFoodMultiPacks,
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
            rollPacks: RollAddictGeneralPacks,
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
            rollPacks: RollFoodMultiPacks,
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
            rollPacks: RollOpeningAddictPacks,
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
        Func<ShopSession, JArray> rollPacks,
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
                if (visit.Data["packs"] is not JArray packs || packs.Count == 0)
                {
                    packs = rollPacks(shop);
                    visit.Data["packs"] = packs;
                }
                var bundles = BuildBundles(packs);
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

    private static JArray RollFoodMultiPacks(ShopSession _)
    {
        var packs = new JArray();
        AddBundle(packs, "blood_bag blood_bag");
        AddBundle(packs, "scrap_metal scrap_metal scrap_metal");
        AddBundle(packs, "scratcher scratcher");
        return packs;
    }

    private static JArray RollOpeningAddictPacks(ShopSession _)
    {
        var packs = new JArray();
        AddBundle(packs, "wire wire wire wire");
        AddBundle(packs, "blood_bag blood_bag blood_bag");
        AddBundle(packs, "processed_meat processed_meat soda_red");
        if (GameplayRandom.Current.Next(100) < 5) AddBundle(packs, "c4");
        if (GameplayRandom.Current.Next(100) < 15) AddBundle(packs, "box_tampon");
        if (GameplayRandom.Current.Next(100) < 15) AddBundle(packs, "combat_knife");
        return packs;
    }

    private static JArray RollAddictGeneralPacks(ShopSession shop)
    {
        var packs = new JArray();
        AddBundle(packs, "wire wire wire");
        AddBundle(packs, "blood_bag blood_bag");
        AddBundle(packs, "glass_shard_shiv pipe_weapon box_cutter");
        foreach (var candidate in AddictExtrasBeforeFood)
            if (GameplayRandom.Current.Next(100) < candidate.Chance) AddBundle(packs, candidate.Pack);
        if (GameplayRandom.Current.Next(100) < 8)
        {
            var foods = new ResourceId[3];
            for (int i = 0; i < foods.Length; i++)
            {
                using var food = shop.Catalog.Results.Get(ShopLoot.Tables)[ShopLoot.PackedFood].Roll(CrateLoot.Context(shop));
                foods[i] = food.Definition.Id;
            }
            AddPack(packs, foods);
        }
        if (GameplayRandom.Current.Next(100) < 7)
            AddBundle(packs, "energy_credit")["charge"] = GameplayRandom.Current.Next(50, 101);
        foreach (var candidate in AddictExtrasBeforeInjectors)
            if (GameplayRandom.Current.Next(100) < candidate.Chance) AddBundle(packs, candidate.Pack);
        if (GameplayRandom.Current.Next(100) < 10) AddBundle(packs, "large_purple_injector")["condition"] = "expired";
        if (GameplayRandom.Current.Next(100) < 2) AddBundle(packs, "large_purple_injector")["condition"] = "genuine";
        foreach (var candidate in AddictExtrasAfterInjectors)
            if (GameplayRandom.Current.Next(100) < candidate.Chance) AddBundle(packs, candidate.Pack);
        return packs;
    }

    private static JObject AddPack(JArray packs, IEnumerable<ResourceId> items)
    {
        var pack = new JObject { ["goods"] = new JArray(items.Select(resource => resource.FullId)) };
        packs.Add(pack);
        return pack;
    }

    private static JObject AddBundle(JArray packs, string goods) =>
        AddPack(packs, goods.Split(' ').Select(StockItem.Item));

    private static List<CounterBarterBundle> BuildBundles(JArray packs)
    {
        var bundles = new List<CounterBarterBundle>(packs.Count);
        foreach (JObject pack in packs)
        {
            var goods = ((JArray)pack["goods"]).Values<string>().Select(ResourceId.Parse).ToArray();
            int? charge = pack.Value<int?>("charge");
            string condition = pack.Value<string>("condition");
            bundles.Add(new CounterBarterBundle((shop, output) =>
            {
                foreach (var resource in goods)
                {
                    var item = shop.ItemFactory.Create(resource);
                    output.Add(item);
                    if (charge is int energy && energy < 100)
                        item.Get<IItemPower>().TrySupply(100 - energy);
                    if (condition is string state)
                        item.Get<IImmunivax>().SetCondition(state == "expired" ? InjectorCondition.Expired : InjectorCondition.Genuine);
                }
            }));
        }
        return bundles;
    }
}
