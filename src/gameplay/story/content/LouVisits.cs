using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Story.Content;

internal static partial class LouVisits
{
    private static readonly ResourceId Firearm = StockItem.Category("firearm"), Makeshift = StockItem.Category("makeshift"), LowTech = StockItem.Category("lowtech");
    private const string Flag = "probablystolen::story_flag/lou/";
    internal static int Day(ShopSession shop, string stage) => shop.Player.Get<StoryFlags>().Get(Flag + stage, -1);
    private static void Stamp(ShopSession shop, string stage) => shop.Player.Get<StoryFlags>().Set(Flag + stage, shop.Day);
    private static bool Due(ShopSession shop, string stage, int delay)
    {
        int day = Day(shop, stage);
        return day >= 0 && shop.Day - day >= delay;
    }
    internal static int Demand(ShopSession shop) => shop.Get<RunOpening>().Difficulty?.LouDemandValue ?? 750;
    internal static bool LockerOutstanding(ShopSession shop) => Day(shop, "locker") >= 0 && Day(shop, "captured") < 0 &&
        Day(shop, "paid") < 0 && Day(shop, "short") < 0;
    private static bool GamesStopped(ShopSession shop) => Day(shop, "shot") >= 0 || Day(shop, "captured") >= 0 || Day(shop, "reveal") >= 0;

