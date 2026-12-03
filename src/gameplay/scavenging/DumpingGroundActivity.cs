using ProbablyOverhaul.Content;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;

namespace ProbablyOverhaul.Shop;

internal sealed class DumpingGroundActivity : OutingActivity
{
    private readonly IItemLootTable loot;
    private readonly IItemRegistry items;
    private readonly TextRef attemptsWounded, attemptsRemaining, minorWoundChance, majorWoundChance;
    private readonly DialogueText minorWound, majorWound, luckSaved, success, empty;
    internal DumpingGroundActivity(IItemLootTable loot, IItemRegistry items, TextCatalog texts)
    {
        this.loot = loot;
        this.items = items;
        TextRef Bind(string field) => texts.Bind(OutingEvents.Dump, field);
        ActionName = Bind("action");
        attemptsWounded = Bind("wounded");
        attemptsRemaining = Bind("remaining");
        minorWoundChance = Bind("minor_chance");
        majorWoundChance = Bind("major_chance");
        minorWound = Bind("minor_wound");
        majorWound = Bind("major_wound");
        luckSaved = Bind("luck_saved");
        success = Bind("success");
        empty = Bind("empty");
    }
    internal static void RegisterNews(Content.RegistrationPlan plan)
    {
        ResourceId Id(string outcome) => new("ps","market_event","serpico_" + outcome);
        plan.OnRegister(Content.BuiltInFlows.MarketEvents,w =>
        {
            foreach (string suffix in new[] { "death", "revolution", "security" })
            {
                var id = Id(suffix);
                w.Register(new MarketEventDefinition(id,w.Texts.Bind(id,"title"),w.Texts.Bind(id,"description"),1,1,cosmetic:true) { DrawRandomly = false });
            }
        });
        plan.OnRegister(Content.BuiltInFlows.StoryEvents,w => w.Register(StoryEventDefinition.Listen(new ResourceId("ps","story","serpico/news"),ShopSession.StoreScene,scope =>
        {
            var shop = scope.Scene<ShopSession>();
            scope.Track(new SerpicoFoodNotice(shop, shop.Texts.Bind(OutingEvents.Dump, "food_enough")));
            scope.On(shop.NightCompleted, night =>
            {
                var state = shop.Player.Get<StoryFlags>();
                if (state.Get<int>("serpico.reportFoodDay") == night.Day)
                {
                    shop.Get<ShopNightServices>().AddNightReportLine(shop.Texts.Bind(OutingEvents.Dump,"food_delivered"),state.Get<int>("serpico.reportFood"),Math.Min(2000,state.Get<int>("serpico.foodKcal")),2000);
                    if (state.Get<int>("serpico.lastFoodDay") == night.Day)
                        shop.Get<ShopNightServices>().AddNightReportLine(shop.Texts.Bind(OutingEvents.Dump,"food_extra_night"),(long)state.Get<int>("character_calendar.serpico") + 10 + state.Get<int>("serpico.extraNights") - night.Day);
                    state.Remove("serpico.reportFoodDay"); state.Remove("serpico.reportFood");
                }
                if (shop.Endless || shop.GetMarket() == null || state.Get<bool>("serpico.reported") || !state.Get<bool>("serpico.letterDelivered")) return;
                int tomorrow = night.Day + 1;
                long outcome = (long)state.Get<int>("character_calendar.serpico") + 11 + state.Get<int>("serpico.extraNights");
                bool fed = state.Get<int>("serpico.foodKcal") >= 2000;
                string news = tomorrow == outcome && !fed ? "death" : tomorrow == outcome + 4 && fed ?
                    state.Get<int>("serpico.documentChoice") switch { 1 => "revolution", 3 => "security", _ => null } : null;
                if (news != null && shop.Catalog.Results.Get(BuiltInFlows.MarketEvents).TryGet(Id(news),out var issue)) shop.GetMarket().Schedule(issue,tomorrow);
            });
        },initiallyActive:true)));
    }
    internal static void Leave(ShopSession shop)
    {
        var flags = shop.Player.Get<StoryFlags>();
        int waste = 0;
        foreach (var placed in shop.OutingGround.Placed)
            if (placed.Item.Definition.Id.Equals(NuclearWaste)) waste++;
        if (waste > 0) flags.Set("georgio.nuclearWasteDumped", checked(flags.Get<int>("georgio.nuclearWasteDumped") + waste));
        if (!FoodWindowOpen(shop, flags)) return;
        int previous = flags.Get<int>("serpico.foodKcal");
        long calories = FoodOnGround(shop.OutingGround);
        if (calories == 0) return;
        int delivered = (int)Math.Min(calories,int.MaxValue - previous);
        int fed = previous + delivered;
        flags.Set("serpico.foodKcal", fed);
        flags.Set("serpico.reportFoodDay",shop.Day);
        flags.Set("serpico.reportFood",delivered);
        if (fed < 2000 && flags.Get<int>("serpico.lastFoodDay") != shop.Day)
        {
            flags.Set("serpico.lastFoodDay", shop.Day);
            flags.Set("serpico.extraNights", flags.Get<int>("serpico.extraNights") + 1);
        }
    }
    internal static bool FoodWindowOpen(ShopSession shop, StoryFlags flags)
    {
        int start = flags.Get("character_calendar.serpico", -1);
        return start >= 0 && !shop.Endless && !flags.Get<bool>("serpico.reported") && flags.Get<bool>("serpico.letterDelivered") &&
            shop.Day >= (long)start + 8 && shop.Day < (long)start + 11 + flags.Get<int>("serpico.extraNights") &&
            flags.Get<int>("serpico.foodKcal") < 2000;
    }

