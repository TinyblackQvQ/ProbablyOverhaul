using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using ProbablyOverhaul.Upgrades;
using ProbablyOverhaul.Unity.Visuals;

internal static class ShopInteractions
{
    internal static void Verify(ContentRegistration content, EventBus events, IReadOnlyDictionary<string,JObject> languages)
    {
        var setup = new NewGameSetup(content.NewGame,content.Perks,false);
        setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using var run = GameRun.Create(setup.CreateRequest(),content);
        var runtime = new ItemRuntimeContext(events);
        ProjectorChecks.Verify(content, setup, runtime, languages);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        string[] opening = null;
        using (shop.Events.GetEvent<GenerateShopCustomers>().Subscribe(day => opening = day.PendingVisits.Select(v => v.Customer.Id).ToArray()))
            shop.Get<ShopStorefront>().SetShutterOpen(true);
        Check(opening != null && opening.SequenceEqual(new[] {"mentor","food_scav_story","spacerFoodStory","spacerFoodStory2","wanted_intro"}),
            "unmodified apprentice tutorial day-one queue: "+string.Join(", ",opening ?? Array.Empty<string>()));
        foreach (var (guest,min,max) in new[] { ("spacerFoodStory",61L,69L), ("spacerFoodStory2",75L,100L) })
        {
            Check(shop.Catalog.TryGetCustomer(new ResourceId("ps","customer",guest),out var customer),"tutorial buyer registered");
            long? budget = customer.StartingBudget.Value(shop);
            Check(budget >= min && budget <= max,"tutorial buyer budget "+guest);
        }

        using var lamp = content.ItemFactory.Create(ResourceId.Parse("ps::item/black_lamp"));
        var art = lamp.Get<IItemSpriteVariant>();
        Check(art.Art.Id.Id.EndsWith("/black_lamp"),"unplaced lamp is off");
        var display = shop.GetGrid(ShopArea.DisplayCase);
        int paints = 0;
        ((IRenderState)art).Changed += () => paints++;
        Check(display.Place(lamp,0,0) && paints == 1,"placing a previously visible lamp in the showcase repaints it");
        foreach (int expected in new[] {2,3,1})
        {
            Check(art.Art.Id.Id.EndsWith("_alt_"+expected),"installed lamp artwork "+expected);
            Check(shop.Get<ShopItemActions>().TryActivate(ShopArea.DisplayCase,0,0),"select next showcase signal");
        }
        Check(paints == 4 && display.Export(lamp) && paints == 5 && art.Art.Id.Id.EndsWith("/black_lamp"),"visible lamps publish each mode change and turn off when removed");
        Check(shop.Counter.PlaceInFirstSpace(lamp),"place lamp on counter");
        var lampTarget = new ShopWindowTarget(ShopArea.Counter,lamp);
        Check(shop.Get<ShopItemActions>().TryActivate(lampTarget) && paints == 5 && art.Art.Id.Id.EndsWith("/black_lamp"),"switching the signal outside the showcase leaves the visible lamp off");
        Check(shop.Counter.Export(lamp) && display.Place(lamp,0,0) && paints == 6 && art.Art.Id.Id.EndsWith("_alt_3"),"returning a lamp displays the selected signal");
        VerifyOccupiedCage(shop,content.ItemFactory);

        VerifyNetworkPhone(shop);
        var upgrade = shop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades).First(u => u.Prerequisites.Count == 0 && shop.Get<NetworkAccount>().NetworkPrice(u) > 1 && !shop.Get<NetworkAccount>().HasNetworkUpgrade(u.Id));
        long price = shop.Get<NetworkAccount>().NetworkPrice(upgrade);
        run.Player.Get<IPlayerWallet>().SetBalance(1);
        shop.Get<NetworkAccount>().AddNetworkFavor(price-1);
        Check(shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(upgrade.Id) && shop.Get<NetworkAccount>().HasNetworkUpgrade(upgrade.Id) && shop.Get<NetworkAccount>().NetworkFavor == 0 && run.Player.Get<IPlayerWallet>().Balance == 0,
            "network purchase combines favor and credit");
        foreach (var (locale, native) in languages)
        {
            content.Texts.SetLocale(locale);
            var hints = new UpgradeHintChecks(locale, content.Texts.Culture, native, languages["en"]);
            VerifyUpgrades(shop,content.ItemFactory,events,hints);
            hints.AdditionalEquipment(shop, content.ItemFactory, events);
        }
        content.Texts.SetLocale("en");
        var informant = new ShopVisit(ResourceId.Parse("ps::customer/shadyCustomerInformation"));
        shop.Get<ShopVisitQueue>().Enqueue(informant, next:true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == informant, "informant arrives");
        Check(shop.Get<DialogueSession>().Advance() && shop.Get<DialogueSession>().Advance(), "informant reaches the offer");
        long creditsBeforeDecline = shop.Player.Get<IPlayerWallet>().Balance;
        var papersBeforeDecline = shop.Counter.ContainedItems.ToArray();
        Check(shop.Get<DialogueSession>().Choose(1) && shop.CurrentVisit == null && !shop.Get<DialogueSession>().IsActive &&
            shop.Player.Get<IPlayerWallet>().Balance == creditsBeforeDecline && papersBeforeDecline.SequenceEqual(shop.Counter.ContainedItems),
            "declining the tip ends the visit immediately without a sale, receipt or closing sales line");
        VerifySeller(shop,content.ItemFactory);
        VerifySkippedOpening(content,runtime);
        GeorgioGoodsChecks.Verify(content, runtime, languages);
        TradeReportChecks.Verify(content, runtime, languages);
        StorageCoordinatorChecks.Verify(content,runtime,languages);
        CatalogChecks.VerifyVisitorAliases(shop, languages);
        OutingTextChecks.Verify(run, content, languages);
        Console.WriteLine("Shop entries passed: normal opening, four skip-tutorial suppliers, chemist budget conversion, machine upgrades and tooltips, lamp modes, mixed payment, thief empty-roll stock and foreign container access.");
    }

    private static void VerifyNetworkPhone(ShopSession shop)
    {
        Check(shop.Catalog.TryGetPhoneContact(8376, out var contact), "the installed Joe Wild number is registered");
        var call = new ProbablyOverhaul.Dialogue.DialogueSession();
        int openings = 0;
        void Open() { openings++; call.Close(); }
        shop.Get<ShopServiceAccess>().NetworkServicesRequested += Open;
        try
        {
            call.Open(contact.Dial(shop));
            Check(openings == 0 && call.Advance() && call.Current.Choices.Count == 2 &&
                  call.Choose(0) && openings == 1 && !call.IsActive, "dialing Wild and choosing services transfers the call immediately");
            Check(contact.DirectoryEntry(shop) == 0, "the assistant can now be quick-dialed");
            call.Open(contact.Dial(shop, quickDial: true));
            Check(call.Current.Choices.Count == 2 && call.Choose(1) && call.Advance() && !call.IsActive && openings == 1,
                "ending a quick call leaves the network closed");
            call.Open(contact.Dial(shop, quickDial: true));
            Check(call.Choose(0) && openings == 2 && !call.IsActive, "quick dial can reopen Wild's services");
        }
        finally { shop.Get<ShopServiceAccess>().NetworkServicesRequested -= Open; }
    }

    private sealed class MissOffers : Random
    {
        public override double NextDouble() => .999;
    }
    private sealed class PickSupplier : Random
    {
        private readonly int choice;
        internal PickSupplier(int choice) : base(17) { this.choice = choice; }
        public override int Next(int maxValue) => maxValue == 4 ? choice : base.Next(maxValue);
    }
    private static void VerifySkippedOpening(ContentRegistration content,ItemRuntimeContext runtime)
    {
        var random = typeof(GameplayRandom).GetField("random",BindingFlags.Static | BindingFlags.NonPublic);
        string[] suppliers = {"miner","shadyPharma","lowerLevelChemist","farmer_standard"};
        for (int i=0;i<suppliers.Length;i++)
        {
            var setup = new NewGameSetup(content.NewGame,content.Perks,false);
            setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
            setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
            Check(setup.TrySetSkipIntro(true),"choose skip tutorial");
            using var run = GameRun.Create(setup.CreateRequest(),content);
            var shop = run.Shop;
            run.Mount(runtime); shop.Mount(runtime);
            Check(shop.Catalog.TryGetCustomer(ResourceId.Parse("ps::customer/rareLowerLevelChemist"),out var rare) &&
                rare.StartingBudget.Value(shop) == 75 && rare.Trade.BudgetConversionPercent == 125,"rare chemist uses the same native budget overload");
            var previous = random.GetValue(null);
            try
            {
                random.SetValue(null,new PickSupplier(i));
                shop.Get<ShopStorefront>().SetShutterOpen(true);
            }
            finally { random.SetValue(null,previous); }
            Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit.Customer.Id == "scavGeneral" && shop.Get<ShopCounterTrade>().CustomerBudget == null,"skip intro opens with a wholesale-only scavenger");
            FinishDialogue(shop);
            Check(shop.Get<ShopCounterTrade>().QuoteWholesale() is { Count: > 0, DiscountPercent: >= 15 and <= 25 },"scavenger offers a discounted lot");
            Check(shop.TryDismissCustomer() && shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit.Customer.Id == suppliers[i],"first-day supplier draw "+suppliers[i]);
            var budget = shop.Get<ShopCounterTrade>().CustomerBudget;
            Check(i switch { 0 => budget is >= 65 and <= 75, 1 => budget == null, 2 => budget == 75, _ => budget is >= 80 and <= 150 },
                "supplier initial funds "+suppliers[i]+": "+budget);
            FinishDialogue(shop);
            var quote = shop.Get<ShopCounterTrade>().QuoteWholesale();
            Check(quote is { Count: > 0 } && (i is 0 or 2 ? quote.DiscountPercent is >= 15 and <= 25 : quote.DiscountPercent == 15),"supplier stock and wholesale terms");
            if (i == 2)
            {
                run.Player.Get<IPlayerWallet>().SetBalance(quote.Price);
                long converted = quote.Lines.Sum(line => line.Price * 125 / 100);
                Check(shop.Get<ShopCounterTrade>().TryBuyWholesale(quote) && shop.Get<ShopCounterTrade>().CustomerBudget == 75 + converted,"actual chemist proceeds increase budget at 125 percent");
            }
        }
    }
    private static void FinishDialogue(ShopSession shop)
    {
        for (int i=0;i<16 && shop.Get<DialogueSession>().IsActive;i++) shop.Get<DialogueSession>().Advance();
        Check(!shop.Get<DialogueSession>().IsActive,"customer finished introducing stock");
    }
    private static void VerifyOccupiedCage(ShopSession shop, IItemFactory factory)
    {
        using var cage = factory.Create(StockItem.Item("animal_cage"));
        Check(shop.Counter.PlaceInFirstSpace(cage),"place occupied cage fixture");
        var view = (ItemInventoryWindow)ItemInventoryWindow.FromItem(cage);
        var target = new ShopWindowTarget(ShopArea.Counter, cage);
        var residents = new List<(int Slot,IGameItem Rat)>();
        void FillRow(SlotGrid area, int y)
        {
            for (int x=0; x<10; x+=2)
            {
                var rat=factory.Create(StockItem.Item("rat"));
                int slot=area.Index(x,y);
                Check(cage.Storage.TryPutItem(rat,slot),"fill cage row " + y);
                residents.Add((slot,rat));
            }
        }
        for (int y=0; y<3; y++) FillRow(view.Layout.Region(2),y);
        int drawnRevision=view.Layout.Revision, drawnHeight=view.Layout.Region(2).Height;
        cage.Components.InformationChanged += () =>
        {
            if (drawnRevision==view.Layout.Revision) return;
            drawnRevision=view.Layout.Revision;
            drawnHeight=view.Layout.Region(2).Height;
        };
        for (int level=0; level<=5; level++)
        {
            using var ingot=factory.Create(StockItem.Item("metal_ingot"));
            Check(shop.Counter.PlaceInFirstSpace(ingot),"place selectable ingot");
            var source=new ShopWindowTarget(ShopArea.Counter,ingot);
            bool available=level<5;
            Check(shop.Get<ShopItemActions>().CanSelectTool(source) && shop.Get<ShopItemActions>().CanUseOn(source,target)==available, "select ingot and preview occupied cage at " + level);
            int revision=view.Layout.Revision;
            Check(shop.Get<ShopItemActions>().TryUseOn(source,target)==available, "use selected ingot on occupied cage at " + level);
            var grid=view.Layout.Region(2);
            int height=3+Math.Min(5,level+1);
            Check(grid.Width==10 && grid.Height==height && drawnHeight==height && (view.Layout.Revision!=revision)==available,
                "live cage panel dimensions after expansion " + level);
            Check(residents.All(row=>ReferenceEquals(cage.Storage.GetSlot(row.Slot).Item,row.Rat)),"existing rats keep their cells");
            if (available) FillRow(grid,height-1);
        }
        var reopened=(ItemInventoryWindow)ItemInventoryWindow.FromItem(cage);
        Check(reopened.Layout.Region(2).Height==8 && residents.Count==40,"reopened full 80-cell cage");
        var condition=cage.Get<ProbablyOverhaul.Agriculture.IRatCage>();
        Check(cage.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight) && condition.Health<condition.MaxHealth,
            "occupied cage takes wear");
        using var scrap=factory.Create(StockItem.Item("scrap_metal"));
        Check(shop.Counter.PlaceInFirstSpace(scrap),"place selectable scrap");
        var repair=new ShopWindowTarget(ShopArea.Counter,scrap);
        Check(shop.Get<ShopItemActions>().CanSelectTool(repair) && shop.Get<ShopItemActions>().CanUseOn(repair,target) && shop.Get<ShopItemActions>().TryUseOn(repair,target) &&
            condition.Health==condition.MaxHealth && reopened.Layout.Region(2).Height==8,"selected scrap repairs without adding a row");
        Console.WriteLine("Occupied cage: 30 to 80 cells through selected ingots, 40 real rats. Showcase: all lamp mode and transfer repaints.");
    }
    private static void VerifyUpgrades(ShopSession shop,IItemFactory factory,EventBus events,UpgradeHintChecks hints)
    {
        int clicks=0;
        using var ratchet=events.GetSource<ItemSound>().Subscribe(sound=> { if (sound.Clip.Equals(GameAudio.Ratchet)) clicks++; });
        foreach (var (id,part,limit) in new[] {
            ("bottle_printer","common_electronic",9), ("vacuum_robot","common_electronic",1), ("metal_scanner","common_electronic",17),
            ("current_converter","common_electronic",5), ("fridge","scrap_metal",7), ("fridge","common_electronic",7),
            ("animal_cage","metal_ingot",5), ("ras","scrap_metal",4), ("ras","metal_ingot",4), ("ras","common_electronic",12),
            ("water_tank","scrap_metal",15)
        })
        {
            using var machine = factory.Create(StockItem.Item(id));
            Check(shop.Counter.PlaceInFirstSpace(machine) && shop.Counter.Contains(machine),"place "+id);
            shop.Counter.TryGetPlacement(machine,out var position);
            int x=position.MainIndex%shop.Counter.Width, y=position.MainIndex/shop.Counter.Width;
            var tooltip = new ShopItemInfoRows();
            string Reading()
            {
                tooltip.Read(machine,ItemInfoView.Details);
                return string.Join("\n",Enumerable.Range(0,tooltip.Count).Select(n=>tooltip[n].Text));
            }
            string first = Reading();
            var matching = new System.Collections.Generic.List<ProbablyOverhaul.Upgrades.Upgrade>();
            for (int n=0;n<=limit;n++)
            {
                hints.Machine(machine,part,n);
                using var material = factory.Create(StockItem.Item(part));
                Check(shop.Counter.PlaceInFirstSpace(material),"place "+part);
                if (machine.TryGet<ProbablyOverhaul.Upgrades.IUpgradable>(out var rules))
                {
                    rules.CollectUpgrades(material,matching);
                    bool available = matching.Any(rule=>rules.CanUpgrade(machine,rule.Id,material));
                    Check(available == (n<limit),"upgrade rule availability "+id+" / "+part+" / "+n);
                }
                shop.Counter.TryGetPlacement(material,out var from);
                bool preview = ShopItemActions.MayDropOn(material,machine);
                int before=clicks;
                bool applied = shop.Get<ShopItemActions>().TryDropOn(ShopArea.Counter,from.MainIndex%shop.Counter.Width,from.MainIndex/shop.Counter.Width,ShopArea.Counter,x,y);
                bool consumed = material.Lifecycle == ItemLifecycle.Destroyed;
                Check(clicks-before == (n<limit?1:0),"successful upgrade plays one ratchet "+id+" / "+n);
                Check(n<limit ? preview && applied && consumed :
                    !consumed && (shop.Counter.Contains(material) || machine.Components.Contents.PhysicalChildren.Contains(material)),
                    id+" / "+part+" / "+n+" preview="+preview+" applied="+applied+" consumed="+consumed);
            }
            Check(first != Reading(),"upgrade changes visible tooltip "+id+" / "+part);
        }
    }
    private static void VerifySeller(ShopSession shop,IItemFactory factory)
    {
        var thief = new ShopVisit(ResourceId.Parse("ps::customer/thief"));
        shop.Get<ShopVisitQueue>().Enqueue(thief,next:true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == thief,"thief starts a selling visit");
        // Drive only the loot rolls. The installed offer callbacks and shop inventory paths run normally.
        var random = typeof(GameplayRandom).GetField("random",BindingFlags.Static | BindingFlags.NonPublic);
        var previous = random.GetValue(null);
        try
        {
            random.SetValue(null,new MissOffers());
            for (int i=0;i<8 && shop.Get<DialogueSession>().IsActive;i++) shop.Get<DialogueSession>().Advance();
        }
        finally { random.SetValue(null,previous); }
        var offers = VisitTradeStock.Items(shop.CurrentVisit).ToArray();
        Check(offers.Length == 3 && offers.All(it => it.Definition == offers[0].Definition && !it.Get<IStolenGoods>().IsStolen) &&
            offers[0].Definition.Id.Id is "common_medical" or "common_chemical","three ordinary goods before stolen tutorial after all thief rolls miss");
        var stolen = offers[0].Get<IStolenGoods>();
        var tooltip = new ShopItemInfoRows();
        bool HeatRow(int value) => Enumerable.Range(0,tooltip.Count).Any(i =>
            tooltip[i].Presentation == ProbablyOverhaul.Presentation.ItemHintStyle.Stolen &&
            tooltip[i].Text.Contains(value.ToString(),StringComparison.Ordinal));
        stolen.SetHeat(75);
        tooltip.Read(offers[0],ItemInfoView.Details);
        Check(HeatRow(75),"stolen tooltip shows actual heat and style");
        stolen.SetHeat(25);
        tooltip.Read(offers[0],ItemInfoView.Details);
        Check(HeatRow(25) && !HeatRow(75),"heat change refreshes the current tooltip");
        stolen.SetHeat(0);
        tooltip.Read(offers[0],ItemInfoView.Details);
        Check(!HeatRow(25),"cooled goods remove the stolen tooltip");

        var box = factory.Create(StockItem.Item("water_test_container"));
        StockItem.Fill(factory,box.Storage,"water_test_strip",1);
        Check(shop.CurrentVisit.Get<ICustomerStock>().TryOffer(box) && shop.FrontCounter.Contains(box),"customer container on visible counter");
        var outer = new ShopWindowTarget(ShopArea.FrontCounter,box);
        var strip = box.Storage.GetSlot(0).Item;
        var inner = new ShopWindowTarget(outer,box.Storage,0,strip);
        Check(strip != null && shop.Get<ShopItemActions>().CanOpenWindow(outer,true) && !shop.Get<ShopItemActions>().CanOpenWindow(outer) &&
            shop.Get<ShopItemActions>().CanInteractWith(inner,true) && !shop.Get<ShopItemActions>().CanInteractWith(inner),"inspect customer container and contents without write permission");
        using var crate = factory.Create(StockItem.Item("eng_box"));
        Check(shop.Counter.PlaceInFirstSpace(crate),"place locked crate on own counter");
        Check(!shop.Get<ShopItemActions>().CanOpenWindow(new ShopWindowTarget(ShopArea.Counter,crate),true),"locked crate cannot be inspected");
    }

    private static void Check(bool valid,string name)
    {
        if (!valid) throw new InvalidOperationException(name);
    }
}
