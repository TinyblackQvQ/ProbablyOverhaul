using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using ProbablyOverhaul.Unity.Visuals;
using UnityEngine;

internal static class StockWineChecks
{
    internal static void Run(Action<bool, string> check)
    {
        using var events = new EventBus(error => throw error);
        var art = new WineSprites();
        var content = new ContentRegistration(new ItemRegistry(), events);
        content.Load(new ContentMod[] { new BaseGameContent(liquidSprites: art), new RackModuleMod() });
        content.Texts.ForSource("ps").Register(content.Texts.Locale, new Dictionary<string,string> {
            ["item/wine_bottle:name"] = "empty-bottle",
            ["item/wine_bottle:bloomberryName"] = "finished-genuine",
            ["item/wine_bottle:gloomberryName"] = "finished-counterfeit",
            ["machine/wine:remaining"] = "fermenting({0})",
            ["machine/wine:age"] = "aged({0})"
        });
        var factory = content.ItemFactory;
        IGameItem Stock(string name) => factory.Create(StockItem.Item(name));
        var water = content.Chemicals.Get(ResourceId.Parse("ps::chemical/water"));
        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, factory, counterWidth: 3, counterHeight: 2);
        var bottle = Stock("wine_bottle");
        var wine = bottle.Get<IWineBottle>();
        var yeast = Stock("wine_yeast_infinite");
        var berries = factory.Create(WineRecipes.Berry);
        var waterBottle = Stock("bottled_water");
        var window = (ItemInventoryWindow)ItemWindows.Build(bottle);
        check(shop.Storage.Place(bottle,0,0) && shop.Storage.Place(berries,2,0) && shop.Storage.Place(yeast,4,0) &&
            shop.Storage.Place(waterBottle,6,0) && waterBottle.Get<ILiquidContainer>().SetAmount(water,750000), "prepare stock on the shop grid");
        check(window.Layout.Region(0).Width == 6 && window.Layout.Region(0).Height == 2 && window.KeepOpen() &&
            shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage,2,0,ShopArea.Storage,0,0,0) &&
            shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage,4,0,ShopArea.Storage,0,0,2) &&
            shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage,6,0,ShopArea.Storage,0,0), "fill the window cells and pour the water");
        var target = new ShopWindowTarget(ShopArea.Storage, bottle);
        check(shop.Get<ShopItemActions>().TryExecutePanelCommand(target, window.Commands, 0) && shop.Storage.Contains(yeast) && shop.Counter.IsEmpty &&
            !window.KeepOpen() && ItemWindows.Build(bottle) == null, "start closes the window and returns the same yeast beside the bottle");
        var readout = new ShopItemInfoRows();
        readout.Read(bottle, ItemInfoView.Details);
        int nights = (int)Math.Ceiling((double)wine.FermentationRemaining / wine.FermentationPower);
        check(readout.FormatText().Contains("fermenting(" + nights + ")") && bottle.Get<IItemSpriteVariant>().Art.Id.Id.EndsWith("/wine_fermenting") &&
            !bottle.Get<ILiquidContainer>().SetAmount(water,1), "fermenting stage has a countdown, artwork, and sealed inlet");
        var fill = waterBottle.Get<ILiquidContainer>();
        fill.SetAmount(water,1);
        check(!shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage,6,0,ShopArea.Storage,0,0) && fill.Contents.Volume == 1, "sealed wine refuses a pour");
        wine.AdvanceNight();
        wine.AdvanceNight();
        var rack = Stock("wine_rack");
        var machine = rack.Get<IItemMachine>();
        var run = rack.Get<IItemProcessor>();
        var display = rack.Get<IWineRackDisplay>();
        using var rackView = new ItemRenderBinding(rack, new ItemRenderQueue());
        using var bottleView = new ItemRenderBinding(bottle, new ItemRenderQueue());
        bottleView.Flush();
        check(bottle.DisplayName == "finished-genuine" && bottle.Get<IItemSpriteVariant>().Art.Id.Id.EndsWith("/bottle" + wine.QualityTier) &&
            art.Last.EndsWith("/wine_label" + wine.QualityTier), "genuine tier determines the body and label");
        var saved = factory.Save(bottle);
        using var red = Stock("wine_yeast_red");
        using var fake = Stock("wine_bottle");
        var forgery = fake.Get<IWineBottle>();
        check(red.Get<IContraband>().Level == 1 && forgery.TryPutIngredient(red,0,0) && fake.Get<ILiquidContainer>().SetAmount(water,750000) &&
            forgery.TryStartFermentation(new List<IGameItem>()) == WineStartResult.Started, "illegal yeast starts a counterfeit batch");
        forgery.AdvanceNight();
        forgery.AdvanceNight();
        using var fakeView = new ItemRenderBinding(fake, new ItemRenderQueue());
        fakeView.Flush();
        check(fake.DisplayName == "finished-counterfeit" && fake.Get<IContraband>().Level == 2 &&
            fake.Get<IItemSpriteVariant>().Art.Id.Id.EndsWith("/bottle2") && art.Last.EndsWith("/wine_label_red") &&
            !machine.TryPutItem(fake,WineRackDefinition.Bottles.Start), "counterfeit label, restriction and rack admission");
        check(!shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage,0,0,ShopArea.Storage,6,0) && wine.Stage == WineStage.Finished &&
            bottle.Get<ILiquidContainer>().Contents.Volume == 750000 && fill.Contents.Volume == 1, "one microlitre short rejects the whole bottle");
        fill.SetAmount(water,0);
        check(shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage,0,0,ShopArea.Storage,6,0) && fill.Contents.Volume == 750000 &&
            wine.Stage == WineStage.Preparing && bottle.UnitValue == 15 && bottle.DisplayName == "empty-bottle" &&
            ItemWindows.Build(bottle) != null, "pour all the wine and reuse the bottle");
        check(fake.Get<IItemTargetTool>().TryUseOn(bottle) && fake.Get<IContraband>().Level == 0 && fake.UnitValue == 15,
            "empty counterfeit bottle loses its restriction");
        var power = Stock("energy_credit");
        var battery = (ItemPower)power.Get<IItemPower>();
        var module = factory.Create("vintner::item/module");
        var note = Stock("postit");
        int open = WineRackDefinition.Modules.Index(1,0);
        check(rack.UnitValue == 350 && rack.Shape.Grid.Width == 3 && rack.Shape.Grid.Height == 3 &&
            machine.TryPutItem(power,0) && !machine.TryPutItem(module,open-1) && machine.TryPutItem(module,open) &&
            machine.TryPutItem(note,WineRackDefinition.Manual) && !run.ProcessOnce(ItemProcessTrigger.Overnight) && battery.Charge == 100,
            "AgeWell sockets, open module cells and idle power");
        for (int i = 0; i < 6; i++) check(machine.TryPutItem(factory.Restore(saved),WineRackDefinition.Bottles.Index(i,0)), "each rack column holds a finished bottle");
        rackView.Flush();
        for (int i = 0; i < 6; i++)
        {
            var layer = rackView.Layer("bottle" + i).Current;
            int y = i < 2 ? 19 : i < 4 ? 27 : 36;
            check(ReferenceEquals(layer.Texture, art.Texture) && layer.Bounds == new Rect((i%2==0?15:27)/48f,(48-y-8)/48f,10/48f,8/48f),
                "wine bottom at native offset " + i);
        }
        check(run.ProcessOnce(ItemProcessTrigger.Overnight) && battery.Charge == 85 && ((RackModule)module.Get<IMachineModule>()).Runs == 1,
            "one powered cycle applies both reductions and notifies the generic module once");
        for (int i = 0; i < 6; i++) check(machine.GetSlot(WineRackDefinition.Bottles.Start+i).Item.Get<IWineBottle>().AgeDays == 3, "quality ages every bottle");
        readout.Read(machine.GetSlot(WineRackDefinition.Bottles.Start).Item, ItemInfoView.Details);
        check(readout.FormatText().Contains("aged(" + machine.GetSlot(WineRackDefinition.Bottles.Start).Item.Get<IWineBottle>().AgeDays + ")") &&
            display.VisibleBottles == 6, "age tooltip and rack display");
        using var restored = factory.Restore(factory.Save(rack));
        check(restored.Get<IWineRackDisplay>().VisibleBottles == 6 && restored.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight) &&
            restored.Get<IItemMachine>().GetSlot(WineRackDefinition.Bottles.Start).Item.Get<IWineBottle>().AgeDays == 6, "restored rack continues with its own bottles, battery and module");
        battery.TrySupply(85);
        check(!run.ProcessOnce(ItemProcessTrigger.Overnight) && machine.GetSlot(WineRackDefinition.Bottles.Start).Item.Get<IWineBottle>().AgeDays == 3,
            "insufficient power leaves wine alone");
        rack.Destroy();

        CheckNestedReturns(shop, factory, water, check);
        Console.WriteLine("STOCK WINE PASS window, direct holder and back-counter returns, sealed transfer, restriction, six layers, module cost and age.");
    }

    private static void CheckNestedReturns(ShopSession shop, IItemFactory factory, Chemical water, Action<bool,string> check)
    {
        var bag = factory.Create("ps::item/kids_backpack");
        var bagGrid = bag.Get<IItemGridStorage>();
        check(shop.Storage.Place(bag,9,0), "bag location");
        var parent = new ShopWindowTarget(ShopArea.Storage, bag);
        var bottle = factory.Create("ps::item/wine_bottle");
        check(bagGrid.TryPutItem(bottle,0), "put the bottle inside the bag");
        var bottleTarget = new ShopWindowTarget(parent,bagGrid,0,bottle);
        IGameItem Brew()
        {
            var yeast = factory.Create("ps::item/wine_yeast_infinite");
            var wine = bottle.Get<IWineBottle>();
            check(wine.TryPutIngredient(factory.Create(WineRecipes.Berry),0,0) && wine.TryPutIngredient(yeast,2,0) &&
                bottle.Get<ILiquidContainer>().SetAmount(water,750000), "refill nested bottle");
            var window = (ItemInventoryWindow)ItemWindows.Build(bottle);
            check(shop.Get<ShopItemActions>().TryExecutePanelCommand(bottleTarget,window.Commands,0), "brew inside the bag");
            wine.AdvanceNight(); wine.AdvanceNight();
            using var receiver = factory.Create("ps::item/bottled_water");
            check(LiquidTransfer.Pour(bottle,receiver)==750000,"empty the bottle in place");
            return yeast;
        }
        var first = Brew();
        check(bagGrid.TryGetPlacement(first,out _) && !shop.Storage.Contains(first) && shop.Counter.IsEmpty, "direct container wins over outer inventory");
        while (true)
        {
            var filler = factory.Create("ps::item/postit");
            int slot = bagGrid.FindInput(filler);
            if (slot < 0) { filler.Destroy(); break; }
            check(bagGrid.TryPutItem(filler,slot), "fill space for a 2x2 yeast");
        }
        var second = Brew();
        check(shop.Counter.Contains(second) && !shop.Storage.Contains(second), "a full direct container returns to the back counter");
        var third = Brew();
        shop.RestoreItems(new[] { third, second, third });
        check(shop.Counter.PendingCount == 1 && third.Lifecycle == ItemLifecycle.Alive, "a full back counter retains the next yeast");
        check(shop.TryMove(ShopArea.Counter,0,0,ShopArea.Storage,14,0) && shop.Counter.Contains(third) &&
            shop.Counter.PendingCount == 0 && shop.Storage.Contains(second), "freeing back-counter space returns exactly the pending instance");

        var left = factory.Create("ps::item/energy_credit");
        var note = factory.Create("ps::item/postit");
        shop.RestoreItems(new[] { left,note });
        check(shop.Counter.Contains(left) && shop.Counter.PendingCount == 1, "batch returns place and queue independently");
        var snapshot = shop.Counter.Save(factory);
        var reloaded = new ShopGrid(3,2);
        try
        {
            reloaded.Restore(factory,snapshot);
            IGameItem moved = null;
            check(reloaded.PendingCount == 1 && reloaded.Export(0,0,out moved), "pending returns survive the inventory document");
            moved.Destroy();
            reloaded.RetryPending();
            check(reloaded.PendingCount == 0 && reloaded.GetItem(0,0).Definition.Id.Equals(note.Definition.Id), "a restored waiting item takes the released space");
        }
        finally { reloaded.DestroyContents(); }
        var document = factory.Create("ps::item/postit");
        shop.RestoreItem(document, ShopArea.Dossier);
        check(shop.GetGrid(ShopArea.Dossier).Contains(document), "explicit return destination");
        note.Destroy();
        check(shop.Counter.PendingCount == 0, "destroying a waiting item releases its pending entry");
        var stale = new ShopItemCommandContext(shop, bottleTarget);
        check(bagGrid.TryExportItem(0, out var removedBottle), "detach the bottle before a delayed action");
        using (removedBottle)
        {
            var recovered = factory.Create("ps::item/energy_credit");
            check(!stale.TryPutInHolder(recovered, item => shop.RestoreItem(item)) && shop.Counter.Owns(recovered) &&
                !bagGrid.TryGetPlacement(recovered, out _), "a stale window cannot put into the previous bag");
        }
    }

    private sealed class WineSprites : ISpriteLayerSource
    {
        internal readonly Texture Texture = (Texture)RuntimeHelpers.GetUninitializedObject(typeof(Texture2D));
        internal string Last;
        public void Prepare(ResourceId id) { }
        public RenderLayerContent GetLayer(ResourceId id) { Last = id.Id; return new RenderLayerContent(Texture); }
    }
    private sealed class RackModule : IMachineModule, IModuleOnUse
    {
        public ModuleStats BaseStats => new(25,50,250);
        public ModuleStats Contribution => BaseStats;
        internal int Runs;
        public void AfterMachineRun(ModuleRunContext run) => Runs++;
    }
    private sealed class RackModuleMod : ContentMod
    {
        internal RackModuleMod() : base("vintner","ps") { }
        public override void ConfigureRegistration(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.Items, writer =>
            writer.Register(new ItemDefinition(ResourceId.Parse("vintner::item/module"),ShapeGrid.SingleCell,b =>
            {
                var module = new RackModule();
                b.Add<IMachineModule>(module);
                b.Add<IModuleOnUse>(module);
            })));
    }
}
