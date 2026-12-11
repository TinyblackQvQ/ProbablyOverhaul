using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Salvage;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

static class Rev2M3ManufacturingChecks
{
    private sealed class PausedPrintJob : ItemComponent, IPrintJob
    {
        public int WorkRemaining => 0;
        public int ProductsRemaining => 0;
        public ResourceId? Product => null;
        public bool IsActive { get; set; }
    }

    private sealed class SyntheticM3Mod : ContentMod
    {
        public static readonly ResourceId CustomGunId = new("rev2m3", "item", "test_carbine");
        public static readonly ResourceId CustomPlateId = new("rev2m3", "item", "overcap_plate");
        public static readonly ResourceId CustomVestId = new("rev2m3", "item", "overcap_vest");
        public static readonly ResourceId BlockedChipId = new("rev2m3", "item", "blocked_chip");
        public static readonly ResourceId UnmappedCardId = new("rev2m3", "item", "unmapped_card");
        public static readonly ResourceId UnmappedChipId = new("rev2m3", "item", "unmapped_chip");
        public static readonly CrateLockType CustomLock = new("LOCK_ID_REV2M3_CUSTOM");
        public static readonly ResourceId CustomLockCardId = new("rev2m3", "item", "custom_lock_card");
        public bool ResolveSlotInvoked { get; private set; }

        private readonly bool replacePrintJob;
        public SyntheticM3Mod(bool replacePrintJob = false) : base("rev2m3") => this.replacePrintJob = replacePrintJob;

        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            if (replacePrintJob)
                plan.OnPostRegister(BuiltInFlows.Items, writer => writer.Items.Get(StockItem.Item("printer"))
                    .Extend(builder => builder.Set<IPrintJob>(new PausedPrintJob())));
            plan.OnRegister(BuiltInFlows.FirearmDisassemblyRecipes, w =>
            {
                var recipe = new FirearmDisassemblyRecipe(
                    FirearmDisassembly.RecipeIdFor(CustomGunId),
                    CustomGunId,
                    new[] { (StockItem.Item("gun_part"), 2) });
                w.Register(recipe);
                w.Edit(recipe.ResolveYields).RegAfter((ref FunctionCall<(IGameItem Firearm, bool Lossless, IList<(ResourceId ItemId, int Count)> Yields), ValueTuple> call) =>
                {
                    ResolveSlotInvoked = true;
                    call.Arguments.Yields.Add((StockItem.Item("scrap_metal"), 1));
                });
            });
            plan.OnRegister(BuiltInFlows.ProgrammableChipPolicies, static w =>
            {
                if (w.TryGet(ProgrammableChipPolicyDefinition.DefaultId, out var policy))
                {
                    w.Edit(policy.CanScanTarget).RegAfter((ref FunctionCall<(IGameItem Chip, IGameItem Target), bool> call) =>
                    {
                        if (call.Arguments.Target.Definition.Id.Equals(BlockedChipId)) call.Result = false;
                    });
                }
            });
            plan.OnRegister(BuiltInFlows.KeycardLockMappings, static w =>
                w.Register(new KeycardLockMappingDefinition(new ResourceId("rev2m3", "keycard_lock_mapping", "custom"), CustomLockCardId, CustomLock, 99)));
            plan.OnRegister(BuiltInFlows.ArmorDefinitions, static w =>
            {
                w.Register(new ArmorItemDefinition(new ResourceId("rev2m3", "armor", "overcap_plate"), CustomPlateId)
                {
                    DefaultName = "Overcap Plate",
                    BaseSprite = "titan_armor",
                    Capacity = 50,
                    Efficiency = 70,
                    Mitigation = 65,
                    Protection = 4,
                    Resilience = 2,
                    AccuracyModifier = 3,
                    DodgeModifier = 2,
                    IsPlate = true
                });
                w.Register(new ArmorItemDefinition(new ResourceId("rev2m3", "armor", "overcap_vest"), CustomVestId)
                {
                    DefaultName = "Overcap Vest",
                    BaseSprite = "armor_vest1",
                    Width = 3,
                    Height = 4,
                    Capacity = 50,
                    Efficiency = 50,
                    Mitigation = 50,
                    IsCarrier = true
                });
            });
            plan.OnRegister(BuiltInFlows.Items, static w =>
            {
                w.Register(new ItemDefinition(CustomGunId, ShapeGrid.SingleCell, b =>
                    b.Add<IDisassemblableFirearm>(new FirearmDisassembly(b.Factory)))
                { DefaultName = "Test Carbine", DefaultUnitValue = 50 });
                w.Register(new ItemDefinition(BlockedChipId, ShapeGrid.SingleCell, b =>
                    b.Add<IPrintProgram>(new DummyPrintProgram()))
                { DefaultName = "Blocked Chip", DefaultUnitValue = 10 });
                w.Register(new ItemDefinition(CustomLockCardId, ShapeGrid.SingleCell, b =>
                    b.Add<ICrateKeycard>(new CrateKeycard(CustomLock)))
                { DefaultName = "Custom Keycard", DefaultUnitValue = 20 });
                w.Register(new ItemDefinition(UnmappedCardId, ShapeGrid.SingleCell, _ => { })
                { DefaultName = "Unmapped Card", DefaultUnitValue = 20 });
                w.Register(new ItemDefinition(UnmappedChipId, ShapeGrid.SingleCell, b =>
                    b.Add<IKeycardProgram>(new DummyKeycardProgram(UnmappedCardId)))
                { DefaultName = "Unmapped Chip", DefaultUnitValue = 20 });
            });
        }

