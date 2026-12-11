using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

internal static class EquipmentChecks
{
    internal static void Run(ContentRegistration content, ItemRuntimeContext runtime, Action<bool,string> check)
    {
        var factory = content.ItemFactory;
        IGameItem Item(string id) => factory.Create("ps::item/" + id);
        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, factory);
        shop.Mount(runtime);

        var cageItem = Item("animal_cage");
        var cutterItem = Item("auto_butcher");
        var cutter = cutterItem.Components.Get<IAutoButcher>();
        var cage = cageItem.Components.Get<IRatCage>();
        check(shop.Counter.Place(cageItem,0,0) && cageItem.Components.Get<IItemMachine>().TryPutItem(cutterItem,RatCage.ButcherSlot), "install cage butcher");
        var rat = Item("rat");
        var state = rat.Components.Get<Rat>().State;
        state.Weight = 801; state.Diseased = true; state.PrionDisease = true;
        var pen = Item("marking_pen");
        check(!pen.Get<IItemTargetTool>().CanUseOn(rat), "a detached pen cannot mark an unowned animal");
        check(shop.Counter.Place(pen, 5, 0) && ItemWindows.Build(pen) is ItemPanelWindow, "mounted pen has its own ink selector");
        check(cage.Enclosure.TryPlace(rat) && !cutter.Tray.TryPlace(rat), "live animals require a processing action");
        var cageWindow = new ShopWindowTarget(ShopArea.Counter, cageItem);
        var cageStorage = cageItem.Storage;
        var ratSlot = AnimalEnclosure.Of(rat).Storage;
        check(ratSlot.TryGetPlacement(rat, out var placedRat), "nested mark target has a physical slot");
        var nestedRat = new ShopWindowTarget(cageWindow, cageStorage, placedRat.MainIndex, rat);
        var penSource = new ShopWindowTarget(ShopArea.Counter, pen);
        pen.Get<IMarkingPen>().Select(AnimalInk.Purple);
        check(shop.Get<ShopItemActions>().TryUseOn(penSource, nestedRat) && rat.Get<IAnimalMark>().Ink == AnimalInk.Purple,
            "using the pen marks the animal in its installed enclosure");
        using (var markedCopy = factory.Restore(factory.Save(rat)))
            check(markedCopy.Get<IAnimalMark>().Ink == AnimalInk.Purple && markedCopy.Get<IHarvestProtection>().Protected,
                "each marked animal retains its own ink");
        shop.Get<ShopNightPhases>().RunPhase(NightPhase.Late);
        check(cutter.LastCount == 0 && cage.Enclosure.Contains(rat), "default settings preserve stock");
        var config = cutter.CopySettings();
        config.Land.Mode = HarvestMode.Carcasses;
        cutter.ApplySettings(config);
        config.Land.Mode = HarvestMode.Off;
        cutter.Run();
        check(cutter.LastCount == 0 && player.Get<PlayerProperties>().Get(HarvestLedger.Total) == 0, "protection wins even for sick animals");
        check(shop.Get<ShopItemActions>().TryUseOn(penSource, nestedRat) && !rat.Get<IHarvestProtection>().Protected, "applying the same ink clears the mark");
        pen.Get<IMarkingPen>().Select(AnimalInk.Green);
        check(shop.Get<ShopItemActions>().TryUseOn(penSource, nestedRat), "second ink marks again");
        pen.Get<IMarkingPen>().Select(null);
        check(shop.Get<ShopItemActions>().TryUseOn(penSource, nestedRat) && rat.Get<IAnimalMark>().Ink == null, "eraser clears any ink");
        pen.Destroy();
        shop.Get<ShopNightPhases>().RunPhase(NightPhase.Late);
        var cuts = cutter.Tray.Residents();
        check(cutter.LastCount == 1 && player.Get<PlayerProperties>().Get(HarvestLedger.Total) == 1 && cuts.Count == 3 &&
            cuts.Select(i => i.Definition.Id.Id).OrderBy(id=>id).SequenceEqual(new[]{"raw_meat","small_morsel","small_raw_meat"}) &&
            cuts.All(i=>i.Components.Get<ILivestockMeat>().CarriesPrions), "late cage cut, disease yield rounding and species/prion flags");
        check(!TurboBoost.IsEligible(cutterItem), "late-only machine cannot be turbo-activated");

