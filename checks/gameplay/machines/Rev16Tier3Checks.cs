using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

internal static class Rev16Tier3Checks
{
    internal static void Run(ContentRegistration content, Action<bool, string> check)
    {
        var factory = content.ItemFactory;
        IGameItem Create(string id) => factory.Create("ps::item/" + id);

        check(ReactorUpgradeGraph.Nodes.Count == 12 && ReactorUpgradeGraph.TotalLevels == 36,
            "reactor graph declares 12 nodes / 36 total levels");

        // 1. Reactor upgrade graph gating, battery expansion, junk repair loss reduction, and v2 persistence.
        using (var reactor = Create("makeshift_reactor"))
        {
            var r = reactor.Get<ILocalReactor>();
            var drop = reactor.Get<IItemDropTarget>().OnDropItem;
            bool TryDrop(IGameItem item) => drop.Invoke(item, ItemDropPhase.Use) == ItemDropResult.Accept;
            check(r.MaxStoredEnergy == 250 && r.StoredEnergy == 0 && r.GenerationPerNight == 10 &&
                  r.Decay == 18 && r.ChargePerNight == 1 && r.JunkMaxLoss == 5,
                "reactor starts with 100-rev16 defaults");
            check(r.IsNodeAvailable("integrity_1") && !r.IsNodeAvailable("integrity_2") &&
                  !r.IsNodeAvailable("charge_1") && !r.IsNodeAvailable("junk_repair"),
                "only integrity_1 is initially unlocked");

            for (int i = 0; i < 6; i++)
            {
                using var part = Create("common_electronic");
                check(TryDrop(part) && part.Lifecycle == ItemLifecycle.Destroyed, "electronic grants reactor point");
            }
            check(r.UpgradePoints == 6 && r.AssignedLevels == 0, "points accumulate before spending");
            for (int i = 0; i < 4; i++) check(r.TrySpendPoint("integrity_1"), "spend integrity_1 " + i);
            check(!r.IsNodeAvailable("charge_1") && !r.IsNodeAvailable("junk_repair"),
                "children stay locked while parent is 4/5");
            check(r.TrySpendPoint("integrity_1") && r.IsNodeAvailable("charge_1") &&
                  r.IsNodeAvailable("integrity_2") && r.IsNodeAvailable("junk_repair"),
                "children unlock once integrity_1 reaches 5/5");
            check(r.TrySpendPoint("charge_1") && r.ChargePerNight == 2 && r.IsNodeAvailable("generation_1"),
                "charge_1 boosts charge and unlocks generation_1");

            // Junk loss reduction: bring junk_repair to 5/5.
            for (int i = 0; i < 5; i++)
            {
                using var part = Create("common_electronic");
                check(TryDrop(part) && r.TrySpendPoint("junk_repair"), "level junk_repair " + i);
            }
            check(r.JunkMaxLoss == 0, "junk_repair 5/5 zeroes junk max integrity loss");
            ((IItemStateComponent)r).ReadData(new JObject
            {
                ["health"] = 60, ["capacity"] = 100, ["waste"] = 0, ["points"] = r.UpgradePoints,
                ["energy"] = 0, ["maxEnergy"] = 250,
                ["nodes"] = new JObject { ["integrity_1"] = 5, ["charge_1"] = 1, ["junk_repair"] = 5 }
            }, 2);
            check(r.TryRepair(30, 5) && r.Integrity == 90 && r.MaxIntegrity == 100,
                "junk repair with junk_repair 5/5 restores 30 without lowering max integrity");

            // Expand max storage via energy_credit (+100) and energy_credit_ext (+250); reject disposable/hypertech.
            using (var cell = Create("energy_credit"))
            {
                check(cell.Get<IItemPower>().TrySupply(40), "drain cell to 60 kJ");
                check(TryDrop(cell) && cell.Lifecycle == ItemLifecycle.Destroyed, "accept energy_credit");
                check(r.MaxStoredEnergy == 350 && r.StoredEnergy == 60, "energy_credit expands max +100 and keeps 60 kJ");
            }
            using (var ext = Create("energy_credit_ext"))
            {
                check(TryDrop(ext) && ext.Lifecycle == ItemLifecycle.Destroyed, "accept energy_credit_ext");
                check(r.MaxStoredEnergy == 600 && r.StoredEnergy == 310, "energy_credit_ext expands max +250 and keeps 250 kJ");
            }
            using (var disp = Create("energy_credit_dis"))
                check(!r.CanAddPowerCell(disp) && !TryDrop(disp), "disposable cell rejected");
            using (var hyp = Create("energy_credit_hyp"))
                check(!r.CanAddPowerCell(hyp) && !TryDrop(hyp), "hypertech cell rejected");

            // Point cap: fill remaining 25 points (11 already spent), reject 37th.
            for (int i = 0; i < 25; i++)
            {
                using var part = Create("common_electronic");
                check(TryDrop(part), "accept point up to total graph capacity");
            }
            using (var extra = Create("common_electronic"))
                check(!TryDrop(extra) && extra.Lifecycle == ItemLifecycle.Alive, "reject electronic beyond 36 total");

            // Save/restore v2 round-trip.
            var saved = factory.Save(reactor);
            using var restored = factory.Restore(saved);
            var rr = restored.Get<ILocalReactor>();
            check(rr.MaxStoredEnergy == 600 && rr.StoredEnergy == 310 && rr.AssignedLevels == 11 &&
                  rr.UpgradePoints == 25 && rr.Decay == 13 && rr.ChargePerNight == 2 && rr.JunkMaxLoss == 0,
                "reactor v2 state round-trips");
        }

        // 2. Legacy v1 migration.
        using (var legacy = Create("makeshift_reactor"))
        {
            var state = (IItemStateComponent)legacy.Get<ILocalReactor>();
            state.ReadData(new JObject { ["health"] = 80, ["capacity"] = 95, ["upgrades"] = 12, ["waste"] = 40 }, 1);
            var lr = legacy.Get<ILocalReactor>();
            check(lr.Integrity == 80 && lr.MaxIntegrity == 95 && lr.Decay == 6 && lr.ChargePerNight == 3 &&
                  lr.GetNodeLevel("integrity_1") == 5 && lr.GetNodeLevel("integrity_2") == 5 &&
                  lr.GetNodeLevel("integrity_3") == 2 && lr.GetNodeLevel("charge_1") == 1 &&
                  lr.GetNodeLevel("charge_2") == 1 && lr.MaxStoredEnergy == 250 && lr.StoredEnergy == 0,
                "legacy v1 reactor save migrates to equivalent v2 nodes");
        }

        // 3. Highest-rate-first ConverterBill offset at closing + zero-rate bucket protection + bucket save/restore.
        {
            var setup = new NewGameSetup(content.NewGame, content.Perks, false);
            check(setup.TrySelectScenario(ResourceId.Parse("ps::scenario/water_merchant")), "select scenario");
            setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
            using var run = GameRun.Create(setup.CreateRequest(), content);
            var shop = run.Shop;
            static bool PlaceAny(ShopGrid grid, IGameItem item)
            {
                for (int y = 0; y < grid.Height; y++)
                    for (int x = 0; x < grid.Width; x++)
                        if (grid.Place(item, x, y)) return true;
                return false;
            }
            var reactor = Create("makeshift_reactor");
            check(PlaceAny(shop.Storage, reactor), "place reactor in storage");
            var cell = Create("energy_credit");
            check(cell.Get<IItemPower>().TrySupply(85), "leave 15 kJ in battery");
            check(reactor.Get<ILocalReactor>().TryAddPowerCell(cell), "seed reactor with 15 kJ");
            check(LocalPower.AvailableStoredEnergy(shop) == 15, "shop reports 15 kJ stored");

            var account = shop.Get<IShopElectricityAccount>();
            check(account.TryRecord(10, 1.0m) && account.TryRecord(10, 1.5m) && account.TryRecord(20, 0m),
                "record multi-rate converter usage");
            check(account.AmountDue == 25, "gross amount due is 25 credits");
            long net = account.PreviewEnergyOffset(15, out long offsetUnits);
            check(offsetUnits == 15 && net == 5,
                $"highest-rate-first offset consumes 10@1.5 + 5@1.0 leaving 5 credits (got offset={offsetUnits}, net={net})");

            // Never consume stored energy for 0-rate buckets.
            long netLarge = account.PreviewEnergyOffset(100, out long offsetLarge);
            check(offsetLarge == 20 && netLarge == 0,
                $"free 0-rate kJ never consumes stored charge (got offset={offsetLarge}, net={netLarge})");

            // Bucket persistence through GameRun save/restore.
            var snap = run.SaveData();
            using var reopened = GameRun.Restore(snap, content);
            var rAccount = reopened.Shop.Get<IShopElectricityAccount>();
            check(rAccount.PreviewEnergyOffset(15, out long rOff) == 5 && rOff == 15,
                "rate buckets survive GameRun save/restore");

            // Junk repair with 0 loss after upgrading, and full closing offset drawing 15 kJ from reactor.
            reopened.Shop.Player.AddCredits(500);
            long beforeCredits = reopened.Shop.Player.Credits;
            var night = reopened.Shop.Get<ShopNightServices>();
            night.QuoteNightServices(false, out decimal totalQuote);
            var converterQuote = night.QuoteNightServices(false, out _).First(q => q.Service.Id.Id == "current_converter");
            check(converterQuote.Cost == 5, "closing quote shows net 5 credits after 15 kJ reactor offset");
            night.SettleServices();
            check(beforeCredits - reopened.Shop.Player.Credits == (long)totalQuote, "player charged exact quoted net total");
            check(LocalPower.AvailableStoredEnergy(reopened.Shop) == 0, "15 kJ drawn from reactor at closing");
            check(rAccount.AmountDue == 0 && rAccount.DayUnits == 0 && !rAccount.Suspended, "bill cleared after closing");
            check(night.NightReportLines().Any(line => line.Contains("15")), "night report logs reactor supply");
        }

        // 4. OutOfStockSign gating, DisplayCase requirement, inspectable-seller collapse, and persistence.
        {
            var setup = new NewGameSetup(content.NewGame, content.Perks, false);
            check(setup.TrySelectScenario(ResourceId.Parse("ps::scenario/water_merchant")), "select scenario for sign");
            setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
            using var run = GameRun.Create(setup.CreateRequest(), content);
            var shop = run.Shop;
            var sign = Create("sign_out_of_stock");
            var toggle = sign.Get<IOutOfStockSign>();
            toggle.SetOff(OutOfStockSign.WaterMerchant, true);
            toggle.SetOff("random_material_seller", true);
            toggle.SetOff(OutOfStockSign.InfoDealer, true);
            toggle.SetOff(OutOfStockSign.InspectableStamp, true);

            static bool PlaceSign(ShopGrid grid, IGameItem item)
            {
                for (int y = 0; y < grid.Height; y++)
                    for (int x = 0; x < grid.Width; x++)
                        if (grid.Place(item, x, y)) return true;
                return false;
            }
            check(PlaceSign(shop.Storage, sign), "place sign in storage");
            check(!OutOfStockSign.IsTurnedAway(shop, OutOfStockSign.WaterMerchant),
                "sign in storage does not block visitors");

            check(shop.Storage.Export(sign) && PlaceSign(shop.GetGrid(ShopArea.DisplayCase), sign),
                "move sign to display case");
            check(OutOfStockSign.IsTurnedAway(shop, OutOfStockSign.WaterMerchant), "blocks retired merchant");
            check(OutOfStockSign.IsTurnedAway(shop, OutOfStockSign.InfoDealer), "blocks info dealer");
            check(OutOfStockSign.IsRandomCustomerTurnedAway(shop, "junker") &&
                  OutOfStockSign.IsRandomCustomerTurnedAway(shop, "miner") &&
                  !OutOfStockSign.IsRandomCustomerTurnedAway(shop, "waterSeller"),
                "blocks random group members only");
            check(OutOfStockSign.IsRandomCustomerTurnedAway(shop, OutOfStockSign.StampSeller),
                "turning off stamp blocks scavStamp");

            var flags = shop.Player.Get<StoryFlags>();
            flags.Set(ShopStoryContent.StampsIntroduced, true);
            flags.Set("tutorial.visualInspectionIntroduced", true);
            flags.Set(InspectionSupplies.InjectorsIntroduced, false);
            check(!OutOfStockSign.IsInspectableSellerTurnedAway(shop),
                "scavInspectable stays active while cigarettes remain allowed");
            toggle.SetOff(OutOfStockSign.InspectableCigarette, true);
            check(OutOfStockSign.IsInspectableSellerTurnedAway(shop),
                "scavInspectable turns away once all unlocked inspectables are off");

            check(shop.Catalog.Results.Get(OutOfStockSign.Merchants).Any(m => m.EntryId == "example_merchant"),
                "external mod registered custom merchant on OutOfStockSign.Merchants");

            var saved = factory.Save(sign);
            using var restored = factory.Restore(saved);
            var rt = restored.Get<IOutOfStockSign>();
            check(rt.IsOff(OutOfStockSign.WaterMerchant) && rt.IsOff("random_material_seller") &&
                  rt.IsOff(OutOfStockSign.InspectableCigarette) && !rt.IsOff(OutOfStockSign.Farmer),
                "out-of-stock sign toggles round-trip");
        }
    }
}
