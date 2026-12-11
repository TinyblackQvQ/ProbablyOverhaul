using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Players;
// TEMP-PARITY: HydroponicDirectory.MealCap, LouToyBoxHelper, LouOperativeHelper, StoreUIManager.TriggerBombing.
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Unity;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

internal static partial class Rev13ReviewChecks
{
    private static void CheckLou(ContentRegistration content, ItemRuntimeContext runtime)
    {
        var meal = content.ItemFactory.Create(Id("item/meal_cap"));
        Check(meal.UnitValue == 19 && meal.Shape.Grid.Width == 1 && meal.Shape.Grid.Height == 2 &&
            meal.Get<IItemCalories>().Calories == 195 && meal.Get<IBlendableIngredient>().Composition != null &&
            !meal.TryGet<IMealCap>(out _), "Standalone meal cap");
        meal.Destroy();
        using var run = NewRun(content, "apprentice", "normal", true);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        var flags = shop.Player.Get<StoryFlags>();
        flags.Set(BusinessPermit.BoughtDay, 1);
        run.SetDay(16);
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        Check(((JArray)run.SaveData()["shop"]["waiting"]).Any(v => (string)v["customer"] == Id("customer/wanted5").FullId),
            "Lou must enter the normal queue fourteen days after her first eligible morning");
        void Call(string id)
        {
            shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(Id("customer/" + id)), next: true);
            Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit.Customer.Equals(Id("customer/"+id)), "Arrive " + id);
        }
        static void Speak(ShopSession s)
        {
            int n = 0;
            while (s.Get<DialogueSession>().IsActive && s.Get<DialogueSession>().Current.Choices.Count == 0 && n++ < 25)
                Check(s.Get<DialogueSession>().Advance(), "Advance Lou dialogue");
        }
        Call("louOperativeIntro");
        Speak(shop);
        var transmitter = shop.FrontCounter.Placed.Single(p => p.Item.Definition.Id.Equals(LouItems.Transmitter)).Item;
        Check(shop.FrontCounter.Export(transmitter), "Pick up the transmitter");
        shop.RestoreItem(transmitter, ShopArea.Storage);
        Call("louBoxDrop");
        Speak(shop);
        var box = shop.FrontCounter.Placed.Single(p => p.Item.Definition.Id.Equals(LouItems.ToyBox)).Item;
        Check(box.Components.Contents.PhysicalChildren.Any(i => i.Definition.Id.Equals(Id("item/lou_old_orders"))), "Original orders in Lou's box");
        Check(shop.Storage.Export(transmitter) && box.Storage.TryPutItem(transmitter, box.Storage.FindInput(transmitter)), "Hide transmitter");
        var extra = content.ItemFactory.Create(Id("item/small_pistol_ammo"));
        Check(box.Storage.TryPutItem(extra, box.Storage.FindInput(extra)), "Additional player property");
        var snapshot = run.SaveData();
        using (var restored = GameRun.Restore(snapshot, content))
        {
            restored.Mount(runtime);
            var s = restored.Shop;
            s.Mount(runtime);
            s.Get<ShopVisitQueue>().Enqueue(new ShopVisit(Id("customer/louBoxCollect")), next: true);
            Check(s.Get<ShopVisitQueue>().TryCallNext(), "Collect box after restoring references");
            Speak(s);
            Check(s.CurrentVisit.TryGet<ICounterBarter>(out var gift) && gift.Pending && gift.IsFreeReward && gift.OfferCount == 4 &&
                s.CurrentVisit.Data.Value<string>("box") == "untouched" &&
                s.Player.Get<StoryFlags>().Get<int>("probablystolen::story_flag/lou/captured") == 16 &&
                s.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Equals(Id("item/small_pistol_ammo"))) &&
                s.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Equals(Id("item/turbo_booster_adv")) && VisitTradeStock.Contains(s.CurrentVisit, p.Item)),
                "Capture through the box, return foreign goods and place first reward offer on counter");
            Check(gift.TryCycleOffer(3) &&
                s.FrontCounter.Placed.Count(p => p.Item.Definition.Id.Equals(Id("item/module_bay_expansion_kit")) && VisitTradeStock.Contains(s.CurrentVisit, p.Item)) == 2 &&
                !s.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Equals(Id("item/turbo_booster_adv"))),
                "Cycle counter reward offer to two module kits");
            Check(gift.TryAccept(), "Accept two module kits through barter tablet");
            Speak(s);
            int kits = s.Counter.Placed.Count(p => p.Item.Definition.Id.Equals(Id("item/module_bay_expansion_kit"))) +
                s.FrontCounter.Placed.Count(p => p.Item.Definition.Id.Equals(Id("item/module_bay_expansion_kit")));
            Check(s.CurrentVisit == null && kits == 2,
                "Gift committed once");
        }
        using (var peek = GameRun.Restore(snapshot, content))
        {
            peek.Mount(runtime);
            var s = peek.Shop;
            s.Mount(runtime);
            var toyBox = s.FrontCounter.Placed.Single(p => p.Item.Definition.Id.Equals(LouItems.ToyBox)).Item;
            var inventory = (ItemInventoryWindow)ItemWindows.Build(toyBox);
            Check(!toyBox.Get<LouToyBox>().Opened, "Building the inventory preview counted as opening the box");
            inventory.Opened();
            s.Get<ShopVisitQueue>().Enqueue(new ShopVisit(Id("customer/louBoxCollect")), next: true);
            Check(s.Get<ShopVisitQueue>().TryCallNext(), "Opened box collection");
            Speak(s);
            Check(s.CurrentVisit.Data.Value<string>("box") == "peeked", "Opened, complete box");
        }
        var trapSnapshot = (JObject)snapshot.DeepClone();
        trapSnapshot["shop"]["waiting"] = new JArray(); // All mandatory visits are finished before the shutter attempt.
        trapSnapshot["shop"]["components"]["probablystolen::component/tenancy"]["dueDay"] = 21; // Day 16 also has no outstanding rent.
        using (var trap = GameRun.Restore(trapSnapshot, content))
        {
            trap.Mount(runtime);
            var s = trap.Shop;
            s.Mount(runtime);
            var toyBox = s.FrontCounter.Placed.Single(p => p.Item.Definition.Id.Equals(LouItems.ToyBox)).Item;
            var device = toyBox.Components.Contents.PhysicalChildren.Single(i => i.Definition.Id.Equals(LouItems.Transmitter));
            var grid = (IItemGridStorage)toyBox.Storage;
            Check(grid.TryGetPlacement(device, out var place) && grid.TryExportItem(place.MainIndex, out _), "Remove transmitter");
            s.RestoreItem(device, ShopArea.FrontCounter);
            s.Get<ShopVisitQueue>().Enqueue(new ShopVisit(Id("customer/louBoxCollect")), next: true);
            Check(s.Get<ShopVisitQueue>().TryCallNext(), "Start the expose route");
            s.OnFixedUpdate(.1);
            Check(!s.CurrentVisit.Data.Value<bool>("revealed") && s.FrontCounter.Export(device), "Expose delay");
            Check(grid.TryPutItem(device, grid.FindInput(device)), "Conceal before reveal");
            s.OnFixedUpdate(.3);
            Check(!s.CurrentVisit.Data.Value<bool>("revealed"), "A hidden transmitter triggered the trap");
            Check(grid.TryGetPlacement(device, out place) && grid.TryExportItem(place.MainIndex, out _), "Expose again");
            s.RestoreItem(device, ShopArea.Counter);
            s.OnFixedUpdate(.31);
            Check(s.CurrentVisit.Data.Value<bool>("revealed") && device.Lifecycle == ItemLifecycle.Destroyed, "Exposed transmitter noticed");
            Speak(s);
            Check(s.Get<DialogueSession>().Current.AllowsTrade, "Trap accepts trade");
            var ammo = content.ItemFactory.Create(Id("item/small_pistol_ammo"));
            Check(s.Counter.PlaceInFirstSpace(ammo), "Place a donation on the scale");
            var offer = new ShopTabletQuote(s, false);
            long contribution = ammo.UnitValue;
            Check(offer.Donation && offer.Total == 0 && offer.DonationCredit == contribution && offer.Exchange(false),
                "Use the trade tablet to donate at intrinsic value");
            Speak(s);
            Check(s.Get<ShopStorefront>().CanCloseShutter, "Lou permits a shutter attempt after mandatory visitors are cleared");
            s.Get<ShopStorefront>().SetShutterOpen(false);
            Check(s.Get<ShopStorefront>().IsShutterOpen && s.CurrentVisit != null && !s.CurrentVisit.Data.Value<bool>("collecting"),
                "The shutter settles Lou's donation through her dismissal handler");
            Speak(s);
            long before = s.Player.Get<IPlayerWallet>().Balance;
            Check(s.Get<DialogueSession>().Choose(0), "Cover remaining trap expenses");
            Speak(s);
            Check(s.Player.Get<IPlayerWallet>().Balance == before - (500 - contribution) && s.CurrentVisit == null &&
                s.Player.Get<StoryFlags>().Get<int>("probablystolen::story_flag/lou/trap_won") == s.Day, "Trap settled once");
        }
        var orders = box.Components.Contents.PhysicalChildren.Single(i => i.Definition.Id.Equals(Id("item/lou_old_orders")));
        orders.Destroy();
        Call("louBoxCollect");
        Speak(shop);
        Check(shop.Get<RunOutcome>().EndingPending && shop.Get<RunOutcome>().Ending == null && !shop.Get<ShopStorefront>().CanCloseShutter && !shop.Get<ShopVisitQueue>().TryCallNext() &&
            shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Equals(Id("item/c4_set"))), "Missing toys start the counter countdown");
        shop.OnFixedUpdate(2);
        using (var restored = GameRun.Restore(run.SaveData(), content))
        {
            restored.Mount(runtime);
            restored.Shop.Mount(runtime);
            restored.Shop.OnFixedUpdate(2.4);
            Check(restored.Get<RunOutcome>().Ending == null, "Ending fired early after load");
            restored.Shop.OnFixedUpdate(.2);
            Check(restored.Get<RunOutcome>().Ending == Id("ending/lou_bombed").FullId, "Countdown must resume");
        }

        using var shot = NewRun(content, "apprentice", "normal", true);
        shot.Mount(runtime);
        shot.Shop.Mount(runtime);
        shot.Shop.Get<ShopStorefront>().SetShutterOpen(true);
        shot.Player.Get<StoryFlags>().Set(ShopStoryContent.SidearmUnlocked, true);
        var suspect = new ShopVisit(Id("customer/wanted5"));
        shot.Shop.Get<ShopVisitQueue>().Enqueue(suspect, next: true);
        Check(shot.Shop.Get<ShopVisitQueue>().TryCallNext(), "First Lou visit at counter");
        var interrupted = shot.Shop.Get<DialogueSession>().Current;
        Check(shot.Shop.Get<CounterSecuritySession>().TryAct(shot.Player, suspect, CounterAction.Draw) &&
            suspect.Get<CounterAimReaction>().Open(shot.Shop).Single().Text.Key.EndsWith(":lou_gun_drawn") &&
            shot.Shop.Get<CounterSecuritySession>().TryAct(shot.Player, suspect, CounterAction.Holster) &&
            ReferenceEquals(interrupted, shot.Shop.Get<DialogueSession>().Current), "Holster resumes the same line");
        Check(shot.Shop.Get<CounterSecuritySession>().TryAct(shot.Player, suspect, CounterAction.Draw) &&
            shot.Shop.Get<CounterSecuritySession>().TryAct(shot.Player, suspect, CounterAction.Shoot), "Lou survives the actual counter encounter");
        Speak(shot.Shop);
        Check(shot.Shop.CurrentVisit == null && shot.Player.Get<StoryFlags>().Get<int>("probablystolen::story_flag/lou/shot") == 1,
            "Departure starts the shot route");
        var later = shot.SaveData();
        later["shop"]["shutterOpen"] = false;
        later["shop"]["waiting"] = new JArray();
        using var delivery = GameRun.Restore(later, content);
        delivery.SetDay(4);
        delivery.Mount(runtime);
        delivery.Shop.Mount(runtime);
        delivery.Shop.Get<ShopStorefront>().SetShutterOpen(true);
        var locker = delivery.Shop.FrontCounter.Placed.Single(p => p.Item.Definition.Id.Equals(LouItems.Locker)).Item;
        Check(locker.Storage is IItemGridStorage { Grid.Width: 10, Grid.Height: 7 } &&
            delivery.Shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Equals(Id("item/lou_etched_round"))) &&
            delivery.Shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Equals(Id("item/handnote"))), "Shot route locker, round and letter");
        GameRun Closed(JObject save)
        {
            save["shop"]["closedForDay"] = true;
            save["shop"]["shutterOpen"] = false;
            save["shop"]["waiting"] = new JArray();
            var overnight = GameRun.Restore(save, content);
            overnight.Mount(runtime);
            overnight.Shop.Mount(runtime);
            return overnight;
        }
        using (var shortLocker = Closed(delivery.SaveData()))
        {
            shortLocker.Shop.EndDay();
            shortLocker.Shop.Get<ShopStorefront>().SetShutterOpen(true);
            Check(shortLocker.Shop.Get<RunOutcome>().EndingPending && !shortLocker.Shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Equals(LouItems.Locker)),
                "An underfunded locker is collected overnight and the following opening starts the debt ending");
        }
        var hidden = content.ItemFactory.Create(LouItems.Transmitter);
        Check(locker.Storage.TryPutItem(hidden, locker.Storage.FindInput(hidden)), "Place device in the debt locker");
        using (var intercepted = Closed(delivery.SaveData()))
        {
            intercepted.Shop.EndDay();
            intercepted.Shop.Get<ShopStorefront>().SetShutterOpen(true);
            Check(!intercepted.Shop.Get<RunOutcome>().EndingPending && intercepted.Player.Get<StoryFlags>().Get<int>("probablystolen::story_flag/lou/captured") == 4,
                "Locker collection with device precedes debt evaluation");
        }
        using var prankRun = NewRun(content, "apprentice", "normal", true);
        prankRun.SetDay(2);
        prankRun.Player.Get<StoryFlags>().Set("probablystolen::story_flag/lou/morning", 1);
        var stash = content.ItemFactory.Create(Id("item/evidence_box"));
        ((ILockableStorage)stash.Storage).Unlock();
        prankRun.Shop.RestoreItem(stash, ShopArea.Storage);
        using (var overnight = Closed(prankRun.SaveData()))
        {
            overnight.Shop.EndDay();
            IGameItem PlantedInStorage(ShopSession s) => s.Storage.Placed.SelectMany(p => LouItems.Children(p.Item))
                .Single(i => i.Definition.Id.Equals(LouItems.Prank));
            var planted = PlantedInStorage(overnight.Shop);
            Check(((LouItems.LouPrank)planted.Get<IPlayerItemUse>()).Armed, "Prank planted inside a container after the overnight disarming phase");
            using var next = Closed(overnight.SaveData());
            next.Shop.EndDay();
            Check(!((LouItems.LouPrank)PlantedInStorage(next.Shop).Get<IPlayerItemUse>()).Armed, "A missed prank disarms the next night");
        }
        var fake = content.ItemFactory.Create(LouItems.Prank);
        shot.Shop.RestoreItem(fake, ShopArea.Storage);
        var use = fake.Get<IPlayerItemUse>();
        Check(use.CanUse(shot.Player) && use.TryUse(shot.Player) && !use.TryUse(shot.Player), "Disarm the prank once");
        var loaded = content.ItemFactory.Restore(content.ItemFactory.Save(fake));
        Check(!((LouItems.LouPrank)loaded.Get<IPlayerItemUse>()).Armed, "Disarmed prank survives restore");
        loaded.Destroy();
        Console.WriteLine("Lou: permit schedule, box outcomes, hidden/exposed transmitter, shot delivery and saved countdown passed.");
    }
}