        var kept = Item("rat"); var spare = Item("rat"); var marked = Item("rat");
        foreach (var animal in new[]{kept,spare,marked})
        {
            var data = animal.Components.Get<Rat>().State;
            data.Female = true; data.Weight = 101;
            check(cage.Enclosure.TryPlace(animal), "stock breeders");
        }
        kept.Components.Get<Rat>().State.Age = 12; spare.Components.Get<Rat>().State.Age = 35;
        marked.Components.Get<Rat>().State.Age = 1; marked.CustomName = "Eve";
        var namedRat = factory.Save(marked);
        const string identityKey = "probablystolen::component/animal_identity";
        check(namedRat["components"][identityKey]["name"] == null, "named stock stores the name once on the item");
        using (var restoredRat = factory.Restore(namedRat))
            check(restoredRat.DisplayName == "Eve" && restoredRat.Components.Get<IHarvestProtection>().Protected,
                "the restored animal name protects it from harvest");
        config = cutter.CopySettings();
        config.Land.Mode = HarvestMode.Age; config.StoreCarcasses = true; cutter.ApplySettings(config);
        cutter.Run();
        check(cage.Enclosure.Contains(kept) && cage.Enclosure.Contains(marked) && cutter.Tray.Contains(spare) &&
            spare.Components.Get<Rat>().Dead && player.Get<PlayerProperties>().Get(HarvestLedger.Total) == 1, "named animal outside range counts, youngest breeder survives, high endpoint unbounded");
        check(cutter.ButcherContents() == 1 && player.Get<PlayerProperties>().Get(HarvestLedger.Total) == 2, "tray processing tallies only an actual animal cut");
        using (var restored = factory.Restore(factory.Save(cageItem)))
        {
            var child = restored.Components.Get<IItemMachine>().GetSlot(RatCage.ButcherSlot).Item.Components.Get<IAutoButcher>();
            check(child.CopySettings().StoreCarcasses && child.LastCount == 1 && child.Tray.Residents().Count == 5 &&
                restored.Components.Get<IRatCage>().Enclosure.Residents().Any(i=>i.Components.Get<AnimalIdentity>().CustomName=="Eve"),
                "nested cage, tray, counters, settings and animal identity survive restore");
        }

        var rasItem = Item("ras"); var ras = rasItem.Components.Get<IRasMachine>();
        var aquatic = rasItem.Components.Get<IAquaticHabitat>().Enclosure;
        var waterCutterItem = Item("auto_butcher"); var wc = waterCutterItem.Components.Get<IAutoButcher>();
        var feederItem = Item("livestock_feed_dispenser"); var feeder = feederItem.Components.Get<LivestockFeedDispenser>();
        var blender = feederItem.Components.Get<IFeedBlender>();
        check(shop.Storage.Place(rasItem,0,0) && ras.TryPutItem(waterCutterItem,ras.SlotsDefinition.ButcherIndex) &&
            ras.TryPutItem(feederItem,ras.SlotsDefinition.DispenserIndex),"install both RAS devices");
        var empty = Item("tilapia_roe"); var fertile = Item("tilapia_roe"); fertile.Get<FishStock>().State.Fertilized = true;
        check(aquatic.TryPlace(empty) && aquatic.TryPlace(fertile),"stock both kinds of roe");
        config = wc.CopySettings(); config.CollectRoe = true; wc.ApplySettings(config);
        shop.Get<ShopNightPhases>().RunPhase(NightPhase.Late);
        check(wc.LastRoe == 1 && wc.LastCount == 0 && wc.Tray.Contains(empty) && aquatic.Contains(fertile), "collect unfertilized roe with harvest switched off");
        var fish = Item("sturgeon"); var fishState = fish.Get<FishStock>().State;
        fishState.Age = 18; fishState.EggGrams = 150; fishState.Eaten = 2000; fishState.PelletKcal = 501;
        check(aquatic.TryPlace(fish),"stock sturgeon");
        config.Water.Mode = HarvestMode.Age; config.Water.MinAge = 1; config.Water.KeepFemales = 0;
        config.CutsToDispenser = true; wc.ApplySettings(config);
        wc.Run();
        check(wc.LastCount == 0 && aquatic.Contains(fish), "spare adult egg layers");
        fishState.Dead = true; fishState.CarcassKcal = 1375;
        wc.Run();
        var caviar = wc.Tray.Residents().Single(i=>i.Definition.Id.Id=="caviar");
        check(wc.LastCount == 1 && feeder.Total == 1375 && caviar.Components.Get<MeatCut>().PelletTainted &&
            player.Get<PlayerProperties>().Get(HarvestLedger.Total) == 2 && wc.Tray.Residents().Count == 2, "route fish cuts including scraps, keep egg jars and apply pellet threshold");
        check(feeder.Draw(1375,true,false,false).Meat == 1375, "fish portions routed as meat");

