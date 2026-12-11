using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Salvage;
using ProbablyOverhaul.Shop;

using var bus = new EventBus(e => throw e);
var content = new ContentRegistration(new ItemRegistry(), bus);
var extMod = new SalvageExtensionMod();
content.Load(new ContentMod[] { new BaseGameContent(), extMod });
var factory = content.ItemFactory;
var registry = content.Items;
IGameItem Item(string id) => factory.Create(StockItem.Item(id));
int assertions = 0;
void Check(bool cond, string msg) { if (!cond) throw new Exception(msg); assertions++; }

// 1. All 8 fixed parts, 3 stock machines, sign, and external tier instantiate
foreach (var id in new[]
{
    "rm_screw_set", "rm_access_panel", "rm_access_panel_small", "rm_card_swiper",
    "rm_wire_set", "rm_structural_panel", "rm_reinforced_panel", "rm_anti_tamper_powered",
    "ruined_machine_small", "ruined_machine_medium", "ruined_machine_large", "sign_ruined_machine"
})
{
    using var created = Item(id);
    Check(created.Lifecycle == ItemLifecycle.Alive, $"instantiate {id}");
}
using (var extMachine = factory.Create(SalvageExtensionMod.CustomTierItem))
{
    var extState = extMachine.Get<IRuinedMachine>();
    Check(extState.Trays.External.Width == 9 && extState.Trays.Cache.Width == 2 && extMachine.Get<IItemUnitValue>().UnitValue == 222,
        "external RuinedMachineTierDefinition builds usable machine");
}

