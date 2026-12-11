using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;

internal static partial class BarterAndOutputDragRegressionChecks
{
    private static readonly ResourceId SyntheticExtractOnlyMachineId = ResourceId.Parse("synthetic::item/extract_only_machine");
    private static readonly ResourceId SyntheticNoRestoreBoxId = ResourceId.Parse("synthetic::item/no_restore_output");
    private static readonly ResourceId SyntheticCellId = ResourceId.Parse("synthetic::item/cell_token");

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Regression check failed: " + label);
    }

    private static void AdvanceAll(ShopSession shop)
    {
        int guard = 0;
        while (shop.Get<DialogueSession>().IsActive)
        {
            Check(shop.Get<DialogueSession>().Current?.Choices.Count == 0,
                "barter visit must not use DialogueChoice buttons (got choice on line: " + shop.Get<DialogueSession>().Current?.Text?.Key + ")");
            Check(shop.Get<DialogueSession>().Advance(), "advance dialogue line");
            Check(++guard < 32, "dialogue loop guard");
        }
    }

    internal static void Run(EventBus bus)
    {
        var content = new ContentRegistration(new ItemRegistry(), bus);
        content.Load(new ContentMod[] { new BaseGameContent(), new SyntheticOutputMod() });

        CheckPaidBarterLifecycleAndSaveLoad(content);
        CheckBarterOfferOwnership(content);
        CheckOutdoorBarterDelivery(content);
        CheckBarterSettlementFailures(content);
        CheckOpeningAndAddictBarterRegistration(content);
        CheckFreeRewardBarterVisitors(content);
        CheckHydroponicOutputDragSingleAndMulti(content);
        CheckExtractOnlyRollbackAndVisibleFallback(content);
        CheckBannedCommissaryBlocksStampSeller(content);
        CheckBottlePrinterWritableOutputAndStaleReaction(content);
        Console.WriteLine("BARTER & OUTPUT DRAG REGRESSION PASS counter barter cycling/save-load/free rewards + extract-only drag retention + writable output + banned_commissary.");
    }

    private static GameRun CreateRun(ContentRegistration content)
    {
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        Check(setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice")), "select apprentice");
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        setup.TrySetSkipIntro(true);
        return GameRun.Create(setup.CreateRequest(), content);
    }

    private static ItemRuntimeContext CreateRuntime() =>
        new(new EventBus(error => throw error));

    private static void CheckPaidBarterLifecycleAndSaveLoad(ContentRegistration content)
    {
        var runtime = CreateRuntime();
        using var run = CreateRun(content);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        Check(shop.Get<ShopStorefront>().IsShutterOpen, "open shutter for barter");

        int tabletRequests = 0;
        shop.Get<ShopCounterTrade>().TradeTabletRequested += () => tabletRequests++;
        int salesSettled = 0;
        shop.Get<ShopCounterTrade>().SaleSettled += (_, _) => salesSettled++;

        shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(new ResourceId("ps", "customer", "normalFoodBarter")), next: true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext(), "call normalFoodBarter");
        Check(shop.CurrentVisit.TryGet<ICounterBarter>(out var barter) && !barter.Introduced && !barter.Pending,
            "barter starts unintroduced during intro lines");

        AdvanceAll(shop);
        Check(barter.Introduced && barter.Pending && !barter.IsFreeReward, "normalFoodBarter active after intro");
        Check(barter.OfferCount == 3 && barter.OfferIndex == 0, "normalFoodBarter has 3 offer sets starting at 0");
        Check(shop.FrontCounter.Placed.Count(p => p.Item.Definition.Id.Id == "blood_bag" && VisitTradeStock.Contains(shop.CurrentVisit, p.Item)) == 2,
            "set 0 places 2 unpriced blood bags on FrontCounter");
        Check(!barter.CanAccept, "cannot accept without food on weighing counter");

        // Cycle forward and backward (wrap-around)
        Check(barter.TryCycleOffer(1) && barter.OfferIndex == 1, "cycle to set 1");
        Check(shop.FrontCounter.Placed.Count(p => p.Item.Definition.Id.Id == "scrap_metal" && VisitTradeStock.Contains(shop.CurrentVisit, p.Item)) == 3 &&
              !shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Id == "blood_bag"),
            "set 1 swaps to 3 scrap metal and withdraws old blood bags");
        Check(barter.TryCycleOffer(-2) && barter.OfferIndex == 2, "wrap-around cycle to set 2");
        Check(shop.FrontCounter.Placed.Count(p => p.Item.Definition.Id.Id == "scratcher" && VisitTradeStock.Contains(shop.CurrentVisit, p.Item)) == 2,
            "set 2 places 2 scratchers");

        // Reject non-food item and allow trade while reaction bubble is active
        var wire = content.ItemFactory.Create(new ResourceId("ps", "item", "wire"));
        shop.RestoreItem(wire, ShopArea.Storage);
        var storageSurf = new InventorySurface(shop, ShopArea.Storage);
        var counterSurf = new InventorySurface(shop, ShopArea.Counter);
        var wirePos = shop.Storage.Position(wire);
        Check(shop.TryPlaceSelection(storageSurf, counterSurf, new HashSet<IGameItem> { wire }, default,
            -(wirePos.OriginIndex % shop.Storage.Width), -(wirePos.OriginIndex / shop.Storage.Width)), "move wire to counter");
        Check(tabletRequests >= 1, "placing item for barter requests trade tablet");
        Check(!barter.CanAccept, "wire does not satisfy food barter");
        Check(shop.Get<ShopCounterTrade>().CanDiscussTrade, "reject reaction keeps trade interactive");

        // Save/load mid-visit must keep index=2 and avoid duplicating customer stock
        var snapshot = run.SaveData();
        using var restored = GameRun.Restore(snapshot, content);
        var rt2 = CreateRuntime();
        restored.Mount(rt2);
        var s2 = restored.Shop;
        s2.Mount(rt2);
        ICounterBarter rb = null;
        Check(s2.CurrentVisit != null && s2.CurrentVisit.TryGet(out rb) &&
              rb.Introduced && rb.Pending && rb.OfferIndex == 2 && rb.OfferCount == 3,
            "reloaded barter preserves index and pending state");
        Check(s2.FrontCounter.Placed.Count(p => p.Item.Definition.Id.Id == "scratcher" && VisitTradeStock.Contains(s2.CurrentVisit, p.Item)) == 2,
            "reloaded barter does not duplicate offered items");

        // Place valid food item and accept
        var meat = content.ItemFactory.Create(new ResourceId("ps", "item", "processed_meat"));
        s2.RestoreItem(meat, ShopArea.Storage);
        var meatPos = s2.Storage.Position(meat);
        int s2Sales = 0;
        s2.Get<ShopCounterTrade>().SaleSettled += (_, _) => s2Sales++;
        Check(s2.TryPlaceSelection(new InventorySurface(s2, ShopArea.Storage), new InventorySurface(s2, ShopArea.Counter),
            new HashSet<IGameItem> { meat }, default,
            2 - (meatPos.OriginIndex % s2.Storage.Width), -(meatPos.OriginIndex / s2.Storage.Width)), "move food to counter");
        Check(rb.CanAccept && rb.AcceptsPayment(meat) && !rb.AcceptsPayment(wire), "food item satisfies barter condition and AcceptsPayment");
        Check(rb.TryAccept(), "accept barter via tablet contract");
        Check(!rb.Pending && s2Sales == 1, "barter completed and recorded sale evidence");
        Check(!s2.Counter.Contains(meat), "payment item removed from counter");
        Check(s2.Counter.Placed.Any(p => p.Item.Definition.Id.Id == "wire"), "unrelated player item remains untouched");
        int ownedScratchers = s2.Counter.Placed.Count(p => p.Item.Definition.Id.Id == "scratcher" && !VisitTradeStock.Contains(s2.CurrentVisit, p.Item) && s2.Player.HeldItems.Contains(p.Item)) +
            s2.FrontCounter.Placed.Count(p => p.Item.Definition.Id.Id == "scratcher" && !VisitTradeStock.Contains(s2.CurrentVisit, p.Item) && s2.Player.HeldItems.Contains(p.Item));
        Check(ownedScratchers == 2, "offered scratchers transferred to player ownership");
        AdvanceAll(s2);
        Check(s2.CurrentVisit == null, "barter visitor departs after accept/done dialogue");
    }

    private static void CheckOpeningAndAddictBarterRegistration(ContentRegistration content)
    {
        var runtime = CreateRuntime();
        using var run = CreateRun(content);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        Check(shop.Get<ShopStorefront>().IsShutterOpen, "open shutter");

        foreach (var id in new[] { "storyFoodBarter", "addictBarter", "addictGeneralBarter" })
        {
            shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(new ResourceId("ps", "customer", id)), next: true);
            Check(shop.Get<ShopVisitQueue>().TryCallNext(), "call " + id);
            AdvanceAll(shop);
            Check(shop.CurrentVisit.TryGet<ICounterBarter>(out var b) && b.Pending && b.OfferCount > 0,
                id + " registered with a usable barter offer");
            Check(shop.FrontCounter.Placed.Any(p => VisitTradeStock.Contains(shop.CurrentVisit, p.Item)),
                id + " places physical items on FrontCounter");
            Check(shop.TryDismissCustomer(), "dismiss " + id);
            Check(!VisitTradeStock.Items(shop.CurrentVisit).Any(), id + " clears customer stock on dismiss");
        }
    }

    private static void CheckFreeRewardBarterVisitors(ContentRegistration content)
    {
        var runtime = CreateRuntime();
        using var run = CreateRun(content);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        Check(shop.Get<ShopStorefront>().IsShutterOpen, "open shutter for rewards");

        int opened = 0;
        shop.Get<ShopCounterTrade>().TradeTabletRequested += () => opened++;

        foreach (var visitor in new[] { "eleanorWarned", "serpicoConclusion" })
        {
            shop.Player.Get<StoryFlags>().Set("serpico.documentChoice", 2);
            int before = opened;
            shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(new ResourceId("ps", "customer", visitor)), next: true);
            Check(shop.Get<ShopVisitQueue>().TryCallNext(), "call " + visitor);
            AdvanceAll(shop);
            Check(opened == before + 1 && shop.CurrentVisit.TryGet<ICounterBarter>(out _) &&
                shop.CurrentVisit.Get<ICounterBarter>().IsFreeReward, visitor + " opens a free reward on the tablet");
            var offer = shop.CurrentVisit.Get<ICounterBarter>();
            var holder = CounterBarterGoods.For(shop, shop.CurrentVisit);
            if (offer.OfferCount > 1)
            {
                var original = holder.Items.ToArray();
                Check(offer.TryCycleOffer(1) && original.All(item => !VisitTradeStock.Contains(shop.CurrentVisit, item)),
                    "switching bundles withdraws the former reward");
            }
            var current = holder.Items.ToArray();
            Check(current.Length > 0 && current.All(item => VisitTradeStock.Contains(shop.CurrentVisit, item)) && offer.CanAccept && offer.TryAccept(),
                "accept the actual displayed rewards without a payment");
            AdvanceAll(shop);
            Check(shop.CurrentVisit == null && current.All(shop.Player.HeldItems.Contains),
                "each displayed reward became player property and the visitor departed");
        }
    }

    private static void CheckHydroponicOutputDragSingleAndMulti(ContentRegistration content)
    {
        var runtime = CreateRuntime();
        using var run = CreateRun(content);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);

        var hydro = content.ItemFactory.Create(new ResourceId("ps", "item", "hydroponic"));
        shop.RestoreItem(hydro, ShopArea.Storage);
        Check(shop.Storage.Contains(hydro), "hydroponic placed in storage");
        var machine = hydro.Get<IItemStorageAccess>();
        var panel = hydro.Get<IItemInventoryPanel>();
        int outputSection = -1, powerSection = -1;
        for (int s = 0; s < panel.SectionCount; s++)
        {
            var r = panel.Region(s);
            if (r.Start == HydroponicDefinition.Output.Start) outputSection = s;
            if (r.Start == 0) powerSection = s;
        }
        Check(outputSection >= 0 && powerSection >= 0, "locate hydroponic output and power sections");

        var b1 = content.ItemFactory.Create(new ResourceId("ps", "item", "wine_berry"));
        var b2 = content.ItemFactory.Create(new ResourceId("ps", "item", "wine_berry"));
        int bw = b1.Shape.Grid.Width;
        int s1 = HydroponicDefinition.Output.Index(0, 0);
        int s2 = HydroponicDefinition.Output.Index(bw, 0);
        Check(((IItemSlotRestore)machine).TryRestoreItem(b1, new SlotPlacement(b1, s1, s1, true), HydroponicDefinition.Output), "seed output b1");
        Check(((IItemSlotRestore)machine).TryRestoreItem(b2, new SlotPlacement(b2, s2, s2, true), HydroponicDefinition.Output), "seed output b2");

        var target = new ShopWindowTarget(ShopArea.Storage, hydro);
        var outSurf = new InventorySurface(shop, target, panel, machine, outputSection);
        var pwrSurf = new InventorySurface(shop, target, panel, machine, powerSection);

        // Single-select dropped onto empty cell inside output
        Check(!shop.TryPlaceSelection(outSurf, outSurf, new HashSet<IGameItem> { b1 }, default, 0, 1),
            "single drag to empty output cell rejected");
        Check(outSurf.Locate(b1, out var p1) && p1.OriginIndex == s1 && shop.Storage.PendingCount == 0,
            "single output item stays at original slot with zero pending items");

        // Single-select dropped back onto itself (no-op)
        Check(!shop.TryPlaceSelection(outSurf, outSurf, new HashSet<IGameItem> { b1 }, default, 0, 0),
            "single no-op drag rejected");
        Check(outSurf.Locate(b1, out p1) && p1.OriginIndex == s1 && shop.Storage.PendingCount == 0,
            "no-op output item stays at original slot");

        // Multi-select dropped onto empty row inside output
        Check(!shop.TryPlaceSelection(outSurf, outSurf, new HashSet<IGameItem> { b1, b2 }, default, 0, 1),
            "multi drag to empty output cells rejected");
        Check(outSurf.Locate(b1, out p1) && p1.OriginIndex == s1 &&
              outSurf.Locate(b2, out var p2) && p2.OriginIndex == s2 && shop.Storage.PendingCount == 0,
            "multi output items stay at original slots with zero pending items");

        // Multi-select shifted by dx=bw (overlapping b2's cells inside output)
        Check(!shop.TryPlaceSelection(outSurf, outSurf, new HashSet<IGameItem> { b1, b2 }, default, bw, 0),
            "overlapping multi drag inside output rejected");
        Check(outSurf.Locate(b1, out p1) && p1.OriginIndex == s1 &&
              outSurf.Locate(b2, out p2) && p2.OriginIndex == s2 && shop.Storage.PendingCount == 0,
            "overlapping multi output items stay at original slots");

        // Output item dragged onto invalid power slot
        Check(!shop.TryPlaceSelection(outSurf, pwrSurf, new HashSet<IGameItem> { b1 }, default, 0, 0),
            "output item drag onto power slot rejected");
        Check(outSurf.Locate(b1, out p1) && p1.OriginIndex == s1 && shop.Storage.PendingCount == 0,
            "output item rejected by power slot remains in output");

        // Valid extraction to shop storage still works cleanly
        var storageSurf = new InventorySurface(shop, ShopArea.Storage);
        Check(shop.PackSelection(outSurf, storageSurf, new HashSet<IGameItem> { b1, b2 }) == 2,
            "extracting output items to shop storage succeeds");
        Check(shop.Storage.Contains(b1) && shop.Storage.Contains(b2), "extracted berries visible in storage");
    }

    private static void CheckExtractOnlyRollbackAndVisibleFallback(ContentRegistration content)
    {
        var runtime = CreateRuntime();
        using var run = CreateRun(content);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);

        // 1. ItemMachine without IMachineSectionLayout: full-grid 2-item swap forces export + IItemSlotRestore rollback
        var machineItem = content.ItemFactory.Create(SyntheticExtractOnlyMachineId);
        shop.RestoreItem(machineItem, ShopArea.Storage);
        var m = machineItem.Get<ExtractOnlyTestMachine>();
        var a = content.ItemFactory.Create(SyntheticCellId);
        var b = content.ItemFactory.Create(SyntheticCellId);
        Check(((IItemSlotRestore)m).TryRestoreItem(a, new SlotPlacement(a, 0, 0, true), ExtractOnlyTestMachine.GridRegion), "seed a");
        Check(((IItemSlotRestore)m).TryRestoreItem(b, new SlotPlacement(b, 1, 1, true), ExtractOnlyTestMachine.GridRegion), "seed b");
        var mTarget = new ShopWindowTarget(ShopArea.Storage, machineItem);
        var mSurf = new InventorySurface(shop, mTarget, m, m, 0);
        // 180-degree rotation around 2x1 group swaps slot 0 <-> slot 1 (both overlap selection!)
        var swapForm = new ShopFormation(0, 0, 2, false);
        Check(!shop.TryPlaceSelection(mSurf, mSurf, new HashSet<IGameItem> { a, b }, swapForm, 1, 0),
            "full-grid swap in extract-only ItemMachine rejected");
        Check(mSurf.Locate(a, out var pa) && pa.OriginIndex == 0 &&
              mSurf.Locate(b, out var pb) && pb.OriginIndex == 1 && shop.Storage.PendingCount == 0,
            "IItemSlotRestore returns both items to exact original output slots");

        // 2. Non-IItemSlotRestore extract-only storage: failed post-export rollback surfaces visibly in Storage (never trapped pending under host)
        var boxItem = content.ItemFactory.Create(SyntheticNoRestoreBoxId);
        shop.RestoreItem(boxItem, ShopArea.Storage);
        var box = boxItem.Get<NoRestoreOutputStorage>();
        var x = content.ItemFactory.Create(SyntheticCellId);
        var y = content.ItemFactory.Create(SyntheticCellId);
        box.Seed(x, 0);
        box.Seed(y, 1);
        var bTarget = new ShopWindowTarget(ShopArea.Storage, boxItem);
        var bSurf = new InventorySurface(shop, bTarget, box, box, 0);
        Check(!shop.TryPlaceSelection(bSurf, bSurf, new HashSet<IGameItem> { x, y }, swapForm, 1, 0),
            "full-grid swap in non-restorable storage rejected");
        Check(shop.Storage.Contains(x) && shop.Storage.Contains(y) && shop.Storage.PendingCount == 0,
            "non-restorable rollback places items visibly into Storage instead of pending under host machine");
    }

    private static void CheckBannedCommissaryBlocksStampSeller(ContentRegistration content)
    {
        var stampSellerId = new ResourceId("ps", "customer", "scavStamp");
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        Check(setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice")), "select apprentice for banned_commissary");
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        setup.TrySetSkipIntro(false);
        Check(setup.TryTogglePerk(ResourceId.Parse("ps::perk/banned_commissary")), "enable banned_commissary perk");

        var runtime = CreateRuntime();
        using var bannedRun = GameRun.Create(setup.CreateRequest(), content);
        bannedRun.Mount(runtime);
        var bannedShop = bannedRun.Shop;
        bannedShop.Mount(runtime);
        Check(!bannedShop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.CommissaryAccess), "banned_commissary disables CommissaryAccess");
        Check(bannedShop.Catalog.TryGetCustomer(stampSellerId, out var stampDef) && !stampDef.Available.Value(bannedShop),
            "scavStamp definition reports unavailable when banned from commissary");
        bannedShop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(stampSellerId));
        Check(bannedShop.Get<ShopVisitQueue>().Count == 0, "direct queue rejects scavStamp under banned_commissary");

        using (bannedShop.Events.GetEvent<GenerateShopCustomers>().Subscribe(day => day.TryEnqueue(new ShopVisit(stampSellerId), next:true)))
            bannedShop.Get<ShopStorefront>().SetShutterOpen(true);
        var queue = (Newtonsoft.Json.Linq.JArray)bannedShop.SaveData()["waiting"];
        Check(!queue.Any(visit => (string)visit["customer"] == stampSellerId.FullId),
            "generation rejects a deliberately nominated supplier when the store bans them");

        // Control: without banned_commissary, scavStamp remains available
        using var normalRun = CreateRun(content);
        normalRun.Mount(runtime);
        var normalShop = normalRun.Shop;
        normalShop.Mount(runtime);
        Check(stampDef.Available.Value(normalShop), "scavStamp remains available without banned_commissary");
    }

    private static void CheckBottlePrinterWritableOutputAndStaleReaction(ContentRegistration content)
    {
        var runtime = CreateRuntime();
        using var run = CreateRun(content);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        shop.Get<ShopStorefront>().SetShutterOpen(true);

        // 1. Writable Output section (BottlePrinter) still allows overlapping shift/rotation of admitted ILiquidContainer items
        var bp = content.ItemFactory.Create(new ResourceId("ps", "item", "bottle_printer"));
        shop.RestoreItem(bp, ShopArea.Storage);
        var bpStorage = bp.Get<IItemStorageAccess>();
        var bpPanel = bp.Get<IItemInventoryPanel>();
        int outSec = -1;
        for (int s = 0; s < bpPanel.SectionCount; s++)
            if (bpPanel.Region(s).Start > 0) { outSec = s; break; }
        Check(outSec >= 0, "locate bottle_printer output section");
        var bottle = content.ItemFactory.Create(new ResourceId("ps", "item", "small_bottled_water"));
        var outRegion = bpPanel.Region(outSec);
        Check(bpStorage.TryPutItem(bottle, outRegion.Index(0, 0)), "place liquid container in bottle_printer output");
        var bpSurf = new InventorySurface(shop, new ShopWindowTarget(ShopArea.Storage, bp), bpPanel, bpStorage, outSec);
        Check(bpSurf.CanAcceptAt(bottle, outRegion.Index(0, 0), (bottle.Shape.Rotation + 1) % 4, bottle.Shape.Grid, overlapsSelection: true),
            "writable BottlePrinter output allows overlapping rotation of liquid container");

        // 2. Externally replaced reaction bubble in CounterBarter does not throw InvalidOperationException
        shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(new ResourceId("ps", "customer", "normalFoodBarter")), next: true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext(), "call normalFoodBarter for stale reaction test");
        AdvanceAll(shop);
        var junk1 = content.ItemFactory.Create(SyntheticCellId);
        var junk2 = content.ItemFactory.Create(SyntheticCellId);
        shop.RestoreItem(junk1, ShopArea.Storage);
        shop.RestoreItem(junk2, ShopArea.Storage);
        var j1Pos = shop.Storage.Position(junk1);
        var j2Pos = shop.Storage.Position(junk2);
        Check(shop.TryMove(ShopArea.Storage, j1Pos.OriginIndex % shop.Storage.Width, j1Pos.OriginIndex / shop.Storage.Width, ShopArea.Counter, 0, 0),
            "move junk1 to counter to open reaction bubble");
        Check(shop.Get<DialogueSession>().IsActive, "reaction bubble opened");
        shop.Get<DialogueSession>().Close();
        using var external = shop.Get<DialogueSession>().Open(
            new ProbablyOverhaul.Dialogue.Conversation("0", _ => new ProbablyOverhaul.Dialogue.DialogueLine("ext", "interrupt"), allowsDismiss: true));
        Check(shop.TryMove(ShopArea.Storage, j2Pos.OriginIndex % shop.Storage.Width, j2Pos.OriginIndex / shop.Storage.Width, ShopArea.Counter, 1, 0),
            "move junk2 while external conversation is active must not throw");
        Check(shop.CurrentVisit.TryGet<ICounterBarter>(out var cb) && cb.Pending, "barter still pending");
        ((ICounterBarterOffer)cb).Cancel();
        Check(!cb.Pending && !shop.FrontCounter.Placed.Any(p => VisitTradeStock.Contains(shop.CurrentVisit, p.Item)), "Cancel withdraws pending offer and clears Pending");
    }

    private sealed class SyntheticOutputMod : ContentMod
    {
        internal SyntheticOutputMod() : base("synthetic", "ps") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnPostRegister(BuiltInFlows.Customers, writer => writer.OnPreparedVisit(assembly =>
            {
                if (!assembly.Visit.Customer.Equals(ResourceId.Parse("ps::customer/normalFoodBarter"))) return;
                CounterBarterBundle Bundle(string item, int count) => new((shop, goods) =>
                {
                    for (int i = 0; i < count; i++) goods.Add(shop.ItemFactory.Create(StockItem.Item(item)));
                });
                new CounterBarter(assembly.Shop, assembly.Visit, "Merchant", () => "Food wanted",
                    new[] { Bundle("blood_bag", 2), Bundle("scrap_metal", 3), Bundle("scratcher", 2) },
                    new Predicate<IGameItem>[] { item => item.Definition.Id.Equals(StockItem.Item("processed_meat")) },
                    completionLines: () => new ProbablyOverhaul.Dialogue.DialogueText[] { "Trade complete" }).Attach();
            }));
            plan.OnRegister(BuiltInFlows.OutsideDestinations, writer => writer.Register(
                new OutsideDestinationDefinition(BarterDepot, "Barter depot", _ => { })
                {
                    Merchant = new DestinationMerchant(ResourceId.Parse("ps::customer/normalFoodBarter"), 7, 5)
                }));
            plan.OnRegister(BuiltInFlows.Items, writer =>
            {
                var def = new ExtractOnlyMachineDef();
                writer.Register(def);
                var boxDef = new ItemDefinition(SyntheticNoRestoreBoxId, ShapeGrid.SingleCell, b =>
                {
                    var st = new NoRestoreOutputStorage();
                    b.Add<NoRestoreOutputStorage>(st);
                    b.Add<IItemStorageAccess>(st);
                    b.Add<IItemSlotTransfer>(st);
                    b.Add<IItemContents>(st);
                });
                writer.Register(boxDef);
                writer.Register(new ItemDefinition(SyntheticCellId, ShapeGrid.SingleCell));
            });
        }
    }

    private sealed class ExtractOnlyMachineDef : MachineDefinition
    {
        internal ExtractOnlyMachineDef() : base(SyntheticExtractOnlyMachineId, ShapeGrid.SingleCell)
        {
            Extend(b =>
            {
                b.Add<IItemShape>(new ItemShape(BodyShape));
                var m = new ExtractOnlyTestMachine(this);
                b.Add<ExtractOnlyTestMachine>(m);
                b.Add<IItemMachine>(m);
                b.Add<IItemStorageAccess>(m);
                b.Add<IItemSlotTransfer>(m);
                b.Add<IItemContents>(m);
                b.Add<IItemInventoryPanel>(m);
            });
        }
    }

    private sealed class ExtractOnlyTestMachine : ItemMachine, IItemStorageAccess, IItemInventoryPanel
    {
        internal static readonly SlotGrid GridRegion = new(0, 2, 1);
        internal ExtractOnlyTestMachine(MachineDefinition def) : base(def, new ISlotBase[] { new BasicSlot(), new BasicSlot() }) { }
        public override string StateKey => "synthetic/extract_only";
        public override int SchemaVersion => 1;
        public override Newtonsoft.Json.Linq.JObject SaveData() => new();
        public override void ReadData(Newtonsoft.Json.Linq.JObject data, int version) { }
        public override bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null) => false;
        public override bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null) => false;
        public int FindInput(IGameItem item) => -1;
        public int NextExport() => Storage.Contents.FirstOrDefault().MainIndex;
        public int SectionCount => 1;
        public int Revision => Storage.Version;
        public SlotGrid Region(int section) => GridRegion;
        public int VisibleWidth(int section) => 2;
        public string SectionTitleKey(int section) => "output";
        public bool TryGetPlacement(IGameItem item, out SlotPlacement placement) => Storage.TryGetPlacement(item, out placement);
    }

    private sealed class NoRestoreOutputStorage : ItemComponent, IItemStorageAccess, IItemContents, IItemInventoryPanel, ISlotStorageOwner
    {
        private static readonly SlotGrid GridRegion = new(0, 2, 1);
        private readonly SlotStorage slots;
        internal NoRestoreOutputStorage() => slots = new SlotStorage(new ISlotBase[] { new BasicSlot(), new BasicSlot() }, this);
        internal void Seed(IGameItem item, int x) => Check(slots.TryPutGrid(item, GridRegion, x, 0, 0), "seed non-restorable slot " + x);
        public ISlotBase GetSlot(int index) => slots.GetSlot(index);
        public bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null) => false;
        public bool TryExportItem(int index, out IGameItem item, string side = null) => slots.TryExport(index, out item);
        public int FindInput(IGameItem item) => -1;
        public int NextExport() => 0;
        public IEnumerable<IGameItem> ContainedItems => slots.Items;
        public IEnumerable<IGameItem> PhysicalChildren => slots.Items;
        public int SectionCount => 1;
        public int Revision => slots.Version;
        public SlotGrid Region(int section) => GridRegion;
        public int VisibleWidth(int section) => 2;
        public string SectionTitleKey(int section) => "output";
        public bool TryGetPlacement(IGameItem item, out SlotPlacement placement) => slots.TryGetPlacement(item, out placement);
    }
}
