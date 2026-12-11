using ProbablyOverhaul.NewGame;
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
    internal DumpingGroundActivity(IItemLootTable loot, IItemRegistry items, TextCatalog texts, Scavenging.ScavengingDestination definition)
    {
        this.definition = definition;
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
                if (shop.Get<RunOpening>().Endless || shop.GetMarketEvents() == null || state.Get<bool>("serpico.reported") || !state.Get<bool>("serpico.letterDelivered")) return;
                int tomorrow = night.Day + 1;
                long outcome = (long)state.Get<int>("character_calendar.serpico") + 11 + state.Get<int>("serpico.extraNights");
                bool fed = state.Get<int>("serpico.foodKcal") >= 2000;
                string news = tomorrow == outcome && !fed ? "death" : tomorrow == outcome + 4 && fed ?
                    state.Get<int>("serpico.documentChoice") switch { 1 => "revolution", 3 => "security", _ => null } : null;
                if (news != null && shop.Catalog.Results.Get(BuiltInFlows.MarketEvents).TryGet(Id(news),out var issue)) shop.GetMarketEvents().Schedule(issue,tomorrow);
            });
        },initiallyActive:true)));
    }
    internal static void Leave(ShopSession shop)
    {
        var carried = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        foreach (var slot in ShopTravel.ReturnSlots) ItemContents.CollectTree(shop.Player.Get<PlayerCarryInventory>()[slot], carried);
        foreach (var item in carried) item.TransferOwnership(shop.Player.OwnerId);
    }

    internal static void RecordDeliveries(ShopSession shop)
    {
        var flags = shop.Player.Get<StoryFlags>();
        int waste = 0;
        foreach (var placed in shop.Get<ShopTravel>().OutingGround.Placed)
            if (placed.Item.Definition.Id.Equals(NuclearWaste)) waste++;
        if (waste > 0) flags.Set("georgio.nuclearWasteDumped", checked(flags.Get<int>("georgio.nuclearWasteDumped") + waste));
        if (!FoodWindowOpen(shop, flags)) return;
        int previous = flags.Get<int>("serpico.foodKcal");
        long calories = FoodOnGround(shop.Get<ShopTravel>().OutingGround);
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
        return start >= 0 && !shop.Get<RunOpening>().Endless && !flags.Get<bool>("serpico.reported") && flags.Get<bool>("serpico.letterDelivered") &&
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
    private readonly Scavenging.ScavengingDestination definition;
    public override bool Available(ShopSession shop) => definition.Preview.Value(shop).CanSearch;
    private static bool Carried(ShopSession shop, string id)
    {
        var key = StockItem.Item(id);
        foreach (var item in shop.Get<ShopTravel>().OutingItems())
            if (item.Definition.Id.Equals(key)) return true;
        return false;
    }
    public override IEnumerable<DialogueText> Describe(ShopSession shop)
    {
        var state = definition.Preview.Value(shop);
        yield return state.FreshWound ? (DialogueText)attemptsWounded : attemptsRemaining.Format(state.Remaining);
        yield return minorWoundChance.Format(state.MinorPercent.ToString("F2", minorWoundChance.Culture));
        yield return majorWoundChance.Format(state.MajorPercent.ToString("F2", majorWoundChance.Culture));
    }
    public override void Perform(ShopSession shop)
    {
        var search = definition.Preview.Value(shop);
        if (!search.CanSearch) return;
        var random = GameplayRandom.Current;
        var state = shop.Player.Get<PlayerOuting>().VisitData;
        var flags = shop.Player.Get<StoryFlags>();
        long used = (long?)state["searches"] ?? 0;
        int luck = shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.Luck);
        int injury = search.RollInjury(random);
        bool foundLoot = false;
        if (injury != 0)
        {
            if (luck <= 0 || random.Next(100) >= luck)
            {
                shop.Player.Get<Scavenging.IScavengingInjuries>().Injure(injury);
                shop.RecordBusiness(injury == 2 ? BusinessStatEvent.MinorInjury : BusinessStatEvent.MajorInjury);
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
            definition.ToolDrops.Value(new Scavenging.SearchFind(shop, random, Spawn, DropRolledItem));
        }
        if (injury == 0)
            shop.Announce(foundLoot ? success : empty, foundLoot ? new Resources.ResourceId("ps", "sound", "debris") : null, warning: !foundLoot);
        state["searches"] = used + 1;
        shop.RecordBusiness(BusinessStatEvent.ScavengeAttempt);
        var searches = shop.Player.Get<PlayerProperties>().GetProperty(Scavenging.ScavengingRisk.Searches);
        if (searches.BaseValue < int.MaxValue) searches.SetBase(searches.BaseValue + 1);
        else shop.Player.Get<Scavenging.ScavengingRisk>().NotifyChanged();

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
            var prize = table.Roll(new ItemLootContext(shop.ItemFactory, random, shop.Day, shop.Get<RunOpening>().SkipIntro, shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.Luck)));
            if (prize == null) return;
            RecordFind(prize);
            try { shop.Get<ShopTravel>().DropOnOutingGround(prize); }
            finally { if (!shop.Get<ShopTravel>().OutingGround.Contains(prize)) prize.Destroy(); }
        }
        void RecordFind(IGameItem item)
        {
            if (shop.TryGet<IShopRunStatistics>(out var stats)) stats.RecordFind(shop.Day, item.DisplayName, shop.CurrentStockValue(item));
        }
        bool Owns(string id)
        {
            return items.TryGet(StockItem.Item(id),out var definition) && (shop.Player.HeldItems.Count(definition) > 0 || Carried(shop,id));
        }
        bool Spawn(ResourceId id)
        {
            if (!items.TryGet(id,out var def)) return false;
            var item = shop.ItemFactory.Create(def);
            RecordFind(item);
            if (shop.Get<ShopTravel>().DropOnOutingGround(item)) return true;
            item.Destroy(); return false;
        }
    }
}