// 2. Circuit powering, isolating wire cut vs non-isolating wire cut, reinforced & removed survivors
using (var machine = Item("ruined_machine_small"))
using (var cutter = Item("wire_cutter"))
using (var screwdriver = Item("screwdriver"))
using (var welder = Item("welder"))
{
    var owner = new ItemPossession();
    void Own(params IGameItem[] list)
    {
        using var t = ItemPossession.BeginTransfer();
        foreach (var it in list) ItemPossession.Transfer(it, owner);
    }

    var rm = (RuinedMachineState)machine.Get<IRuinedMachine>();
    Check(rm.HasPartsLeft(), "unpopulated ruined machine reports HasPartsLeft == true");
    var trays = rm.Trays;
    var grid = trays.Internal;
    rm.RevealInternal();
    trays.ClearGridInternal(grid);

    // Unowned tool interaction rejected before ownership matches
    var unownedScrew = Item("rm_screw_set");
    Check(trays.TryInsertInternal(unownedScrew, grid, 0, 0, 0), "place screw for ownership check");
    Check(!screwdriver.Get<IItemTargetTool>().CanUseOn(unownedScrew), "unowned screwdriver cannot remove screw");
    Own(machine, cutter, screwdriver, welder);
    Check(screwdriver.Get<IItemTargetTool>().CanUseOn(unownedScrew), "matching-owner screwdriver can remove screw");
    trays.ClearGridInternal(grid);

    // Setup: cell(0,0) -> wireNeck(1,0) -> device(2,0) [3x2: x=2..4,y=0..1] -> wireTail(5,0) -> loot(6,0)
    var cell = Item("energy_credit");
    var neck = Item("rm_wire_set");
    var device = Item("rm_anti_tamper_powered");
    var tail = Item("rm_wire_set");
    var loot = Item("common_electronic");
    var reinforced = Item("rm_reinforced_panel");
    Check(trays.TryInsertInternal(cell, grid, 0, 0, 0) &&
          trays.TryInsertInternal(neck, grid, 1, 0, 0) &&
          trays.TryInsertInternal(device, grid, 2, 0, 0) &&
          trays.TryInsertInternal(tail, grid, 5, 0, 0) &&
          trays.TryInsertInternal(loot, grid, 6, 0, 0) &&
          trays.TryInsertInternal(reinforced, grid, 5, 1, 0), "place isolating circuit");
    Check(device.Get<IPuzzleHazard>().IsArmed(), "anti-tamper armed when connected to live battery");
    Check((neck.Get<IPuzzleGridComponent>().WireLinks & (RuinedWireBits.Left | RuinedWireBits.Right)) == (RuinedWireBits.Left | RuinedWireBits.Right),
        "wire links latch permanently onto adjacent linkable items");
    Check((tail.Get<IPuzzleGridComponent>().WireLinks & RuinedWireBits.Down) == 0,
        "wire links ignore reinforced panels");

    var observer = factory.Create(SalvageExtensionMod.Indicator);
    Check(trays.TryInsertInternal(observer, grid, 1, 4, 0), "place independent circuit observer");
    var indicator = (CircuitIndicator)observer.Get<IPuzzleHazard>();
    int previousRefreshes = indicator.Refreshes;

    // Cutting isolating neck wire disconnects power BEFORE detonation re-check -> safe!
    Check(cutter.Get<IItemTargetTool>().TryUseOn(neck), "cut neck wire");
    Check(indicator.Refreshes > previousRefreshes, "cutting a wire refreshes independent hazards in the same grid");
    Check(neck.Lifecycle == ItemLifecycle.Destroyed &&
          device.Lifecycle == ItemLifecycle.Alive &&
          !device.Get<IPuzzleHazard>().IsArmed() &&
          loot.Lifecycle == ItemLifecycle.Alive,
        "cutting isolating wire disarms anti-tamper without detonation");
    Check(rm.IsTampered && machine.Get<IItemUnitValue>().UnitValue == 0,
        "tampering drops ruined machine resale value to 0");

    // Extracting now-offline anti-tamper succeeds cleanly
    Check(screwdriver.Get<IItemTargetTool>().TryUseOn(device) && device.Lifecycle == ItemLifecycle.Destroyed,
        "offline anti-tamper extracts safely with screwdriver");

    // Double-feed: cutting non-isolating spur wire detonates connected circuit except reinforced panel
    trays.ClearGridInternal(grid);
    var cell1 = Item("energy_credit");
    var cell2 = Item("energy_credit");
    var spur1 = Item("rm_wire_set");
    var spur2 = Item("rm_wire_set");
    var guard2 = Item("rm_anti_tamper_powered");
    var prize = Item("common_electronic");
    var armor = Item("rm_reinforced_panel");
    var removedScrew = Item("rm_screw_set");
    removedScrew.Get<IPuzzleGridComponent>().MarkRemoved();
    Check(trays.TryInsertInternal(cell1, grid, 0, 0, 0) &&
          trays.TryInsertInternal(spur1, grid, 1, 0, 0) &&
          trays.TryInsertInternal(guard2, grid, 2, 0, 0) &&
          trays.TryInsertInternal(spur2, grid, 5, 0, 0) &&
          trays.TryInsertInternal(cell2, grid, 6, 0, 0) &&
          trays.TryInsertInternal(prize, grid, 4, 2, 0) &&
          trays.TryInsertInternal(armor, grid, 2, 2, 0) &&
          trays.TryInsertInternal(removedScrew, grid, 3, 2, 0), "place double-feed circuit");
    Check(RuinedMachineCircuit.CountPowerSources(trays.Slots, grid, guard2) == 2, "guard sees two power cells");
    Check(cutter.Get<IItemTargetTool>().TryUseOn(spur1), "cut non-isolating wire");
    Check(guard2.Lifecycle == ItemLifecycle.Destroyed &&
          cell2.Lifecycle == ItemLifecycle.Destroyed &&
          armor.Lifecycle == ItemLifecycle.Alive &&
          removedScrew.Lifecycle == ItemLifecycle.Alive,
        "non-isolating wire cut detonates live connected items while preserving reinforced and removed parts");

    // Structural panel cut with welder
    trays.ClearGridInternal(grid);
    var plate = Item("rm_structural_panel");
    Check(trays.TryInsertInternal(plate, grid, 0, 0, 0), "place plating");
    Check(welder.Get<IItemTargetTool>().TryUseOn(plate) && plate.Lifecycle == ItemLifecycle.Destroyed,
        "welder cuts structural panel");

    // Wire spooler removes entire wire run atomically and isolates cleanly
    trays.ClearGridInternal(grid);
    var c3 = Item("energy_credit");
    var w1 = Item("rm_wire_set");
    var w2 = Item("rm_wire_set");
    var g3 = Item("rm_anti_tamper_powered");
    Check(trays.TryInsertInternal(c3, grid, 0, 0, 0) &&
          trays.TryInsertInternal(w1, grid, 1, 0, 0) &&
          trays.TryInsertInternal(w2, grid, 2, 0, 0) &&
          trays.TryInsertInternal(g3, grid, 3, 0, 0), "place wire run");
    Check(rm.OnWireSpoolerUsed(w1, cutter) &&
          w1.Lifecycle == ItemLifecycle.Destroyed &&
          w2.Lifecycle == ItemLifecycle.Destroyed &&
          g3.Lifecycle == ItemLifecycle.Alive,
        "wire spooler cuts entire wire cluster safely when isolating");

    // In-machine move on double-feed circuit triggers tamper & detonation; TryRearrange disabled
    Check(!((ISectionGridArrangement)trays).TryRearrange(grid, Array.Empty<GridMove>()),
        "ISectionGridArrangement.TryRearrange is blocked on ruined machine");
    trays.ClearGridInternal(grid);
    var mc1 = Item("energy_credit");
    var mc2 = Item("energy_credit");
    var mw1 = Item("rm_wire_set");
    var mw2 = Item("rm_wire_set");
    var mg = Item("rm_anti_tamper_powered");
    Check(trays.TryInsertInternal(mc1, grid, 0, 0, 0) &&
          trays.TryInsertInternal(mw1, grid, 1, 0, 0) &&
          trays.TryInsertInternal(mg, grid, 2, 0, 0) &&
          trays.TryInsertInternal(mw2, grid, 5, 0, 0) &&
          trays.TryInsertInternal(mc2, grid, 6, 0, 0), "place in-machine move double-feed test");
    Check(!trays.TryPutItem(mc1, grid.Start + 4 * grid.Width), "moving one of two cells detonates circuit");
    Check(mc1.Lifecycle == ItemLifecycle.Destroyed && mg.Lifecycle == ItemLifecycle.Destroyed,
        "detonating in-machine move destroys both moved cell and armed anti-tamper");

    // Self-contained welder cannot dismantle its own ruined machine
    trays.ClearGridInternal(trays.External);
    Check(trays.TryInsertInternal(welder, trays.External, 0, 0, 0), "place welder inside machine");
    Check(!welder.Get<IItemTargetTool>().CanUseOn(machine), "welder stored inside machine cannot dismantle it");
}

