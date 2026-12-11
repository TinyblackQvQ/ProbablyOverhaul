using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Players;
// TEMP-PARITY: REV13 MiscItemDirectory, StoreClientList.PlaceSupplierInventory and StoreShutterButton.
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

internal static partial class Rev13ReviewChecks
{
    private static void CheckCatalogItems(ContentRegistration content, ItemRuntimeContext runtime)
    {
        for (int n = 1; n <= 14; n++)
            foreach (var (suffix, price) in new[] { ("", 150), ("l", 70), ("d", 35) })
            {
                var tape = content.ItemFactory.Create(Id("item/cassette" + n + suffix));
                Check(tape.UnitValue == price && tape.Get<IMusicCassette>().Track.Equals(Id("sound/track" + n + suffix)) &&
                    tape.Categories.Contains(Id("category/luxury_item")) == (suffix == ""), "Wrong tape " + n + suffix);
                tape.Destroy();
            }

        for (int size = 0; size < 3; size++)
        {
            var cap = content.ItemFactory.Create(Id("item/dream_cap"));
            cap.Get<ISizedProduce>().SetSize((ProduceSize)size);
            var original = cap.Description;
            cap.Get<IMealCap>().MakeEdible();
            var restored = content.ItemFactory.Restore(content.ItemFactory.Save(cap));
            Check(cap.Description != original && restored.Description == cap.Description &&
                restored.Categories.Contains(Id("category/food")) && !restored.Categories.Contains(Id("category/chemical_supplies")) &&
                restored.UnitValue == new[] { 13, 19, 27 }[size], "Edible harvest " + size);
            cap.Destroy();
            restored.Destroy();
        }

        foreach (var (day, supplier) in new[] { (6, ""), (7, "supplierIntro"), (14, "supplier"), (126, "supplier") })
        {
            using var run = NewRun(content, "apprentice", "normal", true);
            run.Mount(runtime);
            run.Shop.Mount(runtime);
            run.SetDay(day);
            if (day == 126)
                foreach (var access in new[] { "water_trader", "winemaker", "retired_farmer", "retired_chemist" })
                    run.Shop.Get<NetworkAccount>().GrantNetworkAccess(Id("network_upgrade/" + access));
            run.Shop.Get<ShopStorefront>().SetShutterOpen(true);
            var snapshot = run.SaveData();
            var queue = (JArray)snapshot["shop"]["waiting"];
            var sellers = queue?.Where(v => ((string)v["customer"]).EndsWith("/supplier") ||
                ((string)v["customer"]).EndsWith("/supplierIntro")).ToArray() ?? new JToken[0];
            Check(sellers.Length == (supplier.Length == 0 ? 0 : 1), "Supplier schedule " + day);
            if (sellers.Length == 0) continue;
            Check((string)sellers[0]["customer"] == Id("customer/" + supplier).FullId, "Wrong scheduled supplier");
            snapshot["shop"]["waiting"] = new JArray(sellers[0]);
            using var resumed = GameRun.Restore(snapshot, content);
            resumed.Mount(runtime);
            var shop = resumed.Shop;
            shop.Mount(runtime);
            Check(shop.Get<ShopVisitQueue>().TryCallNext() && !VisitTradeStock.Items(shop.CurrentVisit).Any(), "Supplier stock before dialogue");
            for (int line = 0; line < (day == 7 ? 3 : 2); line++)
                Check(shop.Get<DialogueSession>().Advance(), "Supplier dialogue");
            var tapes = VisitTradeStock.Items(shop.CurrentVisit).Where(it => it.TryGet<IMusicCassette>(out _)).ToArray();
            Check(tapes.Any(it => it.Definition.Id.Id.EndsWith("d")) && VisitTradeStock.Items(shop.CurrentVisit).Count(it => it.Definition.Id.Id == "printer_plastic") == 4,
                "Supplier stock after dialogue");
            if (day == 126)
            {
                var stock = VisitTradeStock.Items(shop.CurrentVisit).ToLookup(it => it.Definition.Id.Id);
                Check(tapes.Length == 3 && stock["wine_bottle"].Count() == 3 && stock["50ml_cylinder"].Count() == 1,
                    "Late supplier stock with all four connections");
                Check(stock["water_test_container"].Count() == 2 &&
                    stock["water_test_container"].All(box => box.Components.Contents.PhysicalChildren.Count() == 10) &&
                    stock["nutrifruit_seed_packet"].Single().Components.Contents.PhysicalChildren.Count() == 9,
                    "Supplier delivered empty or incomplete packages");
            }
        }

        using var farm = NewRun(content, "apprentice", "normal", true);
        farm.Mount(runtime);
        farm.Shop.Mount(runtime);
        var ledger = HarvestLedger.For(farm.Shop.Counter);
        for (int count = 0; count < 99; count++) ledger.RecordAnimalButchered();
        farm.Shop.Get<ShopStorefront>().SetShutterOpen(true);
        ledger.RecordAnimalButchered();
        int Knives(ShopSession shop) => shop.FrontCounter.Placed.Count(p => p.Item.Definition.Id.Id == "skinning_knife");
        Check(Knives(farm.Shop) == 0, "Knife issued before the next opening");
        GameRun NextOpening(GameRun before)
        {
            var saved = before.SaveData();
            saved["shop"]["shutterOpen"] = false;
            var next = GameRun.Restore(saved, content);
            next.SetDay(before.Day + 1);
            next.Mount(runtime);
            next.Shop.Mount(runtime);
            next.Shop.Get<ShopStorefront>().SetShutterOpen(true);
            return next;
        }
        using var rewardMorning = NextOpening(farm);
        Check(Knives(rewardMorning.Shop) == 1, "Missing hundredth-animal reward");
        using var laterMorning = NextOpening(rewardMorning);
        Check(laterMorning.Player.Get<PlayerProperties>().Get(HarvestLedger.Total) == 100 && Knives(laterMorning.Shop) == 1, "Butcher reward repeated after restore");
        System.Console.WriteLine("REV13 catalog: 42 tape variants, weekly supplier dialogue and unlocked stock, three edible harvest sizes and one-time knife delivery passed.");
    }
}