        private sealed class DummyPrintProgram : IPrintProgram, ISharableComponent
        {
            public int Work => 1;
            public IReadOnlyList<PrintMaterial> Materials => Array.Empty<PrintMaterial>();
            public bool AcceptsModules(IReadOnlyList<IPrinterModule> modules) => true;
            public PrintBatch MakeBatch(IReadOnlyList<IGameItem> inputs, IReadOnlyList<IPrinterModule> modules) => new(StockItem.Item("scrap_metal"), 1);
        }

        private sealed class DummyKeycardProgram : IKeycardProgram, ISharableComponent
        {
            public ResourceId Output { get; }
            public int Work => 1;
            public DummyKeycardProgram(ResourceId output) => Output = output;
        }
    }

    public static void Run(Action<bool, string> check)
    {
        using var bus = new EventBus(e => throw e);
        var mod = new SyntheticM3Mod();
        var content = new ContentRegistration(new ItemRegistry(), bus);
        content.Load(new ContentMod[] { new BaseGameContent(_ => { }), mod });
        var factory = content.ItemFactory;
        IGameItem Item(string id) => factory.Create("ps::item/" + id);

        CheckU10FirearmDisassemblyAndPrecision(content, factory, Item, mod, check);
        CheckU13ProgrammableChip(factory, Item, check);
        CheckU16HackedKeycard(factory, Item, check);
        CheckU19ArmorAndPlates(content, factory, Item, check);
    }

    private static void CheckU10FirearmDisassemblyAndPrecision(
        ContentRegistration content, IItemFactory factory, Func<string, IGameItem> item, SyntheticM3Mod mod, Action<bool, string> check)
    {
        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, factory);
        var screw = item("screwdriver");
        var tool = item("precision_tool");
        var toolAdv = item("precision_tool_adv");
        check(shop.Storage.Place(screw, 0, 0) && shop.Storage.Place(tool, 3, 0) && shop.Storage.Place(toolAdv, 6, 0),
            "place disassembly and precision tools");

        var bonusToken = new object();
        check(FirearmDisassembly.GetSceneRefurbishBonus(screw) == 50,
            "precision tool refurbish bonus uses non-stacking max (max(20, 50) = 50)");
        toolAdv.Get<PrecisionTool>().BonusPercent.SetModifier(bonusToken, 15);
        check(FirearmDisassembly.GetSceneRefurbishBonus(screw) == 65,
            "precision tool BonusPercent supports external IModifiableProperty modifiers");
        toolAdv.Get<PrecisionTool>().BonusPercent.RemoveModifier(bonusToken);

        foreach (var (gunId, expectedPart, expectedCount) in new[]
        {
            ("printed_gun", "printer_plastic", 1),
            ("handmade_pistol", "gun_part", 1),
            ("heavy_handmade_pistol", "scrap_metal", 2),
            ("revolver", "gun_part", 5)
        })
        {
            using var gPlayer = Player.CreateNew(content.Perks);
            using var gShop = new ShopSession(gPlayer, factory);
            var gScrew = item("screwdriver");
            var gun = item(gunId);
            check(gShop.Storage.Place(gScrew, 0, 0) && gShop.Storage.Place(gun, 2, 0), "place " + gunId);
            check(gun.Get<ISalvageTarget>().TrySalvage(gScrew.Definition.Id, gScrew), "screwdriver disassembles " + gunId);
            check(gun.Lifecycle == ItemLifecycle.Destroyed, gunId + " consumed on disassembly");
            int found = gShop.OwnedItems().Count(x => x.Definition.Id.Id == expectedPart);
            check(found >= expectedCount, gunId + " yields expected base material " + expectedPart);
        }

        // Anti-exploit even split: 2 plastic split across 2 printed guns yields 1 each (no extra +1); 4 yields 2 each (+1 extra).
        var gunA = item("printed_gun");
        var gunB = item("printed_gun");
        var twoPlastic = new Dictionary<ResourceId, int> { [StockItem.Item("printer_plastic")] = 2 };
        PrintMaterialRecord.StampShare(gunA, twoPlastic, 0, 2);
        PrintMaterialRecord.StampShare(gunB, twoPlastic, 1, 2);
        var stamp = gunA.Get<IPrintMaterialRecord>();
        stamp.SetMaterials(stamp.Materials);
        var plasticId = StockItem.Item("printer_plastic");
        check(stamp.GetCount(plasticId) == 1, "replacing a material record from its own view preserves the input");
        bool overflowed = false;
        try { stamp.SetMaterials(new[] { KeyValuePair.Create(plasticId, int.MaxValue), KeyValuePair.Create(plasticId, 1) }); }
        catch (OverflowException) { overflowed = true; }
        check(overflowed && stamp.GetCount(plasticId) == 1, "failed replacement keeps the last committed stamp");
        var recipe = content.Results.Get(BuiltInFlows.FirearmDisassemblyRecipes)[FirearmDisassembly.RecipeIdFor(StockItem.Item("printed_gun"))];
        check(recipe.ComputeLosslessExtra(gunA) == 0 && recipe.ComputeLosslessExtra(gunB) == 0,
            "double-output printed gun batch prevents plastic duplication during lossless disassembly");
        PrintMaterialRecord.StampShare(gunA, new Dictionary<ResourceId, int> { [StockItem.Item("printer_plastic")] = 4 }, 0, 2);
        check(recipe.ComputeLosslessExtra(gunA) == 1, "full-cost printed gun earns lossless extra plastic");
        gunA.Destroy();
        gunB.Destroy();

        // metal_ingot counts as 2 scrap_metal.
        var hp = item("handmade_pistol");
        PrintMaterialRecord.StampShare(hp, new Dictionary<ResourceId, int> { [StockItem.Item("metal_ingot")] = 1 }, 0, 1);
        var hpRecipe = content.Results.Get(BuiltInFlows.FirearmDisassemblyRecipes)[FirearmDisassembly.RecipeIdFor(StockItem.Item("handmade_pistol"))];
        check(hpRecipe.ComputeLosslessExtra(hp) == 1, "metal_ingot counts as 2 scrap_metal for lossless firearm disassembly");
        hp.Destroy();

        // Custom disassembly recipe + ResolveYields HandlerSlot.
        var customGun = factory.Create(SyntheticM3Mod.CustomGunId);
        check(shop.Storage.Place(customGun, 0, 4), "place custom gun");
        check(customGun.Get<IDisassemblableFirearm>().TryDisassemble(tool, lossless: true) && mod.ResolveSlotInvoked,
            "custom FirearmDisassemblyRecipe and ResolveYields HandlerSlot execute cleanly");
    }

    private static void CheckU13ProgrammableChip(IItemFactory factory, Func<string, IGameItem> item, Action<bool, string> check)
    {
        using var bus = new EventBus(e => throw e);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        content.Load(new ContentMod[] { new BaseGameContent(_ => { }), new SyntheticM3Mod(replacePrintJob: true) });
        var f = content.ItemFactory;
        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, f);

        var printer = f.Create("ps::item/printer");
        var progItem = f.Create("ps::item/programmable_printer_chip");
        var prog = progItem.Get<IProgrammablePrintChip>();
        var chip1 = f.Create("ps::item/printer_chip_pistol");
        var chip2 = f.Create("ps::item/printer_chip_gun_part");
        var blocked = f.Create(SyntheticM3Mod.BlockedChipId);
        check(shop.Storage.Place(printer, 0, 0) && shop.Storage.Place(progItem, 5, 0) &&
              shop.Storage.Place(chip1, 5, 2) && shop.Storage.Place(chip2, 5, 4) && shop.Storage.Place(blocked, 5, 6),
            "place printer and chips");

        check(!printer.Storage.TryPutItem(progItem, PrinterSlots.Chip), "blank programmable chip rejected by Printer");
        check(!prog.CanScan(blocked) && !prog.TryScan(blocked), "ProgrammableChipPolicyDefinition rejects blocked chip");
        check(prog.TryScan(chip1) && chip1.Lifecycle == ItemLifecycle.Alive && prog.ActiveChipId.Equals(chip1.Definition.Id),
            "first non-destructive scan keeps source chip alive and auto-activates recipe");
        check(prog.TryScan(chip2) && prog.Memory.Count == 2 && prog.ActiveChipId.Equals(chip1.Definition.Id),
            "second scan appends recipe without switching active recipe");
        check(prog.TryActivate(chip2.Definition.Id) && prog.ActiveChipId.Equals(chip2.Definition.Id),
            "switching active programmable recipe succeeds while idle");
        check(prog.TryActivate(chip1.Definition.Id), "switch back to first recipe");

        check(shop.Storage.Export(progItem) && printer.Storage.TryPutItem(progItem, PrinterSlots.Chip),
            "insert the active chip into the printer with a replacement job");
        var heldJob = (PausedPrintJob)printer.Get<IPrintJob>();
        heldJob.IsActive = true;
        check(prog.IsBusy && !prog.TryActivate(chip2.Definition.Id), "a replacement job can hold the chip between work phases");
        heldJob.IsActive = false;
        check(!prog.IsBusy && prog.CanActivate(chip2.Definition.Id), "releasing the job unlocks its chip");

        // Unknown active recipe cleared on restore while preserved in memory.
        var saved = f.Save(progItem);
        var comp = (JObject)saved["components"]["ps::component/programmable_print_chip"];
        comp["memory"] = new JArray("missing::item/removed_chip", chip1.Definition.Id.FullId);
        comp["active"] = "missing::item/removed_chip";
        using var restored = f.Restore(saved);
        var restoredProg = restored.Get<IProgrammablePrintChip>();
        check(restoredProg.ActiveChipId == null && restoredProg.Memory.Count == 2 &&
              restoredProg.Memory[0].FullId == "missing::item/removed_chip",
            "unknown active recipe cleared on restore while retained in memory");
    }

    private static void CheckU16HackedKeycard(IItemFactory factory, Func<string, IGameItem> item, Action<bool, string> check)
    {
        using var bus = new EventBus(e => throw e);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        content.Load(new ContentMod[] { new BaseGameContent(_ => { }), new SyntheticM3Mod() });
        var f = content.ItemFactory;
        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, f);

        var hacked = f.Create("ps::item/hacked_blank_keycard");
        var multi = hacked.Get<IMultiLockKeycard>();
        check(!hacked.TryGet<ICrateKeycard>(out _), "hacked keycard stays distinct from ICrateKeycard so ruined swipers reject it");

        var secCard = f.Create("ps::item/sec_keycard");
        var cmdCard = f.Create("ps::item/cmd_keycard");
        var customCard = f.Create(SyntheticM3Mod.CustomLockCardId);
        check(shop.Storage.Place(hacked, 0, 0) && shop.Storage.Place(secCard, 2, 0) &&
              shop.Storage.Place(cmdCard, 4, 0) && shop.Storage.Place(customCard, 6, 0),
            "place hacked and disposable keycards");

        // Drop disposable onto hacked card.
        check(hacked.Get<IItemDropTarget>().OnDropItem.Invoke(secCard, ItemDropPhase.Use) == ItemDropResult.Accept &&
              secCard.Lifecycle == ItemLifecycle.Destroyed && multi.GetCharges(CrateLockType.Security) == 1,
            "dropping disposable keycard onto hacked card absorbs charge");
        // Bidirectional: drop hacked onto disposable card.
        check(cmdCard.Get<IItemDropTarget>().OnDropItem.Invoke(hacked, ItemDropPhase.Use) == ItemDropResult.Accept &&
              cmdCard.Lifecycle == ItemLifecycle.Destroyed && multi.GetCharges(CrateLockType.Command) == 1,
            "dropping hacked card onto disposable keycard absorbs charge");
        check(multi.TryAbsorb(customCard) && multi.GetCharges(SyntheticM3Mod.CustomLock) == 1,
            "custom KeycardLockMappingDefinition lock card absorbed");

        // Exact-lock preference over Command when opening security crate without destroying card.
        var secCrate = f.Create("ps::item/sec_box");
        check(shop.Storage.Place(secCrate, 0, 3), "place sealed security crate");
        check(secCrate.Get<IItemDropTarget>().OnDropItem.Invoke(hacked, ItemDropPhase.Use) == ItemDropResult.Accept &&
              hacked.Lifecycle == ItemLifecycle.Alive &&
              !((AccessCardStorage)secCrate.Storage).IsLocked &&
              multi.GetCharges(CrateLockType.Security) == 0 &&
              multi.GetCharges(CrateLockType.Command) == 1,
            "unlocking security crate consumes exact Security charge before Command and preserves hacked card");

        // Desequencer write with StaysInInput false -> moves to output; true -> stays in input.
        var deseq = f.Create("ps::item/desequencer");
        var battery = f.Create("ps::item/energy_credit");
        var chip = f.Create("ps::item/crypto_module_ser");
        check(shop.Counter.Place(deseq, 0, 0), "place desequencer");
        check(shop.Storage.Export(hacked), "lift hacked card into desequencer");
        check(deseq.Storage.TryPutItem(battery, 0) && deseq.Storage.TryPutItem(chip, Desequencer.Chip) &&
              deseq.Storage.TryPutItem(hacked, Desequencer.Input), "load desequencer with hacked card");
        hacked.CustomName = "My Master Card";
        var proc = deseq.Get<IItemProcessor>();
        int steps = 0;
        while (multi.GetCharges(CrateLockType.Service) == 0 && steps++ < 10)
            check(proc.ProcessOnce(ItemProcessTrigger.Overnight), "step desequencer writing into hacked card");
        check(multi.GetCharges(CrateLockType.Service) == 1 &&
              ReferenceEquals(deseq.Storage.GetSlot(Desequencer.Output).Item, hacked) &&
              hacked.CustomName == "My Master Card" &&
              hacked.CustomDescription == null,
            "Desequencer writes charge in place, preserves CustomName, clears progress description, and moves card to output");

        check(deseq.Storage.TryExportItem(Desequencer.Output, out _), "take hacked card from output");
        multi.SetStaysInInput(true);
        check(deseq.Storage.TryPutItem(hacked, Desequencer.Input), "reload hacked card with StaysInInput=true");
        steps = 0;
        while (multi.GetCharges(CrateLockType.Service) == 1 && steps++ < 10)
            check(proc.ProcessOnce(ItemProcessTrigger.Overnight), "step desequencer with StaysInInput=true");
        check(multi.GetCharges(CrateLockType.Service) == 2 &&
              ReferenceEquals(deseq.Storage.GetSlot(Desequencer.Input).Item, hacked),
            "StaysInInput=true keeps hacked card inside Desequencer input slot");

        // Save/restore persistence.
        var saved = f.Save(hacked);
        using var restored = f.Restore(saved);
        var restoredMulti = restored.Get<IMultiLockKeycard>();
        check(restoredMulti.StaysInInput && restoredMulti.GetCharges(CrateLockType.Service) == 2 &&
              restoredMulti.GetCharges(CrateLockType.Command) == 1,
            "hacked keycard charges and StaysInInput persist across save/restore");
    }

    private static void CheckU19ArmorAndPlates(ContentRegistration content, IItemFactory factory, Func<string, IGameItem> item, Action<bool, string> check)
    {
        using var vest = item("armor_vest_edc");
        var vestCond = (ArmorCondition)vest.Get<IArmorCondition>();
        var carrier = vest.Get<IArmorCarrier>();
        long baseVestValue = vest.Get<IItemUnitValue>().UnitValue;
        var plate = item("armor_titan10");
        var plateCond = (ArmorCondition)plate.Get<IArmorCondition>();
        // Damage sprite thresholds: >50% normal, <=50% damaged (_l), <=25% very damaged (_d).
        var plateArt = plate.Get<IItemSpriteVariant>();
        var fullArt = plateArt.Art.Id;
        plateCond.SetArmorValue(50);
        var damagedArt = plateArt.Art.Id;
        check(!damagedArt.Equals(fullArt), "damage changes the armor sprite");
        plateCond.SetArmorValue(25);
        check(!plateArt.Art.Id.Equals(damagedArt) && !plateArt.Art.Id.Equals(fullArt), "25% titan10 uses very damaged sprite");
        plateCond.ApplyCommandData(new Dictionary<string, object> { ["armor_percent"] = 80 });
        check(plateCond.Remaining == 80 && plateArt.Art.Id.Equals(fullArt),
            "IItemCommandData armor_percent updates durability and damage sprite");

        using (var lining = item("armor_lining"))
        {
            var liningCond = lining.Get<IArmorCondition>();
            var liningArt = lining.Get<IItemSpriteVariant>();
            var originalArt = liningArt.Art.Id;
            liningCond.SetArmorValue(25);
            check(!liningArt.Art.Id.Equals(originalArt), "armor_lining applies reactive damage sprites");
        }

        check(carrier.TryInstallPlate(plate), "install titan10 plate into EDC vest");
        check(vestCond.EffectiveCapacity == 180 && vestCond.EffectiveRemaining == 160 && vestCond.EffectiveEfficiency == 23 &&
              vest.Get<IItemUnitValue>().UnitValue == baseVestValue,
            "vest combines armor stats with installed plate without altering own UnitValue");
        check(ReadTooltip(vest).Contains(plate.DisplayName, StringComparison.Ordinal),
            "vest tooltip lists installed plate name");

        using (var restoredVest = factory.Restore(factory.Save(vest)))
        {
            var rCarrier = restoredVest.Get<IArmorCarrier>();
            check(rCarrier.InstalledPlate != null && rCarrier.InstalledArmor.Remaining == 80,
                "vest save/restore preserves installed plate and remaining armor");
        }

        using (var overVest = factory.Create(SyntheticM3Mod.CustomVestId))
        {
            var overPlate = factory.Create(SyntheticM3Mod.CustomPlateId);
            check(overVest.Get<IArmorCarrier>().TryInstallPlate(overPlate), "install synthetic high-stat plate");
            var overCond = (ArmorCondition)overVest.Get<IArmorCondition>();
            var overTip = ReadTooltip(overVest);
            check(overCond.EffectiveEfficiency == 100 && overCond.EffectiveMitigation == 100 &&
                  overTip.Contains("+3", StringComparison.Ordinal) && overTip.Contains("+2", StringComparison.Ordinal),
                "combined efficiency/mitigation cap at 100 and positive modifiers format with plus sign");
        }

        using var pack = item("backpack_medium_military");
        check(string.IsNullOrEmpty(ReadTooltip(pack)), "military backpack suppresses armor tooltip lines");

    }

    private sealed class ListWriter : List<ItemInfoEntry>, IItemInfoWriter { }

    private static string ReadTooltip(IGameItem item)
    {
        var writer = new ListWriter();
        var ctx = new ItemInfoContext(item, ItemInfoView.Details);
        foreach (var prov in item.Components.Contracts.Select(p => p.Value).OfType<IItemInfoProvider>().Distinct())
            prov.WriteInfo(in ctx, writer);
        return string.Join("\n", writer.Select(e => e.Text));
    }
}