// 3. Screw freezing, card swiper keycard unlock, access panel pry External -> Internal -> Cache
using (var player = Player.CreateNew(content.Perks))
using (var machine = Item("ruined_machine_medium"))
using (var screwdriver = Item("screwdriver"))
using (var wrongCard = Item("ser_keycard"))
using (var rightCard = Item("eng_keycard"))
{
    using (ItemPossession.BeginTransfer())
    {
        ItemPossession.Transfer(machine, player.HeldItems);
        ItemPossession.Transfer(screwdriver, player.HeldItems);
        ItemPossession.Transfer(rightCard, player.HeldItems);
    }
    var rm = (RuinedMachineState)machine.Get<IRuinedMachine>();
    rm.EnsurePopulated();
    var trays = rm.Trays;
    trays.ClearGridInternal(trays.External);
    var extPanel = Item("rm_access_panel");
    var screw = Item("rm_screw_set");
    Check(trays.TryInsertInternal(extPanel, trays.External, 2, 2, 0) &&
          trays.TryInsertInternal(screw, trays.External, 1, 2, 0), "place external hatch and screw");
    Check(!extPanel.Get<IPlayerItemUse>().CanUse(player), "installed screw freezes access panel");
    Check(screwdriver.Get<IItemTargetTool>().TryUseOn(screw) && screw.Get<IPuzzleGridComponent>().IsRemoved,
        "screwdriver marks screw removed rather than destroying its frame");
    Check(extPanel.Get<IPlayerItemUse>().TryUse(player) && extPanel.Get<IPuzzleGridComponent>().IsRemoved && rm.IsInternalRevealed,
        "prying unpinned external panel leaves frame and reveals internal compartment");

    // Card swiper pins cache panel until matching keycard is swiped
    trays.ClearGridInternal(trays.Internal);
    var cachePanel = Item("rm_access_panel_small");
    var swiper = Item("rm_card_swiper");
    swiper.Get<IPuzzleCardSwiper>().SetLock(RuinedMachineLocks.Engineering);
    rm.CacheLockId = RuinedMachineLocks.Engineering;
    Check(trays.TryInsertInternal(cachePanel, trays.Internal, 2, 2, 0) &&
          trays.TryInsertInternal(swiper, trays.Internal, 1, 2, 0), "place internal cache hatch and swiper");
    Check(!cachePanel.Get<IPlayerItemUse>().CanUse(player), "locked swiper freezes cache panel");
    Check(swiper.Get<IItemDropTarget>().OnDropItem.Invoke(wrongCard, ItemDropPhase.Preview) == ItemDropResult.Reject, "unowned keycard rejected");
    using (ItemPossession.BeginTransfer()) ItemPossession.Transfer(wrongCard, player.HeldItems);
    Check(swiper.Get<IItemDropTarget>().OnDropItem.Invoke(wrongCard, ItemDropPhase.Preview) == ItemDropResult.Reject, "wrong keycard rejected");
    Check(swiper.Get<IItemDropTarget>().OnDropItem.Invoke(rightCard, ItemDropPhase.Use) == ItemDropResult.Accept &&
          !swiper.Get<IPuzzleCardSwiper>().IsLocked &&
          rightCard.Lifecycle == ItemLifecycle.Destroyed,
        "matching keycard unlocks swiper and is consumed");
    Check(cachePanel.Get<IPlayerItemUse>().TryUse(player) && rm.IsCacheRevealed,
        "prying unlocked cache panel reveals cache");
    Check(trays.Slots.Contents.Any(p => trays.Cache.ContainsIndex(p.OriginIndex)),
        "cache populates with loot on reveal");

    // Save/restore round-trip preserves flags, cacheLock, sealed mask, and removed state
    trays.SealCell(trays.External, 0, 0);
    var saved = factory.Save(machine);
    using var restored = factory.Restore(saved);
    var restoredRm = restored.Get<IRuinedMachine>();
    Check(restoredRm.IsInternalRevealed && restoredRm.IsCacheRevealed && restoredRm.IsTampered &&
          restoredRm.CacheLockId == RuinedMachineLocks.Engineering &&
          restored.Get<IItemUnitValue>().UnitValue == 0 &&
          restoredRm.Trays.IsCellSealed(restoredRm.Trays.External, 0, 0),
        "ruined machine state and sealed cell mask survive save/restore");
}

