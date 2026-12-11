using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Unity;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

internal static class ContainerChecks
{
    internal static void Run(Action<bool,string> check)
    {
        using var events = new EventBus(error => throw error);
        var content = new ContentRegistration(new ItemRegistry(), events);
        content.Load(new ContentMod[] { new BaseGameContent(), new SealedBottleMod() });
        var factory = content.ItemFactory;
        var catalog = content.Chemicals;
        var water = catalog.Get(ResourceId.Parse("ps::chemical/water"));
        var grit = catalog.Get(ResourceId.Parse("ps::chemical/organic_waste"));
        var category = content.Categories.Get(ResourceId.Parse("ps::category/water"));
        var household = content.Categories.Get(ResourceId.Parse("ps::category/household_good"));
        using (var independent = factory.Create("add::item/graded_bottle"))
        using (var recipient = factory.Create("ps::item/mini_bottle"))
        {
            var provider = independent.Get<IWaterQualityLabel>();
            provider.SetLabel(8000, false);
            independent.Get<ILiquidContainer>().SetAmount(water, 100_000);
            check(independent.UnitValue == 12, "The replaced grading rule triples the four-credit contents.");
            check(LiquidTransfer.Pour(independent, recipient) == 100_000 && provider.DisplayPurity == 7123,
                "Emptying an independently graded bottle restores its own declaration.");
        }
        foreach (var (id, millilitres, width, height) in new[]
        {
            ("bottled_water", 750, 1, 4), ("small_bottled_water", 450, 1, 3), ("mini_bottle", 250, 1, 2),
            ("large_bottled_water", 2000, 2, 4), ("water_jug", 6000, 4, 4), ("water_pitcher", 3000, 3, 4),
            ("1ml_dropper", 1, 1, 2), ("5ml_dropper", 5, 1, 2), ("25ml_cylinder", 25, 1, 2),
            ("50ml_cylinder", 50, 1, 2), ("100ml_cylinder", 100, 1, 2), ("med_bottle_red", 250, 1, 2),
            ("med_bottle_blue", 250, 1, 2), ("med_bottle_violet", 250, 1, 2), ("med_bottle_orange", 250, 1, 2),
            ("med_bottle_small_pink", 150, 1, 1)
        })
        {
            using var stock = factory.Create("ps::item/" + id);
            var shape = stock.Components.Get<IItemShape>().Grid;
            check(stock.Components.Get<ILiquidCapacity>().Microlitres == millilitres * 1000 &&
                shape.Width == width && shape.Height == height && stock.Components.Get<ILiquidContainer>().Contents.Volume == 0,
                "Registered stock capacity and footprint: " + id);
        }
        using var bottle = factory.Create("ps::item/bottled_water");
        using var mini = factory.Create("ps::item/mini_bottle");
        var source = bottle.Components.Get<ILiquidContainer>();
        var target = mini.Components.Get<ILiquidContainer>();
        check(bottle.UnitValue == 5 && bottle.Categories.Contains(household), "An empty stock bottle has its container value.");
        source.SetContents(new GameLiquid(catalog, 60, new[] { new ChemicalAmount(water, 300_000), new ChemicalAmount(grit, 200_000) }));
        target.SetContents(new GameLiquid(catalog, 10, new[] { new ChemicalAmount(water, 150_000) }));
        long energy = source.Contents.EnergyMillijoules + target.Contents.EnergyMillijoules;
        check(LiquidTransfer.Pour(bottle, mini) == 100_000 && source.Contents.Volume == 400_000 &&
            target.Contents.Volume == 250_000 && target.Contents.GetAmount(grit) == 40_000 &&
            Math.Abs(target.Contents.Temperature - 30) < .001 && energy == source.Contents.EnergyMillijoules + target.Contents.EnergyMillijoules,
            "The free space determines the proportional pour and mixed temperature.");
        check(LiquidTransfer.Pour(bottle, mini) == 0 && bottle.UnitValue == 21 && bottle.Categories.Contains(category),
            "Full targets leave the source and its volume-based price untouched.");
        using var dropper = factory.Create("ps::item/1ml_dropper");
        var draw = dropper.Components.Get<ILiquidContainer>();
        check(bottle.Components.Get<IItemDropTarget>().OnDropItem.Invoke(dropper, ItemDropPhase.Use) == ItemDropResult.Accept && draw.Contents.Volume == 1000 &&
            draw.Contents.GetAmount(grit) == 400 && bottle.Components.Get<IItemDropTarget>().OnDropItem.Invoke(dropper, ItemDropPhase.Use) == ItemDropResult.Accept && draw.Contents.Volume == 0,
            "The same drag draws with an empty dropper and dispenses with a filled one.");

        using var sealedBottle = factory.Create("add::item/sealed");
        var sealedLiquid = (SealedLiquid)sealedBottle.Components.Get<ILiquidContainer>();
        check(LiquidTransfer.Pour(bottle, sealedBottle) == 0 && source.Contents.Volume == 400_000,
            "An external receiver can refuse without debiting the source.");
        using var pitcher = factory.Create("ps::item/water_pitcher");
        using var cartridge = factory.Create("ps::item/water_filter");
        using var uv = factory.Create("ps::item/uv_filter");
        var socket = pitcher.Components.Get<IItemSocket>();
        var filterState = (IItemStateComponent)cartridge.Components.Get<IInletWaterFilter>();
        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, factory);
        using (var drain = factory.Create("ps::item/drain"))
        using (var independent = factory.Create("add::item/graded_bottle"))
        {
            var grade = independent.Get<IWaterQualityLabel>();
            grade.SetLabel(8000, false);
            independent.Get<ILiquidContainer>().SetAmount(water, 1000);
            check(shop.Storage.Place(drain,0,0) && shop.Storage.Place(independent,0,2) &&
                shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage,0,2,ShopArea.Storage,0,0) &&
                grade.DisplayPurity == 7123 && independent.Get<ILiquidContainer>().Contents.Volume == 0,
                "The working shop drain resets the independent label when it empties the bottle.");
        }
        shop.Storage.Place(bottle, 0, 0);
        shop.Storage.Place(cartridge, 2, 0);
        shop.Storage.Place(pitcher, 4, 0);
        shop.Mount(new ItemRuntimeContext(events));
        check(!socket.CanInstall(uv) && shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, 2, 0, ShopArea.Storage, 4, 0) &&
            socket.Installed == cartridge && cartridge.IsMounted && shop.Storage.GetItem(2, 0) == null, "Install an owned inlet cartridge through a shop drop.");
        check(LiquidTransfer.Pour(sealedBottle, pitcher) == 0 && filterState.SaveData().Value<int>("durability") == 400 &&
            sealedLiquid.Contents.Volume == 11_000, "A sealed source preserves cartridge wear.");
        check(shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, 0, 0, ShopArea.Storage, 4, 0), "A shop drop pours into the pitcher.");
        var filtered = pitcher.Components.Get<ILiquidContainer>().Contents;
        check(source.Contents.Volume == 0 && bottle.Categories.Contains(household) && filtered.GetAmount(water) == 240_000 &&
            filtered.GetAmount(grit) == 256 && filtered.Volume == 240_256 && filterState.SaveData().Value<int>("durability") == 240,
            "Inlet filtration discards trapped matter and charges only the committed cartridge.");
        using var restored = factory.Restore(factory.Save(pitcher));
        var savedFilter = restored.Components.Get<IItemSocket>().Installed;
        check(savedFilter != cartridge && ((IItemStateComponent)savedFilter.Components.Get<IInletWaterFilter>()).SaveData().Value<int>("durability") == 240 &&
            restored.Components.Get<ILiquidContainer>().Contents.GetAmount(grit) == 256 && restored.Categories.Contains(category),
            "The nested cartridge and filtered liquid survive reload.");
        var wear = cartridge.Get<IWaterFilterWear>();
        var bag = factory.Create("ps::item/kids_backpack");
        var grid = bag.Get<IItemGridStorage>();
        using var looseCartridge = factory.Create("ps::item/water_filter");
        check(shop.Storage.Place(bag,12,0) && grid.TryPutItem(looseCartridge,0), "a wearable child in an aggregate grid");
        int bagVersion = bag.Components.InformationVersion;
        looseCartridge.Get<IWaterFilterWear>().SetRemaining(399);
        check(bag.Components.InformationVersion > bagVersion, "wear invalidates an aggregate grid immediately");
        int pitcherVersion = pitcher.Components.InformationVersion;
        wear.SetRemaining(239);
        check(pitcher.Components.InformationVersion > pitcherVersion, "wear invalidates the pitcher immediately");
        check(shop.Get<ShopItemActions>().TryEject(ShopArea.Storage,4,0) && socket.Installed == null && shop.Storage.Contains(cartridge) && cartridge.IsMounted,
            "Eject returns the same cartridge to the grid.");
        pitcherVersion = pitcher.Components.InformationVersion;
        wear.SetRemaining(238);
        check(pitcherVersion == pitcher.Components.InformationVersion, "an ejected filter no longer dirties its former owner");

        var microbe = catalog.Get(ResourceId.Parse("ps::chemical/microbe"));
        check(shop.Storage.Place(uv,7,5) && uv.UnitValue == 150 && uv.Get<ShopSpriteReference>().Id.Id.EndsWith("/uv") &&
            uv.Categories.Contains(StockItem.Category("water_purification_supply")) && uv.TryGet<IWaterFilter>(out _), "UV stock assets and both roles");
        source.SetContents(new GameLiquid(catalog, 20, new[] { new ChemicalAmount(water,500000), new ChemicalAmount(grit,200000), new ChemicalAmount(microbe,50000) }));
        int treatments = 0;
        source.Changed += _ => treatments++;
        check(shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage,7,5,ShopArea.Storage,0,0) && treatments == 1 && source.Contents.Volume == 750000 &&
            source.Contents.GetAmount(water) == 550000 && source.Contents.GetAmount(grit) == 200000 && source.Contents.GetAmount(microbe) == 0,
            "one UV treatment preserves volume and other substances");
        check(shop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage,7,5,ShopArea.Storage,0,0) && treatments == 1, "UV on a clean sample has no extra writes");
        using var root = factory.Create(PurifierRules.PurifierId);
        var machine = root.Get<IPurifierMachine>();
        var art = root.Get<IItemSpriteVariant>();
        var note = factory.Create("ps::item/postit");
        check(root.UnitValue == 250 && art.Art.Id.Id.EndsWith("/purifier") && root.Categories.Contains(StockItem.Category("manufacture")) &&
            note.Shape.Grid.Width == 2 && note.Shape.Grid.Height == 2 && note.UnitValue == 0 && note.Categories.Contains(StockItem.Category("document")) &&
            machine.TryPutItem(note,PurifierDefinition.NoteIndex), "purifier and note match the stock definition");
        check(shop.Storage.Export(bottle) && machine.TryPutItem(bottle,PurifierDefinition.ContainerIndex) && art.Art.Id.Id.EndsWith("/purifier_w") &&
            machine.TryPutItem(factory.Create("ps::item/energy_credit"),PurifierDefinition.BatteryIndex), "insert a real bottle and power cell");
        var rows = new ShopItemInfoRows();
        content.Texts.ForSource("ps").Register(content.Texts.Locale, new System.Collections.Generic.Dictionary<string,string> {
            ["machine/purifier:max_purity"] = "purity({0})", ["machine/purifier:removed"] = "removed({0})"
        });
        rows.Read(root, ItemInfoView.Details);
        check(rows.FormatText().Contains("purity(" + (PurifierRules.GetMaximumPurity(0)/100m).ToString("0.##") + ")") &&
            !rows.FormatText().Contains("removed(") && machine.LastRemovedMicroliters == 0, "empty treatment history and stock purity ceiling");
        int removed = machine.RunNightlyCycle();
        rows.Read(root, ItemInfoView.Details);
        check(removed > 0 && rows.FormatText().Contains("removed(" + (removed/1000m).ToString("0.#") + ")"), "actual treatment volume in millilitres");
        long before = GC.GetAllocatedBytesForCurrentThread();
        int redraws = 0;
        for (int i = 0; i < 1000; i++) if (rows.Read(root,ItemInfoView.Details)) redraws++;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        check(redraws == 0 && allocated == 0, "unchanged stock purifier tooltip reuses status and numeric rows");
        Console.WriteLine($"Stock purifier: 1000 repeated tooltip reads, {redraws} redraws, {allocated} B (offline).");
    }

    private sealed class SealedBottleMod : ContentMod
    {
        internal SealedBottleMod() : base("add", "ps") { }
        public override void ConfigureRegistration(RegistrationPlan plan) =>
            plan.OnRegister(BuiltInFlows.Items, items =>
            {
                var catalog = items.Chemicals;
                var water = catalog.Get(ResourceId.Parse("ps::chemical/water"));
                var waste = catalog.Get(ResourceId.Parse("ps::chemical/organic_waste"));
                var graded = LiquidContainerContent.DefineBottle(items, new WaterBottleOptions(ResourceId.Parse("add::item/graded_bottle"),
                    ShapeGrid.SingleCell, 100, "test", "bottle"));
                graded.Extend(b => b.Set<IWaterQualityLabel>(new ExternalGrade()));
                items.Register(graded);
                items.Register(new ItemDefinition(ResourceId.Parse("add::item/sealed"), ShapeGrid.SingleCell, builder => builder.Add<ILiquidContainer>(
                    new SealedLiquid(new GameLiquid(catalog, 20, new[] { new ChemicalAmount(water, 10_000), new ChemicalAmount(waste, 1000) })))));
            });
    }
    private sealed class ExternalGrade : IGradedWaterQualityLabel
    {
        private readonly WaterQualityGrade grade = new("external", 0, 7123, 200);
        public int DefaultDeclaredPurity => 7123;
        public WaterQualityGrade ResolveGrade(int purity) => grade;
        public int DisplayPurity { get; private set; }
        public bool Exposed { get; private set; }
        public bool StripTested { get; set; }
        public void SetLabel(int purity, bool exposed) { DisplayPurity = purity; Exposed = exposed; }
    }
    private sealed class SealedLiquid : ILiquidContainer
    {
        public IItemLiquid Contents { get; }
        public event Action<ILiquidContainer> Changed { add { } remove { } }
        internal SealedLiquid(IItemLiquid contents) => Contents = contents;
        public bool SetContents(IItemLiquid contents, Func<bool> commitCost = null) => false;
    }
}
