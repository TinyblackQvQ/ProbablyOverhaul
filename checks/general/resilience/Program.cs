using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

internal static class Program
{
    private static int passed;
    private static readonly List<string> failures = new();

    private static ResourceId Id(string path) => ResourceId.Parse("ps::" + path);

    private static void Check(bool condition, string name)
    {
        if (condition) passed++;
        else failures.Add(name);
    }

    private static void SafeRun(string section, Action action)
    {
        try { action(); }
        catch (Exception ex) { failures.Add($"{section}: {ex}"); }
    }

    private sealed class ExtremeModule : IMachineModule, ISharableComponent
    {
        public ModuleStats BaseStats { get; }
        public ModuleStats Contribution => BaseStats;
        internal ExtremeModule(int performance, int efficiency, int quality) =>
            BaseStats = new ModuleStats(performance, efficiency, quality);
    }

    private sealed class InfiniteBattery : IItemPower, ISharableComponent
    {
        public int Charge => int.MaxValue;
        public int Capacity => int.MaxValue;
        public int Available => Charge;
        public int Draws { get; private set; }
        public bool CanSupply(int amount) => amount >= 0 && Charge >= amount;
        public bool TrySupply(int amount) { if (!CanSupply(amount)) return false; Draws++; return true; }
        public int TrySupplyUpTo(int maxAmount) { if (maxAmount <= 0) return 0; Draws++; return maxAmount; }
    }

    private sealed class FakeFinishedWine : IWineBottle, ISharableComponent
    {
        public WineStage Stage => WineStage.Finished;
        public int FermentationRemaining => 0;
        public int FermentationPower => 0;
        public int Score { get; private set; } = 100;
        public int QualityTier { get; private set; } = 3;
        public ResourceId? RecipeId => null;
        public ResourceId? ResultWineId => null;
        public bool IsCounterfeit => false;
        public ulong AgeDays { get; private set; }
        public long UnitValue { get; private set; } = 100;
        public int AlcoholStrength => 12;
        public int UnplacedCount => 0;
        public SlotGrid IngredientGrid => new(0, 1, 1);
        public IGameItem GetIngredient(int x, int y) => null;
        public bool TryPutIngredient(IGameItem ingredient, int x, int y, int rotation = 0) => false;
        public bool TryTakeIngredient(int x, int y, out IGameItem ingredient) { ingredient = null; return false; }
        public bool TryTakeUnplacedIngredient(int index, out IGameItem ingredient) { ingredient = null; return false; }
        public WineStartResult TryStartFermentation(List<IGameItem> returnedIngredients) => WineStartResult.AlreadyStarted;
        public void AdvanceNight() { }
        public void AdvanceAge(ulong days) => AgeDays += days;
        public void SetQualityTier(int qualityTier) => QualityTier = qualityTier;
        public void SetScore(int score) => Score = score;
        public void SetBaseValue(int baseValue) => UnitValue = baseValue;
        public bool TryEmptyUndrinkableWine() => false;
    }

    private sealed class ResilienceMod : ContentMod
    {
        internal static readonly ResourceId NegPerfModule = new("resilience", "item", "neg_perf_module");
        internal static readonly ResourceId ExtremePerfModule = new("resilience", "item", "extreme_perf_module");
        internal static readonly ResourceId ExtremeNegModule = new("resilience", "item", "extreme_neg_module");
        internal static readonly ResourceId TestBattery = new("resilience", "item", "test_battery");
        internal static readonly ResourceId FinishedWine = new("resilience", "item", "finished_wine");
        internal static readonly ResourceId CustomKeycard = new("resilience", "item", "custom_card");
        internal static readonly ResourceId CrateOrder = new("resilience", "shop_order", "service_crate");
        internal static readonly ResourceId TaggedItem = new("resilience", "item", "tagged");
        internal static readonly ResourceId RefHolderItem = new("resilience", "item", "ref_holder");
        internal static readonly ResourceId ModDressingItem = new("resilience", "item", "mod_dressing");
        internal static readonly ResourceId ModChemItem = new("resilience", "item", "mod_chem");
        internal static readonly ResourceId ModGunItem = new("resilience", "item", "mod_gun");
        internal static readonly ResourceId ModSmallBattery = new("resilience", "item", "mod_small_battery");
        internal static readonly ResourceId ModMagType = new("resilience", "magazine_type", "custom_mag");
        internal static readonly ResourceId ModGrowthGeneId = new("resilience", "plant_gene", "mod_growth");
        internal static readonly ModGroupedGrowthGene ModGrowthGene = new();
        internal static readonly ResourceId ModFactionId = new("resilience", "faction", "mod_guild");
        internal static readonly ResourceId ModFactionRankId = new("resilience", "faction_rank", "mod_ally");
        internal static readonly ResourceId WhaleCustomer = new("resilience", "customer", "whale");
        internal static readonly ResourceId Market = new("resilience", "outside_destination", "market");

        internal sealed class ModGroupedGrowthGene : IGroupedPlantGene
        {
            public ResourceId Id => ModGrowthGeneId;
            public int Complexity => 2;
            public ResourceId? ConflictGroup => PlantGeneGroups.Growth;
        }

        internal interface IModPlayerState : IComponent { int Counter { get; set; } }
        internal sealed class ModPlayerState : IModPlayerState, IHostStateComponent
        {
            public int Counter { get; set; }
            public int Restores { get; private set; }
            private static readonly ResourceId SnapshotId = new("resilience", "component", "player_state");
            ResourceId IHostStateComponent.StateId => SnapshotId;
            public JObject SaveState(IItemFactory factory) => new() { ["counter"] = Counter };
            public void RestoreState(JObject state, IItemFactory factory) { Counter = (int)state["counter"]; Restores++; }
        }
        internal interface IModShopState : IComponent { int Tag { get; set; } }
        internal sealed class ModShopState : IModShopState, IHostStateComponent
        {
            public int Tag { get; set; }
            public int Restores { get; private set; }
            private static readonly ResourceId SnapshotId = new("resilience", "component", "shop_state");
            ResourceId IHostStateComponent.StateId => SnapshotId;
            public JObject SaveState(IItemFactory factory) => new() { ["tag"] = Tag };
            public void RestoreState(JObject state, IItemFactory factory) { Tag = (int)state["tag"]; Restores++; }
        }
        internal interface IModRefLink : IItemComponent
        {
            IGameItem Linked { get; }
            void Link(IGameItem target);
        }
        private sealed class ModRefLink : ItemComponent, IModRefLink, IItemDocumentStateComponent
        {
            private ItemReference target;
            public IGameItem Linked => target?.Target;
            public void Link(IGameItem item) => target = item == null ? null : ItemReference.To(item);
            public string StateKey => "resilience::component/ref_link";
            public int SchemaVersion => 1;
            public JObject SaveData() => new();
            public JObject SaveData(IItemFactory op)
            {
                var data = new JObject();
                if (target?.Target != null) data["target"] = op.Document.WriteReference(target);
                return data;
            }
            public void ReadData(JObject data, int version) => target = null;
            public void ReadData(JObject data, int version, IItemFactory op)
            {
                ReadData(data, version);
                if (data?["target"] is { } token) target = op.Document.ReadReference(token);
            }
        }