// 4. Reject external insertion and hopper export; dismantle yield = (1 + size) * (2 junk, 1 scrap_metal, 1 wire)
using (var machine = Item("ruined_machine_large"))
using (var stray = Item("common_electronic"))
using (var welder = Item("welder"))
{
    var dismantleOwner = new ItemPossession();
    using (ItemPossession.BeginTransfer())
    {
        ItemPossession.Transfer(machine, dismantleOwner);
        ItemPossession.Transfer(welder, dismantleOwner);
    }
    var rm = machine.Get<IRuinedMachine>();
    rm.EnsurePopulated();
    Check(RuinedMachineCircuit.SelectWireSprite(RuinedWireBits.Up | RuinedWireBits.Down | RuinedWireBits.Left) == "rm_wire_vertical" &&
          RuinedMachineCircuit.SelectWireSprite(RuinedWireBits.Up | RuinedWireBits.Down | RuinedWireBits.Right) == "rm_wire_vertical" &&
          RuinedMachineCircuit.SelectWireSprite(RuinedWireBits.Up | RuinedWireBits.Down | RuinedWireBits.Left | RuinedWireBits.Right) == "rm_wire_vertical" &&
          RuinedMachineCircuit.SelectWireSprite(RuinedWireBits.Left | RuinedWireBits.Right | RuinedWireBits.Up) == "rm_wire_horizontal" &&
          RuinedMachineCircuit.SelectWireSprite(RuinedWireBits.Left | RuinedWireBits.Right | RuinedWireBits.Down) == "rm_wire_horizontal",
        "T-junction and cross wire masks pick stem base sprite matching branch overlays");
    using (var screwProbe = Item("rm_screw_set"))
    using (var guardProbe = Item("rm_anti_tamper_powered"))
    {
        rm.Trays.TryInsertInternal(screwProbe, rm.Trays.External, 0, 0, 0);
        rm.Trays.TryInsertInternal(guardProbe, rm.Trays.External, 1, 0, 0);
        Check(!screwProbe.Get<ISalvageTarget>().TrySalvage(SalvageContent.Screwdriver, null) &&
              !guardProbe.Get<ISalvageTarget>().TrySalvage(SalvageContent.Screwdriver, null),
            "TrySalvage rejects null tool source on parts and anti-tamper guards");
        screwProbe.Destroy();
        guardProbe.Destroy();
    }
    Check(!rm.Trays.CanPutItem(stray, rm.Trays.External.Start) &&
          !rm.Trays.TryPutItem(stray, rm.Trays.External.Start) &&
          !rm.IsTampered,
        "external items rejected from ruined machine without marking tampered");
    Check(rm.RequiresDismantleConfirmation(out string reason, out _) && reason == "mech_rm_dismantle_confirm_sealed",
        "unopened machine requires sealed dismantle confirmation");
    Check(rm.TryDismantle(welder, out var yields) && machine.Lifecycle == ItemLifecycle.Destroyed,
        "dismantle destroys ruined machine");
    Check(yields.Count(i => i.Definition.Id.Id == "junk") == 6 &&
          yields.Count(i => i.Definition.Id.Id == "scrap_metal") == 3 &&
          yields.Count(i => i.Definition.Id.Id == "wire") == 3,
        "large machine dismantle yields 6 junk, 3 scrap_metal, 3 wire");
    foreach (var y in yields) y.Destroy();
}