    internal static void Register(RegistrationPlan plan)
    {
        LouItems.Register(plan);
        RegisterConversations(plan);
        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(
            new ResourceId("ps", "story", "lou/visits"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.Events.GetEvent<GenerateShopCustomers>(), queue => Morning(shop, queue));
                scope.On(shop.NightCompleted, _ => Night(shop));
                scope.On(shop.Get<ShopCounterTrade>().TradeCompleted, t =>
                {
                    if (t.Direction != TradeDirection.PlayerSells) return;
                    var v = t.Visit;
                    if (v.TryGet<LouEncounter>(out _) && v.TryGet<IDonationOffer>(out var offer) && v.Data.Value<bool>("collecting"))
                    {
                        long credit = Math.Clamp(offer.CreditValue(shop.Player, t.Item) ?? 0, 0, int.MaxValue);
                        v.Data["given"] = Math.Min(int.MaxValue, v.Data.Value<long>("given") + credit);
                        if (t.Item.Categories.Contains(Firearm) && !t.Item.Categories.Contains(Makeshift) && !t.Item.Categories.Contains(LowTech))
                            v.Data["likedInDeal"] = true;
                        return;
                    }
                    if (!v.Customer.Equals(OpeningSchedule.Customer("wanted5"))) return;
                    var flags = shop.Player.Get<StoryFlags>();
                    var previous = flags.Get(Flag + "purchases", "");
                    flags.Set(Flag + "purchases", previous.Length == 0 ? t.Item.Definition.Id.FullId : previous + " " + t.Item.Definition.Id.FullId);
                });
                scope.Track(new LouShopEvents(shop));
            }, initiallyActive: true)));
    }

    internal static void BeginEnding(ShopSession shop, string ending)
    {
        if (shop.Get<RunOutcome>().EndingPending || shop.Get<RunOutcome>().Ending != null) return;
        shop.GiveCounterItem(StockItem.Item("c4_set"), ShopArea.FrontCounter, nearCenter: ending != "bombed");
        shop.Get<RunOutcome>().BeginTimedEnding(new ResourceId("ps", "ending", ending), 4.5,
            new ResourceId("ps", "sound", "countdown"), new ResourceId("ps", "sound", "explosionDebris"));
    }

    private static void Morning(ShopSession shop, GenerateShopCustomers queue)
    {
        void Invite(string key, bool priority = true) => queue.Enqueue(new ShopVisit(OpeningSchedule.Customer(key)), next: priority);
        int permit = shop.Player.Get<StoryFlags>().Get<int>(BusinessPermit.BoughtDay);
        if (permit > 0 && shop.Day > permit && Day(shop, "met") < 0 && !shop.Player.Get<StoryFlags>().Get<bool>("arrested/" + LouItems.Notice.FullId))
        {
            if (Day(shop, "first_visit") < 0 && (shop.Player.Get<IPlayerWallet>().Balance < 75 ||
                shop.GetLease()?.Due(shop.Day) == true && shop.Player.Get<IPlayerWallet>().Balance < shop.GetLease().AmountDue || shop.Day - permit >= 15))
                Stamp(shop, "first_visit");
            if (Day(shop, "first_visit") >= 0) Invite("wanted5", false);
        }

        if (!GamesStopped(shop))
        {
            if (Due(shop, "arrest", 3) && Day(shop, "morning") < 0) Invite("wanted5morning");
            if (Due(shop, "planted", 1) && Day(shop, "bomb_visit") < 0) Invite("louBombVisit");
            if (Due(shop, "bomb_visit", 4) && Day(shop, "box") < 0) Invite("louBoxDrop");
            if (Due(shop, "box", 1) && Day(shop, "collection") < 0) Invite("louBoxCollect");
            if (Due(shop, "collection", 4) && Day(shop, "disguise") < 0) Invite("louDisguise");
            if (Due(shop, "disguise", 7) && Day(shop, "demand") < 0) Invite("louDemandCollect");
        }
        if (Day(shop, "transmitter") < 0)
        {
            if (Day(shop, "shot") >= 0) Invite("louOperativeIntroShot");
            else if (Day(shop, "arrest") >= 0 && Day(shop, "collection") < 0 && Day(shop, "reveal") < 0) Invite("louOperativeIntro");
        }
        else if (Day(shop, "reward") < 0 && Due(shop, "captured", 1)) Invite("louOperativeReward");
        else if (Day(shop, "reward") < 0 && Due(shop, "trap", 1) && Day(shop, "trap_won") < 0) Invite("louOperativeTrapFailed");
        else if (Day(shop, "questioned") < 0 && Day(shop, "captured") < 0 && Day(shop, "reveal") < 0 &&
            (Due(shop, "paid", 2) || Due(shop, "demand", 2))) Invite("louOperativeQuestioning");

        if (Due(shop, "shot", 1) && Day(shop, "round") < 0)
        { Give(shop, "lou_etched_round"); Stamp(shop, "round"); }
        if (Due(shop, "shot", 3) && Day(shop, "locker") < 0 && Day(shop, "captured") < 0 && Day(shop, "trap") < 0)
            GiveLocker(shop, false);
        if (LockerOutstanding(shop) && Day(shop, "reissued") < 0 && !shop.OwnedItems().Any(i => i.Definition.Id.Equals(LouItems.Locker)))
            GiveLocker(shop, true);
        else if (Day(shop, "locker") >= 0 && Day(shop, "captured") < 0 && Day(shop, "paid") < 0 &&
            (Day(shop, "short") >= 0 || Due(shop, "locker", 3)))
        {
            foreach (var item in shop.OwnedItems().Where(i => i.Definition.Id.Equals(LouItems.Locker))) item.Destroy();
            BeginEnding(shop, "lou_bombed_debt");
        }
        else if (Day(shop, "thanks") < 0)
        {
            int at = Day(shop, "trap") >= 0 ? Day(shop, "trap_won") < 0 ? -1 : Day(shop, "trap") + 1 :
                Day(shop, "paid") >= 0 ? Day(shop, "paid") + 2 : Day(shop, "demand") >= 0 && Day(shop, "captured") < 0 ? Day(shop, "demand") + 2 : -1;
            if (at >= 0 && shop.Day >= at)
            {
                Stamp(shop, "thanks");
                if (shop.Day <= at + 3)
                {
                    Give(shop, "storage_bay_expansion_kit", SetShabby);
                    Give(shop, "handnote", note => WriteNote(shop, note, "thanks"));
                }
            }
        }
    }

    private static void Give(ShopSession shop, string id, Action<IGameItem> prepare = null)
    {
        var item = shop.ItemFactory.Create(StockItem.Item(id));
        prepare?.Invoke(item);
        shop.RestoreItem(item, ShopArea.FrontCounter);
    }

    private static void SetShabby(IGameItem item)
        => item.Get<IItemCondition>().SetShabby(true);

    private static void WriteNote(ShopSession shop, IGameItem note, string field) =>
        note.Get<HandwrittenNote>().Write("", shop.Texts.Bind(LouItems.Locker, field).Format(Demand(shop) / 2, 3),
            shop.Texts.Bind(LouItems.Notice, "name").Value);

    private static void GiveLocker(ShopSession shop, bool again)
    {
        IGameItem box = null;
        if (!shop.GiveCounterItem(LouItems.Locker, ShopArea.FrontCounter, i => box = i, nearCenter: true)) return;
        if (!shop.GiveCounterItem(ShopStoryContent.PaperNote, ShopArea.FrontCounter,
            note => WriteNote(shop, note, again ? "replacement_letter" : "letter"))) { box.Destroy(); return; }
        Stamp(shop, "locker");
        if (again) Stamp(shop, "reissued");
    }

    internal static bool Capture(ShopSession shop, IGameItem box)
    {
        var transmitters = LouItems.Children(box).Where(i => i.Definition.Id.Equals(LouItems.Transmitter)).ToArray();
        if (transmitters.Length == 0) return false;
        foreach (var t in transmitters) t.Destroy();
        Stamp(shop, "captured");
        shop.Player.Get<StoryFlags>().Set("arrested/" + LouItems.Notice.FullId, true);
        return true;
    }

    private static void CollectLocker(ShopSession shop)
    {
        if (!LockerOutstanding(shop)) return;
        var box = shop.HomeGrid(ShopArea.FrontCounter).Placed.FirstOrDefault(p => p.Item.Definition.Id.Equals(LouItems.Locker)).Item;
        if (box == null) return;
        if (!Capture(shop, box))
        {
            bool paid = LouItems.ContentValue(box) >= Demand(shop) / 2;
            Stamp(shop, paid ? "paid" : "short");
            if (paid) QueueNews(shop, "louAdmiralAssassinated");
        }
        box.Destroy();
    }

    private static void QueueNews(ShopSession shop, string id)
    {
        if (shop.Catalog.Results.Get(BuiltInFlows.MarketEvents).TryGet(new ResourceId("ps", "market_event", id), out var news))
            shop.GetMarketEvents()?.Schedule(news, shop.Day + 1);
    }

    private static void Night(ShopSession shop)
    {
        CollectLocker(shop);
        if (!Due(shop, "morning", 1) || Day(shop, "planted") >= 0 || GamesStopped(shop)) return;
        var bomb = shop.ItemFactory.Create(LouItems.Prank);
        var targets = new List<(IItemStorageAccess Slots, int Depth, int Tie)>();
        void Visit(IGameItem item, int depth)
        {
            if (item.Storage != null && item.Storage is not ILockableStorage { IsLocked: true } &&
                shop.Player.HeldItems.Contains(item) && !item.TryGet<IItemMachine>(out _))
                targets.Add((item.Storage, depth, GameplayRandom.Current.Next()));
            if (item.Components.Contents is { } content)
                foreach (var child in content.ContainedItems) Visit(child, depth + 1);
        }
        foreach (var p in shop.Storage.Placed) Visit(p.Item, 1);
        bool placed = targets.OrderByDescending(t => t.Depth).ThenBy(t => t.Tie).Any(t =>
        {
            int slot = t.Slots.FindInput(bomb);
            return slot >= 0 && t.Slots.TryPutItem(bomb, slot);
        });
        if (!placed) shop.RestoreItem(bomb, ShopArea.Storage);
        Stamp(shop, "planted");
    }

    private static void GiveToys(ShopSession shop)
    {
        var saved = shop.Player.Get<StoryFlags>().Get(Flag + "purchases", "");
        var goods = saved.Length == 0 ? new[] { "wire_cutter", "welder", "tazer", "kitchen_knife" }.Select(StockItem.Item) :
            saved.Split(' ').Select(ResourceId.Parse);
        if (!shop.GiveCounterItem(LouItems.ToyBox, ShopArea.FrontCounter,
            box => box.Get<LouToyBox>().Fill(shop, goods.Prepend(StockItem.Item("lou_old_orders"))), nearCenter: true))
            Stamp(shop, "box_no_room");
        Stamp(shop, "box");
    }

    private static string CollectToys(ShopSession shop)
    {
        Stamp(shop, "collection");
        var box = shop.OwnedItems().FirstOrDefault(i => i.Definition.Id.Equals(LouItems.ToyBox) && i.Get<LouToyBox>().IsStoryBox);
        return box != null ? box.Get<LouToyBox>().Collect(shop) : Day(shop, "box_no_room") >= 0 ? "untouched" : "taken";
    }
}