        internal ResilienceMod() : base("resilience", "ps") { }
        internal Action<ShopSession> BeforeScavengingReturn { get; set; }

        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.OutsideDestinations, w => w.Register(
                new OutsideDestinationDefinition(Market, "Test market", _ => { }) { Merchant = new DestinationMerchant(WhaleCustomer, 6, 5) }));
            plan.OnPostRegister(BuiltInFlows.OutsideDestinations, w =>
            {
                var dump = w.Get(Id("outside_destination/dumping_ground"));
                w.Edit(dump.Return).RegAfter((ref FunctionCall<ShopSession, ValueTuple> call) => BeforeScavengingReturn?.Invoke(call.Arguments));
            });
            ItemCategoryDefinition visible = null, hidden = null;
            plan.OnRegister(BuiltInFlows.Categories, w =>
            {
                visible = w.RegisterCategory("listed");
                visible.NameSource = () => "visible-probe";
                hidden = w.RegisterCategory("unlisted");
                hidden.NameSource = () => "hidden-probe";
                hidden.ShowInTooltip = false;
            });
            plan.OnRegister(BuiltInFlows.ShopOrders, w => w.Register(new ShopOrderDefinition(
                CrateOrder, Id("faction/lower_level"), w.Texts.Bind(CrateOrder, "title"), null, 1, 1, 0, 0,
                item => item.Definition.Id.Equals(Id("item/service_box")))));
            plan.OnRegister(BuiltInFlows.PlayerProperties, w =>
                w.OnPlayerCreated(player => player.Set<IModPlayerState>(new ModPlayerState())));
            plan.OnRegister(BuiltInFlows.Items, w =>
            {
                var tagged = new ItemDefinition(TaggedItem, ShapeGrid.SingleCell);
                tagged.AddCategory(visible);
                tagged.AddCategory(hidden);
                w.Register(tagged);
                w.Register(new ItemDefinition(NegPerfModule, ShapeGrid.SingleCell, b =>
                    b.Add<IMachineModule>(new ExtremeModule(-200, 0, 0))));
                w.Register(new ItemDefinition(ExtremePerfModule, ShapeGrid.SingleCell, b =>
                    b.Add<IMachineModule>(new ExtremeModule(int.MaxValue, int.MaxValue, int.MaxValue))));
                w.Register(new ItemDefinition(ExtremeNegModule, ShapeGrid.SingleCell, b =>
                    b.Add<IMachineModule>(new ExtremeModule(int.MinValue, int.MinValue, int.MinValue))));
                w.Register(new ItemDefinition(TestBattery, ShapeGrid.SingleCell, b =>
                    b.Add<IItemPower>(new InfiniteBattery())));
                w.Register(new ItemDefinition(FinishedWine, ShapeGrid.SingleCell, b =>
                    b.Add<IWineBottle>(new FakeFinishedWine())));
                w.Register(new ItemDefinition(CustomKeycard, ShapeGrid.SingleCell, b =>
                    b.Add<ICrateKeycard>(new CrateKeycard(CrateLockType.Service))));
                w.Register(new ItemDefinition(RefHolderItem, ShapeGrid.SingleCell, b =>
                    b.Add<IModRefLink>(new ModRefLink())));
                var modDressing = new ItemDefinition(ModDressingItem, ShapeGrid.SingleCell, _ => { });
                modDressing.AddCategory(w.Categories.Get(new ResourceId(ResourceId.VanillaSource, "category", "wound_dressing")));
                w.Register(modDressing);
                var modChem = new ItemDefinition(ModChemItem, ShapeGrid.SingleCell, _ => { });
                modChem.AddCategory(w.Categories.Get(new ResourceId(ResourceId.VanillaSource, "category", "chemical_equipment")));
                w.Register(modChem);
                w.Register(new ItemDefinition(ModGunItem, ShapeGrid.Rectangle(2, 1), b =>
                    b.Add<IEquipmentMounts>(new EquipmentMounts((2, 0), ModMagType))));
                w.Register(new ItemDefinition(ModSmallBattery, ShapeGrid.SingleCell, b =>
                {
                    var cell = new ItemPower(50, 10);
                    b.Add<IItemPower>(cell);
                    b.Add<IRechargeablePower>(cell);
                }));
            });
            plan.OnRegister(AgricultureFlows.PlantGenes, w => w.Register(ModGrowthGene));
            plan.OnRegister(BuiltInFlows.Factions, w =>
            {
                var texts = w.Texts.ForSource(w.Source);
                var modFaction = new FactionDefinition(ModFactionId, new DialogueText("ClientName", "mod_guild"))
                {
                    Ranks = new[]
                    {
                        new FactionDefinition.Rank(w,
                            ModFactionRankId, 25,
                            texts.Bind(ModFactionRankId, "name"),
                            texts.Bind(ModFactionRankId, "description"),
                            texts.Bind(ModFactionRankId, "flavor"),
                            b => b.Modify(ShopReputationProperties.ReviewBudgetPercent, 15))
                    }
                };
                w.Register(modFaction);
            });
            plan.OnRegister(BuiltInFlows.NightServices, w =>
                w.OnShopCreated(shop => shop.Set<IModShopState>(new ModShopState())));
            plan.OnRegister(BuiltInFlows.Customers, w =>
            {
                w.Register(new CustomerDefinition(WhaleCustomer, "Whale", _ => { })
                {
                    Trade = new CustomerTrade((_, item) => TradeValue.Of(item), _ => long.MaxValue / 2)
                });
            });
        }
    }

    public static void Main()
    {
        using var bus = new EventBus(error => throw error);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        var mod = new ResilienceMod();
        content.Load(new ContentMod[] { new BaseGameContent(), mod });
        var runtime = new ItemRuntimeContext(bus);

        SafeRun("PurifierMath", () => CheckPurifierExtremes());
        SafeRun("MachineZeroSpeedAndOverflow", () => CheckMachineExtremes(content, runtime));
        SafeRun("EquipmentRatingAndSockets", () => CheckEquipmentAndPlacement(content, runtime));
        SafeRun("CrateLootAndLocks", () => CheckCratesAndLocks(content, runtime));
        SafeRun("Scavenging title on departure", () => CheckScavengingOwnership(content, mod));
        SafeRun("Interrupted return placement", () => CheckInterruptedReturn(content, runtime));
        SafeRun("Crate prize title after restore", () => CheckCratePrizeOwnership(content));
        SafeRun("Commissary purchase title", () => CheckCommissaryOwnership(content));
        SafeRun("Outing trade title", () => CheckOutingTradeOwnership(content));
        SafeRun("EconomyAndRanks", () => CheckEconomyAndFactionExtremes(content, runtime));
        SafeRun("CollateralAndMarketTips", () => CheckCollateralAndMarketTips(content, runtime));
        SafeRun("Batch5RemediationContracts", () => CheckBatch5Remediations(content, runtime));
        SafeRun("Batch5ExternalModContracts", () => CheckBatch5ExternalModContracts(content, runtime));
        SafeRun("ElectricityBaysAndIngotContracts", () => CheckElectricityBaysAndIngotContracts(content, runtime));
        SafeRun("StockPagingRevolutionAndRecharger", () => CheckStockPagingRevolutionAndRecharger(content, runtime));
        SafeRun("ChlorineAndHydroponicCap", () => CheckChlorineAndHydroponicCap(content, runtime));

        Console.WriteLine($"RESILIENCE: passed={passed}, failed={failures.Count}");
        foreach (var failure in failures) Console.WriteLine("  FAIL: " + failure);
        if (failures.Count > 0) Environment.ExitCode = 1;
    }

    private static GameRun NewRun(ContentRegistration content, string scenario = "apprentice", string difficulty = "normal",
        bool skipIntro = true, params string[] perks)
    {
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        Check(setup.TrySelectScenario(Id("scenario/" + scenario)), "select scenario " + scenario);
        setup.SelectDifficulty(Id("difficulty/" + difficulty));
        setup.TrySetSkipIntro(skipIntro);
        foreach (string perk in perks) Check(setup.TryTogglePerk(Id("perk/" + perk)), "select perk " + perk);
        return GameRun.Create(setup.CreateRequest(), content);
    }

    private static void CheckPurifierExtremes()
    {
        foreach (long perf in new[] { -10_000L, -100L, 0L, 2047L, 100_000L, int.MaxValue, long.MaxValue / 2 })
        {
            foreach (long vol in new[] { 0L, 1L, 10_000_000L, int.MaxValue })
            {
                try
                {
                    var limits = PurifierRules.GetPurifierLimits(new PurifierCycleInput(vol, vol > 0 ? 1 : 0, 5000, perf, perf));
                    Check(limits.BudgetMicroliters >= 0 && limits.MaximumPurityBasisPoints is >= 0 and <= 10000,
                        $"PurifierRules bounds valid for vol={vol}, perf={perf}");
                }
                catch (Exception ex)
                {
                    failures.Add($"PurifierRules threw {ex.GetType().Name} for vol={vol}, perf={perf}: {ex.Message}");
                }
            }
        }

        var a = new ModuleStats(int.MaxValue, int.MinValue, 50_000);
        var b = new ModuleStats(1_000, -1_000, int.MaxValue);
        var sum = a + b;
        Check(sum.Performance == int.MaxValue && sum.Efficiency == int.MinValue && sum.Quality == int.MaxValue,
            "ModuleStats addition saturates without wraparound");
        var scaled = a.Scale(10f);
        Check(scaled.Performance == int.MaxValue && scaled.Efficiency == int.MinValue,
            "ModuleStats scale saturates without overflow");
    }

    private static void CheckMachineExtremes(ContentRegistration content, ItemRuntimeContext runtime)
    {
        var factory = content.ItemFactory;
        IGameItem Make(ResourceId id) => factory.Create(id);

        static bool Insert(IWorkstationAccess access, IGameItem item)
        {
            int slot = access.FindInput(item);
            return slot >= 0 && access.TryPutItem(item, slot);
        }

        // 1. Desequencer with <= -100% performance (speed == 0) must reject before locking Input or drawing power.
        using (var machine = Make(Id("item/desequencer")))
        {
            machine.Mount(runtime);
            var access = machine.Get<IWorkstationAccess>();
            var battery = Make(ResilienceMod.TestBattery);
            var mod = Make(ResilienceMod.NegPerfModule);
            var chip = Make(Id("item/crypto_module_sup"));
            var blank = Make(Id("item/blank_keycard"));
            Check(access.TryPutItem(battery, 0) && access.TryPutItem(chip, Desequencer.Chip) &&
                  access.TryPutItem(blank, Desequencer.Input) && Insert(access, mod),
                "Desequencer setup accepts negative module and card");
            bool ran = machine.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight);
            bool canRemove = access.TryExportItem(Desequencer.Input, out var removed);
            if (canRemove) removed?.Destroy();
            Check(!ran && canRemove && ((InfiniteBattery)battery.Get<IItemPower>()).Draws == 0,
                "Desequencer blocks zero-speed start instead of locking card and draining power");
        }

        // 2. DnaManipulator with <= -200% performance (progress delta == 0) must reject before locking Seed/Disk/Modules.
        using (var machine = Make(Id("item/plant_dna_manipulator")))
        {
            machine.Mount(runtime);
            var access = machine.Get<IWorkstationAccess>();
            var battery = Make(ResilienceMod.TestBattery);
            var mod = Make(ResilienceMod.NegPerfModule);
            var seed = Make(Id("item/coffee_bean"));
            var disk = Make(Id("item/plant_dna_disk"));
            Check(access.TryPutItem(battery, 0) && access.TryPutItem(seed, DnaManipulator.Seed) &&
                  access.TryPutItem(disk, DnaManipulator.CopyDisk) && Insert(access, mod),
                "DnaManipulator setup accepts negative module, seed and disk");
            bool ran = machine.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight);
            bool canRemoveSeed = access.TryExportItem(DnaManipulator.Seed, out var removedSeed);
            if (canRemoveSeed) removedSeed?.Destroy();
            Check(!ran && canRemoveSeed && ((InfiniteBattery)battery.Get<IItemPower>()).Draws == 0,
                "DnaManipulator blocks zero-speed start instead of locking seed and draining power");
        }

        // 3. Printer with <= -100% performance rejects before drawing power or destroying plastic.
        using (var printer = Make(Id("item/printer")))
        {
            printer.Mount(runtime);
            var access = printer.Get<IWorkstationAccess>();
            var battery = Make(ResilienceMod.TestBattery);
            var chip = Make(Id("item/printer_chip_pistol"));
            var plastic = Make(Id("item/printer_plastic"));
            var mod = Make(ResilienceMod.NegPerfModule);
            Check(access.TryPutItem(battery, PrinterSlots.Battery) && access.TryPutItem(chip, PrinterSlots.Chip) &&
                  access.TryPutItem(plastic, PrinterSlots.Input.Start) && Insert(access, mod),
                "Printer accepts negative module setup");
            var check = ((ICheckedItemProcessor)printer.Get<IItemProcessor>()).CheckProcess(ItemProcessTrigger.Overnight);
            bool ran = printer.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight);
            Check(!check.CanRun && !ran && ((InfiniteBattery)battery.Get<IItemPower>()).Draws == 0 &&
                  plastic.Lifecycle == ItemLifecycle.Alive,
                "Printer blocks zero-speed configuration without drawing power or consuming inputs");
        }

        // 4. HydroponicMachine with <= -200% performance (steps == 0) rejects before drawing power or water.
        using (var hydro = Make(Id("item/hydroponic")))
        {
            hydro.Mount(runtime);
            var machine = hydro.Get<IHydroponicMachine>();
            var battery = Make(ResilienceMod.TestBattery);
            var mod = Make(ResilienceMod.NegPerfModule);
            var water = Make(Id("item/large_bottled_water"));
            water.Get<ILiquidContainer>().SetContents(new GameLiquid(content.Chemicals,
                components: new[] { new ChemicalAmount(content.Chemicals.Get(Id("chemical/water")), 1_000_000) }));
            var seed = Make(Id("item/coffee_bean"));
            Check(machine.TryPutItem(battery, HydroponicDefinition.BatterySlot) &&
                  machine.TryPutItem(water, HydroponicDefinition.WaterSlot) &&
                  machine.TryPutItem(seed, HydroponicDefinition.SeedSlot) &&
                  Insert((IWorkstationAccess)machine, mod),
                "Hydroponic setup accepts negative module");
            var night = machine.AdvanceNight();
            Check(night == HydroponicNightResult.NoProgress && ((InfiniteBattery)battery.Get<IItemPower>()).Draws == 0,
                "Hydroponic blocks zero-speed night without draining power");
        }

        // 5. WineRack with extreme +/- Performance, Efficiency, and Quality saturates cleanly.
        foreach (var modId in new[] { ResilienceMod.ExtremePerfModule, ResilienceMod.ExtremeNegModule })
        {
            using var rack = Make(Id("item/wine_rack"));
            rack.Mount(runtime);
            var access = rack.Get<IWorkstationAccess>();
            var battery = Make(ResilienceMod.TestBattery);
            var mod = Make(modId);
            var wine = Make(ResilienceMod.FinishedWine);
            Check(access.TryPutItem(battery, WineRackDefinition.Battery) &&
                  Insert(access, mod) &&
                  access.TryPutItem(wine, WineRackDefinition.Bottles.Start),
                $"WineRack accepts extreme module {modId.Id}");
            bool ran = rack.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight);
            var fake = (FakeFinishedWine)wine.Get<IWineBottle>();
            Check(ran && fake.AgeDays >= 1, $"WineRack completes overnight cycle without overflow for {modId.Id}");
        }
    }

    private static void CheckEquipmentAndPlacement(ContentRegistration content, ItemRuntimeContext runtime)
    {
        var factory = content.ItemFactory;
        using var run = NewRun(content);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);

        // Equipment rating extreme quality saturation check.
        using (var gun = factory.Create(Id("item/printed_gun")))
        {
            gun.Get<IPrintedProduct>().FinishPrint(int.MaxValue);
            int extremeFirepower = gun.Get<IEquipmentRatings>().Rating(EquipmentRating.Firepower);
            Check(extremeFirepower >= 0, "Equipment rating clamps extreme positive PrintQuality without wraparound");
            gun.Get<IPrintedProduct>().FinishPrint(int.MinValue);
            int minFirepower = gun.Get<IEquipmentRatings>().Rating(EquipmentRating.Firepower);
            Check(minFirepower <= 0, "Equipment rating handles int.MinValue PrintQuality without throwing");
        }

        // EquipmentSockets enlargement rollback on tight grid vs PlayerCarryInventory & locked crate rejection.
        var pistol = factory.Create(Id("item/handmade_pistol"));
        var silencer = factory.Create(Id("item/silencer"));      // extends width by +1
        var blocker = factory.Create(Id("item/scav_token"));     // 1x1
        int baseWidth = pistol.Shape.Grid.Width;
        Check(shop.Counter.Place(pistol, 0, 0) && shop.Counter.Place(blocker, baseWidth, 0), "place pistol next to blocker on empty counter");
        var sockets = pistol.Get<IItemSockets>();
        Check(!sockets.Sockets[4].CanInstall(silencer) && !sockets.Sockets[4].TryInstall(silencer) &&
              pistol.Shape.Grid.Width == baseWidth && sockets.Sockets[4].Installed == null,
            "Blocked silencer install leaves pistol shape and socket untouched");

        // Carry inventory allows resize when held in hand.
        Check(shop.Counter.Export(pistol) && run.Player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.LeftHand, pistol),
            "move pistol from counter grid to player hand");
        Check(sockets.Sockets[4].TryInstall(silencer) && pistol.Shape.Grid.Width > baseWidth,
            "Player hand allows attachment footprint expansion");
        // Removing silencer shrinks it back to original width.
        Check(sockets.Sockets[4].TryRemove(out var removed) && ReferenceEquals(removed, silencer) && pistol.Shape.Grid.Width == baseWidth,
            "Removing silencer shrinks pistol back to original width");
        removed.Destroy();

        // EquipmentFrame in locked crate cannot be silently replaced via drop.
        var frame = factory.Create(Id("item/handmade_pistol_frame"));
        var barrel = factory.Create(Id("item/gun_part"));
        var crate = factory.Create(Id("item/service_box"));
        Check(crate.Storage.TryPutItem(frame, 0) == false, "Locked crate Storage refuses direct frame insert");
        // Put frame in player hand and verify EquipmentFrame.TryDrop replaces in-hand via ItemPlacement.
        Check(run.Player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.RightHand, frame) &&
              frame.Get<IItemDropTarget>().OnDropItem.Invoke(barrel, ItemDropPhase.Use) == ItemDropResult.Accept &&
              run.Player.Get<PlayerCarryInventory>()[CarrySlot.RightHand].Definition.Id.Equals(Id("item/handmade_pistol")),
            "EquipmentFrame replaces itself cleanly while held in PlayerCarryInventory");
    }

    private static void CheckScavengingOwnership(ContentRegistration content, ResilienceMod mod)
    {
        using var player = Player.CreateNew(content);
        using var shop = new ShopSession(player, content.ItemFactory, content.Shop);
        player.Get<ProbablyOverhaul.Story.StoryFlags>().Set("tutorial.afterhoursIntroduced", true);
        var bag = shop.ItemFactory.Create(Id("item/fanny_pack"));
        var packed = shop.ItemFactory.Create(ResilienceMod.ModSmallBattery);
        var left = shop.ItemFactory.Create(ResilienceMod.ModSmallBattery);
        var right = shop.ItemFactory.Create(ResilienceMod.ModSmallBattery);
        var abandoned = shop.ItemFactory.Create(ResilienceMod.ModSmallBattery);
        Check(shop.Player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.Backpack, bag) &&
              shop.Get<ShopTravel>().TryTravelTo(Id("outside_destination/dumping_ground"), bag), "enter scavenging with a bag");
        Check(bag.Storage.TryPutItem(packed, 0) && shop.Player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.LeftHand, left) &&
              shop.Get<ShopTravel>().DropOnOutingGround(right) && shop.Get<ShopTravel>().DropOnOutingGround(abandoned),
            "put unowned finds in both hands, the bag and on the ground");
        var brought = new[] { bag, packed, left, right };
        Check(!shop.Get<ShopTravel>().TryReturnFromOutside() && brought.All(item => item.OwnerId == null),
            "carrying a find and declining to abandon the ground do not confer title");
        bool titledAtReturn = false;
        shop.Get<ShopTravel>().DestinationChanged += () => titledAtReturn = brought.All(item => shop.Player.OwnerId.Equals(item.OwnerId));
        try
        {
            var rejection = new InvalidOperationException("Destination cancelled departure.");
            mod.BeforeScavengingReturn = _ => throw rejection;
            try { shop.Get<ShopTravel>().TryReturnFromOutside(true); throw new Exception("Destination refusal was ignored."); }
            catch (InvalidOperationException ex) when (ex == rejection) { }
            Check(shop.Get<ShopTravel>().IsOutside && brought.All(item => item.OwnerId == null), "a rejected departure is not a handoff");
            mod.BeforeScavengingReturn = s => Check(s.Get<ShopTravel>().OutingGround.Export(right) && s.Player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.RightHand, right),
                "a destination callback can hand the player a final find");
            Check(shop.Get<ShopTravel>().TryReturnFromOutside(true) && titledAtReturn && abandoned.OwnerId == null,
                "successful departure grants only the final carried items, including nested contents");
        }
        finally { mod.BeforeScavengingReturn = null; }
    }

    private static void CheckInterruptedReturn(ContentRegistration content, ItemRuntimeContext runtime)
    {
        using var player = Player.CreateNew(content);
        using var shop = new ShopSession(player, content.ItemFactory, content.Shop);
        shop.Mount(runtime);
        player.Get<ProbablyOverhaul.Story.StoryFlags>().Set("tutorial.afterhoursIntroduced", true);
        var right = content.ItemFactory.Create(ResilienceMod.ModSmallBattery);
        var left = content.ItemFactory.Create(ResilienceMod.ModSmallBattery);
        Check(shop.Get<ShopTravel>().TryTravelTo(Id("outside_destination/dumping_ground")) &&
            player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.RightHand, right) && player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.LeftHand, left),
            "both hands hold finds before unloading");
        var failure = new ApplicationException("Return placement interrupted.");
        void Interrupt()
        {
            if (!shop.Counter.Contains(right)) return;
            shop.Counter.LayoutChanged -= Interrupt;
            throw failure;
        }
        shop.Counter.LayoutChanged += Interrupt;
        try { shop.Get<ShopTravel>().TryReturnFromOutside(); throw new Exception("Placement failure was suppressed."); }
        catch (Exception ex) when (ex == failure || ex is AggregateException aggregate && aggregate.Flatten().InnerExceptions.Contains(failure)) { }
        finally { shop.Counter.LayoutChanged -= Interrupt; }
        Check(!shop.Get<ShopTravel>().IsOutside && player.OwnerId.Equals(right.OwnerId) && player.OwnerId.Equals(left.OwnerId) &&
            player.Get<PlayerCarryInventory>().AwaitsReturn(CarrySlot.LeftHand), "a committed return keeps title and schedules the unprocessed hand");
        shop.OnFixedUpdate(.02);
        Check(shop.Counter.Contains(right) && shop.Counter.Contains(left) && !player.Get<PlayerCarryInventory>().HasPendingReturns,
            "retry places the same returned items without another outing");
    }

    private static void CheckCratePrizeOwnership(ContentRegistration content)
    {
        var factory = content.ItemFactory;
        var owner = Id("owner/player");
        using var crate = factory.Create(content.Items.Get(Id("item/service_box")), box =>
        {
            void Put(IItemStorageAccess storage, IGameItem item)
            {
                if (!storage.TryPutItem(item, storage.FindInput(item))) throw new Exception("Test contents do not fit.");
            }
            var manifest = box.Get<ICrateManifest>();
            manifest.Stamp(Id("loot_table/loot_crate_service"), 0);
            var existing = factory.Create(ResilienceMod.ModSmallBattery);
            existing.CustomName = "pre-existing";
            Put(box.Storage, existing);
            manifest.GenerateLoot(() =>
            {
                var pack = factory.Create(Id("item/water_test_container"));
                Put(pack.Storage, factory.Create(Id("item/water_test_strip")));
                Put(box.Storage, pack);
            });
        });
        crate.TransferOwnership(owner);
        using var restored = factory.Restore(factory.Save(crate));
        var contents = restored.Components.Contents.PhysicalChildren.ToArray();
        var bag = contents.Single(i => i.Storage != null);
        var nested = bag.Components.Contents.PhysicalChildren.Single();
        Check(nested.OwnerId == null && bag.OwnerId == null, "sealed prizes stay unowned after buying and restoring their crate");
        restored.Get<ILockableStorage>().Unlock();
        Check(owner.Equals(bag.OwnerId) && owner.Equals(nested.OwnerId) &&
              contents.Single(i => i.CustomName == "pre-existing").OwnerId == null,
            "opening the restored crate grants exactly its generated prizes, including nested items");

        using var player = Player.CreateNew(content);
        using var shop = new ShopSession(player, factory, content.Shop);
        var rerolled = factory.Restore(factory.Save(crate));
        Check(shop.Counter.PlaceInFirstSpace(rerolled), "place an unscanned crate in the returning owner's shop");
        var oldContents = rerolled.Components.Contents.PhysicalChildren.ToArray();
        var original = oldContents.Single(i => i.CustomName == "pre-existing");
        var pack = oldContents.Single(i => i.Storage != null);
        var foreign = factory.Create(Id("item/water_test_strip"));
        var otherOwner = ResourceId.Parse("warehouse::owner/shop");
        foreign.TransferOwnership(otherOwner);
        Check(pack.Storage.TryPutItem(foreign, pack.Storage.FindInput(foreign)), "retain an independently titled item inside a generated pack");
        player.Get<PlayerProperties>().SetModifier(ShopPlayerProperties.Luck, new object(), 500);
        rerolled.Get<ILockableStorage>().Unlock();
        var openContents = rerolled.Components.Contents.PhysicalChildren.ToArray();
        Check(openContents.Contains(original) && original.OwnerId == null && openContents.Contains(pack) &&
            pack.Components.Contents.PhysicalChildren.Contains(foreign) && otherOwner.Equals(foreign.OwnerId) &&
            openContents.Any(i => !oldContents.Contains(i) && owner.Equals(i.OwnerId)),
            "a luck reroll grants fresh prizes while preserving pre-existing and foreign items in place");
    }

    private static void CheckOutingTradeOwnership(ContentRegistration content)
    {
        using var player = Player.CreateNew(content);
        using var shop = new ShopSession(player, content.ItemFactory, content.Shop);
        player.Get<ProbablyOverhaul.Story.StoryFlags>().Set("tutorial.afterhoursIntroduced", true);
        Check(shop.Get<ShopTravel>().TryTravelTo(ResilienceMod.Market), "enter the synthetic trading destination");
        var seller = shop.CurrentVisit.OwnerId;
        var item = content.ItemFactory.Create(ResilienceMod.ModSmallBattery);
        item.TransferOwnership(seller);
        Check(shop.CurrentVisit.Get<ICustomerStock>().TryOffer(item, queueWhenFull: false), "offer a titled external merchant item");
        var origin = shop.FrontCounter.Position(item).OriginIndex;
        Check(shop.TryMove(ShopArea.FrontCounter, origin % shop.FrontCounter.Width, origin / shop.FrontCounter.Width,
                ShopArea.Counter, 0, 0) && shop.Get<ShopCounterTrade>().TryQuoteTrade(item, out var direction, out long price) &&
              !shop.Get<ShopCounterTrade>().TryTradeAt(item, direction, price + 1) && seller.Equals(item.OwnerId),
            "moving, quoting and rejecting a stale quote preserve the seller's title");
        Check(shop.Get<ShopCounterTrade>().TryTrade(item) && player.OwnerId.Equals(item.OwnerId), "a purchase conveys title before leaving the market");
        Check(shop.Get<ShopCounterTrade>().TryTrade(item) && seller.Equals(item.OwnerId), "selling back conveys title to that merchant immediately");
        var loose = content.ItemFactory.Create(ResilienceMod.ModSmallBattery);
        Check(player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.LeftHand, loose) && shop.Get<ShopTravel>().TryReturnFromOutside(true) && loose.OwnerId == null,
            "ordinary market departure carries an untitled item without applying the scavenging rule");
    }

    private static void CheckCommissaryOwnership(ContentRegistration content)
    {
        using var player = Player.CreateNew(content);
        using var shop = new ShopSession(player, content.ItemFactory, content.Shop);
        var flags = player.Get<ProbablyOverhaul.Story.StoryFlags>();
        flags.Set("tutorial.afterhoursIntroduced", true);
        flags.Set(ProbablyOverhaul.Story.Content.ShopStoryContent.StampsIntroduced, true);
        player.Get<PlayerProperties>().Set(ShopPlayerProperties.CommissaryAccess, true);
        var store = shop.Get<CommissaryInventory>();
        store.RestockProvisions(true);
        var product = content.Shop.Results.Get(BuiltInFlows.CommissaryProducts).Values.First(p => store.CommissaryQuantity(p) > 0);
        player.Get<PlayerProperties>().Set(CommissaryStock.Credit, product.Price);
        Check(shop.Get<ShopTravel>().TryTravelTo(OutingEvents.Commissary), "visit the commissary");
        bool ownedAtDebit = false;
        var listenerError = new ApplicationException("Debit observer failed.");
        void ObserveDebit(int oldBalance, int newBalance)
        {
            ownedAtDebit = shop.Get<ShopTravel>().OutingGround.Placed.Any(p => p.Item.Definition == product.Item && player.OwnerId.Equals(p.Item.OwnerId));
            throw listenerError;
        }
        var credit = player.Get<PlayerProperties>().GetProperty(CommissaryStock.Credit);
        credit.Changed += ObserveDebit;
        try { store.TryBuyProvision(product); throw new Exception("Debit observer failure was suppressed."); }
        catch (ApplicationException ex) when (ex == listenerError) { }
        finally { credit.Changed -= ObserveDebit; }
        var paid = shop.Get<ShopTravel>().OutingGround.Placed.Single(p => p.Item.Definition == product.Item).Item;
        Check(ownedAtDebit && player.OwnerId.Equals(paid.OwnerId) && !store.TryBuyProvision(product),
            "a paid provision belongs to the player on the outing ground, before returning");
    }

    private static void CheckCratesAndLocks(ContentRegistration content, ItemRuntimeContext runtime)
    {
        using var run = NewRun(content);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);

        // Verify all 5 loot tables populate crates, lock them, support Luck reroll, and freeze when scanned.
        foreach (string table in new[] { "evidence", "medical", "security", "service", "engineering" })
        {
            var crate = shop.Catalog.Results.Get(ShopLoot.Tables)[Id("loot_table/loot_crate_" + table)].Roll(CrateLoot.Context(shop));
            Check(crate != null && crate.Storage is ILockableStorage { IsLocked: true } &&
                  crate.Components.Contents.PhysicalChildren.Any(),
                $"Crate table {table} spawns locked with physical loot contents");
            Check(crate.Storage.NextExport() < 0 && crate.Storage.GetSlot(0)?.Item == null,
                $"Crate table {table} hides Storage cells while locked");
            crate.Destroy();
        }

        // First-open Luck reroll vs scanned freeze + wrong keycard non-consumption.
        var serviceCrate = shop.Catalog.Results.Get(ShopLoot.Tables)[Id("loot_table/loot_crate_service")].Roll(CrateLoot.Context(shop));
        Check(shop.Counter.Place(serviceCrate, 0, 0), "place service crate on counter");
        var wrongCard = factoryCard(content, "sec_keycard");
        var rightCard = factoryCard2(content, ResilienceMod.CustomKeycard);
        Check(shop.Counter.Place(wrongCard, 7, 0) && shop.Counter.Place(rightCard, 10, 0), "place keycards on counter");
        Check(serviceCrate.Get<IItemDropTarget>().OnDropItem.Invoke(wrongCard, ItemDropPhase.Use) == ItemDropResult.Reject &&
              wrongCard.Lifecycle == ItemLifecycle.Alive && ((ILockableStorage)serviceCrate.Storage).IsLocked,
            "Wrong keycard rejects without consuming card or unlocking crate");

        // Test scan freeze on a second crate.
        var frozenCrate = shop.Catalog.Results.Get(ShopLoot.Tables)[Id("loot_table/loot_crate_service")].Roll(CrateLoot.Context(shop));
        Check(shop.Counter.Place(frozenCrate, 12, 0), "place frozen service crate on counter");
        Check(shop.Get<ShopOrderBoard>().TryIssueOrder(ResilienceMod.CrateOrder), "issue order accepting the crate itself");
        var crateOrder = shop.Get<ShopOrderBoard>().Orders.Single(order => order.Definition.Id.Equals(ResilienceMod.CrateOrder));
        Check(!shop.Get<ShopOrderBoard>().CanDeliverOrder(crateOrder) && !shop.Get<ShopOrderBoard>().TryDeliverOrder(crateOrder), "sealed crate cannot itself be delivered");
        var beforeIds = frozenCrate.Components.Contents.PhysicalChildren.Select(i => i.InstanceId).ToArray();
        frozenCrate.TransferOwnership(shop.Player.OwnerId);
        Check(frozenCrate.Components.Contents.PhysicalChildren.All(i => i.OwnerId == null),
            "transferring a sealed crate does not transfer its contents");
        frozenCrate.Get<ICrateManifest>().MarkScanned();
        run.Player.Get<PlayerProperties>().SetModifier(ShopPlayerProperties.Luck, new object(), 500);
        var cmdCard = factoryCard(content, "cmd_keycard");
        Check(shop.Counter.Place(cmdCard, 7, 2), "place command keycard on counter");
        Check(frozenCrate.Get<IItemDropTarget>().OnDropItem.Invoke(cmdCard, ItemDropPhase.Use) == ItemDropResult.Accept &&
              cmdCard.Lifecycle == ItemLifecycle.Destroyed && !((ILockableStorage)frozenCrate.Storage).IsLocked,
            "Command keycard unlocks and is consumed");
        var afterIds = frozenCrate.Components.Contents.PhysicalChildren.Select(i => i.InstanceId).ToArray();
        Check(frozenCrate.Components.Contents.PhysicalChildren.All(i => shop.Player.OwnerId.Equals(i.OwnerId)),
            "opening grants the previously scanned loot to the crate owner");
        Check(beforeIds.SequenceEqual(afterIds), "Scanned crate freezes contents even when player Luck rises before unlock");
        Check(shop.Get<ShopOrderBoard>().CanDeliverOrder(crateOrder) && shop.Get<ShopOrderBoard>().TryDeliverOrder(crateOrder) &&
              frozenCrate.Lifecycle == ItemLifecycle.Destroyed && serviceCrate.Lifecycle == ItemLifecycle.Alive,
            "delivery uses the opened crate and preserves the sealed one");

        static IGameItem factoryCard(ContentRegistration c, string id) => c.ItemFactory.Create(Id("item/" + id));
        static IGameItem factoryCard2(ContentRegistration c, ResourceId id) => c.ItemFactory.Create(id);
    }

    private static void CheckEconomyAndFactionExtremes(ContentRegistration content, ItemRuntimeContext runtime)
    {
        using var run = NewRun(content, "apprentice", "hard", skipIntro: true, "diplomatic", "minimalist");
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);

        // Hard difficulty starts smaller + minimalist shrinks storage further (never negative/zero width).
        Check(shop.Storage.Width >= 1 && shop.Storage.Width < 24, "Minimalist perk shrinks storage safely");

        // Shop improvements & showcase expand preserve coordinates.
        run.Player.Get<IPlayerWallet>().Add(50_000);
        var display = shop.GetGrid(ShopArea.DisplayCase);
        var sign = content.ItemFactory.Create(Id("item/sign_water"));
        Check(shop.Counter.Place(sign, 0, 0) && shop.TryMove(ShopArea.Counter, 0, 0, ShopArea.DisplayCase, 1, 1),
            "place sign in display case before upgrade");
        Check(shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(Id("network_upgrade/showcase_i")) &&
              shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(Id("network_upgrade/showcase_ii")) &&
              ReferenceEquals(display.GetItem(1, 1), sign),
            "Showcase upgrades expand grid while preserving placed item coordinates");
        var account = shop.Get<NetworkAccount>();
        var advanced = new[] { "endorsement1","endorsement2","endorsement3","hypertech_smuggler" }
            .Select(name => content.Results.Get(BuiltInFlows.NetworkUpgrades)[Id("network_upgrade/"+name)]).ToArray();
        Check(advanced.All(upgrade => !upgrade.IsVisible.Value(shop) && !account.TryPurchaseNetworkUpgrade(upgrade.Id)),
            "renting hides all advanced offers and prevents direct purchase");
        var lease = shop.GetLease();
        long price = shop.Get<ShopTenancy>().PropertyPrice;
        run.Player.Get<IPlayerWallet>().Add(price);
        Check(lease.TakeMortgage(run.Player,shop.Day,price,.25m,0,2) && lease.TryPay(run.Player,lease.DueDay) &&
            advanced.All(upgrade => !upgrade.IsVisible.Value(shop)), "advanced offers stay hidden during the mortgage");
        Check(lease.TryPay(run.Player,lease.DueDay) && advanced.All(upgrade => upgrade.IsVisible.Value(shop)),
            "paying the final installment reveals the advanced offers");
        Check(shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(Id("network_upgrade/renovation1")) &&
              shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(Id("network_upgrade/renovation2")) &&
              shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(Id("network_upgrade/renovation3")) &&
              shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(Id("network_upgrade/endorsement3")) == false &&
              shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(Id("network_upgrade/endorsement1")) &&
              shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(Id("network_upgrade/endorsement2")) &&
              shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(Id("network_upgrade/endorsement3")),
            "Upgrade prerequisites enforced and renovations stack");

        // FactionRanks: UL_PETITION hysteresis across -60 threshold + budget saturation at long.MaxValue / 2.
        var upper = run.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Upper);
        var sec = run.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Security);
        upper.ChangeRaw(-70);
        sec.Change(-10); // hard loss (1.25x?) + UL_PETITION (2x)
        double afterPetitionDrop = sec.Amount;
        upper.ChangeRaw(30); // recover above -60 -> UL_PETITION detaches
        sec.Change(-10);
        double afterRecoveryDrop = sec.Amount - afterPetitionDrop;
        Check(Math.Abs(afterPetitionDrop) > Math.Abs(afterRecoveryDrop),
            "UL_PETITION attaches below -60 and detaches when Upper reputation recovers");

        upper.ChangeRaw(200); // clamped to 100 -> UL_TOP_REVIEW
        sec.ChangeRaw(200);   // clamped to 100 -> SEC_RELIABLE_VENDOR
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        var whale = new ShopVisit(ResilienceMod.WhaleCustomer);
        shop.Get<ShopVisitQueue>().Enqueue(whale, next: true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.Get<ShopCounterTrade>().CustomerBudget == long.MaxValue,
            "Extreme customer budget with stacked rank/endorsement/attractiveness bonuses saturates to long.MaxValue");

        // Extreme negative penalty clamps bid to 0, extreme positive multiplier saturates without OverflowException.
        var item = content.ItemFactory.Create(Id("item/bandage_item"));
        Check(shop.Counter.PlaceInFirstSpace(item), "place item on counter");
        run.Player.Get<PlayerProperties>().SetModifier(ShopPlayerProperties.TradePenaltyPercent, new object(), 50_000);
        Check(shop.Get<ShopCounterTrade>().TryQuoteTrade(item, out _, out long crushedPrice) && crushedPrice == 0,
            "Extreme TradePenaltyPercent clamps customer bid cleanly to 0");
        run.Player.Get<PlayerProperties>().SetModifier(ShopPlayerProperties.SaleMultiplier, new object(), 1_000_000_000m);
        run.Player.Get<PlayerProperties>().SetModifier(ShopPlayerProperties.TradePenaltyPercent, new object(), 0);
        Check(shop.Get<ShopCounterTrade>().TryQuoteTrade(item, out _, out long cappedPrice) && cappedPrice >= 0,
            "Extreme SaleMultiplier avoids OverflowException");

        // A distrustful supplier withholds restricted stock before the player can purchase it.
        shop.TryDismissCustomer();
        var lower = run.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Lower);
        lower.ChangeRaw(-60);
        var llBuyer = new ShopVisit(Id("customer/lower_level_flexi_buyer"));
        shop.Get<ShopVisitQueue>().Enqueue(llBuyer, next: true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext(), "welcome lower level buyer");
        using var illegal = content.ItemFactory.Create(Id("item/sec_box"));
        Check(!shop.CurrentVisit.Get<ICustomerStock>().TryOffer(illegal, queueWhenFull: false) && !VisitTradeStock.Contains(shop.CurrentVisit, illegal) &&
            !shop.FrontCounter.Contains(illegal) && !shop.Get<ShopCounterTrade>().TryQuoteTrade(illegal, out _, out _),
            "A distrustful Lower supplier keeps its contraband off the counter");
    }

    private sealed class OnlyTake : IShopSeizureRules
    {
        private readonly IGameItem collectible;
        internal OnlyTake(IGameItem collectible) => this.collectible = collectible;
        public SeizureDisposition Classify(IGameItem item) =>
            item == collectible ? SeizureDisposition.Take : SeizureDisposition.SearchContents;
    }

    private static void CheckCollateralAndMarketTips(ContentRegistration content, ItemRuntimeContext runtime)
    {
        using var run = NewRun(content, "chemist");
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        var insurance = shop.Catalog.Results.Get(BuiltInFlows.NightServices).Single(s => s.Id.Equals(Id("store_service/insurance")));
        shop.Get<ShopServiceAccess>().IntroduceService(insurance.Id);
        Check(!insurance.Available.Value(shop), "Cartel protection precludes buying a second insurance policy");

        var factory = content.ItemFactory;
        IGameItem Valuable()
        {
            var item = factory.Create(Id("item/bandage_item"));
            ((IItemValueOverride)item).CustomUnitValue = 10_000_000;
            return item;
        }
        var sealedGoods = Valuable();
        var crate = factory.Create(content.Items.Get(Id("item/eng_box")), box =>
            Check(box.Storage.TryPutItem(sealedGoods, 0), "Seal the collateral inside a crate"));
        var hidden = Valuable();
        var bay = factory.Create(Id("item/smuggler_bay_mini"));
        Check(bay.Storage.TryPutItem(hidden, 0), "Put the collateral inside the smuggler bay");
        var module = factory.Create(Id("item/system_module_performance"));
        module.Get<IModuleFastening>().Stuck = true;
        ((IItemValueOverride)module).CustomUnitValue = 10_000_000;
        shop.RestoreItems(new[] { crate, bay, module });
        Check(shop.Get<ShopNightServices>().Collateral(1_000_000) == null, "Hidden, locked and jammed goods cannot cover the installment");

        var loose = Valuable();
        shop.RestoreItem(loose);
        using (shop.Override<IShopSeizureRules>(new OnlyTake(sealedGoods)))
            Check(shop.Get<ShopNightServices>().Collateral(1_000_000) == null, "A custom seizure policy still respects the crate lock");
        using (shop.Override<IShopSeizureRules>(new OnlyTake(loose)))
            Check(shop.Get<ShopNightServices>().Collateral(1_000_000)?.Single() == loose, "The shop uses the replacement seizure policy");

        var carry = run.Player.Get<PlayerCarryInventory>();
        var held = Valuable();
        Check(carry.TryEquip(CarrySlot.LeftHand, held), "Equip the outstanding return");
        carry.SetAwaitingReturn(CarrySlot.LeftHand, true);
        bool notified = false;
        void OnRemoved() => notified = carry[CarrySlot.LeftHand] == null && !carry.HasPendingReturns;
        carry.Changed += OnRemoved;
        held.Destroy();
        carry.Changed -= OnRemoved;
        Check(notified && !carry.AwaitsReturn(CarrySlot.LeftHand), "Destruction clears the return marker before notifying observers");

        using var slip = factory.Create(Id("item/slip"));
        slip.Get<ISlipText>().Body = "Receipt";
        var ordinary = factory.Save(slip);
        var title = content.Texts.ForSource("resilience").Bind(new ResourceId("resilience","market_event","arrival"),"name","Arrival");
        var tip = slip.Get<IMarketTipSlip>();
        tip.Issue(title, 1, 3);
        using var copy = factory.Restore(factory.Save(slip));
        Check(copy.Get<IMarketTipSlip>().DaysUntilStart == 1 && copy.Get<IMarketTipSlip>().Duration == 3 &&
            copy.Get<IMarketTipSlip>().EventTitle.FullKey == title.FullKey, "A dated tip restores the external event reference");
        factory.ApplyData(slip, ordinary);
        slip.Get<ILateNightProcessor>().ProcessLateNight();
        Check(tip.EventTitle == null && slip.Get<ISlipText>().Body == "Receipt" && slip.Lifecycle == ItemLifecycle.Alive,
            "Returning to an ordinary receipt clears the optional tip and its expiration");
    }

    private sealed class RejectingTransferHolder : ISlotStorageOwner, IItemSlotTransfer
    {
        internal readonly SlotStorage Slots;
        internal bool AllowSecond = true;
        internal int Puts, Exports;
        private readonly HashSet<ResourceId> denied = new();
        internal RejectingTransferHolder(params ResourceId[] deny)
        {
            foreach (var id in deny) denied.Add(id);
            Slots = new SlotStorage(new[] { new BasicSlot() }, this);
            Slots.Start();
        }
        public ISlotBase GetSlot(int index) => Slots.GetSlot(index);
        public bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null)
        {
            Puts++;
            if (denied.Contains(item.Definition.Id)) return false;
            if (!AllowSecond && Puts > 1) return false;
            return Slots.TryPutSingle(item, index);
        }
        public bool TryExportItem(int index, out IGameItem item, string side = null)
        {
            Exports++;
            return Slots.TryExport(index, out item);
        }
    }

    private static void CheckBatch5Remediations(ContentRegistration content, ItemRuntimeContext runtime)
    {
        // 1. WaterTestStrip + ItemReference cross-inventory save/restore + Match/Confront.
        var water = content.Chemicals.Get(Id("chemical/water"));
        var contaminant = content.Chemicals.Get(Id("chemical/chemical_contaminant"));
        using (var run = NewRun(content, "apprentice", "normal", skipIntro: true))
        {
            run.Mount(runtime);
            var shop = run.Shop;
            shop.Mount(runtime);
            var playerBottle = content.ItemFactory.Create(Id("item/bottled_water"));
            var mix = playerBottle.Get<ILiquidContainer>();
            var dirty = new GameLiquid(mix.Contents.Catalog);
            dirty.SetAmount(water, 350_000);
            dirty.SetAmount(contaminant, 400_000); // ~46.67% gutterflow, advertised label is basewater (9850)
            mix.SetContents(dirty);
            var playerStrip = content.ItemFactory.Create(Id("item/water_test_strip"));
            var strip = playerStrip.Get<IWaterTestStrip>();
            var playerLabel = playerBottle.Get<IWaterQualityLabel>();
            int initialDeclared = playerLabel.DisplayPurity;

            Check(shop.Storage.PlaceInFirstSpace(playerStrip) && shop.Counter.Place(playerBottle, 0, 0), "place strip and bottle across inventories");
            int stripX = shop.Storage.Position(playerStrip).OriginIndex % shop.Storage.Width;
            int stripY = shop.Storage.Position(playerStrip).OriginIndex / shop.Storage.Width;
            Check(strip.TryUseOn(playerBottle) && !playerLabel.Exposed && playerLabel.DisplayPurity == initialDeclared &&
                playerLabel.StripTested && strip.TestedContainer == playerBottle,
                "WaterTestStrip sampling records reading without prematurely relabeling bottle");
            Check(strip.CanMatch(shop) && !strip.CanConfront(shop), "player bottle enables Match, not Confront");

            // External mod ItemReference holder in Player.Get<PlayerCarryInventory>() linking an item on Shop.FrontCounter.
            var modHolder = content.ItemFactory.Create(ResilienceMod.RefHolderItem);
            var modTarget = content.ItemFactory.Create(Id("item/bandage_item"));
            Check(run.Player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.LeftHand, modHolder) && shop.FrontCounter.PlaceInFirstSpace(modTarget),
                "equip external mod ItemReference holder in LeftHand");
            int modTargetX = shop.FrontCounter.Position(modTarget).OriginIndex % shop.FrontCounter.Width;
            int modTargetY = shop.FrontCounter.Position(modTarget).OriginIndex / shop.FrontCounter.Width;
            modHolder.Get<ResilienceMod.IModRefLink>().Link(modTarget);

            // Unknown player component section preservation across save -> restore -> save.
            run.Player.Get<ResilienceMod.IModPlayerState>().Counter = 42;
            var snap = run.SaveData();
            ((JObject)snap["player"]["components"])["unloaded_mod::component/extra"] = new JObject { ["note"] = "keep-me" };

            using (var restored = GameRun.Restore(JObject.Parse(snap.ToString()), content))
            {
                restored.Mount(runtime);
                var rShop = restored.Shop;
                rShop.Mount(runtime);
                var rState = (ResilienceMod.ModPlayerState)restored.Player.Get<ResilienceMod.IModPlayerState>();
                Check(rState.Counter == 42 && rState.Restores >= 1,
                    "OnPlayerCreated attaches mod IHostStateComponent before ReadComponentState during GameRun.Restore");
                var reSaved = restored.SaveData();
                Check((string)reSaved["player"]["components"]["unloaded_mod::component/extra"]?["note"] == "keep-me",
                    "StatefulComponentHost preserves unknown component state sections across save round-trip");

                var rStripItem = rShop.Storage.GetItem(stripX, stripY);
                var rBottle = rShop.Counter.GetItem(0, 0);
                var rStrip = rStripItem.Get<IWaterTestStrip>();
                Check(ReferenceEquals(rStrip.TestedContainer, rBottle),
                    "WaterTestStrip ItemReference survives cross-inventory save/restore (Storage <-> Counter)");
                Check(rStrip.Match(rShop) && rBottle.Get<IWaterQualityLabel>().Exposed && !rStrip.CanMatch(rShop),
                    "WaterTestStrip.Match relabels owned bottle on click");

                // External mod ItemReference (LeftHand <-> FrontCounter)
                var rModHolder = restored.Player.Get<PlayerCarryInventory>()[CarrySlot.LeftHand];
                var rModTarget = rShop.FrontCounter.GetItem(modTargetX, modTargetY);
                Check(ReferenceEquals(rModHolder.Get<ResilienceMod.IModRefLink>().Linked, rModTarget),
                    "External mod ItemReference survives across Carry <-> FrontCounter");

                // Standalone export of strip drops target reference while retaining purity reading.
                var standalone = content.ItemFactory.Restore(content.ItemFactory.Save(rStripItem));
                Check(standalone.Get<IWaterTestStrip>().PurityBasisPoints == rStrip.PurityBasisPoints &&
                    standalone.Get<IWaterTestStrip>().TestedContainer == null,
                    "Standalone item save omits cross-item reference while preserving reading");
                standalone.Destroy();

                // Customer bottle confrontation via WaterTestStrip.
                rShop.Get<ShopStorefront>().SetShutterOpen(true);
                var waterBuyer = new ShopVisit(Id("customer/generic_water_buyer"));
                rShop.Get<ShopVisitQueue>().Enqueue(waterBuyer, next: true);
                Check(rShop.Get<ShopVisitQueue>().TryCallNext(), "welcome water customer");
                while (rShop.Get<DialogueSession>().IsActive) rShop.Get<DialogueSession>().Advance();
                var guestBottle = content.ItemFactory.Create(Id("item/bottled_water"));
                guestBottle.Get<ILiquidContainer>().SetContents(dirty);
                var guestStrip = content.ItemFactory.Create(Id("item/water_test_strip"));
                Check(rShop.Storage.PlaceInFirstSpace(guestStrip) && rShop.CurrentVisit.Get<ICustomerStock>().TryOffer(guestBottle, queueWhenFull: false),
                    "offer customer bottle");
                Check(guestStrip.Get<IWaterTestStrip>().TryInspect(guestBottle) &&
                    !guestBottle.Get<IWaterQualityLabel>().Exposed &&
                    guestStrip.Get<IWaterTestStrip>().CanConfront(rShop) &&
                    !guestStrip.Get<IWaterTestStrip>().CanMatch(rShop),
                    "Customer mismatched bottle activates Confront on strip without premature exposure");
                Check(guestStrip.Get<IWaterTestStrip>().Confront(rShop) &&
                    guestBottle.Get<IWaterQualityLabel>().Exposed &&
                    rShop.Get<DialogueSession>().IsActive,
                    "WaterTestStrip.Confront exposes label and opens confrontation dialogue");
            }
        }

        // 2. Dossier accepts sign_* and marking_pen (plus toolbox_item still intact).
        using (var run = NewRun(content, "apprentice", "normal", skipIntro: true))
        {
            run.Mount(runtime);
            var shop = run.Shop;
            shop.Mount(runtime);
            var signWater = content.ItemFactory.Create(Id("item/sign_water"));
            var pen = content.ItemFactory.Create(Id("item/marking_pen"));
            Check(shop.Accepts(signWater, ShopArea.Dossier) && shop.GetGrid(ShopArea.Dossier).PlaceInFirstSpace(signWater),
                "Dossier accepts shop sign");
            Check(shop.Accepts(pen, ShopArea.Dossier) && pen.Categories.Contains(content.Categories.Get(Id("category/toolbox_item"))) &&
                shop.GetGrid(ShopArea.Dossier).PlaceInFirstSpace(pen),
                "Dossier accepts marking_pen while retaining toolbox_item");
        }

        // An ordinary visit can offer reportable stock without a scripted arrest conversation.
        using (var tutorial = NewRun(content, "apprentice", "normal", skipIntro: true))
        {
            tutorial.Mount(runtime);
            var shop = tutorial.Shop;
            shop.Mount(runtime);
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            var fugitive = new ShopVisit(Id("customer/lower_level_flexi_buyer"));
            fugitive.Data["carryContraband"] = true;
            shop.Get<ShopVisitQueue>().Enqueue(fugitive, next: true);
            Check(shop.Get<ShopVisitQueue>().TryCallNext(), "welcome ordinary fugitive customer");
            while (shop.Get<DialogueSession>().IsActive) shop.Get<DialogueSession>().Advance();
            var contraband = content.ItemFactory.Create(Id("item/dream_dust"));
            Check(shop.CurrentVisit.Get<ICustomerStock>().TryOffer(contraband, queueWhenFull: false), "offer contraband for arrest trigger");
            Check(fugitive.TryGet<IArrestConversation>(out _) && shop.Get<CounterSecuritySession>().TryAct(tutorial.Player, fugitive, CounterAction.Report) && shop.Get<DialogueSession>().IsActive,
                "Ordinary customer uses the explicitly installed arrest conversation");
        }

        // 4. Core: ShapeGrid.Mirrored(), TryShrinkFootprint(), and ReplaceThroughHolder rollback via Holder.
        var lShape = new ShapeGrid(2, 2, new byte[] { 1, 0, 1, 1 });
        var mirrored = lShape.Mirrored();
        Check(mirrored.Contains(1, 0, 0) && !mirrored.Contains(0, 0, 0), "Public ShapeGrid.Mirrored() flips asymmetric grid");
        var holder = new RejectingTransferHolder(Id("item/bandage_item"));
        var initialItem = content.ItemFactory.Create(Id("item/bandage_item"));
        var rejectedNext = content.ItemFactory.Create(Id("item/bandage_item"));
        Check(holder.Slots.TryPutSingle(initialItem, 0), "place initial item into custom transfer holder");
        bool threw = false;
        try { ItemPlacement.TryReplaceWith(initialItem, rejectedNext); }
        catch (InvalidOperationException) { threw = true; }
        Check(threw && !holder.Slots.ContainsItem(initialItem) && !holder.Slots.ContainsItem(rejectedNext),
            "ReplaceThroughHolder routes both put and rollback through Holder rather than bypassing to raw slots");
        initialItem.Destroy();
        rejectedNext.Destroy();
        var allowedHolder = new RejectingTransferHolder(Id("item/water_test_strip"));
        var origAllowed = content.ItemFactory.Create(Id("item/bandage_item"));
        var badReplacement = content.ItemFactory.Create(Id("item/water_test_strip"));
        Check(allowedHolder.Slots.TryPutSingle(origAllowed, 0) &&
            !ItemPlacement.TryReplaceWith(origAllowed, badReplacement) &&
            ReferenceEquals(allowedHolder.Slots.GetSlot(0).Item, origAllowed),
            "ReplaceThroughHolder restores original item via Holder when Holder rejects replacement");
        origAllowed.Destroy();
        badReplacement.Destroy();

        // 5. SlotStorage.TryShrinkFootprint (public) + LabelSelection Revision/Copy/Repeat.
        var boxGrid = new SlotGrid(0, 4, 4);
        var boxCells = new ISlotBase[16];
        for (int i = 0; i < 16; i++) boxCells[i] = new BasicSlot();
        var boxStorage = new SlotStorage(boxCells);
        boxStorage.Start();
        var wideItem = content.ItemFactory.Create(Id("item/smuggler_bay_mini")); // > 1x1
        var compactShape = ShapeGrid.SingleCell;
        if (wideItem.Shape.Grid.Width > 1 || wideItem.Shape.Grid.Height > 1)
        {
            var neighbor = content.ItemFactory.Create(Id("item/bandage_item"));
            Check(boxStorage.TryPutGrid(wideItem, boxGrid, 0, 0, 0) &&
                  boxStorage.TryShrinkFootprint(wideItem, compactShape, () => { }) &&
                  boxStorage.TryPutGrid(neighbor, boxGrid, 1, 0, 0),
                "Public SlotStorage.TryShrinkFootprint frees shrunk cells safely");
            neighbor.Destroy();
        }
        wideItem.Destroy();

        using (var labelRun = NewRun(content, "apprentice", "normal", skipIntro: true))
        {
            var sel = LabelSelection.For(labelRun.Player);
            int rev0 = sel.Revision;
            int events = 0;
            sel.Changed += _ => events++;
            var b1 = content.ItemFactory.Create(Id("item/bottled_water"));
            var b2 = content.ItemFactory.Create(Id("item/bottled_water"));
            Check(b1.Get<IWaterQualityLabel>() is IEditableItemLabel e1 && e1.TrySelect("pure_water"), "set bottle 1 label");
            sel.Remember(b1);
            var copy = sel.Copy();
            Check(sel.Revision == rev0 + 1 && events == 1 && copy.CanRepeat(b2) && copy.Repeat(b2) &&
                  b2.Get<IWaterQualityLabel>().DisplayPurity == 9990,
                "LabelSelection Remember/Revision/Changed/Copy/Repeat work coherently");
            b1.Destroy();
            b2.Destroy();
        }
    }

    private static void CheckBatch5ExternalModContracts(ContentRegistration content, ItemRuntimeContext runtime)
    {
        // 1. External FactionDefinition.Rank attaches/detaches PlayerProperties modifiers across threshold and unmount.
        using (var run = NewRun(content, "apprentice", "normal", skipIntro: true))
        {
            run.Mount(runtime);
            var standing = run.Player.Get<PlayerReputation>().ForFaction(ResilienceMod.ModFactionId);
            Check(run.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.ReviewBudgetPercent) == 0,
                "External FactionDefinition.Rank inactive below threshold");
            standing.ChangeRaw(30);
            Check(run.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.ReviewBudgetPercent) == 15,
                "External FactionDefinition.Rank attaches ShopReputationProperties modifier when threshold reached");
            standing.ChangeRaw(-10);
            Check(run.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.ReviewBudgetPercent) == 0,
                "External FactionDefinition.Rank detaches modifier when standing drops below threshold");
            standing.ChangeRaw(15);
            Check(run.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.ReviewBudgetPercent) == 15,
                "External FactionDefinition.Rank re-attaches above threshold");
            run.Unmount();
            Check(run.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.ReviewBudgetPercent) == 0,
                "Unmounting player detaches external FactionDefinition.Rank modifiers");
        }

        // 2. External IGroupedPlantGene enforces shared PlantGeneGroups conflict in Plant DNA Manipulator.
        using (var run = NewRun(content, "apprentice", "normal", skipIntro: true))
        {
            run.Mount(runtime);
            var manipulator = content.ItemFactory.Create(Id("item/plant_dna_manipulator"));
            var disk = content.ItemFactory.Create(Id("item/plant_dna_disk"));
            var conflictingSeed = content.ItemFactory.Create(Id("item/nutrifruit_seed")); // innate fast_grower (Growth)
            var compatibleSeed = content.ItemFactory.Create(Id("item/dream_cap_seed"));  // no Growth gene
            var access = manipulator.Get<IWorkstationAccess>();
            Check(disk.Get<IPlantDnaDisk>().TryWrite(ResilienceMod.ModGrowthGene, 1, 1), "write external IGroupedPlantGene to plant DNA disk");
            Check(access.CanPutItem(conflictingSeed, DnaManipulator.Seed) && access.TryPutItem(conflictingSeed, DnaManipulator.Seed),
                "place nutrifruit seed in DNA manipulator");
            Check(!access.CanPutItem(disk, DnaManipulator.TraitDisk),
                "External IGroupedPlantGene in PlantGeneGroups.Growth rejected against seed with vanilla fast_grower");
            Check(access.TryExportItem(DnaManipulator.Seed, out _), "remove conflicting seed");
            Check(access.TryPutItem(compatibleSeed, DnaManipulator.Seed) && access.CanPutItem(disk, DnaManipulator.TraitDisk),
                "External IGroupedPlantGene in PlantGeneGroups.Growth accepted against seed without Growth conflict");
            manipulator.Destroy();
            disk.Destroy();
            conflictingSeed.Destroy();
            compatibleSeed.Destroy();
        }

        // 3. External firearm IEquipmentMounts + external wound_dressing + category-based storage_bay_chem.
        var modGun = content.ItemFactory.Create(ResilienceMod.ModGunItem);
        var silencer = content.ItemFactory.Create(Id("item/silencer"));
        var mag10 = content.ItemFactory.Create(Id("item/mag_10mm"));
        var expanded = silencer.Get<IEquipmentFootprint>().Apply(modGun, silencer, modGun.Shape.Grid, out _);
        Check(silencer.Get<IEquipmentAttachment>().Fits(modGun) && expanded.Contains(2, 0, 0) &&
              !mag10.Get<IEquipmentAttachment>().Fits(modGun),
            "External IEquipmentMounts accepts vanilla silencer at custom BarrelAnchor and rejects mismatched 10mm mag");
        modGun.Destroy();
        silencer.Destroy();
        mag10.Destroy();

        using (var run = NewRun(content, "apprentice", "normal", skipIntro: true))
        {
            run.Mount(runtime);
            var shop = run.Shop;
            shop.Mount(runtime);
            var shard = content.ItemFactory.Create(Id("item/glass_shard"));
            var dressing = content.ItemFactory.Create(ResilienceMod.ModDressingItem);
            var chemBay = content.ItemFactory.Create(Id("item/storage_bay_chem"));
            var modChem = content.ItemFactory.Create(ResilienceMod.ModChemItem);
            var nonChem = content.ItemFactory.Create(Id("item/printer_plastic"));
            Check(shop.Counter.PlaceInFirstSpace(shard) &&
                  shard.Get<IItemDropTarget>().OnDropItem.Invoke(dressing, ItemDropPhase.Preview) == ItemDropResult.Accept &&
                  shard.Get<IItemDropTarget>().OnDropItem.Invoke(dressing, ItemDropPhase.Use) == ItemDropResult.Accept,
                "External wound_dressing item accepted by glass_shard drop target");
            var chemSlots = chemBay.Get<IItemStorageAccess>();
            Check(chemSlots.TryPutItem(modChem, 0) && !chemSlots.TryPutItem(nonChem, 1),
                "External chemical_equipment item accepted by storage_bay_chem while unrelated item rejected");
            chemBay.Destroy();
            nonChem.Destroy();
        }
    }

    private static void CheckElectricityBaysAndIngotContracts(ContentRegistration content, ItemRuntimeContext runtime)
    {
        static void CloseShopForDay(ShopSession s)
        {
            s.Get<ShopStorefront>().SetShutterOpen(true);
            while (!s.Get<ShopStorefront>().CanCloseShutter)
            {
                if (s.CurrentVisit == null) s.Get<ShopVisitQueue>().TryCallNext();
                else if (!s.TryDismissCustomer()) s.Get<DialogueSession>().Advance();
            }
            s.Get<ShopStorefront>().SetShutterOpen(false);
        }

        // 1. Metal ingot keeps true purity without editable labeler bypass.
        var ingot = content.ItemFactory.Create(Id("item/metal_ingot"));
        var labeler = content.ItemFactory.Create(Id("item/labeler"));
        ingot.Get<IMetalMaterial>().Purity = MetalPurity.VeryLow;
        long veryLowValue = ingot.UnitValue;
        ingot.Get<IMetalMaterial>().Purity = MetalPurity.Perfect;
        Check(!ingot.TryGet<IEditableItemLabel>(out _) && !labeler.Get<IItemTargetTool>().CanUseOn(ingot) &&
              ingot.UnitValue > veryLowValue,
            "Metal ingot uses real purity for valuation and is not editable by LabelPrinter");
        ingot.Destroy();
        labeler.Destroy();

        // 2. Machine bay, disposable battery, recharger, powerblock multi-cell dedup, and ShopSession component/arrears lifecycle.
        using (var run = NewRun(content, "apprentice", "normal", skipIntro: true))
        {
            run.Mount(runtime);
            var shop = run.Shop;
            shop.Mount(runtime);
            run.Player.Get<IPlayerWallet>().Add(5_000);
            shop.Get<ResilienceMod.IModShopState>().Tag = 77;

            var extBay = content.ItemFactory.Create(Id("item/machine_bay_ext"));
            var block = content.ItemFactory.Create(Id("item/powerblock"));       // 2x2
            var recharger = content.ItemFactory.Create(Id("item/recharger"));    // 4x2
            var battery = content.ItemFactory.Create(Id("item/energy_credit"));  // 1x2, capacity 100
            var neighborCell = content.ItemFactory.Create(Id("item/energy_credit"));
            var disposable = content.ItemFactory.Create(Id("item/energy_credit_dis")); // 1000 kJ, non-rechargeable
            Check(battery.Get<IItemPower>().TrySupply(50) && neighborCell.Get<IItemPower>().TrySupply(50) &&
                  disposable.Get<IItemPower>().TrySupply(100) &&
                  disposable.UnitValue == 1 + 900 * 33 / 100,
                "Prepare batteries and verify disposable battery valuation");
            Check(!disposable.TryGet<IRechargeablePower>(out _) &&
                  !recharger.Get<IWorkstationAccess>().TryPutItem(disposable, 0) &&
                  recharger.Get<IWorkstationAccess>().TryPutItem(battery, 0),
                "Recharger accepts rechargeable cells and rejects disposable batteries");

            // Place powerblock at (0,0)-(1,1) and neighborCell at (2,0)-(2,1) inside 11x14 extBay (touches 2 orthogonal cells!).
            var bayAccess = extBay.Get<IItemStorageAccess>();
            Check(shop.Storage.PlaceInFirstSpace(extBay) && shop.Storage.PlaceInFirstSpace(recharger) &&
                  bayAccess.TryPutItem(block, 0) && bayAccess.TryPutItem(neighborCell, 2),
                "Place machine_bay_ext, powerblock, neighbor cell and recharger");

            // Converter: efficiency upgrades cap at 5, extreme bounds check, and billing/arrears suspension.
            var converterItem = content.ItemFactory.Create(Id("item/current_converter"));
            var converter = converterItem.Get<ICurrentConverter>();
            Check(shop.Counter.PlaceInFirstSpace(converterItem), "place converter in shop");
            for (int i = 0; i < 6; i++)
            {
                var elec = content.ItemFactory.Create(Id("item/common_electronic"));
                bool upgraded = converter.TryUpgradeEfficiency(elec);
                Check(i < 5 ? upgraded : !upgraded, $"converter efficiency upgrade {i + 1}");
                if (!upgraded) elec.Destroy();
            }
            Check(converter.EfficiencyUpgrades == 5 && converter.UnitRate == 1.0m, "converter max 5 upgrades yields 1.0 rate");
            var account = shop.Get<IShopElectricityAccount>();
            var market = shop.GetMarket();
            string blackout = Id("market_event/stationWideBlackout").FullId;
            market.Restore(new JObject
            {
                ["entries"] = new JArray(new JObject { ["id"] = blackout, ["start"] = shop.Day, ["end"] = shop.Day })
            }, shop.Day, shop.Catalog);
            Check(market.GridPowerInterrupted && !converter.CanSupply(1) && !converter.TrySupply(1) &&
                  account.DayUnits == 0 && account.AmountDue == 0,
                "a blackout prevents converter draw without charging the shop");

            // This billing and save/load scenario needs grid power on every subsequent day.
            market.Restore(new JObject { ["entries"] = new JArray(), ["retired"] = new JArray(blackout) }, shop.Day, shop.Catalog);
            Check(converter.CanSupply(0) && converter.TrySupply(0) && converter.MeteredUnits == 0, "zero draw records nothing");
            bool negThrew = false;
            try { converter.CanSupply(-1); } catch (ArgumentOutOfRangeException) { negThrew = true; }
            Check(negThrew, "negative draw throws ArgumentOutOfRangeException cleanly");

            Check(converter.TrySupply(20) && account.DayUnits == 20 && account.NightUnits == 0 && account.AmountDue == 20,
                "daytime converter draw bills DayUnits");

            // Close shop, explicitly defer current_converter service -> suspended that night & next day!
            CloseShopForDay(shop);
            var meterSvc = content.Shop.Results.Get(BuiltInFlows.NightServices).First(s => s.Id.Equals(Id("store_service/current_converter")));
            Check(shop.Get<ShopNightServices>().SelectNightService(meterSvc, false),
                "defer converter electricity payment at close");
            shop.EndDay(); // processes Night 1 (with OverdueCredits = 20, Recharger +3, PowerBlock +2), advances to Day 2

            Check(account.Suspended && account.OverdueCredits == 20 && account.AmountDue == 20 &&
                  !converter.CanSupply(1) && !converter.TrySupply(1) &&
                  disposable.Get<IItemPower>().TrySupply(50),
                "Unpaid electricity suspends converters across night and next day while batteries keep working");
            Check(((StoredItemPower)battery.Get<IItemPower>()).Charge == 53 &&
                  ((StoredItemPower)neighborCell.Get<IItemPower>()).Charge == 52,
                "Overnight recharger (+3) and powerblock (+2 once across 2 shared edges) charge on base power");

            // Sell/destroy original converter, save with unknown component, restore -> arrears persist!
            int convCell = shop.Counter.Position(converterItem).OriginIndex;
            Check(shop.Counter.Export(converterItem), "export original converter");
            converterItem.Destroy();
            var replacement = content.ItemFactory.Create(Id("item/current_converter"));
            Check(shop.Counter.Place(replacement, convCell % shop.Counter.Width, convCell / shop.Counter.Width),
                "place replacement converter before save");

            var snap = run.SaveData();
            ((JObject)snap["shop"]["components"])["unloaded_mod::component/shop_extra"] = new JObject { ["v"] = 99 };

            using (var restored = GameRun.Restore(JObject.Parse(snap.ToString()), content))
            {
                restored.Mount(runtime);
                var rShop = restored.Shop;
                rShop.Mount(runtime);
                var rState = (ResilienceMod.ModShopState)rShop.Get<ResilienceMod.IModShopState>();
                Check(rState.Tag == 77 && rState.Restores >= 1,
                    "OnShopCreated attaches mod IHostStateComponent before ReadComponentState on ShopSession restore");
                var reSaved = restored.SaveData();
                Check((int?)reSaved["shop"]["components"]["unloaded_mod::component/shop_extra"]?["v"] == 99,
                    "ShopSession preserves unknown component state sections across restore/save round-trip");

                var rAccount = rShop.Get<IShopElectricityAccount>();
                var rConverter = rShop.Counter.GetItem(convCell % rShop.Counter.Width, convCell / rShop.Counter.Width).Get<ICurrentConverter>();
                Check(rAccount.Suspended && rAccount.OverdueCredits == 20 && !rConverter.CanSupply(1),
                    "Selling original converter and restoring save preserves arrears suspension on replacement");

                // Pay arrears at Day 2 close (keep default selected=true) -> cleared before Night 2!
                Check(rShop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(Id("network_upgrade/commercial_power")) &&
                      rShop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(Id("network_upgrade/power_hijack")),
                    "purchase commercial_power and power_hijack upgrades");
                CloseShopForDay(rShop);
                rShop.Get<ShopNightServices>().SelectNightService(meterSvc, true);
                rShop.EndDay(); // clears OverdueCredits=0, recharger +6, powerblock +4!
                Check(!rAccount.Suspended && rAccount.OverdueCredits == 0 && rConverter.CanSupply(1) &&
                      Math.Abs(rConverter.UnitRate - 1.5m * 0.85m) < 0.0001m,
                    "Paying electricity bill lifts suspension and power_hijack lowers converter rate");

                var rRecharger = rShop.Storage.Placed.First(p => p.Item.Definition.Id.Id == "recharger").Item;
                var rExtBay = rShop.Storage.Placed.First(p => p.Item.Definition.Id.Id == "machine_bay_ext").Item;
                var rBattery = rRecharger.Get<IItemContents>().PhysicalChildren.First();
                var rNeighbor = rExtBay.Get<IItemContents>().PhysicalChildren.First(i => i.Definition.Id.Id == "energy_credit");
                Check(((StoredItemPower)rBattery.Get<IItemPower>()).Charge == 59 &&
                      ((StoredItemPower)rNeighbor.Get<IItemPower>()).Charge == 56,
                    "Commercial power doubles overnight recharger (+6) and adjacent powerblock (+4)");

                // Extreme electricity saturation: near long.MaxValue blocks overflow cleanly and defers arrears without overflow.
                Check(rAccount.TryRecord(1, long.MaxValue) && !rAccount.CanRecord(1, 1m) && !rConverter.CanSupply(1) &&
                      rAccount.AmountDue == long.MaxValue,
                    "ConverterBill saturates cleanly at long.MaxValue without overflow");
                CloseShopForDay(rShop);
                rShop.EndDay(); // Credits < long.MaxValue -> AllowArrears defers whole long.MaxValue bill cleanly
                Check(rAccount.Suspended && rAccount.OverdueCredits == long.MaxValue,
                    "NightServices handles long.MaxValue electricity arrears deferral cleanly");
            }
            disposable.Destroy();
        }
    }

    private static void CheckStockPagingRevolutionAndRecharger(ContentRegistration content, ItemRuntimeContext runtime)
    {
        // 1. Recharger tracks sparse 1x1 cell in second row (index 5) without colliding with empty row 1 cells.
        var recharger = content.ItemFactory.Create(Id("item/recharger"));
        var smallCell = content.ItemFactory.Create(ResilienceMod.ModSmallBattery);
        Check(recharger.Get<IWorkstationAccess>().TryPutItem(smallCell, 5) &&
              ReferenceEquals(recharger.Get<IItemMachine>().GetSlot(5).Item, smallCell) &&
              ReferenceEquals(recharger.Get<IRechargerDisplay>().Face.Battery(0), smallCell),
            "Recharger keeps the physical slot and fills the first faceplate position");
        recharger.Destroy();

        // 2. MerchantStockPages: cross-page picking, player FrontCounter item preservation, bounds, save/restore mid-browse.
        using (var run = NewRun(content, "apprentice", "normal", skipIntro: true))
        {
            run.Mount(runtime);
            var shop = run.Shop;
            shop.Mount(runtime);
            run.Player.Get<IPlayerWallet>().Add(50_000);
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            var playerItem = content.ItemFactory.Create(ResilienceMod.ModSmallBattery);
            Check(shop.FrontCounter.PlaceInFirstSpace(playerItem), "place player item on FrontCounter before merchant arrival");

            shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(ResilienceMod.WhaleCustomer), next: true);
            Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit.Customer.Equals(ResilienceMod.WhaleCustomer),
                "open the test merchant's visit");
            int displayCells = shop.FrontCounter.Width * shop.FrontCounter.Height;
            for (int i = 0; i <= displayCells; i++)
                if (!shop.CurrentVisit.Get<ICustomerStock>().TryOffer(ResilienceMod.ModSmallBattery, 1))
                    throw new InvalidOperationException("Could not offer the test merchant's stock.");
            Check(shop.Get<ShopCounterTrade>().MerchantStockPage == 1 && shop.Get<ShopCounterTrade>().MerchantStockPageCount >= 2 &&
                  !shop.Get<ShopCounterTrade>().TryShowMerchantStockPage(0) &&
                  !shop.Get<ShopCounterTrade>().TryShowMerchantStockPage(shop.Get<ShopCounterTrade>().MerchantStockPageCount + 1),
                "MerchantStockPages starts on page 1 with >=2 pages and rejects out-of-range pages");

            var p1Offer = shop.FrontCounter.Placed.First(p => VisitTradeStock.Contains(shop.CurrentVisit, p.Item));
            int p1X = p1Offer.MainIndex % shop.FrontCounter.Width, p1Y = p1Offer.MainIndex / shop.FrontCounter.Width;
            Check(shop.TryMove(ShopArea.FrontCounter, p1X, p1Y, ShopArea.Counter, 0, 0),
                "move page 1 item onto Counter");

            int pageCountBefore = shop.Get<ShopCounterTrade>().MerchantStockPageCount;
            Check(shop.Get<ShopCounterTrade>().TryShowMerchantStockPage(2) && shop.Get<ShopCounterTrade>().MerchantStockPage == 2 &&
                  shop.FrontCounter.Contains(playerItem) && shop.Counter.Contains(p1Offer.Item),
                "Switching to page 2 preserves player item on FrontCounter and page 1 item on Counter");

            var p2Offer = shop.FrontCounter.Placed.First(p => VisitTradeStock.Contains(shop.CurrentVisit, p.Item));
            int p2X = p2Offer.MainIndex % shop.FrontCounter.Width, p2Y = p2Offer.MainIndex / shop.FrontCounter.Width;
            Check(shop.TryMove(ShopArea.FrontCounter, p2X, p2Y, ShopArea.Counter, 1, 0) &&
                  shop.Get<ShopCounterTrade>().TryQuoteTrade(p1Offer.Item, out var dir1, out long price1) && dir1 == TradeDirection.PlayerBuys &&
                  shop.Get<ShopCounterTrade>().TryQuoteTrade(p2Offer.Item, out var dir2, out long price2) && dir2 == TradeDirection.PlayerBuys,
                "Items picked from page 1 and page 2 quote cleanly together on Counter");

            var snap = run.SaveData();
            using (var restored = GameRun.Restore(JObject.Parse(snap.ToString()), content))
            {
                restored.Mount(runtime);
                var rShop = restored.Shop;
                rShop.Mount(runtime);
                Check(rShop.Get<ShopCounterTrade>().MerchantStockPage == 2 && rShop.Get<ShopCounterTrade>().MerchantStockPageCount == pageCountBefore &&
                      rShop.Counter.Placed.Count(p => VisitTradeStock.Contains(rShop.CurrentVisit, p.Item)) == 2 &&
                      rShop.Get<ShopCounterTrade>().TryShowMerchantStockPage(1) &&
                      rShop.FrontCounter.Placed.Any(p => VisitTradeStock.Contains(rShop.CurrentVisit, p.Item)),
                    "Save/restore preserves active merchant page, page count, Counter picks and hidden page-1 stock");
                var buys = rShop.Counter.Placed.Where(p => VisitTradeStock.Contains(rShop.CurrentVisit, p.Item)).Select(p => p.Item).ToArray();
                Check(buys.Length == 2 && buys.All(item => item.OwnerId == null && rShop.Get<ShopCounterTrade>().TryTrade(item) &&
                    rShop.Player.OwnerId.Equals(item.OwnerId)),
                    "Cross-page picked merchant items check out cleanly after restore");
            }
        }

        // 3. RevolutionOrders: codeword slip, sender preservation across save/restore, locked-item exclusion, delivery reward.
        using (var run = NewRun(content, "apprentice", "normal", skipIntro: true))
        {
            run.Mount(runtime);
            var shop = run.Shop;
            shop.Mount(runtime);
            run.Player.Get<IPlayerWallet>().Add(5_000);
            Check(shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(Id("network_upgrade/marketplace_requests")),
                "purchase marketplace_requests upgrade");
            run.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Revolution).ChangeRaw(25);
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            Check(shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Equals(Id("item/slip"))),
                "Opening shutter delivers Revolution codeword slip once unlocked");

            var orderId = Id("shop_order/rev_seccard");
            var senders = content.Results.Get(BuiltInFlows.ShopOrders)[orderId].Requesters;
            var sender = senders.First();
            var board = shop.Get<ShopOrderBoard>();
            Check(board.TryIssueOrder(orderId, sender.Key) && !board.TryIssueOrder(orderId, sender.Key),
                "Revolution order accepts valid sender and deduplicates active order");
            Check(!shop.Get<ShopOrderBoard>().CanDeliverOrder(shop.Get<ShopOrderBoard>().Orders[0]),
                "Order cannot deliver without required item in accessible inventory");

            var snap = run.SaveData();
            using (var restored = GameRun.Restore(JObject.Parse(snap.ToString()), content))
            {
                restored.Mount(runtime);
                var rShop = restored.Shop;
                rShop.Mount(runtime);
                var rOrder = rShop.Get<ShopOrderBoard>().Orders.Single(o => o.Definition.Id.Equals(orderId));
                Check(rOrder.SenderId?.Equals(sender.Key) == true && rOrder.Requester.FullKey == sender.Value.FullKey,
                    "Restored Revolution order preserves original sender");
                var validCard = content.ItemFactory.Create(Id("item/sec_keycard"));
                Check(rShop.Storage.PlaceInFirstSpace(validCard), "place deliverable sec_keycard");
                long creditsBefore = restored.Player.Get<IPlayerWallet>().Balance;
                double revBefore = restored.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Revolution).Amount;
                Check(rShop.Get<ShopOrderBoard>().CanDeliverOrder(rOrder) && rShop.Get<ShopOrderBoard>().TryDeliverOrder(rOrder) &&
                      rOrder.Delivered && rShop.Get<ShopOrderBoard>().DeliveryCount(orderId) == 1 &&
                      restored.Player.Get<IPlayerWallet>().Balance == creditsBefore + rOrder.Definition.Credits &&
                      restored.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Revolution).Amount > revBefore,
                    "Delivering Revolution order awards credits, reputation and increments DeliveryCount");
            }
        }
    }

    private static void CheckChlorineAndHydroponicCap(ContentRegistration content, ItemRuntimeContext runtime)
    {
        // 1. Chlorine purification reaches <= 0.70% residual contaminant instead of stalling above 0.70% due to chlorine volume.
        Chemical Chem(string id) => content.Chemicals.Get(Id("chemical/" + id));
        var sample = new LiquidReaction(content.Chemicals);
        sample.SetAmount(Chem("water"), 500_000);
        sample.SetAmount(Chem("chemical_contaminant"), 3_630);
        sample.SetAmount(Chem("chlorine"), 15_000);
        content.Chemistry.CalculateNext(sample);
        long postContaminant = sample.GetAmount(Chem("chemical_contaminant"));
        Check(sample.GetAmount(Chem("chlorine")) == 0 &&
              postContaminant * 1000L <= sample.Volume * 7L &&
              (int)(500_000L * 10000L / sample.Volume) >= 9930,
            "Chlorine purification clears residual contaminants down to <= 0.70% (99.30% purity) in one dose");

        // 3. Hydroponic harvest count clamps safely to [0, MaxHarvestCount] under extreme quality bonuses.
        var crop = new HydroponicCrop(Id("item/fillerweed_seed"), 8, 3, 100);
        Check(HydroponicRules.GetHydroponicHarvestCount(crop, 50) == 5 &&
              HydroponicRules.GetHydroponicHarvestCount(crop, int.MaxValue) == HydroponicRules.MaxHarvestCount &&
              HydroponicRules.GetHydroponicHarvestCount(crop, int.MinValue) == 0,
            "HydroponicRules.GetHydroponicHarvestCount preserves normal rounding and clamps extremes to [0, 1024]");

        // 4. Direct drop into installed vending_machine facility accepts eligible items and rejects ineligible/customer stock.
        using (var vRun = NewRun(content, "apprentice", "normal", skipIntro: true))
        {
            vRun.Player.Get<IPlayerWallet>().Add(5000);
            vRun.Mount(runtime);
            var vShop = vRun.Shop;
            vShop.Mount(runtime);
            vShop.Get<ShopStorefront>().SetShutterOpen(true);
            IGameItem vending = null;
            Check(vShop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(Id("network_upgrade/vending_machine")) &&
                  vShop.TryGet<ShopFacilities>(out var facilities) &&
                  facilities.TryGet(Id("item/vending_machine"), out vending),
                "purchase and install vending_machine facility");
            var ingot = content.ItemFactory.Create(Id("item/metal_ingot"));
            var bottle = content.ItemFactory.Create(Id("item/bottled_water"));
            Check(vShop.Storage.PlaceInFirstSpace(ingot) && vShop.Storage.PlaceInFirstSpace(bottle),
                "place eligible and ineligible items in storage");
            var selection = new HashSet<IGameItem>(ItemReferenceComparer.Instance) { ingot, bottle };
            int moved = vShop.DropIntoFacility(new InventorySurface(vShop, ShopArea.Storage), selection, Id("item/vending_machine"));
            var shelf = vending.Get<IItemContents>().PhysicalChildren;
            Check(moved == 1 && !vShop.Storage.Contains(ingot) && shelf.Contains(ingot) &&
                  vShop.Storage.Contains(bottle) && !shelf.Contains(bottle),
                "DropIntoFacility moves eligible items to vending_machine shelf and leaves ineligible items in storage");
            Check(vShop.Get<ShopVisitQueue>().TryCallNext(), "welcome visitor before offering customer stock");
            vShop.CurrentVisit.Get<ICustomerStock>().TryOffer(Id("item/metal_ingot"));
            var customerIngot = VisitTradeStock.Items(vShop.CurrentVisit).First();
            var frontSelection = new HashSet<IGameItem>(ItemReferenceComparer.Instance) { customerIngot };
            Check(vShop.DropIntoFacility(new InventorySurface(vShop, ShopArea.FrontCounter), frontSelection, Id("item/vending_machine")) == 0 &&
                  !shelf.Contains(customerIngot),
                "DropIntoFacility blocks unpaid customer stock");
        }

        // 5. Chemist opening openable items (blender window/socket/command/variant, guides/cards/receipts, and target tool windows).
        using (var cRun = NewRun(content, "chemist", "normal", skipIntro: true))
        {
            cRun.Mount(runtime);
            var cShop = cRun.Shop;
            cShop.Mount(runtime);

            foreach (string docId in new[] { "chemistry_guide", "card_brewer", "card_chem", "card_pharma", "card_mining", "sec_slip" })
            {
                using var doc = content.ItemFactory.Create(Id("item/" + docId));
                bool expectReadable = docId != "sec_slip";
                Check((!expectReadable || doc.TryGet<ReadableDocument>(out _)) && ItemWindows.Build(doc) != null,
                    $"Document {docId} exposes an openable window");
            }

            var blender = cShop.Storage.Placed.Select(p => p.Item).FirstOrDefault(it => it.Definition.Id.Equals(Id("item/blender")));
            var bottle = content.ItemFactory.Create(Id("item/small_bottled_water"));
            var chemical = content.ItemFactory.Create(Id("item/coffee_bean"));
            var idleBlenderId = new ShopSpriteReference("Items/items_tool2", "blender").Id;
            var loadedBlenderId = new ShopSpriteReference("Items/items_tool2", "blender_b").Id;
            IItemSpriteVariant blenderArt = null;
            IItemCommands blenderCommands = null;
            Check(blender != null &&
                  blender.TryGet<ISocketStorage>(out var blenderSocket) && blenderSocket.IsSocketSlot(Blender.Bottle) && !blenderSocket.IsSocketSlot(Blender.Input.Start) &&
                  blender.TryGet<IItemInventoryPanel>(out var blenderPanel) && blenderPanel.SectionCount == 3 &&
                  blender.TryGet(out blenderCommands) && blenderCommands.Count == 1 && !blenderCommands.CanExecute(0) &&
                  blender.TryGet(out blenderArt) && blenderArt.Art.Id.Equals(idleBlenderId) &&
                  ItemWindows.Build(blender) is ItemInventoryWindow win && win.SectionFrames && win.Body != null,
                "Blender mounts socket storage, 3-section panel, Start command, idle art and framed window");
            var blenderAccess = blender.Get<IItemStorageAccess>();
            Check(blenderAccess.TryPutItem(bottle, Blender.Bottle) &&
                  blenderAccess.TryPutItem(chemical, Blender.Input.Start) &&
                  blenderArt.Art.Id.Equals(loadedBlenderId) &&
                  blenderCommands.CanExecute(0) &&
                  blenderCommands.Execute(0) &&
                  bottle.Get<ILiquidContainer>().Contents.Volume > 0,
                "Blender updates variant art when bottle inserted and blends ingredients via Start command");
            Check(blenderAccess.TryExportItem(Blender.Bottle, out var freedBottle) && freedBottle == bottle &&
                  blenderArt.Art.Id.Equals(idleBlenderId),
                "Blender restores idle variant art when bottle unloaded");
            freedBottle?.Destroy();
            if (chemical.Lifecycle == ItemLifecycle.Alive) chemical.Destroy();

            using var labeler = content.ItemFactory.Create(Id("item/labeler"));
            using var chemScanner = content.ItemFactory.Create(Id("item/chem_scanner"));
            using var jar = content.ItemFactory.Create(Id("item/small_bottled_water"));
            Check(cShop.Counter.PlaceInFirstSpace(jar) &&
                  cShop.Storage.PlaceInFirstSpace(labeler) &&
                  cShop.Storage.PlaceInFirstSpace(chemScanner) &&
                  !ItemWindows.CanOpen(labeler) && ItemWindows.Build(labeler) == null &&
                  !ItemWindows.CanOpen(chemScanner) && ItemWindows.Build(chemScanner) == null &&
                  labeler.Get<IItemTargetTool>().TryUseOn(jar) && ItemWindows.CanOpen(labeler) && ItemWindows.Build(labeler) != null &&
                  chemScanner.Get<IItemTargetTool>().TryUseOn(jar) && ItemWindows.CanOpen(chemScanner) && ItemWindows.Build(chemScanner) != null,
                "Target tools return null window before targeting and open their inspection/label window after TryUseOn");
        }

        // 6. Shape-change policy separates in-place resize/commission work from item export ownership.
        using (var gRun = NewRun(content, "gunsmith", "normal", skipIntro: true))
        {
            gRun.Mount(runtime);
            var gShop = gRun.Shop;
            bool queued = false;
            using var hook = gShop.Events.GetEvent<GenerateShopCustomers>().Subscribe(e =>
            {
                if (queued) return;
                queued = true;
                e.Offer(Id("customer/merc_gun_buyer"));
                var visit = new ShopVisit(Id("customer/merc_gun_buyer"));
                visit.Data["probablystolen::component/equipment_order"] = new JObject
                {
                    ["greeting"] = 0,
                    ["extraPay"] = 0,
                    ["model"] = "ps::item/heavy_handmade_pistol",
                    ["grade"] = (int)EquipmentGrade.Good
                };
                e.Enqueue(visit, next: true);
            });
            gShop.Mount(runtime);
            gShop.Get<ShopStorefront>().SetShutterOpen(true);
            Check(gShop.Get<ShopVisitQueue>().TryCallNext() &&
                  gShop.CurrentVisit?.Customer.Equals(Id("customer/merc_gun_buyer")) == true,
                "Welcome deterministic firearm service commission customer");
            while (gShop.Get<DialogueSession>().IsActive) gShop.Get<DialogueSession>().Advance();

            var gun = VisitTradeStock.Find(gShop.CurrentVisit)?.CommissionWorkpiece;
            using var silencer = content.ItemFactory.Create(Id("item/silencer"));
            using var extraSilencer = content.ItemFactory.Create(Id("item/silencer"));
            var nonCommissionGun = content.ItemFactory.Create(Id("item/handmade_pistol"));
            using var sealedCrate = content.ItemFactory.Create(Id("item/sec_box"));
            Check(gun != null && VisitTradeStock.Contains(gShop.CurrentVisit, gun) &&
                  gShop.FrontCounter.Contains(gun) &&
                  !(gShop.FrontCounter as IItemExportPolicy).CanExportItem(gun) &&
                  (gShop.FrontCounter as IItemShapePolicy).CanChangeItemShape(gun),
                "Commissioned gun on front counter stays non-exportable while allowing in-place shape checks");

            var sight = content.ItemFactory.Create(Id("item/rds"));
            var sightSocket = gun.Get<IItemSockets>().Sockets.First(s => s.CanInstall(sight));
            Check(sightSocket.TryInstall(sight) && !sightSocket.TryRemove(out _),
                "The customer's own optic remains on their service firearm");
            var security = gShop.Get<CounterSecuritySession>().SecurityRulesFor(gShop.CurrentVisit);
            var bareEvidence = security.EvaluateEvidence(gShop, gShop.CurrentVisit);
            Check(bareEvidence.Illegal && bareEvidence.Severity == 2 && bareEvidence.Reward == 75,
                "A customer's level-two service firearm is reportable for 75 credits");
            int beforeCells = gun.Shape.Grid.OccupiedCount;
            Check(gun != null && gShop.Storage.PlaceInFirstSpace(silencer) && gShop.Storage.PlaceInFirstSpace(extraSilencer),
                "Place silencers in shop storage");
            var sp = gShop.Storage.Position(silencer).MainIndex;
            var gp = gShop.FrontCounter.Position(gun).MainIndex;
            Check(gShop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, sp % gShop.Storage.Width, sp / gShop.Storage.Width,
                      ShopArea.FrontCounter, gp % gShop.FrontCounter.Width, gp / gShop.FrontCounter.Width),
                "Install footprint-enlarging silencer onto commissioned customer firearm");
            Check(gun != null && gun.Shape.Grid.OccupiedCount > beforeCells &&
                  gun.Get<IItemSockets>().Sockets.Any(s => ReferenceEquals(s.Installed, silencer)) &&
                  !gShop.TryStow(ShopArea.FrontCounter, gp % gShop.FrontCounter.Width, gp / gShop.FrontCounter.Width, ShopArea.Storage) &&
                  !((IItemSlotTransfer)gShop.FrontCounter).TryExportItem(gp, out _),
                "Commissioned firearm grows in place while remaining protected against lifting/export");

            var spare = content.ItemFactory.Create(Id("item/gun_part"));
            Check(gShop.Storage.PlaceInFirstSpace(spare), "Place repair material in the player's storage");
            var materialAt = gShop.Storage.Position(spare).MainIndex;
            Check(gShop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, materialAt % gShop.Storage.Width, materialAt / gShop.Storage.Width,
                      ShopArea.FrontCounter, gp % gShop.FrontCounter.Width, gp / gShop.FrontCounter.Width) &&
                  spare.Lifecycle == ItemLifecycle.Destroyed, "A repair consumes the player's spare part on this commission");

            var customerCard = content.ItemFactory.Create(Id("item/cmd_keycard"));
            var battery = content.ItemFactory.Create(Id("item/energy_credit_breeder"));
            battery.Get<IStolenGoods>().SetHeat(100);
            var cargo = content.ItemFactory.Create(content.Items.Get(Id("item/eng_box")), box =>
                Check(box.Storage.TryPutItem(customerCard, 0) && box.Storage.TryPutItem(battery, 4),
                    "Prepare the customer's supply crate with individually identifiable contents"));
            Check(gShop.CurrentVisit.Get<ICustomerStock>().TryOffer(cargo) && security.EvaluateEvidence(gShop, gShop.CurrentVisit).Reward == 75,
                "The legal sealed crate conceals its restricted credentials and stolen battery");
            using var key = content.ItemFactory.Create(Id("item/cmd_keycard"));
            Check(cargo.Get<IItemDropTarget>().OnDropItem.Invoke(key, ItemDropPhase.Use) == ItemDropResult.Accept,
                "Unseal the supply crate for the evidence check");
            cargo.Get<IStolenGoods>().SetHeat(100);
            ItemPossession.Transfer(battery, gRun.Player.HeldItems);
            int cardLevel = customerCard.LevelFor(null);
            var expectedReward = 75 + (cardLevel == 2 ? 25 : cardLevel == 3 ? 40 : cardLevel == 4 ? 60 : 0) +
                (long)decimal.Round((cargo.UnitValue + customerCard.UnitValue) * .04m);
            Check(gShop.CurrentVisit.Get<VisitTradeStock>().TryConsign(cargo, 31) && gRun.Player.HeldItems.Contains(battery) &&
                  cardLevel >= 2 && security.EvaluateEvidence(gShop, gShop.CurrentVisit).Reward == expectedReward,
                "An opened stolen crate exposes the customer's card and excludes the player's stolen battery from evidence and reward");

            Check(gRun.Player.HeldItems.Contains(silencer) && !gRun.Player.HeldItems.Contains(sight) &&
                  security.EvaluateEvidence(gShop, gShop.CurrentVisit).Reward == expectedReward,
                "Installing a player-owned attachment preserves the customer's original evidence and reward");
            using (var restored = GameRun.Restore(gRun.SaveData(), content))
            {
                var restoredShop = restored.Shop;
                var restoredGun = VisitTradeStock.Find(restoredShop.CurrentVisit)?.CommissionWorkpiece;
                var restoredParts = restoredGun.Get<IItemSockets>().Sockets.Select(s => s.Installed).Where(p => p != null).ToArray();
                var ownPart = restoredParts.Single(p => p.Definition.Id.Equals(silencer.Definition.Id));
                var customerPart = restoredParts.Single(p => p.Definition.Id.Equals(sight.Definition.Id));
                Check(restored.Player.HeldItems.Contains(ownPart) && !restored.Player.HeldItems.Contains(customerPart),
                    "Mixed title is restored on the exact installed instances before mounting");
                restored.Mount(runtime);
                restoredShop.Mount(runtime);
                var restoredVisit = restoredShop.CurrentVisit;
                var restoredCargo = VisitTradeStock.Items(restoredShop.CurrentVisit).Single(item => item.Definition.Id.Equals(cargo.Definition.Id));
                var restoredBattery = restoredCargo.Components.Contents.ContainedItems.Single(item => item.Definition.Id.Equals(battery.Definition.Id));
                var restoredEvidence = restoredShop.Get<CounterSecuritySession>().SecurityRulesFor(restoredVisit).EvaluateEvidence(restoredShop, restoredVisit);
                var credits = restored.Player.Get<IPlayerWallet>().Balance;
                var unusedSpareCount = restored.Player.HeldItems.Count(spare.Definition);
                Check(restoredEvidence.Reward == expectedReward && restoredEvidence.Severity == Math.Max(2, cardLevel) &&
                      restoredShop.Get<CounterSecuritySession>().TryAct(restored.Player, restoredVisit, CounterAction.Report),
                    "Actual report on restored customer work uses the same evidence");
                for (int line = 0; line < 16 && restoredShop.Get<DialogueSession>().IsActive; line++) restoredShop.Get<DialogueSession>().Advance();
                Check(restored.Player.Get<IPlayerWallet>().Balance == credits + expectedReward && restored.Player.HeldItems.Contains(ownPart) &&
                      restored.Player.HeldItems.Contains(restoredBattery) && restoredShop.Counter.Owns(restoredBattery) &&
                      restored.Player.HeldItems.Count(spare.Definition) == unusedSpareCount + 1 &&
                      ownPart.Lifecycle == ItemLifecycle.Alive && customerPart.Lifecycle == ItemLifecycle.Destroyed &&
                      restoredGun.Lifecycle == ItemLifecycle.Destroyed && restoredShop.CurrentVisit != restoredVisit,
                    "Report pays once, returns the player's physical attachment and retained cargo, and refunds one consumed spare");
            }

            Check(gShop.CurrentVisit.Get<VisitTradeStock>().TryReleaseCustody(cargo) && gRun.Player.HeldItems.Contains(cargo),
                "Releasing the entire offered cargo to the player removes its evidence");
            cargo.Destroy();

            // Non-commissioned customer stock still rejects attachment drops.
            Check(gShop.Get<ShopCounterTrade>().PlaceCustomerProperty(nonCommissionGun), "Place ordinary non-commissioned customer firearm");
            var ep = gShop.Storage.Position(extraSilencer).MainIndex;
            var np = gShop.FrontCounter.Position(nonCommissionGun).MainIndex;
            Check(!gShop.Get<ShopItemActions>().TryDropOn(ShopArea.Storage, ep % gShop.Storage.Width, ep / gShop.Storage.Width,
                      ShopArea.FrontCounter, np % gShop.FrontCounter.Width, np / gShop.FrontCounter.Width) &&
                  gShop.Storage.Contains(extraSilencer),
                "Non-commissioned customer firearm still rejects player attachment drop");

            // Locked ItemStorage still blocks in-place shape policy checks.
            Check(!(sealedCrate.Storage as IItemShapePolicy).CanChangeItemShape(nonCommissionGun),
                "Locked ItemStorage blocks in-place shape change policy");

            // Dismissing the customer triggers Cancel(), returning the installed silencer and removing the workpiece.
            while (!gShop.TryDismissCustomer() && gShop.Get<DialogueSession>().IsActive) gShop.Get<DialogueSession>().Advance();
            if (gShop.CurrentVisit != null && !gShop.Get<DialogueSession>().IsActive) gShop.TryDismissCustomer();
            Check(silencer.Lifecycle == ItemLifecycle.Alive &&
                  silencer.Components.Possession == gRun.Player.HeldItems &&
                  gun.Lifecycle == ItemLifecycle.Destroyed,
                "Cancelling commission returns installed attachment to player and destroys workpiece");
        }

        // 7. Chemist, Rancher, RAS, Hydroponic, and Firearm UX/tooltip regressions
        static List<string> ReadInfo(IGameItem target)
        {
            var lines = new List<string>();
            var sink = new InfoCollector(lines);
            ItemInformation.Write(target, ItemInfoView.Details, sink);
            return lines;
        }

        // Unpacking asks for confirmation until the shop unlocks its supplier.
        using (var cIntroRun = NewRun(content))
        {
            cIntroRun.Mount(runtime);
            var cIntroShop = cIntroRun.Shop;
            cIntroShop.Mount(runtime);
            using var commonSupply = content.ItemFactory.Create(Id("item/common_chemical"));
            using var restrictedSupply = content.ItemFactory.Create(Id("item/restricted_chemical"));
            Check(cIntroShop.Storage.PlaceInFirstSpace(commonSupply) &&
                  commonSupply.TryGet<IPlayerItemUse>(out var commonUse) && commonUse.CanUse(cIntroRun.Player) &&
                  commonUse.TryUse(cIntroRun.Player) && commonSupply.Lifecycle == ItemLifecycle.Alive &&
                  cIntroShop.Get<ShopConfirmations>().AnswerConfirmation(cIntroShop.Get<ShopConfirmations>().PendingConfirmation, false) && commonSupply.Lifecycle == ItemLifecycle.Alive &&
                  commonUse.TryUse(cIntroRun.Player) && cIntroShop.Get<ShopConfirmations>().AnswerConfirmation(cIntroShop.Get<ShopConfirmations>().PendingConfirmation, true) &&
                  commonSupply.Lifecycle == ItemLifecycle.Destroyed,
                "common_chemical unpacks via IPlayerItemUse inside shop");
            var unpackedItems = cIntroShop.Storage.Placed.Select(p => p.Item).ToList();
            Check(unpackedItems.Count(it => it.Definition.Id.Equals(Id("item/mini_bottle"))) >= 2 &&
                  unpackedItems.Any(it => it.Definition.Id.Equals(Id("item/med_bottle_small_pink"))) &&
                  unpackedItems.Any(it => it.Definition.Id.Equals(Id("item/med_bottle_red"))) &&
                  unpackedItems.Any(it => it.Definition.Id.Equals(Id("item/med_bottle_blue"))),
                "common_chemical produces mini alcohol, lipobond, acid and base bottles");

            cIntroShop.Get<NetworkAccount>().GrantNetworkAccess(Id("network_upgrade/retired_chemist"));
            Check(cIntroShop.Storage.PlaceInFirstSpace(restrictedSupply) &&
                  restrictedSupply.TryGet<IPlayerItemUse>(out var restrictedUse) && restrictedUse.TryUse(cIntroRun.Player) &&
                  restrictedSupply.Lifecycle == ItemLifecycle.Destroyed,
                "restricted_chemical unpacks via IPlayerItemUse inside shop");
            unpackedItems = cIntroShop.Storage.Placed.Select(p => p.Item).ToList();
            Check(unpackedItems.Count(it => it.Definition.Id.Equals(Id("item/med_bottle_violet"))) >= 2 &&
                  unpackedItems.Any(it => it.Definition.Id.Equals(Id("item/med_bottle_orange"))),
                "restricted_chemical produces methylol/stabilizer and reducing agent bottles");
        }

        // 7b. ChemicalFinisher AutoMatch + AvailableBatches + TryFinishBatch & HeatingPlate module threshold
        using (var labRun = NewRun(content, "apprentice", "normal", skipIntro: true))
        {
            labRun.Mount(runtime);
            labRun.Shop.Mount(runtime);
            var finisher = content.ItemFactory.Create(Id("item/chem_finisher"));
            var mixBottle = content.ItemFactory.Create(Id("item/med_bottle_red"));
            var chemCatalog = content.Chemicals;
            var activeDream = chemCatalog.Get(Id("chemical/dream_cap_extract"));
            var batchLiquid = new GameLiquid(chemCatalog, temperature: 20);
            batchLiquid.SetAmount(activeDream, 6_000);
            mixBottle.Get<ILiquidContainer>().SetContents(batchLiquid);
            Check(labRun.Shop.Storage.PlaceInFirstSpace(finisher) &&
                  finisher.Get<IItemStorageAccess>().TryPutItem(mixBottle, 0),
                "Place loaded bottle into ChemicalFinisher");
            var fin = finisher.Get<IChemicalFinisher>();
            Check(fin.AutoMatch() && fin.Selected?.Id.Equals(Id("finishing_recipe/dream_dust")) == true &&
                  fin.AvailableBatches() == 3 && fin.TryFinishBatch() &&
                  mixBottle.Get<ILiquidContainer>().Contents.Volume == 0 &&
                  finisher.Get<IItemContents>().PhysicalChildren.Count(it => it.Definition.Id.Equals(Id("item/dream_dust"))) == 3,
                "ChemicalFinisher AutoMatch + batch dispense consumes liquid into 3 dream_dust outputs");
            finisher.Destroy();

            using var hotplate = content.ItemFactory.Create(Id("item/heating_plate"));
            var plate = hotplate.Get<IHeatingPlate>();
            Check(!plate.SetTarget(105) && plate.Target == 99, "HeatingPlate blocks target adjustment below 2 modules");
            using var mod1 = content.ItemFactory.Create(Id("item/chem_module"));
            using var mod2 = content.ItemFactory.Create(Id("item/chem_module"));
            var plateStorage = hotplate.Get<IItemStorageAccess>();
            Check(plateStorage.TryPutItem(mod1, 1) && plateStorage.TryPutItem(mod2, 3) &&
                  plate.SetTarget(120) && plate.Target == 120,
                "HeatingPlate allows target adjustment once 2 modules installed");
        }

        // 7c. LabelSelection.Matches prevents unedited item close from clobbering remembered repeat template
        using (var labelRun = NewRun(content, "chemist", "normal", skipIntro: true))
        {
            labelRun.Mount(runtime);
            var template = LabelSelection.For(labelRun.Player);
            using var srcBottle = content.ItemFactory.Create(Id("item/small_bottled_water"));
            using var otherBottle = content.ItemFactory.Create(Id("item/small_bottled_water"));
            srcBottle.Get<IWaterQualityLabel>().SetLabel(9990, false);
            template.Remember(srcBottle);
            Check(template.Matches(srcBottle) && !template.Matches(otherBottle) &&
                  template.CanRepeat(otherBottle) && template.Repeat(otherBottle) && template.Matches(otherBottle),
                "LabelSelection distinguishes edited template from unedited item and repeats onto target");
        }

        // 7d. Rat & LivestockFeedDispenser tooltips + RatCage & RAS upgrades + RAS 4-in-1 filters & direct liquid pour
        using (var ranchRun = NewRun(content, "rancher", "normal", skipIntro: true))
        {
            ranchRun.Mount(runtime);
            var rShop = ranchRun.Shop;
            rShop.Mount(runtime);
            var rat = rShop.Storage.Placed.Select(p => p.Item).FirstOrDefault(it => it.Definition.Id.Equals(Id("item/rat")));
            var cage = rShop.Storage.Placed.Select(p => p.Item).FirstOrDefault(it => it.Definition.Id.Equals(Id("item/animal_cage")));
            var dispenser = cage?.Get<IItemContents>().PhysicalChildren
                .FirstOrDefault(it => it.Definition.Id.Equals(Id("item/livestock_feed_dispenser")));
            Check(rat != null && ReadInfo(rat).Count >= 8, "Rat emits full stat & status tooltip lines");
            Check(dispenser != null && ReadInfo(dispenser).Count >= 3, "LivestockFeedDispenser emits calorie & auto-blend lines");

            using var ingot = content.ItemFactory.Create(Id("item/metal_ingot"));
            Check(rShop.Storage.PlaceInFirstSpace(ingot) &&
                  cage.Get<IItemDropTarget>().OnDropItem.Invoke(ingot, ItemDropPhase.Use) == ItemDropResult.Accept &&
                  cage.Get<IRatCage>().Enclosure.Grid.Height == 4,
                "RatCage accepts metal_ingot drop upgrade");

            using var ras = content.ItemFactory.Create(Id("item/ras"));
            using var rasTank = content.ItemFactory.Create(Id("item/ras_water_tank"));
            using var scrap = content.ItemFactory.Create(Id("item/scrap_metal"));
            using var elec = content.ItemFactory.Create(Id("item/common_electronic"));
            using var jug = content.ItemFactory.Create(Id("item/water_jug"));
            WaterStock.Fill(jug, 3);
            Check(rShop.Storage.PlaceInFirstSpace(ras) && rShop.Storage.PlaceInFirstSpace(scrap) &&
                  rShop.Storage.PlaceInFirstSpace(elec) && rShop.Storage.PlaceInFirstSpace(jug) &&
                  ras.Get<IItemStorageAccess>().TryPutItem(rasTank, 1) &&
                  ras.Get<IItemInventoryPanel>() is { SectionCount: 6 } rasPanel &&
                  rasPanel.Region(2).Width == 4 && rasPanel.Region(2).Height == 1,
                "RAS places all 4 filter slots into a single 4x1 panel section");
            Check(ras.Get<IItemDropTarget>().OnDropItem.Invoke(scrap, ItemDropPhase.Use) == ItemDropResult.Accept &&
                  ras.Get<IRasMachine>().WidthUpgrades == 1 &&
                  ras.Get<IItemDropTarget>().OnDropItem.Invoke(elec, ItemDropPhase.Use) == ItemDropResult.Accept &&
                  ras.Get<IRasMachine>().PowerUpgrades == 1 &&
                  ras.Get<IItemDropTarget>().OnDropItem.Invoke(jug, ItemDropPhase.Use) == ItemDropResult.Accept &&
                  rasTank.Get<ILiquidContainer>().Contents.Volume > 0 &&
                  ReadInfo(ras).Count >= 6,
                "RAS accepts scrap/electronic upgrades, forwards water pour to slotted tank, and writes tank/upgrade tooltip");
        }

        // 7e. Firearms & attachments expose tooltip bonuses and update state + categories hide internal tags
        {
            using var pistol = content.ItemFactory.Create(Id("item/printed_gun"));
            using var silencerMod = content.ItemFactory.Create(Id("item/silencer"));
            Check(ReadInfo(pistol).Count >= 6 && ReadInfo(silencerMod).Count >= 3,
                "Firearms and gun mods report ratings and stat bonuses");
            Check(pistol.Get<IItemSockets>().Sockets[4].TryInstall(silencerMod) &&
                  pistol.Get<IEquipmentRatings>().Suppression == SuppressionLevel.Regular,
                "Installing silencer on printed_gun updates suppression & tooltip ratings");

            using var tagged = content.ItemFactory.Create(ResilienceMod.TaggedItem);
            var details = new ProbablyOverhaul.Unity.ShopItemInfoRows();
            details.Read(tagged, ItemInfoView.Details, includeItemText: true);
            var displayed = details.FormatText();
            Check(displayed.Contains("visible-probe") && !displayed.Contains("hidden-probe"),
                "Published tag visibility determines which assembled categories are actually displayed");

            using var hydro = content.ItemFactory.Create(Id("item/hydroponic"));
            var processor = hydro.Get<ICheckedItemProcessor>();
            var preview = processor.CheckProcess(ItemProcessTrigger.Overnight);
            var attempted = processor.TryProcess(ItemProcessTrigger.Overnight);
            Check(!preview.CanRun && !attempted.CanRun && !string.IsNullOrWhiteSpace(preview.MessageKey) &&
                !string.IsNullOrWhiteSpace(preview.Message) && attempted.MessageKey == preview.MessageKey && attempted.Message == preview.Message,
                "Preview and execution of an empty farm report the same localized failure");
        }
    }

    private sealed class InfoCollector : IItemInfoWriter
    {
        private readonly List<string> lines;
        internal InfoCollector(List<string> lines) => this.lines = lines;
        public void Add(ItemInfoEntry entry) { if (!string.IsNullOrEmpty(entry.Text)) lines.Add(entry.Text); }
    }
}