// 5. StripNextPart drains a populated machine safely without detonation
using (var machine = Item("ruined_machine_small"))
{
    var rm = machine.Get<IRuinedMachine>();
    int steps = 0;
    while (steps < 200)
    {
        var step = rm.StripNextPart();
        if (step == null) break;
        step.Loot?.Destroy();
        steps++;
    }
    Check(steps > 0 && steps < 200 && rm.IsInternalRevealed && !rm.HasPartsLeft(),
        "StripNextPart strips external and internal sections completely");
}

// 6. Procedural generator produces valid external layout and solvable internal layout across sizes 0..2
var rng = new Random(12345);
for (int size = 0; size <= 2; size++)
{
    string id = size == 0 ? "ruined_machine_small" : size == 1 ? "ruined_machine_medium" : "ruined_machine_large";
    for (int sample = 0; sample < 5; sample++)
    {
        using var m = Item(id);
        var rm = (RuinedMachineState)m.Get<IRuinedMachine>();
        RuinedMachineGenerator.PopulateExternalGrid(rm.Trays, rm.Trays.External, rm.Tier.LayoutParams, factory, registry, rng);
        var extReport = RuinedMachineLayoutAnalyzer.Analyze(rm.Trays.Slots, rm.Trays.External, size, isInternal: false);
        Check(extReport.Errors.Count == 0, $"generated external size={size} sample={sample} has no errors");

        RuinedMachineGenerator.PopulateInternalGrid(rm.Trays, rm.Trays.Internal, rm.Tier.LayoutParams, factory, registry, null, rng);
        var intReport = RuinedMachineLayoutAnalyzer.Analyze(rm.Trays.Slots, rm.Trays.Internal, size, isInternal: true);
        Check(intReport.Solvable && intReport.Errors.Count == 0,
            $"generated internal size={size} sample={sample} solvable: {string.Join("; ", intReport.Errors)}");
    }
}

// 7. Layout JSON parsing, mirror transform, and offline registration flow
var layouts = content.Results.Get(BuiltInFlows.RuinedMachineLayouts);
Check(layouts.TryGet(SalvageExtensionMod.SampleLayoutId, out var parsedLayout) && parsedLayout.IsInternal,
    "external layout registered via BuiltInFlows.RuinedMachineLayouts");
using (var m = Item("ruined_machine_small"))
{
    var rm = (RuinedMachineState)m.Get<IRuinedMachine>();
    int skipped = RuinedMachineLayoutLoader.Apply(rm.Trays, rm.Trays.Internal, parsedLayout, 0, factory, registry,
        resolve: true, seal: true, mirrorX: true, mirrorY: true);
    Check(skipped == 0, "mirrored JSON layout places all entries cleanly");
    var report = RuinedMachineLayoutAnalyzer.Analyze(rm.Trays.Slots, rm.Trays.Internal, 0, isInternal: true);
    Check(report.Solvable && report.Counts[RuinedMachineLayoutAnalyzer.MetricDevices] == 1 &&
          report.Counts[RuinedMachineLayoutAnalyzer.MetricCells] == 1,
        "mirrored JSON layout remains solvable");
}

