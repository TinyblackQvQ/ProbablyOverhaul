using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;
using ProbablyOverhaul.Trading;
using ProbablyOverhaul.Unity;

internal static class Rev2M2NetworkChecks
{
    private sealed class OtherCassette : IMusicCassette, ISharableComponent
    {
        public ResourceId Track => new("example", "sound", "track");
    }

    private sealed class FixedNightRoll : Random
    {
        public override int Next(int maxValue) => 0;
        public override double NextDouble() => 0.4;
    }

    private sealed class ReluctantPortions : ItemComponent, IItemUnitCount
    {
        public int UnitCount => 2;
        public ItemResourceReservation TryReserveOne() => null;
    }

    private sealed class SyntheticBottleRestocker : IEmptyBottleRestocker { }

    private sealed class SyntheticFlowExtensionMod : ContentMod
    {
        internal static readonly ResourceId RefusingRation = ResourceId.Parse("example::item/refusing_ration");
        internal static readonly ResourceId Tier1ExtraChip = StockItem.Item("printer_chip_small_bottle");
        internal static readonly ResourceId WaterUpgradeChip = StockItem.Item("printer_chip_gun_part");
        internal static readonly ResourceId SpringWaterSource = new("example", "water_source", "spring");
        internal int IntroducedCallbacks;
        internal int PolicyConsumedCallbacks;
        internal Func<(IGameItem Item, int Kcal)> OverrideMeal;
        internal SyntheticFlowExtensionMod() : base("example") { }

        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Items, static w =>
            {
                var tape = new ItemDefinition(ResourceId.Parse("example::item/cassette1"), ShapeGrid.Rectangle(1, 1));
                tape.Extend(builder => builder.Add<IMusicCassette>(new OtherCassette()));
                w.Register(tape);
                var ration = new ItemDefinition(RefusingRation, ShapeGrid.SingleCell);
                ration.Extend(builder => builder.Add<IItemUnitCount>(new ReluctantPortions()));
                w.Register(ration);
            });
            plan.OnRegister(BuiltInFlows.ShopWaterSources, static w =>
                w.Register(new ShopWaterSourceDefinition(SpringWaterSource, priority: 300,
                    static _ => 9800, static _ => true, static _ => "Spring Line")));
            plan.OnRegister(BuiltInFlows.EquipmentSupplyPolicies, w =>
            {
                var policy = w.Get(EquipmentSupplyPolicyDefinition.DefaultId);
                w.Edit(policy.ComputeExtraGunChance).RegAfter(static (ref FunctionCall<(ShopSession Shop, int BaseChance), int> call) =>
                    call.Result = Math.Min(100, call.Result + 7));
                w.Edit(policy.ComputeSupplierDeliveryDelay).RegAfter(static (ref FunctionCall<(ShopSession Shop, int BaseDays), int> call) =>
                    call.Result = call.Result + 2);
                w.Edit(policy.ResolveMaterialTier).RegAfter(static (ref FunctionCall<int, int> call) =>
                    call.Result = Math.Min(3, call.Result + 1));
                w.Edit(policy.OnIntroduceSuppliers).RegAfter((ref FunctionCall<ShopSession, ValueTuple> _) => IntroducedCallbacks++);
            });
            plan.OnRegister(BuiltInFlows.NightEatingPolicies, w =>
            {
                var policy = w.Get(NightEatingPolicyDefinition.DefaultId);
                w.ReplaceMain(policy.SelectTarget, (shop, meals, rng) =>
                    OverrideMeal == null ? NightEatingState.DefaultSelectTarget(shop, meals, rng) : OverrideMeal());
                w.Edit(policy.OnItemConsumed).RegAfter((ref FunctionCall<(ShopSession, IGameItem, int), ValueTuple> _) => PolicyConsumedCallbacks++);
            });
            plan.OnRegister(BuiltInFlows.PermitGuaranteedChips, static w =>
            {
                w.Register(new PermitGuaranteedChipDefinition(new ResourceId("example", "permit_guaranteed_chip", "small_bottle"), 1, Tier1ExtraChip));
                w.Register(new PermitGuaranteedChipDefinition(new ResourceId("example", "permit_guaranteed_chip", "water_gun_part"), 0, WaterUpgradeChip,
                    new ResourceId("ps", "network_upgrade", "water_trader")));
            });
            plan.OnRegister(BuiltInFlows.NightEatingCalorieRules, static w =>
            {
                w.Register(new NightEatingCalorieRule(new ResourceId("example", "night_eating_calorie_rule", "ration"),
                    static item => item.Definition.Id.Equals(RefusingRation) ? 500 : null));
                w.Register(new NightEatingCalorieRule(new ResourceId("example", "night_eating_calorie_rule", "low_tablet"),
                    static item => item.Definition.Id.Id == "water_tablet" ? 350 : null, priority: 10));
                w.Register(new NightEatingCalorieRule(new ResourceId("example", "night_eating_calorie_rule", "high_tablet"),
                    static item => item.Definition.Id.Id == "water_tablet" ? 750 : null, priority: 50));
                w.Register(new NightEatingCalorieRule(new ResourceId("example", "night_eating_calorie_rule", "protected_probe"),
                    static item => item.Definition.Id.Id == "gamblers_coin" ? 500 : null, priority: 100));
            });
        }
    }

    internal static void Run(ContentRegistration content, EventBus bus, Action<bool, string> check)
    {
        var runtime = new ItemRuntimeContext(bus);
        CheckSideStreet(content, check);
        CheckFaucetSelector(content, check);
        CheckWaterBuyers(content, runtime, check);
        CheckMerchantStockHelpers(content, check);
        CheckNewPerks(content, runtime, check);
        CheckNightPortions(content, check);
        CheckFlowExtensions(content, bus, check);
        CheckLayoutAndStockingAhead(content, runtime, check);
    }

    private static GameRun CreateRun(ContentRegistration content, string scenario = "apprentice", params string[] perks)
    {
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        if (!setup.TrySelectScenario(new ResourceId("ps", "scenario", scenario)))
            throw new Exception("failed to select scenario " + scenario);
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        foreach (var perk in perks)
            if (!setup.TryTogglePerk(new ResourceId("ps", "perk", perk)))
                throw new Exception("failed to toggle perk " + perk);
        return GameRun.Create(setup.CreateRequest(), content);
    }

    private static void CheckNightPortions(ContentRegistration content, Action<bool, string> check)
    {
        using var run = CreateRun(content, "apprentice", "night_eating");
        foreach (var old in run.Shop.OwnedItems().Where(i => NightEatingState.GetCalories(i) > 0).ToList()) old.Destroy();
        var state = run.Player.Get<INightEatingState>();
        state.BurnPerNight.SetModifier(new object(), 3000);
        var single = content.ItemFactory.Create("ps::item/zerochew");
        var stack = content.ItemFactory.Create("ps::item/zerochew");
        run.Shop.RestoreItem(single, ShopArea.Counter);
        run.Shop.RestoreItem(stack, ShopArea.Counter);
        // Put the four-copy candidate second in the actual ownership enumeration.
        var ordered = run.Shop.OwnedItems().Where(i => i == single || i == stack).ToArray();
        single = ordered[0];
        stack = ordered[1];
        var portions = (ItemUnitCount)stack.Get<IItemUnitCount>();
        portions.SetCount(4);
        int callbacks = 0;
        state.ItemConsumed += (shop, item, kcal) => { check(item == stack && kcal == NightEatingState.ZeroChewKcal, "one serving in callback"); callbacks++; };
        check(state.SettleNight(run.Shop, new FixedNightRoll()) == stack && callbacks == 1 &&
            portions.UnitCount == 3 && run.Player.HeldItems.Contains(stack) && single.Lifecycle == ItemLifecycle.Alive &&
            state.Balance == -state.MaxDeficit.Value + NightEatingState.ZeroChewKcal, "night draw weighs all copies but consumes and credits only one");
        using (var restored = content.ItemFactory.Restore(content.ItemFactory.Save(stack)))
            check(restored.Get<IItemUnitCount>().UnitCount == 3, "remaining servings round-trip through the item factory");
        var use = stack.Get<IPlayerItemUse>();
        int balance = state.Balance;
        check(use.TryUse(run.Player) && portions.UnitCount == 2 && state.Balance == balance + NightEatingState.ZeroChewKcal,
            "manual use consumes and credits exactly one serving");
        check(use.TryUse(run.Player) && use.TryUse(run.Player) && stack.Lifecycle == ItemLifecycle.Destroyed &&
            !use.TryUse(run.Player), "manual use destroys exactly the final serving");
        using var huge = content.ItemFactory.Create("ps::item/zerochew");
        ((ItemUnitCount)huge.Get<IItemUnitCount>()).SetCount(int.MaxValue);
        var weights = new[] { (huge, int.MaxValue), (huge, int.MaxValue), (huge, int.MaxValue), (single, 1) };
        check(NightEatingState.DefaultSelectTarget(run.Shop, weights, new FixedNightRoll()).Item == huge,
            "lottery accepts totals larger than Int64.MaxValue");
    }

    private static void CheckSideStreet(ContentRegistration content, Action<bool, string> check)
    {
        var sideStreetId = ResourceId.Parse("ps::perk/side_street");
        using var baseline = CreateRun(content);
        int baseAttraction = baseline.Shop.AttractionBase.Value;
        int baseVisitors = baseline.Player.Properties.GetOrDefault(ShopPlayerProperties.VisitorAdjustment);

        using var side = CreateRun(content, "apprentice", "side_street");
        check(side.Shop.AttractionBase.Value == baseAttraction - 50, "side_street reduces AttractionBase by 50");
        check(side.Player.Properties.GetOrDefault(ShopPlayerProperties.VisitorAdjustment) == baseVisitors,
            "side_street no longer alters VisitorAdjustment");

        using (var restored = GameRun.Restore(side.SaveData(), content))
            check(restored.Shop.AttractionBase.Value == baseAttraction - 50, "side_street does not double-apply on restore");

        check(side.Player.TryRemovePerk(sideStreetId), "remove side_street perk");
        check(side.Shop.AttractionBase.Value == baseAttraction, "removing side_street restores AttractionBase");
    }

    private static void CheckFaucetSelector(ContentRegistration content, Action<bool, string> check)
    {
        using var run = CreateRun(content);
        var shop = run.Shop;
        var account = shop.Get<NetworkAccount>();
        var selector = shop.Get<IShopWaterSourceSelector>();
        run.Player.AddCredits(20000);

        check(!selector.CanSwitch && selector.ActiveSourceId == null, "no faucet source active before installation");
        check(account.TryPurchaseNetworkUpgrade(ResourceId.Parse("ps::network_upgrade/water_trader")) &&
            account.TryPurchaseNetworkUpgrade(ShopWaterSupply.Gutter), "install gutterflow_tap");
        check(!selector.CanSwitch && selector.ActiveSourceId?.Equals(ShopWaterSupply.Gutter) == true && selector.Purity == 8000,
            "tier 1 faucet uses gutterflow_tap and cannot switch");

        int changes = 0;
        selector.SourceChanged += () => changes++;
        var tapBeforeUpgrade = shop.Get<ShopFacilities>().TryGet(ShopWaterSupply.Fixture, out var initialTap) ? initialTap : null;
        int infoVersionBefore = tapBeforeUpgrade.Components.InformationVersion;
        check(account.TryPurchaseNetworkUpgrade(ShopWaterSupply.Rust), "upgrade to rustwater_tap");
        check(selector.CanSwitch && selector.ActiveSourceId?.Equals(ShopWaterSupply.Rust) == true && selector.Purity == 9000,
            "tier 2 faucet defaults to rustwater_tap and enables switching");
        check(tapBeforeUpgrade.Components.InformationVersion != infoVersionBefore,
            "upgrading to rustwater_tap invalidates faucet fixture tooltip version");

        check(selector.TryToggleSource() && selector.ActiveSourceId?.Equals(ShopWaterSupply.Gutter) == true &&
            selector.Purity == 8000 && changes >= 1, "toggle faucet down to gutterflow_tap");

        using (var restored = GameRun.Restore(run.SaveData(), content))
        {
            var restoredSelector = restored.Shop.Get<IShopWaterSourceSelector>();
            check(restoredSelector.CanSwitch && restoredSelector.ActiveSourceId?.Equals(ShopWaterSupply.Gutter) == true &&
                restoredSelector.Purity == 8000, "selected faucet water source persists across restore");

            var tap = restored.Shop.Get<ShopFacilities>().TryGet(ShopWaterSupply.Fixture, out var fixture) ? fixture : null;
            IItemContextActions menu = null;
            check(tap != null && tap.TryGet(out menu), "faucet fixture exposes context actions");
            var actions = new List<ItemContextAction>();
            menu.GetActions(tap, restored.Player, actions);
            check(actions.Count == 1, "tier 2 faucet offers single Toggle action");
            actions[0].Execute();
            check(restoredSelector.ActiveSourceId?.Equals(ShopWaterSupply.Rust) == true && restoredSelector.Purity == 9000,
                "faucet Toggle action flips back to rustwater_tap");

            var customId = new ResourceId("example", "water_source", "distilled");
            restoredSelector.RegisterSource(new ShopWaterSourceEntry(customId, () => 9999, () => true, _ => "Distilled"));
            check(restoredSelector.TrySelectSource(customId) && restoredSelector.Purity == 9999 &&
                restoredSelector.ReadActiveFixtureText(restored.Shop.Texts) == "Distilled",
                "custom external water source integrates with selector");
            var fillBottle = content.ItemFactory.Create("ps::item/bottled_water");
            check(restored.Shop.Counter.PlaceInFirstSpace(fillBottle), "place bottle for custom source fill");
            var surface = new InventorySurface(restored.Shop, ShopArea.Counter);
            check(restored.Shop.DropIntoFacility(surface, new HashSet<IGameItem> { fillBottle }, ShopWaterSupply.Fixture) == 1 &&
                WaterStock.Purity(fillBottle.Get<ILiquidContainer>().Contents) == 9999,
                "faucet Tap.Fill reads purity from IShopWaterSourceSelector");
        }
    }

    private static void CheckWaterBuyers(ContentRegistration content, ItemRuntimeContext runtime, Action<bool, string> check)
    {
        using var run = CreateRun(content, "water_merchant");
        var shop = run.Shop;
        run.Mount(runtime);
        shop.Mount(runtime);
        try
        {
            run.Player.AddCredits(5000);
            shop.SetShutterOpen(true);
            check(shop.IsShutterOpen, "shutter opened for water buyer check");

            shop.QueueCustomer(new ShopVisit(OpeningSchedule.Customer("thirstySpacer")), next: true);
            check(shop.TryCallNextCustomer(), "call thirstySpacer");
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            var offeredIds = shop.CustomerStock.Select(i => i.Definition.Id.Id).ToHashSet();
            check(offeredIds.Contains("bottled_water") && offeredIds.Contains("large_bottled_water"),
                "thirstySpacer carries upgraded bottle tier: " + string.Join(", ", offeredIds));
            int beforeCount = shop.CustomerStock.Count();
            var emptyPlaced = shop.FrontCounter.Placed.First(p => p.Item.TryGet<ILiquidContainer>(out var lc) && lc.Contents.Volume == 0);
            check(shop.TryMove(ShopArea.FrontCounter, emptyPlaced.OriginIndex % shop.FrontCounter.Width,
                emptyPlaced.OriginIndex / shop.FrontCounter.Width, ShopArea.Counter, 0, 0), "move bottle to counter");
            check(shop.TryQuoteTrade(emptyPlaced.Item, out var dir, out long price) && dir == TradeDirection.PlayerBuys, "quote bottle");
            check(shop.TryTradeAt(emptyPlaced.Item, dir, price), "buy empty bottle from thirstySpacer");
            check(shop.CustomerStock.Count() == beforeCount - 1, "water buyer does not restock empty bottles after purchase");
            emptyPlaced.Item.Destroy();
            shop.Conversation.Close();
            check(shop.TryDismissCustomer(), "dismiss thirstySpacer");

            var customVisit = new ShopVisit(OpeningSchedule.Customer("thirstySpacer"));
            customVisit.Set<IEmptyBottleRestocker>(new SyntheticBottleRestocker());
            shop.QueueCustomer(customVisit, next: true);
            check(shop.TryCallNextCustomer(), "call visit with IEmptyBottleRestocker");
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            int customBefore = shop.CustomerStock.Count();
            var customPlaced = shop.FrontCounter.Placed.First(p => p.Item.TryGet<ILiquidContainer>(out var lc) && lc.Contents.Volume == 0);
            check(shop.TryMove(ShopArea.FrontCounter, customPlaced.OriginIndex % shop.FrontCounter.Width,
                customPlaced.OriginIndex / shop.FrontCounter.Width, ShopArea.Counter, 0, 0), "move restocker bottle to counter");
            check(shop.TryQuoteTrade(customPlaced.Item, out var customDir, out long customPrice) &&
                customDir == TradeDirection.PlayerBuys && shop.TryTradeAt(customPlaced.Item, customDir, customPrice), "buy bottle from restocker visit");
            check(shop.CustomerStock.Count() == customBefore, "external IEmptyBottleRestocker still replenishes empty bottle");
            shop.Conversation.Close();
            shop.TryDismissCustomer();
        }
        finally
        {
            run.Unmount();
        }
    }

    private static void CheckMerchantStockHelpers(ContentRegistration content, Action<bool, string> check)
    {
        using var run = CreateRun(content);
        var shop = run.Shop;
        var account = shop.Get<NetworkAccount>();
        check(FirearmLicensing.GetGuaranteedChipIds(shop).Count == 0, "no guaranteed chips before gun_permit_i");

        account.GrantNetworkAccess(ResourceId.Parse("ps::network_upgrade/gun_permit_i"));
        var tier1 = FirearmLicensing.GetGuaranteedChipIds(shop);
        check(tier1.Count == FirearmLicensing.PermitIChipIds.Count && tier1.Distinct().Count() == tier1.Count,
            "gun_permit_i guarantees full deduplicated tier 1 chip set");

        var ownedChip = content.ItemFactory.Create(FirearmLicensing.PermitIChipIds[0]);
        check(shop.Counter.PlaceInFirstSpace(ownedChip), "place owned chip on counter");
        var afterOwned = FirearmLicensing.GetGuaranteedChipIds(shop);
        check(afterOwned.Count == tier1.Count - 1 && !afterOwned.Contains(FirearmLicensing.PermitIChipIds[0]),
            "guaranteed chip helper omits player-owned chip");

        account.GrantNetworkAccess(ResourceId.Parse("ps::network_upgrade/gun_permit_ii"));
        account.GrantNetworkAccess(ResourceId.Parse("ps::network_upgrade/gun_permit_iii"));
        var allTiers = FirearmLicensing.GetGuaranteedChipIds(shop);
        check(allTiers.Contains(FirearmLicensing.PermitIIChipIds[0]) && allTiers.Contains(FirearmLicensing.PermitIIIChipIds[0]),
            "tier 2 and 3 permits append their guaranteed chips");

        var lower = run.Player.Reputation.ForFaction(FactionRanks.Lower);
        lower.ChangeRaw(-lower.Amount);
        check(EquipmentSuppliers.GetExtraGunChance(shop, EquipmentSuppliers.SecondGunBaseChance) == 50 &&
            EquipmentSuppliers.GetExtraGunChance(shop, EquipmentSuppliers.ThirdGunBaseChance) == 25,
            "neutral extra gun chances");
        lower.ChangeRaw(-200);
        check(EquipmentSuppliers.GetExtraGunChance(shop, EquipmentSuppliers.SecondGunBaseChance) == 25 &&
            EquipmentSuppliers.GetExtraGunChance(shop, EquipmentSuppliers.ThirdGunBaseChance) == 13,
            "extra gun chances clamp at lower floor");
        lower.ChangeRaw(400);
        check(EquipmentSuppliers.GetExtraGunChance(shop, EquipmentSuppliers.SecondGunBaseChance) == 100 &&
            EquipmentSuppliers.GetExtraGunChance(shop, EquipmentSuppliers.ThirdGunBaseChance) == 100,
            "extra gun chances clamp at 100");

        int[] days = { 1, 14, 15, 39, 40, 74, 75, 100 };
        int[] expectedTiers = { 0, 0, 1, 1, 2, 2, 3, 3 };
        for (int i = 0; i < days.Length; i++)
            check(SupplierSign.GetMaterialTier(days[i]) == expectedTiers[i], "material tier on day " + days[i]);
    }

    private static void CheckNewPerks(ContentRegistration content, ItemRuntimeContext runtime, Action<bool, string> check)
    {
        using (var stashRun = CreateRun(content, "apprentice", "secret_stash"))
        {
            var bays = stashRun.Shop.OwnedItems().Where(i => i.Definition.Id.Id == "smuggler_bay_mini").ToList();
            check(bays.Count == 1, "secret_stash grants one smuggler_bay_mini");
            check(bays[0].TryGet<IItemCondition>(out var cond) && cond.Shabby, "secret_stash bay is shabby");
        }

        using (var connRun = CreateRun(content, "apprentice", "supplier_connection"))
        {
            var shop = connRun.Shop;
            var account = shop.Get<NetworkAccount>();
            var flags = connRun.Player.Get<StoryFlags>();
            foreach (var (id, cardId) in SupplierContacts.BuiltInSuppliers)
            {
                check(account.HasNetworkUpgrade(new ResourceId("ps", "network_upgrade", id)), "unlocks supplier " + id);
                check(shop.OwnedItems().Count(i => i.Definition.Id.Id == cardId) == 1, "grants single business card " + cardId);
                check(flags.Get<bool>("supplier." + id + ".introduced"), "marks supplier introduced without sample: " + id);
            }
            check(SupplierContacts.ComputeDeliveryDelay(shop, 1) == 0, "before shutter opens delay floor is 0");
            check(SupplierContacts.ComputeDeliveryDelay(shop, 2) == 1, "size-2 delay drops from 2 to 1");
            check(SupplierContacts.ComputeDeliveryDelay(shop, 3) == 2, "delay decreases by 1 day");
            connRun.Mount(runtime);
            shop.Mount(runtime);
            try
            {
                shop.SetShutterOpen(true);
                check(shop.IsShutterOpen, "shutter opened for supplier_connection check");
                check(SupplierContacts.ComputeDeliveryDelay(shop, 1) == 1, "after shutter opens delay floor is 1");
            }
            finally
            {
                    connRun.Unmount();
            }
        }

        var perkDef = content.Perks.Get(ResourceId.Parse("ps::perk/night_eating"));
        check(perkDef.Starting.MindEditable,
            "night_eating perk is mind-editable");

        using (var inactiveRun = CreateRun(content))
        {
            var state = inactiveRun.Player.Get<INightEatingState>();
            check(state.Balance == NightEatingState.StartKcal && state.TriggerChance == 0, "initial night eating balance");
            state.SettleNight(inactiveRun.Shop, new Random(1));
            check(state.Balance == NightEatingState.StartKcal, "inactive night_eating does not burn calories");
            var chew = content.ItemFactory.Create("ps::item/zerochew");
            check(inactiveRun.Shop.Counter.PlaceInFirstSpace(chew), "place zerochew");
            check(!chew.Get<IPlayerItemUse>().CanUse(inactiveRun.Player), "zerochew unusable without night_eating perk");
        }

        using (var nightRun = CreateRun(content, "apprentice", "night_eating"))
        {
            var shop = nightRun.Shop;
            foreach (var existing in shop.OwnedItems().Where(i => NightEatingState.GetCalories(i) > 0).ToList())
                existing.Destroy();
            var state = nightRun.Player.Get<INightEatingState>();
            var rng = new Random(42);
            check(state.SettleNight(shop, rng) == null && state.Balance == 0 && state.TriggerChance == 0, "night 1 burns to 0");
            state.SettleNight(shop, new Random(0));
            check(state.Balance == -200 && state.TriggerChance == 20, "night 2 burns to -200 (20%)");
            for (int i = 0; i < 6; i++) state.SettleNight(shop, rng);
            check(state.Balance == -NightEatingState.MaxDeficitKcal && state.TriggerChance == 100,
                "empty shop deficit clamps at -1000 (100%)");

            var protectedItem = content.ItemFactory.Create("ps::item/gamblers_coin");
            check(shop.Counter.PlaceInFirstSpace(protectedItem), "place protected item");
            var snack = content.ItemFactory.Create("ps::item/zerochew");
            check(NightEatingState.GetCalories(shop, protectedItem) == 0, "protected_property excluded from night eating");
            check(state.SettleNight(shop, rng) == null && protectedItem.Lifecycle == ItemLifecycle.Alive,
                "protected_property is not eaten");

            var rawCrate = content.ItemFactory.Create("ps::item/sec_box");
            rawCrate.Get<ILockableStorage>().Unlock();
            var lockedSnack = content.ItemFactory.Create("ps::item/zerochew");
            check(rawCrate.Storage.TryPutItem(lockedSnack, rawCrate.Storage.FindInput(lockedSnack)), "put snack inside crate");
            var crateJson = content.ItemFactory.Save(rawCrate);
            rawCrate.Destroy();
            crateJson.Descendants().OfType<JProperty>().Single(p => p.Name == "locked").Value = true;
            var lockedCrate = content.ItemFactory.Restore(crateJson);
            check(((ILockableStorage)lockedCrate.Storage).IsLocked && shop.Counter.PlaceInFirstSpace(lockedCrate),
                "place relocked crate containing snack on counter");
            var rat = content.ItemFactory.Create("ps::item/rat");
            check(NightEatingState.GetCalories(shop, rat) == 0, "animals excluded from night eating");
            check(state.SettleNight(shop, rng) == null, "snack inside locked crate is skipped during night eating");
            rat.Destroy();
            lockedCrate.Destroy();

            int reportBefore = shop.Get<ShopNightServices>().NightReportLines().Count();
            check(shop.Counter.PlaceInFirstSpace(snack), "place zerochew on counter");
            bool readableAtReport = false;
            state.ItemConsumed += (_, consumed, _) =>
            {
                readableAtReport = consumed.TryGet<IItemUnitCount>(out var copies) && copies.UnitCount == 1 &&
                    copies.TryReserveOne() == null;
            };
            var eaten = state.SettleNight(shop, rng);
            check(readableAtReport, "report sees a readable final serving exclusively reserved for this meal");
            check(ReferenceEquals(eaten, snack) && snack.Lifecycle != ItemLifecycle.Alive, "zerochew eaten at 100% chance");
            check(state.Balance == -NightEatingState.MaxDeficitKcal + NightEatingState.ZeroChewKcal,
                "eating restores item calories");
            check(shop.Get<ShopNightServices>().NightReportLines().Count() == reportBefore + 1,
                "eating logs a night report entry");

            var heldChew = content.ItemFactory.Create("ps::item/zerochew");
            check(!heldChew.Get<IPlayerItemUse>().CanUse(nightRun.Player), "unheld zerochew cannot be used");
            check(shop.Counter.PlaceInFirstSpace(heldChew), "place held zerochew");
            check(heldChew.Get<IPlayerItemUse>().TryUse(nightRun.Player) && heldChew.Lifecycle != ItemLifecycle.Alive,
                "held zerochew consumable triggers when perk active");
            check(state.Balance == 200, "zerochew adds +600 kcal");

            state.AddCalories(5000);
            check(state.Balance == NightEatingState.MaxKcal, "calorie reserve clamps at MaxKcal");

            using var restored = GameRun.Restore(nightRun.SaveData(), content);
            check(restored.Player.Get<INightEatingState>().Balance == NightEatingState.MaxKcal,
                "night eating balance round-trips through save/restore");
        }
    }

    private static void CheckFlowExtensions(ContentRegistration baselineContent, EventBus bus, Action<bool, string> check)
    {
        var extMod = new SyntheticFlowExtensionMod();
        var extended = new ContentRegistration(new ItemRegistry(), bus);
        extended.Load(new ContentMod[] { new BaseGameContent(), extMod });

        using var baseRun = CreateRun(baselineContent);
        using var extRun = CreateRun(extended, "apprentice", "night_eating");
        using var otherCassette = extended.ItemFactory.Create("example::item/cassette1");
        extRun.Shop.RestoreItem(otherCassette, ShopArea.Counter);
        using var storedCassette = extended.ItemFactory.Create("ps::item/cassette1");
        using var foreignCassette = baselineContent.ItemFactory.Create("ps::item/cassette2");
        baseRun.Shop.RestoreItem(foreignCassette, ShopArea.Counter);
        void VisitStored(Action<IGameItem> visit) { visit(storedCassette); visit(foreignCassette); }
        extRun.Shop.CollectingNightItems += VisitStored;
        check(!CassetteCatalog.GetOwnedCassetteIds(extRun.Shop).Contains("cassette1"),
            "a third-party track with the same local ID and nightly simulation alone do not claim a vanilla tape");
        extRun.Shop.CollectingStoredPlayerItems += VisitStored;
        var ownedTapes = CassetteCatalog.GetOwnedCassetteIds(extRun.Shop);
        check(ownedTapes.Contains("cassette1") && !ownedTapes.Contains("cassette2"),
            "stored player property counts for duplicate protection, while another shop's tape stays independent");
        extRun.Shop.CollectingStoredPlayerItems -= VisitStored;
        extRun.Shop.CollectingNightItems -= VisitStored;
        check(!CassetteCatalog.RollUnownedCassetteForSale(extRun.Shop, 100, CassetteCatalog.StatePristine, new Random(1)),
            "without an active customer a cassette offer reports rejection");
        var extWater = extRun.Shop.Get<IShopWaterSourceSelector>();
        check(extWater.ActiveSourceId?.Equals(SyntheticFlowExtensionMod.SpringWaterSource) == true &&
            extWater.Purity == 9800 && extWater.ReadActiveFixtureText(extRun.Shop.Texts) == "Spring Line",
            "BuiltInFlows.ShopWaterSources registers priority-ordered declarative faucet source");
        check(baseRun.Shop.Get<IShopWaterSourceSelector>().ActiveSourceId == null,
            "ShopWaterSources stays isolated to its ContentRegistration");
        var purityModSource = new object();
        var baseSupply = baseRun.Shop.Get<ShopWaterSupply>();
        int baseGutter = baseSupply.GutterPurity.BaseValue;
        baseSupply.GutterPurity.SetModifier(purityModSource, 125);
        check(baseSupply.GutterPurity.Value == baseGutter + 125, "ShopWaterSupply.GutterPurity accepts additive modifiers");
        baseSupply.GutterPurity.RemoveModifier(purityModSource);
        check(baseSupply.GutterPurity.Value == baseGutter, "removing GutterPurity modifier restores base purity");

        check(EquipmentSuppliers.GetExtraGunChance(extRun.Shop, EquipmentSuppliers.SecondGunBaseChance) ==
            EquipmentSuppliers.GetExtraGunChance(baseRun.Shop, EquipmentSuppliers.SecondGunBaseChance) + 7,
            "EquipmentSupplyPolicyDefinition.ComputeExtraGunChance HandlerSlot intercepts chance");
        check(SupplierContacts.ComputeDeliveryDelay(extRun.Shop, 1) == 3 &&
            SupplierContacts.ComputeDeliveryDelay(baseRun.Shop, 1) == 1,
            "EquipmentSupplyPolicyDefinition.ComputeSupplierDeliveryDelay HandlerSlot intercepts delay");
        check(SupplierSign.GetMaterialTier(extRun.Shop, 1) == 1 && SupplierSign.GetMaterialTier(baseRun.Shop, 1) == 0,
            "EquipmentSupplyPolicyDefinition.ResolveMaterialTier HandlerSlot intercepts tier");
        int introBefore = extMod.IntroducedCallbacks;
        SupplierContacts.IntroduceAllWithoutSamples(extRun.Shop);
        check(extMod.IntroducedCallbacks == introBefore + 1, "OnIntroduceSuppliers HandlerSlot fires during supplier introduction");

        var baseAccount = baseRun.Shop.Get<NetworkAccount>();
        var extAccount = extRun.Shop.Get<NetworkAccount>();
        var waterTrader = new ResourceId("ps", "network_upgrade", "water_trader");
        var permit1 = new ResourceId("ps", "network_upgrade", "gun_permit_i");

        extAccount.GrantNetworkAccess(waterTrader);
        var beforePermit = FirearmLicensing.GetGuaranteedChipIds(extRun.Shop);
        check(beforePermit.Contains(SyntheticFlowExtensionMod.WaterUpgradeChip) &&
            !beforePermit.Contains(SyntheticFlowExtensionMod.Tier1ExtraChip),
            "custom RequiredUpgrade chip registered via BuiltInFlows.PermitGuaranteedChips unlocks independently");

        extAccount.GrantNetworkAccess(permit1);
        baseAccount.GrantNetworkAccess(permit1);
        baseAccount.GrantNetworkAccess(waterTrader);
        check(FirearmLicensing.GetGuaranteedChipIds(extRun.Shop).Contains(SyntheticFlowExtensionMod.Tier1ExtraChip),
            "tier 1 chip registered via BuiltInFlows.PermitGuaranteedChips is included in extended registration");
        var baseChips = FirearmLicensing.GetGuaranteedChipIds(baseRun.Shop);
        check(!baseChips.Contains(SyntheticFlowExtensionMod.Tier1ExtraChip) &&
            !baseChips.Contains(SyntheticFlowExtensionMod.WaterUpgradeChip),
            "PermitGuaranteedChips entries stay isolated to their ContentRegistration");

        using var extTablet = extended.ItemFactory.Create("ps::item/water_tablet");
        using var extProtected = extended.ItemFactory.Create("ps::item/gamblers_coin");
        using var baseTablet = baselineContent.ItemFactory.Create("ps::item/water_tablet");
        check(NightEatingState.GetCalories(extRun.Shop, extTablet) == 750,
            "BuiltInFlows.NightEatingCalorieRules evaluates higher priority rule first");
        check(NightEatingState.GetCalories(extRun.Shop, extProtected) == 0,
            "protected_property remains excluded even when matched by a NightEatingCalorieRule");
        check(NightEatingState.GetCalories(baseRun.Shop, baseTablet) == 0,
            "NightEatingCalorieRules stay isolated to their ContentRegistration");

        var nightState = extRun.Player.Get<INightEatingState>();
        var modSource = new object();
        nightState.BurnPerNight.SetModifier(modSource, 300);
        nightState.MaxReserve.SetModifier(modSource, 1000);
        nightState.MaxDeficit.SetModifier(modSource, 500);
        nightState.ChanceStepSize.SetModifier(modSource, -200);
        nightState.AddCalories(2800);
        check(nightState.Balance == 3000, "INightEatingState.MaxReserve modifier raises calorie cap");
        nightState.SettleNight(extRun.Shop, new Random(1));
        check(nightState.Balance == 2500, "INightEatingState.BurnPerNight modifier increases nightly burn");
        nightState.ChanceStepSize.RemoveModifier(modSource);
        foreach (var existing in extRun.Shop.OwnedItems().Where(i => NightEatingState.GetCalories(extRun.Shop, i) > 0).ToList())
            existing.Destroy();
        for (int i = 0; i < 10; i++) nightState.SettleNight(extRun.Shop, new Random(1));
        check(nightState.Balance == -1500, "INightEatingState.MaxDeficit modifier expands deficit floor");
        nightState.ChanceStepSize.SetModifier(modSource, -200);
        check(nightState.TriggerChance == 0, "non-positive effective ChanceStepSize safely yields 0% without dividing by zero");
        nightState.ChanceStepSize.RemoveModifier(modSource);
        int eventFired = 0;
        nightState.ItemConsumed += (_, _, kcal) => eventFired += kcal;
        var tabletMeal = extended.ItemFactory.Create("ps::item/water_tablet");
        check(extRun.Shop.Counter.PlaceInFirstSpace(tabletMeal), "place flow-scored meal");
        using var otherRun = CreateRun(extended, "apprentice", "night_eating");
        var foreignMeal = extended.ItemFactory.Create("ps::item/water_tablet");
        otherRun.Shop.RestoreItem(foreignMeal, ShopArea.Counter);
        int originalBalance = nightState.Balance;
        check(nightState.SettleNight(otherRun.Shop) == null && nightState.Balance == originalBalance,
            "a player's night state cannot operate on another shop's property");
        extMod.OverrideMeal = () => (foreignMeal, 750);
        check(nightState.SettleNight(extRun.Shop, new Random(1)) == null && otherRun.Player.HeldItems.Contains(foreignMeal),
            "external selection cannot consume another player's meal");
        extMod.OverrideMeal = () => (tabletMeal, 9999);
        check(nightState.SettleNight(extRun.Shop, new Random(1)) == null && extRun.Player.HeldItems.Contains(tabletMeal),
            "external selection must retain the candidate's evaluated calories");
        extMod.OverrideMeal = null;
        int policyBefore = extMod.PolicyConsumedCallbacks;
        check(ReferenceEquals(nightState.SettleNight(extRun.Shop, new Random(1)), tabletMeal) &&
            extMod.PolicyConsumedCallbacks == policyBefore + 1 && eventFired == 750,
            "NightEatingPolicyDefinition.OnItemConsumed and INightEatingState.ItemConsumed both fire");
        var refusal = extended.ItemFactory.Create("example::item/refusing_ration");
        extRun.Shop.RestoreItem(refusal, ShopArea.Counter);
        extMod.OverrideMeal = () => (refusal, 500);
        int beforeRefusal = nightState.Balance;
        int callsBeforeRefusal = extMod.PolicyConsumedCallbacks;
        check(nightState.SettleNight(extRun.Shop, new FixedNightRoll()) == null &&
            nightState.Balance == Math.Max(-nightState.MaxDeficit.Value, beforeRefusal - nightState.BurnPerNight.Value) &&
            extMod.PolicyConsumedCallbacks == callsBeforeRefusal && extRun.Player.HeldItems.Contains(refusal) &&
            refusal.Get<IItemUnitCount>().UnitCount == 2, "external rejected consumption leaves servings, credit and callbacks intact");
        refusal.Destroy();
        extMod.OverrideMeal = null;
        var error = new ApplicationException("meal notification failure");
        var nextMeal = extended.ItemFactory.Create("ps::item/water_tablet");
        extRun.Shop.RestoreItem(nextMeal, ShopArea.Counter);
        nightState.ItemConsumed += (session, food, kcal) =>
        {
            check(nightState.SettleNight(session) == null, "a callback cannot consume a second meal");
            throw error;
        };
        int beforeError = nightState.Balance;
        try { nightState.SettleNight(extRun.Shop, new Random(1)); throw new Exception("observer did not run"); }
        catch (ApplicationException thrown) when (ReferenceEquals(error, thrown)) { }
        check(nextMeal.Lifecycle == ItemLifecycle.Destroyed &&
            nightState.Balance == Math.Max(-nightState.MaxDeficit.Value, beforeError - nightState.BurnPerNight.Value) + 750,
            "notification failure preserves the single caloric payment");
        nightState.BurnPerNight.RemoveModifier(modSource);
        nightState.MaxReserve.RemoveModifier(modSource);
        nightState.MaxDeficit.RemoveModifier(modSource);
    }

    private static void CheckLayoutAndStockingAhead(ContentRegistration content, ItemRuntimeContext runtime, Action<bool, string> check)
    {
        check(MerchantStageLayout.ComputeFittedCounterHeight(0, 0, 200, 250, 100, 100, 20, 16, 21) == 21,
            "disjoint bag leaves counter height unchanged");
        check(MerchantStageLayout.ComputeFittedCounterHeight(0, 0, 200, 50, 260, 100, 20, 16, 21) == 14,
            "overlapping bag clamps height respecting chromeHeight and bagGap=4");
        check(MerchantStageLayout.ComputeFittedCounterHeight(0, 0, 200, 50, 100, 100, 20, 16, 21) == 10,
            "high overlapping bag clamps at minHeight=10");
        check(MerchantStageLayout.ComputeFittedCounterHeight(0, 0, 200, 50, 100, 100, 20, 0, 21) == 21,
            "non-positive cell size leaves height unchanged");

        using var run = CreateRun(content, "water_merchant");
        var shop = run.Shop;
        run.Mount(runtime);
        shop.Mount(runtime);
        try
        {
            run.Player.AddCredits(5000);
            int offersDuringStaging = 0, offersOnAdopt = 0;
            bool sawNullVisit = false;
            using var sub = shop.StockOffered.Subscribe(offer =>
            {
                if (offer.Visit == null) sawNullVisit = true;
                if (shop.IsStockingAhead) offersDuringStaging++;
                else offersOnAdopt++;
            });

            check(!shop.IsStockingAhead && !shop.OfferCounterItem(StockItem.Item("water_jug")),
                "OfferCounterItem rejected with no visit outside BeginStockingAhead");
            // Out-of-order disposal of nested scopes must not stick IsStockingAhead=true.
            var outer = shop.BeginStockingAhead();
            var inner = shop.BeginStockingAhead();
            check(shop.OfferCounterItem(StockItem.Item("water_jug")), "stage preliminary item");
            outer.Dispose();
            check(shop.IsStockingAhead, "outer dispose alone keeps inner scope counted");
            inner.Dispose();
            check(!shop.IsStockingAhead, "out-of-order inner dispose restores IsStockingAhead to false");

            // Re-entering BeginStockingAhead withdraws previous staged stock instead of stranding overflow pages.
            using (shop.BeginStockingAhead())
            {
                check(shop.CustomerStock.Count() == 0 && shop.MerchantStockPageCount == 1,
                    "re-entering BeginStockingAhead clears prior staged stock and resets page count");
                for (int i = 0; i < 40; i++)
                    check(shop.OfferCounterItem(StockItem.Item("water_jug")), "stage overflow item " + i);
                int pagesBeforeNested = shop.MerchantStockPageCount;
                check(pagesBeforeNested >= 2, "ahead-of-visit staging creates multiple stock pages");
                using (shop.BeginStockingAhead())
                    check(shop.IsStockingAhead && shop.MerchantStockPageCount == pagesBeforeNested,
                        "nested BeginStockingAhead preserves staged pages");
                check(shop.IsStockingAhead, "disposing nested scope keeps outer scope active");
            }
            check(!shop.IsStockingAhead && offersDuringStaging == 0 && !sawNullVisit,
                "StockOffered is suppressed while staging without an active visit");
            shop.SetShutterOpen(true);
            check(shop.IsShutterOpen, "shutter opened for stocking-ahead check");
            shop.QueueCustomer(new ShopVisit(OpeningSchedule.Customer("thirstySpacer")), next: true);
            check(shop.TryCallNextCustomer(), "activate visit after staging");
            bool threwDuringTrade = false;
            try { shop.BeginStockingAhead(); }
            catch (InvalidOperationException) { threwDuringTrade = true; }
            check(threwDuringTrade, "BeginStockingAhead rejects entry while a trade session is active");
            check(shop.AdoptStockPages() >= 2 && offersOnAdopt >= 40 && !sawNullVisit,
                "AdoptStockPages adopts staged multi-page offers and emits StockOffered with active visit");
            while (shop.Conversation.IsActive) shop.Conversation.Advance();
            foreach (var existing in shop.Counter.Placed.Select(p => p.Item).ToList()) existing.Destroy();
            var stagedPlaced = shop.FrontCounter.Placed.First(p => p.Item.Definition.Id.Id == "water_jug");
            check(shop.TryMove(ShopArea.FrontCounter, stagedPlaced.OriginIndex % shop.FrontCounter.Width,
                stagedPlaced.OriginIndex / shop.FrontCounter.Width, ShopArea.Counter, 0, 0) &&
                shop.TryQuoteTrade(stagedPlaced.Item, out var stagedDir, out long stagedPrice) &&
                stagedDir == TradeDirection.PlayerBuys &&
                shop.TryTradeAt(stagedPlaced.Item, stagedDir, stagedPrice),
                "staged offer can be quoted and bought after AdoptStockPages");
        }
        finally
        {
            run.Unmount();
        }
    }
}