    private static readonly ResourceId Food = StockItem.Category("food");

    // The abandoned ground inventory includes the physical contents of closed crates.
    internal static long FoodOnGround(ShopGrid ground, Action<ItemComponents> observe = null)
    {
        long calories = 0;
        foreach (var placed in ground.Placed) Count(placed.Item);
        return calories;

        void Count(IGameItem item)
        {
            var contents = item.Components.Contents;
            bool hasCalories = item.TryGet<Nutrition.IItemCalories>(out var food);
            if (hasCalories && item.Categories.Contains(Food)) calories += Math.Max(0, food.Calories.GetValueOrDefault());
            if (hasCalories || contents != null) observe?.Invoke(item.Components);
            if (contents != null)
                foreach (var child in contents.PhysicalChildren) Count(child);
        }
    }

    private static readonly ResourceId NuclearWaste = StockItem.Item("nuclear_waste");
    public override DialogueText ActionName { get; }
    private static int Used(ShopSession shop) => (int?)shop.Player.Get<PlayerOuting>().VisitData["searches"] ?? 0;
    private static bool Hurt(ShopSession shop) => Scavenging.ScavengingInjuries.Read(shop.Player).Fresh;
    private static int Limit(ShopSession shop)
    {
        var properties = shop.Player.Properties;
        int count = 5 + properties.Get(ShopPlayerProperties.ExtraSearches) - (properties.Get(ShopPlayerProperties.CarefulSearch) ? 2 : 0);
        count += (int)OutingEvents.Modifier(shop, OutingEvents.Dump, OutingEvents.Attempts);
        if (properties.Get(ShopPlayerProperties.DecliningMobility))
        {
            count -= (shop.Day - 1) / 7;
            if (count < 3) return 0;
        }
        return Math.Max(0,count);
    }
    private static float RiskFactor(ShopSession shop) => !shop.Player.Properties.TryGet(Scavenging.ScavengingInjuries.Condition, out _) ||
        shop.Player.Properties.Get(ShopPlayerProperties.CarefulSearch) ? 0 :
        OutingEvents.Modifier(shop, OutingEvents.Dump, OutingEvents.Immune) > 0 ? 0 :
        (Carried(shop,"flashlight") ? .5f : 1) * (float)Math.Max(0, 1 + OutingEvents.Modifier(shop, OutingEvents.Dump, OutingEvents.Injury) / 100);
    public override bool Available(ShopSession shop) => shop.Player.Properties.Get(ShopPlayerProperties.CanScavenge) && !Hurt(shop) && Used(shop) < Limit(shop);
    private static bool Carried(ShopSession shop, string id)
    {
        var key = StockItem.Item(id);
        foreach (var item in shop.OutingItems())
            if (item.Definition.Id.Equals(key)) return true;
        return false;
    }
    public override IEnumerable<DialogueText> Describe(ShopSession shop)
    {
        int used = Used(shop);
        yield return Hurt(shop) ? (DialogueText)attemptsWounded : attemptsRemaining.Format(Limit(shop) - used);
        float factor = RiskFactor(shop);
        yield return minorWoundChance.Format(((5 + used) * factor).ToString("F2", minorWoundChance.Culture));
        yield return majorWoundChance.Format(((1 + used * .25f) * factor).ToString("F2", majorWoundChance.Culture));
    }
    public override void Perform(ShopSession shop)
    {
        if (!Available(shop)) return;
        var random = GameplayRandom.Current;
        var state = shop.Player.Get<PlayerOuting>().VisitData;
        var flags = shop.Player.Get<StoryFlags>();
        int total = flags.Get<int>("ps::dumping_ground/searches");
        int used = Used(shop);
        double factor = RiskFactor(shop);
        int luck = shop.Player.Properties.Get(ShopPlayerProperties.Luck);
        int injury = total >= 10 && random.NextDouble()*100 < (5 + used)*factor ? 2 :
            total >= 20 && random.NextDouble()*100 < (1 + used*.25)*factor ? 5 : 0;
        bool foundLoot = false;
        if (injury != 0)
        {
            if (luck <= 0 || random.Next(100) >= luck)
            {
                Scavenging.ScavengingInjuries.Injure(shop.Player, injury);
                shop.Announce(injury == 2 ? minorWound : majorWound,
                    new Resources.ResourceId("ps", "sound", injury == 2 ? "debris_impact2" : "debris_impact"), warning: true);
            }
            else shop.Announce(luckSaved);
        }
        else if (luck >= 0 || random.Next(100) >= -(long)luck)
        {
            foundLoot = true;
            DropRolledItem();
            if (random.Next(100) < 3)
            {
                string find = !flags.Get<bool>("ps::dumping_ground/satchel") && !Owns("satchel") ? "satchel" :
                !flags.Get<bool>("ps::dumping_ground/kids_backpack") && !Owns("kids_backpack") ? "kids_backpack" : null;
                if (find != null && Spawn(StockItem.Item(find))) flags.Set("ps::dumping_ground/" + find,true);
            }
            if (random.Next(100) == 0)
            {
                var installed = new HashSet<ResourceId>();
                foreach (var slot in shop.GetGrid(ShopArea.CassetteDeck).Placed) installed.Add(slot.Item.Definition.Id);
                var remaining = new List<ResourceId>();
                for (int i = 1; i <= 14; i++)
                {
                    var tape = StockItem.Item("cassette"+i+"d");
                    if (!installed.Contains(tape) && items.TryGet(tape,out _)) remaining.Add(tape);
                }
                if (remaining.Count != 0) Spawn(remaining[random.Next(remaining.Count)]);
            }
            if (random.Next(100) == 0) Spawn(StockItem.Item("mouse_trap"));
            Extra("screwdriver","nuts_metal"); Extra("wire_cutter","wire"); Extra("welder","scrap_metal");
            foreach (var item in shop.OutingItems())
            {
                if (!item.TryGet<IScavengingScanner>(out var scanner)) continue;
                int chance = scanner.ExtraDropPercent;
                if (chance <= 0) continue;
                if (random.NextDouble() * 100 < chance)
                    DropRolledItem();
                break;
            }
        }
        if (injury == 0)
            shop.Announce(foundLoot ? success : empty, foundLoot ? new Resources.ResourceId("ps", "sound", "debris") : null, warning: !foundLoot);
        state["searches"] = used + 1;
        flags.Set("ps::dumping_ground/searches",total+1);

        void DropRolledItem()
        {
            var table = loot;
            double change = OutingEvents.Modifier(shop, OutingEvents.Dump, OutingEvents.Junk);
            if (change != 0)
            {
                double junk = .65 * Math.Max(0, 1 + change / 100);
                var pool = random.NextDouble() * (junk + .35) < junk ? DumpingGroundLoot.Junk : DumpingGroundLoot.NonJunk;
                table = shop.Catalog.Results.Get(ShopLoot.Tables)[pool];
            }
            var prize = table.Roll(new ItemLootContext(shop.ItemFactory, random, shop.Day, shop.SkipIntro, shop.Player.Properties.Get(ShopPlayerProperties.Luck)));
            if (prize == null) return;
            try { shop.DropOnOutingGround(prize); }
            finally { if (!shop.OutingGround.Contains(prize)) prize.Destroy(); }
        }
        bool Owns(string id)
        {
            return items.TryGet(StockItem.Item(id),out var definition) && (shop.Player.HeldItems.Count(definition) > 0 || Carried(shop,id));
        }
        void Extra(string tool,string id) { if (Carried(shop,tool) && random.Next(100) < 10) Spawn(StockItem.Item(id)); }
        bool Spawn(ResourceId id)
        {
            if (!items.TryGet(id,out var def)) return false;
            var item = shop.ItemFactory.Create(def);
            if (shop.DropOnOutingGround(item)) return true;
            item.Destroy(); return false;
        }
    }
}