        var feed = Item("industrial_fish_feed");
        check(blender.Intake.TryPlace(feed) && feeder.Total == 0, "manual mode retains loose food");
        blender.SetAutoBlend(true);
        var pellet = Item("gutterflow_pellet");
        check(feeder.Total == 5000 && blender.Intake.TryPlace(pellet) && blender.Intake.Contains(pellet), "toggle blends old stock and defers newly inserted feed");
        using (var restored = factory.Restore(factory.Save(feederItem)))
        {
            restored.OnFixedUpdate(.02);
            check(restored.Components.Get<IFeedBlender>().AutoBlend && restored.Components.Get<LivestockFeedDispenser>().Total == 5000 &&
                restored.Components.Get<IFeedBlender>().Intake.Residents().Count == 1,"restoring an enabled feeder causes no blending");
        }
        using (var host = new SceneHost(content.Scenes, runtime)) host.OnUpdate(.02);
        check(feeder.Total == 9000 && !blender.Intake.Contains(pellet), "deferred blend consumes each insertion once");
        var deferred = Item("gutterflow_pellet");
        check(blender.Intake.TryPlace(deferred) && ras.TryExportItem(ras.SlotsDefinition.DispenserIndex,out _), "unmount a feeder with a pending blend");
        runtime.AdvanceFrame();
        check(blender.Intake.Contains(deferred) && ras.TryPutItem(feederItem,ras.SlotsDefinition.DispenserIndex), "unmounted work is cancelled");
        runtime.AdvanceFrame();
        check(feeder.Total == 13000, "remount schedules pending work exactly once");
        blender.SetAutoBlend(false);
        var loose = Item("rat"); loose.Components.Get<Rat>().State.Weight = 400;
        check(blender.Intake.TryPlace(loose),"place live rat for manual blending");
        blender.EmptyStoredFeed();
        check(blender.Intake.Contains(loose) && blender.Blend() && feeder.Total == 1200 &&
            player.Get<PlayerProperties>().Get(HarvestLedger.Total) == 3 && feeder.Draw(1200,true,false,false,Rat.RatSpecies).SameSpecies,
            "emptying only clears bins, blender preserves land-meat species");
        using var restoredPlayer = Player.Restore(content, player.SaveData());
        check(restoredPlayer.Get<PlayerProperties>().Get(HarvestLedger.Total) == 3,"player tally is persistent");
        for (int i = 0; i < 8; i++) check(feeder.TryLoad(Item("industrial_fish_feed")), "fill dispenser");
        feeder.Draw(400,false,false,true);
        var extras = Item("tilapia"); var remaining = extras.Get<FishStock>().State;
        remaining.Dead = true; remaining.CarcassKcal = 1350;
        check(aquatic.TryPlace(extras),"stock second carcass");
        wc.Run();
        check(feeder.RemainingCalories == 0 && wc.Tray.Residents().Any(i=>i.Definition.Id.Id=="large_fish_fillet") &&
            wc.Tray.Residents().Single(i=>i.Definition.Id.Id=="fish_scrap").Components.Get<MeatCut>().Calories == 50,
            "only whole pieces fitting the remaining feed capacity are routed");
        check(ras.TrySetUpgradeLevels(0,0,int.MaxValue) && ras.PowerUse == 1 &&
            !ras.TrySetUpgradeLevels(int.MaxValue,0,0) && ras.WidthUpgrades == 0 && ras.PowerUpgrades == int.MaxValue,
            "excessive efficiency cannot wrap and impossible grid dimensions leave the old layout intact");
        using var fry = Item("tilapia_fry");
        check(!blender.Intake.TryPlace(fry) && !TurboBoost.IsEligible(feederItem), "fry are not blender stock and feeder is not a turbo target");

        var bench = Item("auto_butcher"); var standalone = bench.Components.Get<IAutoButcher>();
        var excess = Item("rat"); excess.Components.Get<Rat>().State.Weight = float.MaxValue;
        excess.Get<IAnimalMark>().SetInk(AnimalInk.Red);
        check(shop.Storage.Place(bench,5,0) && shop.Counter.Place(excess,5,0), "standalone butcher and marked target");
        check(!shop.Get<ShopItemActions>().TryDropOn(ShopArea.Counter,5,0,ShopArea.Storage,6,1) && !excess.Components.Get<Rat>().Dead &&
            standalone.Tray.Residents().Count == 0 && player.Get<PlayerProperties>().Get(HarvestLedger.Total) == 3, "oversized yield rolls back all tentative cuts and leaves the source alive");
        excess.Components.Get<Rat>().State.Weight = 400;
        check(shop.Get<ShopItemActions>().TryDropOn(ShopArea.Counter,5,0,ShopArea.Storage,6,1) && player.Get<PlayerProperties>().Get(HarvestLedger.Total) == 4 &&
            standalone.LastCount == 0, "explicit drop onto any occupied target cell overrides the automatic protection policy");
        var stray = Item("eel"); var eel = stray.Get<FishStock>().State;
        eel.Dead = true; eel.CarcassKcal = 875;
        check(shop.Storage.Place(stray,10,0), "place standalone carcass");
        config = standalone.CopySettings(); config.Water.Mode = HarvestMode.Carcasses; standalone.ApplySettings(config);
        shop.Get<ShopNightPhases>().RunPhase(NightPhase.Late);
        check(standalone.LastCount == 1 && standalone.Tray.Residents().Select(i=>i.Definition.Id.Id).OrderBy(id=>id)
            .SequenceEqual(new[]{"eel_fillet","fish_scrap","raw_meat","small_eel_fillet","tiny_fish_fillet"}), "standalone late pass uses its own inventory and eel-specific portions");
    }
}
