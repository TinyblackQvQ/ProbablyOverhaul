using System;
using System.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Recycling;
using ProbablyOverhaul.Reloading;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Salvage;
using ProbablyOverhaul.Shop;

internal static class Rev2M4RecyclingChecks
{
    private sealed class CustomRecyclingMod : ContentMod
    {
        internal static readonly ResourceId RecipeId = new("testmod", "recycle_recipe", "flux_to_glass");
        internal CustomRecyclingMod() : base("testmod") { }

        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.RecycleRecipes, static w =>
            {
                var fluxId = StockItem.Item("flux_agent");
                w.Register(new RecycleRecipeDefinition(RecipeId,
                    item => item.Definition.Id.Equals(fluxId),
                    new[] { new RecycleYieldSpec(RecyclingContent.GlassCulletId, 50, 100) },
                    order: 5));
            });
        }
    }

    internal static void Run(Action<bool, string> check)
    {
        using var bus = new EventBus(e => throw e);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        content.Load(new[] { new BaseGameContent() });

        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        check(setup.TrySelectScenario(new ResourceId("ps", "scenario", "apprentice")), "select apprentice");
        check(setup.TrySetSkipIntro(true, true), "skip intro");
        setup.SelectDifficulty(new ResourceId("ps", "difficulty", "normal"));
        using var run = GameRun.Create(setup.CreateRequest(), content);
        var shop = run.Shop;
        var factory = content.ItemFactory;
        var items = content.Items;
        var compactors = content.Results.Get(BuiltInFlows.MaterialCompactorKinds);

        var ownership = run.Player.HeldItems;
        IGameItem MakeOwned(ResourceId id)
        {
            var item = factory.Create(id);
            ItemPossession.Transfer(item, ownership);
            return item;
        }
        void PlaceInShop(IGameItem item)
        {
            ItemPossession.Transfer(item, null);
            shop.RestoreItem(item);
        }
        static SlotStorage SlotsOf(IGameItem machine) => ((Workstation)machine.Get<IItemMachine>()).Slots;

        // --- U24 Material Compactors ---
        check(compactors.Kinds.Count == 6, "6 vanilla compactor kinds");
        var organizerItem = MakeOwned(RecyclingContent.PartsOrganizerId);
        check(organizerItem.Get<ShopSpriteReference>().Id.Id.EndsWith("/part_organizer", StringComparison.Ordinal), "parts_organizer singular sprite");
        check(!organizerItem.Categories.Contains(StockItem.Category("container")), "compactor lacks container category");
        check(items.Get(RecyclingContent.PartsOrganizerId).DefaultUnitValue == 300, "compactor base value 300");
        organizerItem.Destroy();

        var filamentItem = MakeOwned(RecyclingContent.FilamentSpoolId);
        check(filamentItem.Get<ShopSpriteReference>().Id.Id.EndsWith("/fillament_spool", StringComparison.Ordinal), "filament_spool sprite typo matches upstream");
        check(filamentItem.Categories.Contains(StockItem.Category("gunsmith_supply")), "filament_spool carries gunsmith_supply");
        filamentItem.Destroy();

        var compactorItem = MakeOwned(RecyclingContent.ScrapCompactorId);
        check(compactorItem.Description.Contains("Scrap Metal", StringComparison.Ordinal) &&
              compactorItem.Description.Contains("20", StringComparison.Ordinal), "compactor description formatted");
        PlaceInShop(compactorItem);
        var compactorTool = compactorItem.Get<IItemTargetTool>();
        var compactor = compactorItem.Get<IMaterialCompactor>();
        foreach (long val in new[] { 10L, 11L, 12L })
        {
            var s = MakeOwned(StockItem.Item("scrap_metal"));
            ((IItemValueOverride)s).CustomUnitValue = val;
            PlaceInShop(s);
            check(compactorTool.CanUseOn(s) && compactorTool.TryUseOn(s), "compact scrap unit " + val);
            check(s.Lifecycle != ItemLifecycle.Alive, "loose scrap destroyed on compact");
        }
        var packedScrap = compactor.InteriorStorage.Items.Single();
        var scrapStack = packedScrap.Get<CompactedMaterialStack>();
        check(scrapStack.UnitCount == 3 && scrapStack.UnitValue == 33 && scrapStack.SingleUnitValue == 11, "cumulative value conserved");

        // Uncompact 1 unit into interior 6x3 grid first
        check(packedScrap.Get<IPlayerItemUse>().TryUse(run.Player), "uncompact one scrap into interior");
        check(scrapStack.UnitCount == 2 && scrapStack.UnitValue == 22, "remaining stack holds 2 units value 22");
        check(compactor.InteriorStorage.Items.Count() == 2, "uncompacted scrap placed in compactor interior");

        // Add-by-hand rejected on scrap_metal, accepted on common_electronic
        var extraScrap = MakeOwned(StockItem.Item("scrap_metal"));
        check(!scrapStack.CanAddLooseMaterial(extraScrap), "compacted_scrap_metal disallows add-by-hand");
        extraScrap.Destroy();

        var elecTray = MakeOwned(RecyclingContent.ElectronicTrayId);
        var elecStack = elecTray.Get<CompactedMaterialStack>();
        var looseElec = MakeOwned(StockItem.Item("common_electronic"));
        check(elecStack.CanAddLooseMaterial(looseElec) && elecStack.TryAddLooseMaterial(looseElec), "common_electronic_tray accepts add-by-hand");
        check(elecStack.UnitCount == 2 && elecStack.UnitValue == 66, "electronic tray count & value updated");
        check(looseElec.Lifecycle != ItemLifecycle.Alive, "loose electronic consumed");

        // Merge stack capping at 20 with remainder conserved
        var scrapSource = MakeOwned(RecyclingContent.CompactedScrapMetalId);
        scrapSource.Get<CompactedMaterialStack>().Initialize(19, 190);
        PlaceInShop(scrapSource);
        check(compactorTool.TryUseOn(scrapSource), "merge 19 into stack of 2");
        check(scrapStack.UnitCount == 20 && scrapStack.UnitValue == 202, "target capped at 20 with value 202");
        check(scrapSource.Lifecycle == ItemLifecycle.Alive && scrapSource.Get<CompactedMaterialStack>().UnitCount == 1 && scrapSource.Get<CompactedMaterialStack>().UnitValue == 10, "remainder unit left on source");

        // Stack save/restore round-trip
        var restoredStack = factory.Restore(factory.Save(scrapSource));
        check(restoredStack.Get<CompactedMaterialStack>().UnitCount == 1 && restoredStack.Get<CompactedMaterialStack>().UnitValue == 10, "compacted stack round-trip");
        restoredStack.Destroy();

        // Transient loose-unit use-on-target (common_electronic_tray upgrades ammo_press)
        var press = MakeOwned(StockItem.Item("ammo_press"));
        var elecTool = elecTray.Get<IItemTargetTool>();
        check(elecTool.CanUseOn(press) && elecTool.TryUseOn(press), "electronic tray upgrades ammo press");
        check(elecStack.UnitCount == 1 && elecStack.UnitValue == 33, "electronic tray decremented after transient use");
        check(press.Get<IAmmoPress>().PowerUpgrades == 1, "ammo press power upgrade applied");
        press.Destroy();
        elecTray.Destroy();

        // Wire spooler single-wire toggle persists
        var spooler = MakeOwned(RecyclingContent.WireSpoolerId);
        check(!spooler.Get<IMaterialCompactor>().SingleWireMode, "wire spooler defaults to connected run");
        check(spooler.Get<IPlayerItemUse>().TryUse(run.Player) && spooler.Get<IMaterialCompactor>().SingleWireMode, "wire spooler toggles single mode");
        var restoredSpooler = factory.Restore(factory.Save(spooler));
        check(restoredSpooler.Get<IMaterialCompactor>().SingleWireMode, "wire spooler single mode persists");
        spooler.Destroy();
        restoredSpooler.Destroy();

        // Ruined machine dismantling allowed with scrap_compactor
        var smallRuined = MakeOwned(StockItem.Item("ruined_machine_small"));
        check(smallRuined.Get<IRuinedMachine>().CanDismantleWith(RecyclingContent.ScrapCompactorId), "scrap_compactor can dismantle ruined machine");
        smallRuined.Destroy();

        // ISalvageYieldAbsorber absorbs into compactor
        var absorberCompactor = MakeOwned(RecyclingContent.ScrapCompactorId);
        var rawYield = factory.Create(StockItem.Item("junk"));
        check(absorberCompactor.Get<ISalvageYieldAbsorber>().TryAbsorbYield(rawYield), "compactor absorbs salvage yield");
        check(rawYield.Lifecycle != ItemLifecycle.Alive && absorberCompactor.Get<IMaterialCompactor>().InteriorStorage.Items.Single().Definition.Id.Equals(RecyclingContent.CompactedJunkId), "absorbed junk packed");
        absorberCompactor.Destroy();

        // Furnace smelts compacted_scrap_metal and rejects compacted_junk without junk module
        var furnaceItem = MakeOwned(StockItem.Item("furnace"));
        var furnace = (Furnace)furnaceItem.Get<IItemMachine>();
        check(SlotsOf(furnaceItem).TryPutSingle(MakeOwned(StockItem.Item("energy_credit_ext")), 0), "insert furnace battery");
        var packedScrapFeed = MakeOwned(RecyclingContent.CompactedScrapMetalId);
        packedScrapFeed.Get<CompactedMaterialStack>().Initialize(8, 80);
        check(SlotsOf(furnaceItem).TryPutGrid(packedScrapFeed, Furnace.Input, 0, 0, 0), "furnace accepts compacted_scrap_metal");
        var packedJunkRejected = MakeOwned(RecyclingContent.CompactedJunkId);
        check(!furnace.CanPutItem(packedJunkRejected, Furnace.Input.Start + 3), "furnace rejects compacted_junk without junk module");
        packedJunkRejected.Destroy();
        check(furnace.ProcessOnce(ItemProcessTrigger.Overnight), "furnace smelts from compacted scrap");
        check(packedScrapFeed.Get<CompactedMaterialStack>().UnitCount < 8, "furnace consumed units from compacted stack");
        furnaceItem.Destroy();

        // Printer prints from filament_spool and consumes 1 unit
        var printerItem = MakeOwned(StockItem.Item("printer"));
        var printerTrays = (PrinterTrays)printerItem.Get<IItemMachine>();
        var printer = (Printer)printerItem.Get<IPrintJob>();
        check(printerTrays.Slots.TryPutSingle(MakeOwned(StockItem.Item("energy_credit_ext")), PrinterSlots.Battery), "insert printer battery");
        check(printerTrays.Slots.TryPutSingle(MakeOwned(StockItem.Item("printer_chip_22_mag")), PrinterSlots.Chip), "insert 22 mag chip");
        var spool = MakeOwned(RecyclingContent.FilamentSpoolId);
        spool.Get<CompactedMaterialStack>().Initialize(5, 60);
        check(printerTrays.Slots.TryPutGrid(spool, PrinterSlots.Input, 0, 0, 0), "printer accepts filament_spool");
        check(printer.TryProcess(ItemProcessTrigger.Overnight).CanRun, "printer starts batch from filament_spool");
        check(spool.Get<CompactedMaterialStack>().UnitCount == 4, "printer consumed 1 unit from filament_spool");
        printerItem.Destroy();

        // --- U25 Glass Cullet, Bottle Chips, Recycler ---
        check(items.Get(RecyclingContent.GlassCulletId).DefaultUnitValue == 15, "glass_cullet value 15");
        var beerProg = content.Results.Get(BuiltInFlows.PrintPrograms)[new ResourceId("ps", "print_program", "empty_beer_bottle")];
        var wineProg = content.Results.Get(BuiltInFlows.PrintPrograms)[new ResourceId("ps", "print_program", "wine_bottle")];
        check(beerProg.Count == 7 && beerProg.Work == 16 && wineProg.Count == 3 && wineProg.Work == 24, "glass bottle chip definitions");

        var recyclerItem = MakeOwned(RecyclingContent.RecyclerId);
        PlaceInShop(recyclerItem);
        MachineInstructions.Install(factory, recyclerItem);
        var recycler = (RecyclerMachine)recyclerItem.Get<IRecyclerMachine>();
        check(SlotsOf(recyclerItem).GetSlot(RecyclerMachine.ManualSlot).Item != null, "recycler manual installs");
        var recBat = MakeOwned(StockItem.Item("energy_credit_ext"));
        int chargeBefore = recBat.Get<IItemPower>().Available;
        check(SlotsOf(recyclerItem).TryPutSingle(recBat, RecyclerMachine.BatterySlot), "insert recycler battery");
        check(!recycler.ProcessOnce(ItemProcessTrigger.Overnight) && recBat.Get<IItemPower>().Available == chargeBefore, "empty recycler draws no power");

        var blockedOut = MakeOwned(StockItem.Item("scrap_metal"));
        check(!recycler.CanPutItem(blockedOut, RecyclerMachine.Output.Start), "recycler output blocks manual insertion");
        blockedOut.Destroy();

        var junkBlock = MakeOwned(RecyclingContent.CompactedJunkId);
        junkBlock.Get<CompactedMaterialStack>().Initialize(6, 18);
        check(SlotsOf(recyclerItem).TryPutGrid(junkBlock, RecyclerMachine.Input, 0, 0, 0), "recycler accepts compacted_junk");
        check(recycler.ProcessOnce(ItemProcessTrigger.Overnight), "recycler processes compacted_junk");
        check(recBat.Get<IItemPower>().Available == chargeBefore - 6, "recycler drew lazy base power 6");
        check(recycler.LastNightCount == 4, "recycler capped at 4 items per night");
        check(junkBlock.Get<CompactedMaterialStack>().UnitCount == 2, "4 of 6 compacted junk consumed");
        check(recycler.GetProgressX100(StockItem.Item("scrap_metal")) == 400, "scrap_metal flushed at 10000 leaving 400");
        check(SlotsOf(recyclerItem).Items.Any(it => it.Definition.Id.Equals(StockItem.Item("scrap_metal"))), "scrap_metal placed in output");

        // Bare bottle accepted; filled bottle rejected
        var waterBottle = MakeOwned(StockItem.Item("bottled_water"));
        if (waterBottle.TryGet<ILiquidContainer>(out var liq) && liq.Contents != null && liq.Contents.Volume > 0)
        {
            check(!recycler.CanAcceptInput(waterBottle), "filled bottled_water rejected");
            liq.SetContents(null);
        }
        check(recycler.CanAcceptInput(waterBottle), "bare empty bottled_water accepted");
        waterBottle.Destroy();

        // Ammo round recycles into reloading components
        var ammoRecyclerItem = MakeOwned(RecyclingContent.RecyclerId);
        PlaceInShop(ammoRecyclerItem);
        var ammoRecycler = (RecyclerMachine)ammoRecyclerItem.Get<IRecyclerMachine>();
        check(SlotsOf(ammoRecyclerItem).TryPutSingle(MakeOwned(StockItem.Item("energy_credit_ext")), RecyclerMachine.BatterySlot), "ammo recycler battery");
        check(SlotsOf(ammoRecyclerItem).TryPutGrid(MakeOwned(StockItem.Item("small_pistol_ammo")), RecyclerMachine.Input, 0, 0, 0), "insert round 1");
        check(SlotsOf(ammoRecyclerItem).TryPutGrid(MakeOwned(StockItem.Item("small_pistol_ammo")), RecyclerMachine.Input, 1, 0, 0), "insert round 2");
        check(ammoRecycler.ProcessOnce(ItemProcessTrigger.Overnight), "recycler processes 2 ammo rounds");
        check(ammoRecycler.GetProgressX100(StockItem.Item("projectile_22")) == 2000, "projectile_22 remainder 2000 after flush");

        // Save/restore preserves recycler state; idle night clears lastNightCount
        var restoredRec = factory.Restore(factory.Save(recyclerItem));
        check(((RecyclerMachine)restoredRec.Get<IRecyclerMachine>()).GetProgressX100(StockItem.Item("scrap_metal")) == 400 &&
              restoredRec.Get<IRecyclerMachine>().LastNightCount == 4, "recycler state persists");
        restoredRec.Destroy();

        junkBlock.Destroy();
        int chargeAfter = recBat.Get<IItemPower>().Available;
        check(!recycler.ProcessOnce(ItemProcessTrigger.Overnight) && recycler.LastNightCount == 0 && recBat.Get<IItemPower>().Available == chargeAfter, "lastNightCount resets on idle night");

        // --- U27 Deconstructor ---
        check(DeconstructorMachine.RollUnits(100f, 100) == 1 && DeconstructorMachine.RollUnits(100f, 200) == 2 && DeconstructorMachine.RollUnits(50f, 0) == 0, "RollUnits exact counts");
        var deconstructorItem = MakeOwned(RecyclingContent.DeconstructorId);
        PlaceInShop(deconstructorItem);
        MachineInstructions.Install(factory, deconstructorItem);
        var deconstructor = (DeconstructorMachine)deconstructorItem.Get<IDeconstructorMachine>();
        check(SlotsOf(deconstructorItem).GetSlot(DeconstructorMachine.ManualSlot).Item != null, "deconstructor manual installs");
        var decBat = MakeOwned(StockItem.Item("energy_credit_ext"));
        int decChargeBefore = decBat.Get<IItemPower>().Available;
        check(SlotsOf(deconstructorItem).TryPutSingle(decBat, DeconstructorMachine.BatterySlot), "deconstructor battery");
        check(!deconstructor.ProcessOnce(ItemProcessTrigger.Overnight) && decBat.Get<IItemPower>().Available == decChargeBefore, "empty deconstructor draws no power");

        var staged = MakeOwned(RecyclingContent.CompactedScrapMetalId);
        check(SlotsOf(deconstructorItem).TryPutGrid(staged, DeconstructorMachine.Output, 0, 0, 0), "deconstructor output allows staging compacted stack");
        var nestedMachine = MakeOwned(StockItem.Item("furnace"));
        check(!deconstructor.CanPutItem(nestedMachine, DeconstructorMachine.Output.Start + 3), "deconstructor output rejects machines");
        nestedMachine.Destroy();

        var targetRuined = MakeOwned(StockItem.Item("ruined_machine_small"));
        check(SlotsOf(deconstructorItem).TryPutGrid(targetRuined, DeconstructorMachine.Input, 0, 0, 0), "deconstructor accepts ruined machine");
        check(deconstructor.ProcessOnce(ItemProcessTrigger.Overnight), "deconstructor strips ruined machine");
        check(decBat.Get<IItemPower>().Available == decChargeBefore - 8, "deconstructor drew base power 8");
        for (int n = 0; n < 10 && targetRuined.Lifecycle == ItemLifecycle.Alive; n++)
        {
            deconstructor.Recharge(100);
            deconstructor.ProcessOnce(ItemProcessTrigger.Overnight);
        }
        check(targetRuined.Lifecycle != ItemLifecycle.Alive, "ruined machine fully dismantled");

        // Medium ruined machine (Size == 1) yields 2x dismantle shell yield (4 junk, 2 scrap, 2 wire)
        var medDecItem = MakeOwned(RecyclingContent.DeconstructorId);
        PlaceInShop(medDecItem);
        var medDec = (DeconstructorMachine)medDecItem.Get<IDeconstructorMachine>();
        check(SlotsOf(medDecItem).TryPutSingle(MakeOwned(StockItem.Item("energy_credit_ext")), DeconstructorMachine.BatterySlot), "med deconstructor battery");
        var medRuined = MakeOwned(StockItem.Item("ruined_machine_medium"));
        var medState = medRuined.Get<IRuinedMachine>();
        while (medState.HasPartsLeft())
        {
            var step = medState.StripNextPart();
            if (step == null && medState.HasPartsLeft()) break;
            step?.Loot?.Destroy();
        }
        check(SlotsOf(medDecItem).TryPutGrid(medRuined, DeconstructorMachine.Input, 0, 0, 0), "med empty ruined machine inserted");
        check(medDec.ProcessOnce(ItemProcessTrigger.Overnight), "med empty ruined machine dismantled");
        check(medRuined.Lifecycle != ItemLifecycle.Alive, "med ruined machine destroyed");
        int medScrap = 0, medJunk = 0, medWire = 0;
        foreach (var entry in SlotsOf(medDecItem).Contents)
        {
            if (entry.Item.TryGet<IMaterialUnitSource>(out var src))
            {
                if (src.MaterialId.Equals(StockItem.Item("scrap_metal"))) medScrap += src.UnitCount;
                else if (src.MaterialId.Equals(StockItem.Item("junk"))) medJunk += src.UnitCount;
                else if (src.MaterialId.Equals(StockItem.Item("wire"))) medWire += src.UnitCount;
            }
        }
        check(medJunk == 4 && medScrap == 2 && medWire == 2, $"medium shell yield 2x (got j={medJunk}, s={medScrap}, w={medWire})");

        // Rotated 3x2 item occupancy in HasFreeBlock (2x3 at x=2 blocks both 3x3 halves of 6x3 grid)
        var rotTool = MakeOwned(RecyclingContent.ScrapCompactorId);
        var rotScrap = MakeOwned(StockItem.Item("scrap_metal"));
        check(SlotsOf(rotTool).TryPutGrid(rotScrap, MaterialCompactorTool.Interior, 2, 0, 1), "place rotated scrap at x=2");
        check(!MaterialCompactorCatalog.HasFreeBlock(SlotsOf(rotTool), MaterialCompactorTool.Interior, 3, 3), "rotated 3x2 blocks 3x3 in 6x3 interior");
        check(MaterialCompactorCatalog.HasFreeBlock(SlotsOf(rotTool), MaterialCompactorTool.Interior, 3, 3, rotScrap), "ignoring rotated scrap frees 3x3");
        rotTool.Destroy();

        // In-tool partial stack merge via tool use
        var mergeTool = MakeOwned(RecyclingContent.ScrapCompactorId);
        var partA = MakeOwned(RecyclingContent.CompactedScrapMetalId);
        var partB = MakeOwned(RecyclingContent.CompactedScrapMetalId);
        partA.Get<CompactedMaterialStack>().Initialize(3, 30);
        partB.Get<CompactedMaterialStack>().Initialize(4, 40);
        check(SlotsOf(mergeTool).TryPutGrid(partA, MaterialCompactorTool.Interior, 0, 0, 0), "place partial stack A");
        check(SlotsOf(mergeTool).TryPutGrid(partB, MaterialCompactorTool.Interior, 3, 0, 0), "place partial stack B");
        check(mergeTool.Get<IItemTargetTool>().CanUseOn(partB) && mergeTool.Get<IItemTargetTool>().TryUseOn(partB), "in-tool stack merge succeeds");
        check(partA.Get<IMaterialUnitSource>().UnitCount == 7 && partB.Lifecycle != ItemLifecycle.Alive, "in-tool stack merged into A");
        var unownedScrap = factory.Create(StockItem.Item("scrap_metal"));
        check(!mergeTool.Get<IItemMachine>().CanPutItem(unownedScrap, MaterialCompactorTool.Interior.Start), "compactor rejects unowned input");
        mergeTool.Destroy();

        // Hand-add via click-to-select IItemTargetTool on printer_plastic and common_electronic
        var spool2 = MakeOwned(StockItem.Item("filament_spool"));
        var plastic = MakeOwned(StockItem.Item("printer_plastic"));
        check(plastic.TryGet<IItemTargetTool>(out var plasticTool) && plasticTool.CanUseOn(spool2) && plasticTool.TryUseOn(spool2), "plastic tool adds to filament_spool");
        check(spool2.Get<IMaterialUnitSource>().UnitCount == 2 && plastic.Lifecycle != ItemLifecycle.Alive, "filament_spool count incremented");
        var elecTray2 = MakeOwned(StockItem.Item("common_electronic_tray"));
        var elec = MakeOwned(StockItem.Item("common_electronic"));
        check(elec.TryGet<IItemTargetTool>(out var elecTool2) && elecTool2.CanUseOn(elecTray2) && elecTool2.TryUseOn(elecTray2), "electronic tool adds to common_electronic_tray");
        check(elecTray2.Get<IMaterialUnitSource>().UnitCount == 2 && elec.Lifecycle != ItemLifecycle.Alive, "common_electronic_tray count incremented");
        spool2.Destroy();
        elecTray2.Destroy();

        // Unowned target rejected by CompactedMaterialStack.CanUseOn
        var ownedBlock = MakeOwned(RecyclingContent.CompactedScrapMetalId);
        var unownedReactor = factory.Create(StockItem.Item("scrap_metal"));
        check(!ownedBlock.Get<IItemTargetTool>().CanUseOn(unownedReactor), "compacted stack CanUseOn rejects unowned target");
        ownedBlock.Destroy();
        unownedReactor.Destroy();

        // Value override honored by UnitValueOf and modified UnitPrice rejected by IsPackable
        var compactorCatalog = content.Results.Get(BuiltInFlows.MaterialCompactorKinds);
        check(compactorCatalog.TryGetByMaterial(StockItem.Item("scrap_metal"), out var scrapKind), "scrap kind resolved");
        var customScrap = MakeOwned(StockItem.Item("scrap_metal"));
        if (customScrap is IItemValueOverride overridable) overridable.CustomUnitValue = 27;
        check(MaterialCompactorCatalog.UnitValueOf(customScrap) == 27, "UnitValueOf respects CustomUnitValue");
        check(MaterialCompactorCatalog.IsPackable(scrapKind, customScrap), "unmodified CustomUnitValue scrap stays packable");
        customScrap.UnitPrice.SetModifier("test", 10);
        check(!MaterialCompactorCatalog.IsPackable(scrapKind, customScrap), "value-modified scrap rejected by IsPackable");
        customScrap.UnitPrice.RemoveModifier("test");
        customScrap.Destroy();
        unownedScrap.Destroy();

        // Malformed ReadData snapshots rejected with ArgumentException
        static bool ThrowsArg(Action action) { try { action(); return false; } catch (ArgumentException) { return true; } }
        check(ThrowsArg(() => recycler.ReadData(null, 1, factory)), "recycler rejects null snapshot");
        check(ThrowsArg(() => recycler.ReadData(new Newtonsoft.Json.Linq.JObject { ["contents"] = new Newtonsoft.Json.Linq.JArray(), ["waiting"] = new Newtonsoft.Json.Linq.JArray("bad") }, 1, factory)), "recycler rejects non-object waiting entry");
        check(ThrowsArg(() => recycler.ReadData(new Newtonsoft.Json.Linq.JObject { ["contents"] = new Newtonsoft.Json.Linq.JArray(), ["progress"] = new Newtonsoft.Json.Linq.JObject { ["probablystolen::category/junk"] = 10 } }, 1, factory)), "recycler rejects non-item progress id");
        check(ThrowsArg(() => deconstructor.ReadData(null, 1, factory)), "deconstructor rejects null snapshot");
        check(ThrowsArg(() => deconstructor.ReadData(new Newtonsoft.Json.Linq.JObject { ["contents"] = new Newtonsoft.Json.Linq.JArray(), ["waiting"] = new Newtonsoft.Json.Linq.JArray(42) }, 1, factory)), "deconstructor rejects non-object waiting entry");

        // --- Extensibility via BuiltInFlows.RecycleRecipes ---
        using var modBus = new EventBus(e => throw e);
        var modContent = new ContentRegistration(new ItemRegistry(), modBus);
        modContent.Load(new ContentMod[] { new BaseGameContent(), new CustomRecyclingMod() });
        var modSetup = new NewGameSetup(modContent.NewGame, modContent.Perks, false);
        modSetup.TrySelectScenario(new ResourceId("ps", "scenario", "apprentice"));
        modSetup.SelectDifficulty(new ResourceId("ps", "difficulty", "normal"));
        using var modRun = GameRun.Create(modSetup.CreateRequest(), modContent);
        var modRec = modContent.ItemFactory.Create(RecyclingContent.RecyclerId);
        var modFlux = modContent.ItemFactory.Create(StockItem.Item("flux_agent"));
        ItemPossession.Transfer(modRec, modRun.Player.HeldItems);
        ItemPossession.Transfer(modFlux, modRun.Player.HeldItems);
        check(modRec.Get<IRecyclerMachine>().CanAcceptInput(modFlux), "mod recycle recipe accepted");
    }
}