LayoutValuationChecks.Run(content, bus, extMod, Check);

// 8. RUINED_MACHINE1..3 network upgrades, starter kit, rm_scav tier scaling, and OutOfStockSign integration
using (var player = Player.CreateNew(content.Perks))
using (var shop = new ShopSession(player, factory))
{
    player.AddCredits(2000);
    var net = shop.Get<NetworkAccount>();
    Check(RuinedMachineNetworkContent.GetRuinedMachineTier(shop) == 0 && !RuinedMachineNetworkContent.IsRuinedMachineUnlocked(shop),
        "ruined machines locked initially");
    Check(!net.TryPurchaseNetworkUpgrade(RuinedMachineNetworkContent.Tier2), "tier 2 requires tier 1");
    Check(net.TryPurchaseNetworkUpgrade(RuinedMachineNetworkContent.Tier1), "buy RUINED_MACHINE1 (350)");
    Check(RuinedMachineNetworkContent.GetRuinedMachineTier(shop) == 1 && RuinedMachineNetworkContent.IsRuinedMachineUnlocked(shop),
        "tier 1 active after purchase");
    Check(RuinedMachineNetworkContent.GetScavengerOfferIds(shop).Count == 2, "tier 1 rm_scav offers 2 small machines");
    bool Owns(string id) => registry.TryGet(StockItem.Item(id), out var def) && player.HeldItems.Count(def) > 0;
    Check(Owns("sign_ruined_machine") && Owns("screwdriver") && Owns("welder") && Owns("wire_cutter"),
        "RUINED_MACHINE1 grants shabby sign and three starter salvage tools");
    Check(net.TryPurchaseNetworkUpgrade(RuinedMachineNetworkContent.Tier2) &&
          RuinedMachineNetworkContent.GetScavengerOfferIds(shop).Any(id => id.Id == "ruined_machine_medium"),
        "tier 2 adds medium machine to rm_scav");
    Check(net.TryPurchaseNetworkUpgrade(RuinedMachineNetworkContent.Tier3) &&
          RuinedMachineNetworkContent.GetScavengerOfferIds(shop).Any(id => id.Id == "ruined_machine_large"),
        "tier 3 adds large machine to rm_scav");
    var junkerEntry = content.Results.Get(OutOfStockSign.Merchants)
        .First(m => m.EntryId == OutOfStockSign.Junker);
    Check(junkerEntry.Weekday == 1 && junkerEntry.IsUnlocked(shop),
        "OutOfStockSign lists retired_junker on Monday and unlocks via RUINED_MACHINE1");
}

