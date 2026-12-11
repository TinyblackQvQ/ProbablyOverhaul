// TEMP-PARITY: 101-rev4
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Purifier;
using ProbablyOverhaul.Recycling;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Salvage;
using ProbablyOverhaul.Scavenging;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story.Content;
using UnityEngine;
using FileDirectory = System.IO.Directory;
using GunModLoadedMod = ProbablyOverhaul.Manufacturing.GunModLoadedMod;
using GunModPlacementRegistry = ProbablyOverhaul.Manufacturing.GunModPlacementRegistry;

internal static class Rev4ParityChecks
{
    private sealed class ListWriter : IItemInfoWriter
    {
        internal readonly List<string> Lines = new();
        public void Add(ItemInfoEntry entry) { if (!string.IsNullOrEmpty(entry.Text)) Lines.Add(entry.Text); }
    }

    internal static void Run(Action<bool, string> check)
    {
        using var bus = new EventBus(e => throw e);
        var items = new ItemRegistry();
        var content = new ContentRegistration(items, bus);
        content.Load(new ContentMod[] { new BaseGameContent() });
        var factory = content.ItemFactory;
        var runtime = new ItemRuntimeContext(bus);

        using (var pipette = factory.Create("ps::item/pipette"))
        {
            var cap = pipette.Get<IToggleableLiquidCapacity>();
            check(cap.Microlitres == 100 && cap.MaximumMicrolitres == 100 && cap.Presets.SequenceEqual(new[] { 100, 50 }),
                "stock pipette starts with the rev4 100/50 uL presets");
        }
        check(GutterflowPressContent.BaseUnitValue == 300 && GutterflowPressAttachment.DefaultPelletCapKcal == 4000,
            "rev4 press has its documented trade value and pellet bag size");

        var repack = content.Results.Get(BuiltInFlows.RepackagerDefinitions)[RepackagerDefinition.DefaultId];
        var programmers = content.Results.Get(BuiltInFlows.ModuleProgrammerDefinitions);
        var standard = programmers[ModuleProgrammerDefinition.StandardId];
        var hyper = programmers[ModuleProgrammerDefinition.HypertechId];
        check(repack.MaxHeatUpgrades == 4 && repack.MaxPowerUpgrades == 4 && standard.MaxCharges == 6 &&
            standard.MaxEnergy == 144 && hyper.UpgradeRateIncrement == 24, "rev4 stock machine upgrade parameters");
        using (var item = factory.Create("ps::item/blender"))
        {
            var blender = item.Get<IBlender>();
            var info = new ListWriter();
            ItemInformation.Write(item, ItemInfoView.Details, info);
            check(!blender.AutoBlend && info.Lines.Any(text => text.Contains("Auto Blend: Off")), "rev4 blender starts in manual mode");
            blender.SetAutoBlend(true);
            info.Lines.Clear();
            ItemInformation.Write(item, ItemInfoView.Details, info);
            check(info.Lines.Any(text => text.Contains("Auto Blend: On")), "rev4 automatic blending label");
        }

        GameRun StartRun(string scenario, params string[] perks)
        {
            var setup = new NewGameSetup(content.NewGame, content.Perks, false);
            check(setup.TrySelectScenario(new ResourceId("ps", "scenario", scenario)), $"select scenario {scenario}");
            setup.TrySetSkipIntro(true, true);
            setup.SelectDifficulty(new ResourceId("ps", "difficulty", "normal"));
            foreach (var p in perks)
                check(setup.TryTogglePerk(new ResourceId("ps", "perk", p)), $"toggle perk {p}");
            var run = GameRun.Create(setup.CreateRequest(), content);
            run.Mount(runtime);
            run.Shop.Mount(runtime);
            return run;
        }

        // 1. Deconstructor 13x8 grid, halted quality-to-yield scaling, legacy 11x6 snapshot remap, and spill packing.
        check(DeconstructorMachine.Output.Width == 13 && DeconstructorMachine.Output.Height == 8 && DeconstructorMachine.ManualSlot == 164,
            "deconstructor output expanded to 13x8 with ManualSlot 164");
        check(DeconstructorMachine.QualityPerYieldPoint == 2, "deconstructor QualityPerYieldPoint is 2");
        using (var run = StartRun("apprentice"))
        {
            var shop = run.Shop;
            IGameItem MakeOwned(string id)
            {
                var item = factory.Create(StockItem.Item(id));
                ItemPossession.Transfer(item, shop.Player.HeldItems);
                return item;
            }
            var decItem = factory.Create(StockItem.Item("deconstructor"));
            shop.RestoreItem(decItem, ShopArea.Storage);
            var dec = (DeconstructorMachine)decItem.Get<IDeconstructorMachine>();
            var decSlots = dec.Slots;
            var qualMod = MakeOwned("system_module_quality");
            qualMod.Get<IConfigurableModuleStats>().SetBaseStats(new ModuleStats(0, 0, 51));
            var exp = decItem.Get<IExpandableModuleBay>();
            check(exp.TryExpand() && exp.TryExpand(), "expand deconstructor module bay");
            check(dec.TryPutItem(qualMod, ProcessingWorkstation.Modules.Index(0, 0)),
                $"install +51 quality module (shape={qualMod.Shape.Grid.Width}x{qualMod.Shape.Grid.Height}, level={exp.ExpansionLevel})");
            check(dec.YieldPercent == 125, $"deconstructor yield divides quality by 2 (got {dec.YieldPercent})");
            using var priorityNote = MakeOwned("postit");
            check(dec.FindInput(priorityNote) == DeconstructorMachine.ManualSlot, "deconstructor InputPriority routes postit to ManualSlot ahead of Output");

            // Legacy 11x6 snapshot remap (slot 71 -> row 1 col 0 = slot 73; slot 126 -> ManualSlot 164).
            var decState = dec.SaveData();
            check(decState["outputWidth"]?.Value<int>() == 13, "deconstructor SaveData records outputWidth 13");
            decState.Remove("outputWidth");
            var rawContents = (JArray)decState["contents"];
            var scrapForLegacy = factory.Create(StockItem.Item("scrap_metal"));
            var noteForLegacy = factory.Create(StockItem.Item("postit"));
            rawContents.Add(new JObject { ["slot"] = 71, ["item"] = factory.Save(scrapForLegacy) });
            rawContents.Add(new JObject { ["slot"] = 126, ["item"] = factory.Save(noteForLegacy) });
            scrapForLegacy.Destroy();
            noteForLegacy.Destroy();
            using var migrated = factory.Create(StockItem.Item("deconstructor"));
            ((DeconstructorMachine)migrated.Get<IDeconstructorMachine>()).ReadData(decState, 1, factory);
            var migSlots = migrated.Get<IWorkstationAccess>();
            check(migSlots.GetSlot(73).Item?.Definition.Id.Id == "scrap_metal", "legacy 11x6 output slot 71 remaps to 13x8 slot 73");
            check(migSlots.GetSlot(164).Item?.Definition.Id.Id == "postit", "legacy manual slot 126 remaps to slot 164");
            static bool ThrowsArg(Action action) { try { action(); return false; } catch (ArgumentException) { return true; } }
            var badWidth = dec.SaveData();
            badWidth["outputWidth"] = (long)int.MaxValue + 1L;
            check(ThrowsArg(() => ((DeconstructorMachine)migrated.Get<IDeconstructorMachine>()).ReadData(badWidth, 1, factory)),
                "deconstructor ReadData throws ArgumentException on overflowing outputWidth");
            var badLegacySlot = new JObject
            {
                ["contents"] = new JArray(new JObject { ["slot"] = 140, ["item"] = new JObject() }),
                ["bayLevel"] = 0
            };
            check(ThrowsArg(() => ((DeconstructorMachine)migrated.Get<IDeconstructorMachine>()).ReadData(badLegacySlot, 1, factory)),
                "deconstructor ReadData rejects out-of-range legacy slot > 126 when outputWidth is omitted");

            // TryPackUnitInto skips unowned partial stacks when packing player-owned output.
            var compactors = content.Results.Get(BuiltInFlows.MaterialCompactorKinds);
            check(compactors.TryGetByMaterial(StockItem.Item("scrap_metal"), out var scrapKind), "lookup scrap compactor kind");
            var unownedStack = factory.Create(scrapKind.CompactedId);
            unownedStack.Get<CompactedMaterialStack>().Initialize(1, scrapKind.MaterialBaseValue);
            var counterGrid = shop.GetGrid(ShopArea.Counter);
            check(counterGrid.Place(unownedStack, 0, 0), "place unowned stack");
            using (ItemPossession.BeginTransfer()) ItemPossession.Transfer(unownedStack, null);
            var ownedStack = factory.Create(scrapKind.CompactedId);
            ownedStack.Get<CompactedMaterialStack>().Initialize(1, scrapKind.MaterialBaseValue);
            shop.RestoreItem(ownedStack, ShopArea.Counter);
            check(MaterialCompactorCatalog.TryPackUnitInto(counterGrid.InventoryRegion.Storage, counterGrid.InventoryRegion.Grid,
                factory, scrapKind, scrapKind.MaterialBaseValue, shop.Player.HeldItems), "TryPackUnitInto packs into owned stack");
            check(unownedStack.Get<CompactedMaterialStack>().UnitCount == 1 && ownedStack.Get<CompactedMaterialStack>().UnitCount == 2,
                "TryPackUnitInto skips unowned compacted stack and increments owned stack");

            // Deconstructor overflow spill packing into owned partial stack on store spill chain when output is full.
            for (int y = 0; y < DeconstructorMachine.Output.Height; y++)
                for (int x = 0; x < DeconstructorMachine.Output.Width; x++)
                {
                    var note = MakeOwned("postit");
                    if (!decSlots.TryPutGrid(note, DeconstructorMachine.Output, x, y, 0)) note.Destroy();
                }
            for (int y = 0; y < DeconstructorMachine.Output.Height; y++)
                for (int x = 0; x < DeconstructorMachine.Output.Width; x++)
                    if (decSlots.GetSlot(DeconstructorMachine.Output.Index(x, y)).Item == null)
                    {
                        var filler = MakeOwned("printer_chip_pistol");
                        if (filler.Shape.Grid.Width == 1 && filler.Shape.Grid.Height == 1)
                            decSlots.TryPutGrid(filler, DeconstructorMachine.Output, x, y, 0);
                        else filler.Destroy();
                    }
            var decBat = factory.Create(StockItem.Item("energy_credit_ext"));
            using (ItemPossession.BeginTransfer()) ItemPossession.Transfer(decBat, shop.Player.HeldItems);
            decSlots.TryPutSingle(decBat, DeconstructorMachine.BatterySlot);
            var emptyRuined = factory.Create(StockItem.Item("ruined_machine_small"));
            var ruinedComp = (RuinedMachineState)emptyRuined.Get<IRuinedMachine>();
            ruinedComp.EnsurePopulated(allowIntro: false);
            while (ruinedComp.HasPartsLeft())
            {
                var step = ruinedComp.StripNextPart();
                step?.Loot?.Destroy();
                if (step == null) break;
            }
            using (ItemPossession.BeginTransfer()) ItemPossession.Transfer(emptyRuined, shop.Player.HeldItems);
            decSlots.TryPutGrid(emptyRuined, DeconstructorMachine.Input, 0, 0, 0);
            int beforeSpillCount = ownedStack.Get<CompactedMaterialStack>().UnitCount;
            check(dec.ProcessOnce(ItemProcessTrigger.Overnight), "deconstructor dismantles empty ruined machine with full output");
            check(ownedStack.Get<CompactedMaterialStack>().UnitCount > beforeSpillCount,
                "deconstructor spills packable scrap overflow into owned compacted stack on store counter");

            // 2. Ruined machine drop rebalance constants.
            check(RuinedMachineLayoutParams.ScrewMetalScrewChance == 25 && RuinedMachineLayoutParams.WireSalvageChance == 35,
                "screw/wire salvage chances updated to 25% / 35%");
            var lg = RuinedMachineLayoutParams.ForSize(2);
            var md = RuinedMachineLayoutParams.ForSize(1);
            var sm = RuinedMachineLayoutParams.ForSize(0);
            check(lg.ExternalModuleChance == 32 && lg.PrizeModuleChance == 35 && lg.SalvageChance == 33 &&
                  md.ExternalModuleChance == 20 && md.PrizeModuleChance == 42 && md.SalvageChance == 33 &&
                  sm.ExternalModuleChance == 12 && sm.PrizeModuleChance == 38 && sm.SalvageChance == 16,
                "ruined machine size 2/1/0 module and salvage chances match 101-rev4");

            // 3. parts_organizer acts as full screwdriver (ruined module + firearm disassembly) and uses new tooltip.
            var organizer = factory.Create(RecyclingContent.PartsOrganizerId);
            var ruinedMod = factory.Create(StockItem.Item("system_module_ruined"));
            var pistol = factory.Create(StockItem.Item("glock_receiver"));
            shop.RestoreItem(organizer, ShopArea.Storage);
            shop.RestoreItem(ruinedMod, ShopArea.Storage);
            shop.RestoreItem(pistol, ShopArea.Storage);
            var orgTool = organizer.Get<IItemTargetTool>();
            check(orgTool.CanUseOn(ruinedMod) && orgTool.CanUseOn(pistol), "parts_organizer targets ruined modules and firearms like a screwdriver");
            using var unownedRuinedMod = factory.Create(StockItem.Item("system_module_ruined"));
            check(!orgTool.CanUseOn(unownedRuinedMod), "parts_organizer refuses unowned system_module_ruined");
            check(orgTool.TryUseOn(ruinedMod) && ruinedMod.Lifecycle != ItemLifecycle.Alive, "parts_organizer dismantles system_module_ruined");
            check(orgTool.TryUseOn(pistol) && pistol.Lifecycle != ItemLifecycle.Alive, "parts_organizer disassembles firearm");
            var orgInfo = new ListWriter();
            var orgCtx = new ItemInfoContext(organizer, ItemInfoView.Summary, shop.Player.HeldItems, host: shop);
            ItemInformation.Write(in orgCtx, orgInfo);
            check(orgInfo.Lines.Any(l => l.Contains("Also works as a Screwdriver.", StringComparison.Ordinal)),
                "parts_organizer displays updated screwdriver tooltip");

            // 4. Disposable battery 7-step artwork updates on drain and after save/restore.
            var disBat = factory.Create(StockItem.Item("energy_credit_dis"));
            shop.RestoreItem(disBat, ShopArea.Storage);
            var disArt = disBat.Get<IItemSpriteVariant>();
            var disPower = disBat.Get<IStoredItemPower>();
            check(disArt.Art.Id.Id.EndsWith("/battery_dis100", StringComparison.Ordinal), "disposable battery starts at battery_dis100");
            disPower.TrySupply(250); // 75%
            check(disArt.Art.Id.Id.EndsWith("/battery_dis80", StringComparison.Ordinal), "75% disposable battery shows battery_dis80");
            disPower.TrySupply(700); // 5%
            check(disArt.Art.Id.Id.EndsWith("/battery_dis10", StringComparison.Ordinal), "5% disposable battery shows battery_dis10");
            using var disRestored = factory.Restore(factory.Save(disBat));
            check(disRestored.Get<IItemSpriteVariant>().Art.Id.Id.EndsWith("/battery_dis10", StringComparison.Ordinal),
                "restored disposable battery preserves charge-matched sprite");
            disPower.TrySupply(50); // 0%
            check(disArt.Art.Id.Id.EndsWith("/battery_dis0", StringComparison.Ordinal), "0% disposable battery shows battery_dis0");

            // 5. Purifier OthersThenPurifierOnly clears non-exclusive contaminants before heavy_metal / chemical_contaminant.
            var water = content.Chemicals.Get(new ResourceId("ps", "chemical", "water"));
            var organic = content.Chemicals.Get(new ResourceId("ps", "chemical", "organic_waste"));
            var heavy = content.Chemicals.Get(new ResourceId("ps", "chemical", "heavy_metal"));
            var chemContam = content.Chemicals.Get(new ResourceId("ps", "chemical", "chemical_contaminant"));
            var purifierDef = (PurifierDefinition)items.Get(PurifierRules.PurifierId);
            check(purifierDef.RemovalMode == PurifierRemovalMode.OthersThenPurifierOnly, "water_purifier defaults to OthersThenPurifierOnly");
            var sample = new GameLiquid(water.Catalog);
            sample.SetAmount(water, 50_000);
            sample.SetAmount(organic, 20_000);
            sample.SetAmount(heavy, 20_000);
            sample.SetAmount(chemContam, 10_000);
            var status = purifierDef.Treatment.Evaluate(sample, 0, 200, _ => new PurifierCycleLimits(15_000, 10000), true, out var treated, out int removed);
            check(status.CanRun && removed == 15_000 && treated.GetAmount(organic) == 5_000 &&
                  treated.GetAmount(heavy) == 20_000 && treated.GetAmount(chemContam) == 10_000,
                "purifier spends budget on non-purifier-only contaminants before heavy_metal and chemical_contaminant");
            var status2 = purifierDef.Treatment.Evaluate(sample, 0, 200, _ => new PurifierCycleLimits(29_000, 10000), true, out var treated2, out int removed2);
            check(status2.CanRun && removed2 == 29_000 && treated2.GetAmount(organic) == 0 &&
                  treated2.GetAmount(heavy) == 14_000 && treated2.GetAmount(chemContam) == 7_000,
                "purifier allocates leftover budget proportionally across heavy_metal and chemical_contaminant");

            // 6. Gutterflow pellet exposes organic_waste blendable content synced to kcal and survives save/restore.
            var pellet = factory.Create(StockItem.Item("gutterflow_pellet"));
            var blend = pellet.Get<IBlendableIngredient>();
            var feed = (HusbandrySupplies.FishFeed)pellet.Get<IPortionedFishFeed>();
            check(blend.Composition.GetAmount(organic) == 200_000, "4000 kcal gutterflow pellet yields 200 mL organic_waste");
            feed.SetCalories(1000);
            check(blend.Composition.GetAmount(organic) == 50_000, "1000 kcal gutterflow pellet syncs to 50 mL organic_waste");
            using var pelletRestored = factory.Restore(factory.Save(pellet));
            check(pelletRestored.Get<IBlendableIngredient>().Composition.GetAmount(organic) == 50_000,
                "restored gutterflow pellet reports synced organic_waste");
            var pelletInfo = new ListWriter();
            var pelletInfoCtx = new ItemInfoContext(pellet, ItemInfoView.Summary, shop.Player.HeldItems, host: shop);
            ItemInformation.Write(in pelletInfoCtx, pelletInfo);
            check(pelletInfo.Lines.Count(l => l.Contains("Organic Waste", StringComparison.Ordinal) && l.Contains("20", StringComparison.Ordinal)) == 1,
                $"gutterflow pellet registers exactly one IItemInfoProvider line for organic waste (got {pelletInfo.Lines.Count})");
            pellet.Destroy();

            // 7. Programmable print chip copies missing recipes from another programmable chip.
            var chipA = factory.Create(ProgrammablePrintChipContent.ItemId);
            var chipB = factory.Create(ProgrammablePrintChipContent.ItemId);
            var pistolChip = factory.Create(StockItem.Item("printer_chip_pistol"));
            var barrelChip = factory.Create(StockItem.Item("printer_chip_barrel"));
            shop.RestoreItem(chipA, ShopArea.Storage);
            shop.RestoreItem(chipB, ShopArea.Storage);
            shop.RestoreItem(pistolChip, ShopArea.Storage);
            shop.RestoreItem(barrelChip, ShopArea.Storage);
            var progA = chipA.Get<IProgrammablePrintChip>();
            var progB = chipB.Get<IProgrammablePrintChip>();
            check(progA.TryScan(pistolChip) && progA.TryScan(barrelChip), "seed source programmable chip");
            check(progA.TryActivate(barrelChip.Definition.Id), "activate barrel recipe on source chip");
            check(progB.CanScan(chipA) && progB.TryScan(chipA), "target programmable chip copies from source chip");
            check(progB.Memory.Count == 2 && progB.ActiveChipId?.Equals(barrelChip.Definition.Id) == true,
                "target chip inherits both recipes and source active recipe when blank");
            check(!progB.CanScan(chipA), "CanScan returns false once target has all source recipes");
            pistolChip.Destroy();
            barrelChip.Destroy();
            var chipC = factory.Create(ProgrammablePrintChipContent.ItemId);
            shop.RestoreItem(chipC, ShopArea.Storage);
            check(chipC.Get<IProgrammablePrintChip>().ScanAllOwned(shop.Player) == 2,
                "ScanAllOwned counts individual recipes copied from owned programmable chips");

            // 8. Hacked keycard pays underground exchange in two passes (exact before command wildcard), stays in trash, and shows tooltip when unlocked.
            var hacked = factory.Create(HackedKeycardContent.ItemId);
            var card = hacked.Get<IMultiLockKeycard>();
            var cardInfoLocked = new ListWriter();
            var cardCtxLocked = new ItemInfoContext(hacked, ItemInfoView.Summary, shop.Player.HeldItems, host: shop);
            ItemInformation.Write(in cardCtxLocked, cardInfoLocked);
            check(!cardInfoLocked.Lines.Any(l => l.Contains("Underground Exchange", StringComparison.Ordinal)),
                "hacked keycard hides exchange hint while locked");
            var exchange = shop.Get<UndergroundExchange>();
            exchange.Unlocked = true;
            var cardInfoUnlocked = new ListWriter();
            var cardCtxUnlocked = new ItemInfoContext(hacked, ItemInfoView.Summary, shop.Player.HeldItems, host: shop);
            ItemInformation.Write(in cardCtxUnlocked, cardInfoUnlocked);
            check(cardInfoUnlocked.Lines.Any(l => l.Contains("Underground Exchange", StringComparison.Ordinal)),
                "hacked keycard displays exchange hint once exchange is unlocked");
            card.TryRecordWrittenOutput(StockItem.Item("cmd_keycard"));
            shop.RestoreItem(hacked, ShopArea.Trash);
            var trash = shop.GetGrid(ShopArea.Trash);
            var settled = exchange.Settle(shop, trash);
            check(settled != null && settled.Count == 2 && card.GetCharges(CrateLockType.Command) == 0,
                "hacked keycard command charge pays command_card underground exchange barter");
            foreach (var r in settled) r.Destroy();
            // Verify janitorial sweep keeps hacked keycard alive.
            shop.SetShutterOpen(false);
            var janitorial = shop.Catalog.Results.Get(BuiltInFlows.NightServices).First(s => s.Id.Id == "janitorial");
            janitorial.Resolve.Value(shop, true);
            check(hacked.Lifecycle == ItemLifecycle.Alive && trash.Contains(hacked),
                "janitorial trash sweep preserves hacked_blank_keycard");

            // 9. CassetteCatalog ownership across cassette deck, shop inventory, and parked hidden stash + 3-tier priority.
            var stashHost = shop.Get<DumpingGroundStashHost>();
            ((IHostStateComponent)stashHost).RestoreState(new JObject { ["found"] = false, ["failedSearches"] = 2 }, factory);
            var unfoundSaved = ((IHostStateComponent)stashHost).SaveState(factory);
            check(unfoundSaved != null && unfoundSaved["failedSearches"]?.Value<int>() == 2 && unfoundSaved["found"]?.Value<bool>() == false,
                "DumpingGroundStashHost.SaveState preserves failedSearches while stash is undiscovered and parkedGrid is empty");
            var stashItem = factory.Create(HiddenStashContent.ItemId);
            var tape1d = factory.Create(StockItem.Item("cassette1d"));
            var tape2 = factory.Create(StockItem.Item("cassette2"));
            var hatchet = factory.Create(StockItem.Item("hatchet"));
            var stash = stashItem.Get<HiddenStashContainer>();
            stash.Unlock();
            check(stash.TryPutItem(tape1d, 0), "place cassette1d in hidden stash");
            check(stash.TryPutItem(hatchet, 4), "place hatchet in hidden stash");
            using (ItemPossession.BeginTransfer())
            {
                var stashSave = new JObject
                {
                    ["found"] = true,
                    ["failedSearches"] = 3
                };
                var tmpGrid = new ShopGrid(12, 9);
                stashItem.Get<HiddenStashContainer>().SetSystemRelocate(true);
                tmpGrid.Place(stashItem, 0, 0);
                stashItem.Get<HiddenStashContainer>().SetSystemRelocate(false);
                stashSave["parked"] = tmpGrid.Save(factory);
                tmpGrid.DestroyContents();
                ((IHostStateComponent)stashHost).RestoreState(stashSave, factory);
            }
            check(stashHost.FailedSearches == 3, "DumpingGroundStashHost persists and restores failedSearches");
            check(DumpingGroundStashHost.OwnsItemIncludingParkedStash(shop, StockItem.Item("hatchet")),
                "OwnsItemIncludingParkedStash detects hatchet inside parked hidden stash");
            var policy = HiddenStashPolicyDefinition.Resolve(shop);
            double chanceWithFailures = policy.DefaultDiscoveryChance(shop);
            check(Math.Abs(chanceWithFailures - 0.8) < 0.0001, $"3 failed searches add +0.3% discovery (got {chanceWithFailures})");
            shop.RestoreItem(tape2, ShopArea.CassetteDeck);
            var ownedTapes = CassetteCatalog.GetOwnedCassetteIds(shop);
            check(ownedTapes.Contains("cassette1d") && ownedTapes.Contains("cassette2"),
                "GetOwnedCassetteIds includes cassette deck and parked hidden stash");
            // Seed tracks 3..14 in pristine so only track 1 (worse-only) and track 2 (already pristine) differ when picking damaged (state 1).
            for (int t = 3; t <= 14; t++)
                shop.RestoreItem(factory.Create(StockItem.Item(CassetteCatalog.GetCassetteId(t, CassetteCatalog.StatePristine))), ShopArea.Storage);
            check(CassetteCatalog.PickUnownedCassetteId(shop, CassetteCatalog.StateDamaged, new System.Random(1)) == "cassette1l",
                "PickUnownedCassetteId prefers worse-owned track over better-owned tracks");
            check(CassetteCatalog.PickOrRandomCassetteId(shop, CassetteCatalog.StateCorrupted, new System.Random(1)).EndsWith("d", StringComparison.Ordinal),
                "PickOrRandomCassetteId returns a corrupted cassette id");

            // 10. StoragePreset.CanAssign and upstream KeyName formatting.
            check(StoragePreset.KeyName(KeyCode.None, () => "None") == "None" &&
                  StoragePreset.KeyName(KeyCode.Keypad0, () => "None") == "Numpad 0" &&
                  StoragePreset.KeyName(KeyCode.Mouse3, () => "None") == "Mouse 4" &&
                  StoragePreset.KeyName(KeyCode.Mouse6, () => "None") == "Mouse 7" &&
                  StoragePreset.KeyName(KeyCode.LeftControl, () => "None") == "Left Ctrl" &&
                  StoragePreset.KeyName(KeyCode.PageUp, () => "None") == "Page Up",
                "StoragePreset.KeyName matches upstream KeyBindHelper formatting");
            check(StoragePreset.CanAssign(KeyCode.Alpha0) && StoragePreset.CanAssign(KeyCode.Keypad0) &&
                  StoragePreset.CanAssign(KeyCode.D) && StoragePreset.CanAssign(KeyCode.G) && StoragePreset.CanAssign(KeyCode.H) &&
                  StoragePreset.CanAssign(KeyCode.Mouse3) && StoragePreset.CanAssign(KeyCode.Mouse6),
                "StoragePreset.CanAssign permits Alpha0, Keypad0, D, G, H, and Mouse3..Mouse6");
            check(!StoragePreset.CanAssign(KeyCode.Escape) && !StoragePreset.CanAssign(KeyCode.O) &&
                  StoragePreset.CanAssign(KeyCode.F9) && !StoragePreset.CanAssign(KeyCode.F9, developerTools: true) && !StoragePreset.CanAssign(KeyCode.Mouse0),
                "F9 is available in retail and reserved when developer tools are active");

            // 11. AppraisalCertificate chance suffix reflects missed display visits.
            check(AppraisalCertificate.Instance.ChanceSuffix(shop) == string.Empty, "appraisal suffix empty with 0 missed days");

            // 12. Appraisal walkout immediately withdraws consigned non-owned stock.
            shop.SetShutterOpen(true);
            var appVisit = new ShopVisit(OpeningSchedule.Customer("scavAppraisalRandom"));
            appVisit.Data["appraisal.impatience"] = 60;
            shop.QueueCustomer(appVisit, next: true);
            check(shop.TryCallNextCustomer(), "admit appraisal visitor");
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            var appItem = shop.CustomerStock.FirstOrDefault();
            if (appItem == null)
            {
                appItem = factory.Create(StockItem.Item("hand"));
                check(shop.PlaceCustomerProperty(appItem), "place customer appraisal item on counter");
            }
            var appClient = appVisit.Get<IAppraisalClient>();
            check(appClient.Submit(shop, appItem, 9_999_999), "submit wild appraisal estimate triggering walkout");
            check(!shop.CustomerStock.Any() && appItem.Lifecycle != ItemLifecycle.Alive,
                "appraisal walkout withdraws consigned stock immediately");

            run.Unmount();
        }

        // 13. Specialist + Sawyer's Crew allowed together, grants silent exchange access + directive, excludes underground_exchange from outside count.
        using (var comboRun = StartRun("apprentice", "sawyer_crew", "specialist"))
        {
            var shop = comboRun.Shop;
            var account = shop.Get<NetworkAccount>();
            check(account.HasNetworkUpgrade(SpecialistRules.UndergroundExchangeAccess),
                "sawyer_crew + specialist silently grants underground_exchange_access");
            check(shop.Get<UndergroundExchange>().Unlocked, "sawyer_crew + specialist unlocks underground exchange");
            int directives = shop.OwnedItems().Count(i => i.Definition.Id.Equals(StockItem.Item("exchange_directive")));
            check(directives == 1, $"sawyer_crew + specialist grants exactly one exchange_directive (got {directives})");
            check(SpecialistRules.CountOutsideGroupsOpened(shop) == 0,
                "specialist outside group count excludes underground_exchange when sawyer_crew is active");
            comboRun.Unmount();
        }
        using (var revOrderRun = StartRun("apprentice", "specialist", "sawyer_crew"))
        {
            check(revOrderRun.Shop.Get<UndergroundExchange>().Unlocked &&
                  revOrderRun.Shop.OwnedItems().Count(i => i.Definition.Id.Equals(StockItem.Item("exchange_directive"))) == 1,
                "specialist + sawyer_crew works identically regardless of toggle order");
            revOrderRun.Unmount();
        }

        // 14. GunModPlacementRegistry multi-folder VersionBuilds loading and EditableSource replacement guard.
        string tempRoot = Path.Combine(Path.GetTempPath(), "po_rev4_gunmods_" + Guid.NewGuid().ToString("N"));
        try
        {
            string baseDir = Path.Combine(tempRoot, "GunMods");
            string buildDir = Path.Combine(tempRoot, "v1014", "GunMods");
            FileDirectory.CreateDirectory(baseDir);
            FileDirectory.CreateDirectory(buildDir);
            string baseFile = Path.GetFullPath(Path.Combine(baseDir, "placements.json"));
            string buildFile = Path.GetFullPath(Path.Combine(buildDir, "placements.json"));
            File.WriteAllText(baseFile, "{\n  \"placements\": [\n    {\"gun\":\"stinger_smg\",\"mod\":\"rds\",\"x\":11,\"y\":2}\n  ]\n}\n");
            File.WriteAllText(buildFile, "{\n  \"placements\": [\n    {\"gun\":\"stinger_smg\",\"mod\":\"rds\",\"x\":77,\"y\":9}\n  ]\n}\n");
            int warnings = 0;
            var reg = new GunModPlacementRegistry(logWarning: _ => warnings++);
            var modInfo = new GunModLoadedMod("vermod", "Versioned Mod", tempRoot, isLocal: true,
                activeBuildKey: "1.0.1.4",
                gunModFolders: new[] { baseDir, buildDir },
                isReplacedByBuild: f => string.Equals(Path.GetFullPath(f), baseFile, StringComparison.OrdinalIgnoreCase));
            reg.LoadMod(modInfo);
            var row = reg.Find("stinger_smg", "rds");
            check(row != null && row.X == 77 && row.Y == 9, "LoadMod loads version-build override JSON and skips replaced base file");
            check(reg.EditableSource(modInfo) == null && warnings == 1, "EditableSource returns null and logs warning when placements.json is replaced by build");
            check(reg.EditableSource(modInfo) == null && warnings == 1, "EditableSource warns only once per mod id");
        }
        finally
        {
            if (FileDirectory.Exists(tempRoot)) FileDirectory.Delete(tempRoot, recursive: true);
        }
    }
}