// 10. RuinedMachinePanel tile backdrops, legacy restore fallback, and Cache panel visibility
using (var rm = Item("ruined_machine_small"))
{
    var state = rm.Get<IRuinedMachine>();
    var trays = (RuinedMachineTrays)rm.Get<IItemMachine>();
    var panel = rm.Get<IItemInventoryPanel>() as IStyledInventoryPanel;
    Check(panel != null, "ruined machine exposes IStyledInventoryPanel");
    Check(panel.ShowUnavailableCell(0, 0) && panel.ShowUnavailableCell(1, trays.Internal.Start) && !panel.ShowUnavailableCell(2, trays.Cache.Start),
        "only External and Internal render unavailable sealed/unrevealed plating tiles");
    Check(panel.CellBackdrop(1, trays.Internal.Start, available: false).Equals(RuinedMachinePanel.SolidSprite),
        "unrevealed Internal renders reinforced plating sprite");
    Check(panel.CellBackdrop(2, trays.Cache.Start, available: true).Equals(RuinedMachinePanel.BackdropSprite),
        "Cache section renders rm_background sprite");

    var wire = Item("rm_wire_set");
    Check(trays.TryInsertInternal(wire, trays.External, 1, 1, 0), "wire inserts into External for backdrop stamping");
    int wireSlot = trays.External.Index(1, 1);
    int openSlot = trays.External.Index(0, 0);
    Check(panel.CellBackdrop(0, wireSlot, available: true).Equals(RuinedMachinePanel.BackdropSprite),
        "wire stamps permanent rm_background cell backdrop");
    Check(panel.CellBackdrop(0, openSlot, available: true).Equals(RuinedMachinePanel.FloorSprite),
        "unstamped open puzzle cell renders rm_component_background floor");

    int revBeforeSeal = panel.Revision;
    trays.SealCell(trays.External, 0, 0, true);
    Check(panel.Revision != revBeforeSeal && panel.CellBackdrop(0, openSlot, available: false).Equals(RuinedMachinePanel.SolidSprite),
        "sealing a cell bumps panel revision and selects reinforced plating sprite");

    wire.Destroy();
    Check(trays.HasBackdropCell(wireSlot), "stamped cell backdrop survives part removal");

    var saved = trays.SaveData(factory);
    Check(!string.IsNullOrEmpty(saved.Value<string>("backdrop")), "stamped backdrop mask persists in save data");
    using (var restored = Item("ruined_machine_small"))
    {
        var restoredTrays = (RuinedMachineTrays)restored.Get<IItemMachine>();
        restoredTrays.ReadData(saved, restoredTrays.SchemaVersion, factory);
        Check(restoredTrays.HasBackdropCell(wireSlot) && restoredTrays.IsSealed(openSlot),
            "restored trays retain both stamped backdrop and sealed masks");

        // Malformed length and non-string mask tokens must roll back both sealed and backdrop masks intact.
        foreach (var bad in new[]
        {
            new Newtonsoft.Json.Linq.JObject(saved) { ["sealed"] = new Newtonsoft.Json.Linq.JArray(1, 2) },
            new Newtonsoft.Json.Linq.JObject(saved) { ["backdrop"] = new Newtonsoft.Json.Linq.JObject() },
            new Newtonsoft.Json.Linq.JObject(saved) { ["backdrop"] = "101" }
        })
        {
            bool threw = false;
            try { restoredTrays.ReadData(bad, restoredTrays.SchemaVersion, factory); }
            catch (ArgumentException) { threw = true; }
            Check(threw && restoredTrays.HasBackdropCell(wireSlot) && restoredTrays.IsSealed(openSlot),
                "invalid ruined machine mask token/length throws and preserves existing masks");
        }
    }

    // Legacy snapshot lacking the "backdrop" field rebuilds backdrops from resident puzzle components.
    using (var legacySource = Item("ruined_machine_small"))
    using (var legacyRestored = Item("ruined_machine_small"))
    {
        var srcTrays = (RuinedMachineTrays)legacySource.Get<IItemMachine>();
        var legacyWire = Item("rm_wire_set");
        Check(srcTrays.TryInsertInternal(legacyWire, srcTrays.External, 2, 2, 0), "insert wire for legacy backdrop test");
        int legacySlot = srcTrays.External.Index(2, 2);
        var legacyData = srcTrays.SaveData(factory);
        legacyData.Remove("backdrop");
        var dstTrays = (RuinedMachineTrays)legacyRestored.Get<IItemMachine>();
        dstTrays.ReadData(legacyData, dstTrays.SchemaVersion, factory);
        Check(dstTrays.HasBackdropCell(legacySlot), "legacy save without backdrop rebuilds backdrop from installed puzzle part");
    }

    var built = ItemWindows.Build(rm) as ItemInventoryWindow;
    Check(built != null && built.SectionFrames && built.Body != null, "ruined machine resolves RuinedMachineWindowBuilder");
    var probe = new SalvageWindowProbe(rm);
    built.Body(probe);
    Check(probe.Sections?.Length == 3 && probe.Sections.All(s => s.TitleTable == "UI"),
        "ruined machine section headers resolve from UI localization table");
    Check(probe.Sections[0].Visible == null && probe.Sections[1].Visible == null && probe.Sections[2].Visible != null,
        "only Cache section carries dynamic visibility binding");
    Check(!probe.Sections[2].Visible.Read(), "Cache section starts hidden");
    int revBeforeReveal = panel.Revision;
    state.RevealCache();
    Check(probe.Sections[2].Visible.Read() && panel.Revision != revBeforeReveal,
        "RevealCache flips Cache section visible and bumps panel revision");
}

Console.WriteLine($"salvage checks passed ({assertions} assertions)");

sealed class SalvageWindowProbe : IInventoryWindowControls
{
    public IGameItem Item { get; }
    public MachineSection[] Sections { get; private set; }
    public SalvageWindowProbe(IGameItem item) => Item = item;
    public WindowElement SectionRow(params MachineSection[] sections) { Sections = sections; return static _ => { }; }
    public WindowElement SectionGrid(int columns, params MachineSection[] sections) => SectionRow(sections);
    public WindowElement Slots(int storageSection) => static _ => { };
    public WindowElement CommandButtons() => static _ => { };
    public WindowElement ItemIcon(WindowValue<ShopSpriteReference> sprite, int width, int height) => static _ => { };
    public WindowElement ItemButton(ShopSpriteReference sprite, WindowCaption tooltip, Action onClick,
        WindowValue<bool> selected = null, WindowValue<bool> highlighted = null, WindowValue<bool> enabled = null, int size = 22) => static _ => { };
}

sealed class CircuitIndicator : IPuzzleHazard
{
    public int Refreshes { get; private set; }
    public bool IsDisarmed => true;
    public bool IsArmed() => false;
    public void Disarm() { }
    public void RefreshVisual() => Refreshes++;
}

sealed class SalvageExtensionMod : ContentMod
{
    public static readonly ResourceId Indicator = ResourceId.Parse("test::item/circuit_indicator");
    public static readonly ResourceId CustomTierId = ResourceId.Parse("test::ruined_machine_tier/custom");
    public static readonly ResourceId CustomTierItem = ResourceId.Parse("test::item/rm_custom");
    public static readonly ResourceId SampleLayoutId = ResourceId.Parse("test::ruined_machine_layout/sample_internal");

    internal readonly List<IGameItem> ValuationProbes = new();
    internal bool TraceValuation;
    private sealed class SampleLifetime : ItemComponent
    {
        private readonly SalvageExtensionMod mod;
        internal SampleLifetime(SalvageExtensionMod mod) => this.mod = mod;
        protected override void OnCreated() { if (mod.TraceValuation) mod.ValuationProbes.Add(Owner); }
    }

    public SalvageExtensionMod() : base("test") { }

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnPostRegister(BuiltInFlows.Items, w =>
        {
            foreach (string id in new[] { "system_module_performance", "system_module_efficiancy", "system_module_quality",
                "system_module_overclock", "system_module_eco", "system_module_fineness", "turbo_booster" })
                w.Items.Get(StockItem.Item(id)).Extend(b => b.Add<SampleLifetime>(new SampleLifetime(this)));
        });
        plan.OnRegister(BuiltInFlows.Items, w => w.Register(new ItemDefinition(Indicator, ShapeGrid.SingleCell,
            b => b.Add<IPuzzleHazard>(new CircuitIndicator()))));
        plan.OnRegister(BuiltInFlows.RuinedMachineTiers, static w =>
            w.Register(new RuinedMachineTierDefinition(
                CustomTierId, 0, CustomTierItem, 9, 7, 2, 222, 0f,
                ShapeGrid.Rectangle(3, 2), new[] { "ruined_machine_small" }, "mech_rm_size_small", "Custom")));

        plan.OnRegister(BuiltInFlows.RuinedMachineLayouts, static w =>
        {
            const string json = @"{
              ""id"": ""sample_internal"",
              ""size"": 0,
              ""section"": ""internal"",
              ""weight"": 10,
              ""enabled"": true,
              ""intro"": 0,
              ""items"": [
                { ""id"": ""energy_credit"", ""x"": 0, ""y"": 0, ""o"": 0, ""f"": false, ""opt"": ""50"" },
                { ""id"": ""rm_wire_set"", ""x"": 1, ""y"": 0, ""o"": 0, ""f"": false, ""opt"": """" },
                { ""id"": ""rm_anti_tamper_powered"", ""x"": 2, ""y"": 0, ""o"": 0, ""f"": false, ""opt"": """" },
                { ""id"": ""rm_wire_set"", ""x"": 5, ""y"": 0, ""o"": 0, ""f"": false, ""opt"": """" },
                { ""id"": ""common_electronic"", ""x"": 6, ""y"": 0, ""o"": 0, ""f"": false, ""opt"": """" }
              ]
            }";
            w.Register(RuinedMachineLayoutLoader.ParseJson(SampleLayoutId, json));
        });
    }
}
