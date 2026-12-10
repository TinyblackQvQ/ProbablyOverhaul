using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;
using UnityEngine;
using GunModFit = ProbablyOverhaul.Manufacturing.GunModFit;
using GunModGunRule = ProbablyOverhaul.Manufacturing.GunModGunRule;
using GunModPlacement = ProbablyOverhaul.Manufacturing.GunModPlacement;
using GunOrderItemReward = ProbablyOverhaul.Shop.GunOrderItemReward;

internal static class Rev2M4FirearmsAndOrdersChecks
{
    private sealed class SyntheticGunMod : ContentMod
    {
        public SyntheticGunMod() : base("testgunmod") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.GunModPlacements, w =>
            {
                var contrib = new GunModPlacementContribution(new ResourceId("testgunmod", "gun_mod_placement", "rules"), "testgunmod");
                contrib.Placements.Add(new GunModPlacement
                {
                    Gun = "double_barrel_shotgun",
                    Mod = "barrel",
                    Sprite = "barrel_view",
                    X = 99,
                    Y = -4,
                    Orientation = 1,
                    Flip = true,
                    Layer = -2,
                    CellsW = 2,
                    CellsH = 1,
                    CellsX = 7,
                    CellsY = 0
                });
                w.Register(contrib);
            });
            plan.OnRegister(BuiltInFlows.GunModCalibers, w =>
                w.Register(new GunModCaliberDefinition(
                    new ResourceId("testgunmod", "gun_mod_caliber", "bipod_demo"),
                    StockItem.Item("bipod"),
                    new ResourceId("ps", "cartridge_family", "launcher"))));
        }
    }

    private sealed class TempEnv : IGunModEnvironment
    {
        public string ModsRootPath { get; }
        public IReadOnlyList<GunModLoadedMod> LoadedMods { get; }
        public TempEnv(string root, params GunModLoadedMod[] mods) { ModsRootPath = root; LoadedMods = mods; }
        public string LoadVanillaJson() => null;
        public Sprite FindSprite(string atlas, string spriteMod, string sprite) => null;
        public bool TryDescribeSprite(ResourceId spriteId, out string atlas, out string spriteMod, out string sprite)
        {
            atlas = string.Empty; spriteMod = string.Empty; sprite = string.Empty; return false;
        }
        public IReadOnlyList<(string Key, Sprite Sprite)> EnumerateSprites() => Array.Empty<(string, Sprite)>();
    }

    internal static void Run(Action<bool, string> check)
    {
        using var bus = new EventBus(e => throw e);
        var items = new ItemRegistry();
        var content = new ContentRegistration(items, bus);
        content.Load(new ContentMod[] { new BaseGameContent() });

        var placements = content.Results.Get(BuiltInFlows.GunModPlacements);
        check(placements.VanillaSource != null && placements.VanillaSource.Placements.Count == 116,
            $"embedded vanilla gun_mod_placements loaded (got {placements.VanillaSource?.Placements.Count})");
        check(GunModPlacementCodec.Serialize(placements.VanillaSource) == GunModPlacementRegistry.LoadEmbeddedVanillaJson().Replace("\r\n", "\n"),
            "vanilla gun_mod_placements round-trips byte-for-byte");

        // Sprite key parsing & pivot table
        GunModPlacementCodec.ParseSpriteKey("barrel_view", out var a1, out var m1, out var s1);
        check(a1 == "" && m1 == "" && s1 == "barrel_view", "default atlas sprite key");
        GunModPlacementCodec.ParseSpriteKey("Items/items_mod2:scope_view", out var a2, out var m2, out var s2);
        check(a2 == "Items/items_mod2" && m2 == "" && s2 == "scope_view", "explicit atlas sprite key");
        GunModPlacementCodec.ParseSpriteKey("mymod:custom_sight", out var a3, out var m3, out var s3);
        check(a3 == "" && m3 == "mymod" && s3 == "custom_sight", "mod sprite key");
        check(GunModPlacement.ComputePivot(0, false) == new Vector2(0f, 1f) &&
              GunModPlacement.ComputePivot(0, true) == new Vector2(1f, 1f) &&
              GunModPlacement.ComputePivot(1, false) == new Vector2(1f, 1f) &&
              GunModPlacement.ComputePivot(1, true) == new Vector2(0f, 1f) &&
              GunModPlacement.ComputePivot(2, false) == new Vector2(1f, 0f) &&
              GunModPlacement.ComputePivot(2, true) == new Vector2(0f, 0f) &&
              GunModPlacement.ComputePivot(3, false) == new Vector2(0f, 0f) &&
              GunModPlacement.ComputePivot(3, true) == new Vector2(1f, 0f),
            "CCW + flip pivot table matches upstream");

        // All 3 new guns, 2 frames, 6 mods, 10 chips registered
        string[] expectedIds =
        {
            "double_barrel_shotgun", "decker_smg", "stinger_smg",
            "stinger_smg_frame", "decker_smg_frame",
            "scope_variable", "scope_compact", "sight_ar_reflex", "grip_express", "double_barrel_stock", "double_barrel_pistol_grip",
            "printer_chip_double_barrel_stock", "printer_chip_double_barrel_pistol_grip", "printer_chip_grip_express",
            "printer_chip_scope_compact", "printer_chip_scope_variable", "printer_chip_sight_ar_reflex",
            "printer_chip_barrel", "printer_chip_stinger_smg_frame", "printer_chip_decker_smg_frame",
            "printer_chip_double_barrel_shotgun"
        };
        foreach (string id in expectedIds)
            check(items.TryGet(StockItem.Item(id), out _), $"item registered: {id}");

        var factory = content.ItemFactory;
        var stingerFrame = factory.Create(StockItem.Item("stinger_smg_frame"));
        var deckerFrame = factory.Create(StockItem.Item("decker_smg_frame"));
        check(stingerFrame.Shape.Grid.Width == 4 && stingerFrame.Shape.Grid.Height == 2 && stingerFrame.BaseUnitValue == 110, "stinger_smg_frame 4x2 val 110");
        check(deckerFrame.Shape.Grid.Width == 4 && deckerFrame.Shape.Grid.Height == 2 && deckerFrame.BaseUnitValue == 130, "decker_smg_frame 4x2 val 130");
        stingerFrame.Destroy();
        deckerFrame.Destroy();

        // Spacer manufacturer check
        var db = factory.Create(StockItem.Item("double_barrel_shotgun"));
        check(db.TryGet<IItemManufacturer>(out var dbMaker) && dbMaker.Id.Id == "spacer", "double_barrel_shotgun manufacturer spacer");
        check(db.Shape.Grid.Width == 7 && db.Shape.Grid.Height == 2 && db.BaseUnitValue == 100, "double_barrel_shotgun 7x2 val 100");
        check(db.TryGet<IPrintedProduct>(out _), "double_barrel_shotgun implements IPrintedProduct");

        // Negative cellsX body shift (+3 cells = +48px)
        var dbStock = factory.Create(StockItem.Item("double_barrel_stock"));
        var stockSocket = db.Get<IItemSockets>().Sockets[0];
        check(stockSocket.TryInstall(dbStock), "double_barrel_stock installs on double_barrel_shotgun");
        check(db.Shape.Grid.Width == 10 && db.Shape.Grid.Height == 2 && db.Get<EquipmentSockets>().BodyCellOffset == (3, 0),
            "double_barrel_stock expands 7x2 -> 10x2 with BodyCellOffset (3, 0)");

        // Composed grip_express stays anchored to original unshifted body (3 + 3 = 6)
        var express = factory.Create(StockItem.Item("grip_express"));
        var underSocket = db.Get<IItemSockets>().Sockets[3];
        check(underSocket.TryInstall(express), "grip_express installs alongside double_barrel_stock");
        check(db.Shape.Grid.Width == 10 && db.Shape.Grid.Height == 3 && db.Shape.Grid.Contains(6, 2) && db.Shape.Grid.Contains(7, 2) && !db.Shape.Grid.Contains(5, 2),
            "grip_express expands at shifted bodyX+3");

        // Blocked silencer on double_barrel_shotgun
        var silencer = factory.Create(StockItem.Item("silencer"));
        check(!db.Get<IItemSockets>().Sockets[4].CanInstall(silencer), "double_barrel_shotgun blocks silencer via JSON");
        silencer.Destroy();
        db.Destroy();

        // stinger_smg + mag_22 (bypasses C# mount check, layer -1 behind gun body) & blocked pistol_switch
        var stinger = factory.Create(StockItem.Item("stinger_smg"));
        var mag22 = factory.Create(StockItem.Item("mag_22"));
        var pSwitch = factory.Create(StockItem.Item("pistol_switch"));
        check(stinger.Get<IItemSockets>().Sockets[2].TryInstall(mag22), "stinger_smg accepts mag_22 via JSON override");
        check(placements.Find("stinger_smg", "mag_22").Layer == -1, "stinger_smg + mag_22 uses layer -1");
        check(!stinger.Get<IItemSockets>().Sockets[5].CanInstall(pSwitch), "stinger_smg blocks pistol_switch via JSON");
        check(stinger.TryGet<ICartridgeFamily>(out var stingerCal) && stingerCal.Family.Id == "light_pistol", "stinger_smg light_pistol family");
        pSwitch.Destroy();
        stinger.Destroy();

        // Bypass scope restores C# baseline (printed_gun + barrel requires CompactMagazine in C#, allowed by JSON)
        var printed = factory.Create(StockItem.Item("printed_gun"));
        var barrel = factory.Create(StockItem.Item("barrel"));
        check(printed.Get<IItemSockets>().Sockets[4].CanInstall(barrel), "printed_gun accepts barrel via JSON");
        using (placements.EnterBypass())
            check(!printed.Get<IItemSockets>().Sockets[4].CanInstall(barrel), "printed_gun rejects barrel under Bypass");
        check(printed.Get<IItemSockets>().Sockets[4].CanInstall(barrel), "Bypass restores cleanly");
        barrel.Destroy();
        printed.Destroy();

        // CNC-only chips (scope_variable, sight_ar_reflex)
        var programs = content.Results.Get(BuiltInFlows.PrintPrograms);
        var varProg = programs.First(p => p.Id.Id == "scope_variable");
        var arProg = programs.First(p => p.Id.Id == "sight_ar_reflex");
        check(!varProg.RequiresMetal && varProg.RequiresCnc && varProg.Materials.Any(m => m.ItemId.Id == "glass_cullet" && m.Count == 2),
            "scope_variable CNC-only using 2 glass_cullet");
        check(!arProg.RequiresMetal && arProg.RequiresCnc && arProg.Materials.Any(m => m.ItemId.Id == "glass_cullet" && m.Count == 1),
            "sight_ar_reflex CNC-only using 1 glass_cullet");

        // Layered JSON overlay ordering (file < code, listedOnly) & IsAllowedPath guard
        string tempRoot = Path.Combine(Path.GetTempPath(), "po_gunmod_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            string localDir = Path.Combine(tempRoot, "my_local");
            string gunModsDir = Path.Combine(localDir, "GunMods");
            Directory.CreateDirectory(gunModsDir);
            File.WriteAllText(Path.Combine(gunModsDir, "a.json"), "{ \"guns\": [{ \"gun\": \"printed_gun\", \"listedOnly\": true }], \"placements\": [{ \"gun\": \"printed_gun\", \"mod\": \"rds\", \"sprite\": \"rds_view\", \"x\": 11, \"y\": 2 }] }");
            File.WriteAllText(Path.Combine(gunModsDir, "b.json"), "{ \"placements\": [{ \"gun\": \"printed_gun\", \"mod\": \"rds\", \"sprite\": \"rds_view\", \"x\": 22, \"y\": 3 }] }");
            var localMod = new GunModLoadedMod("local.id", "Local", localDir, isLocal: true);
            var wsMod = new GunModLoadedMod("ws.id", "Workshop", Path.Combine(tempRoot, "ws"), isLocal: false);
            var reg = new GunModPlacementRegistry(environment: new TempEnv(tempRoot, localMod, wsMod));
            int verBeforeLoad = reg.Version;
            reg.LoadMod(localMod);
            check(reg.Version > verBeforeLoad, "LoadMod increments registry version");
            check(reg.Find("printed_gun", "rds").X == 22, "later JSON file wins in OrdinalIgnoreCase sort");
            check(reg.GetFit("printed_gun", "unlisted_mod") == GunModFit.No, "listedOnly blocks unlisted mod");
            reg.Register("local.id", new GunModPlacement { Gun = "printed_gun", Mod = "rds", Sprite = "rds_view", X = 33, Y = 4 });
            check(reg.Find("printed_gun", "rds").X == 33, "code override supersedes file source of same mod");
            var editable = reg.EditableSource(localMod);
            check(reg.CanSave(editable), "local mod GunMods/placements.json passes IsAllowedPath");
            var traversal = new GunModPlacementSource { Id = "local.id", FilePath = Path.Combine(gunModsDir, "..", "escape.json") };
            check(!reg.CanSave(traversal), "path traversal rejected by IsAllowedPath");
            var workshopSrc = new GunModPlacementSource { Id = "ws.id", FilePath = Path.Combine(tempRoot, "ws", "GunMods", "placements.json") };
            check(!reg.CanSave(workshopSrc), "non-local workshop mod rejected by IsAllowedPath");
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }

        // --- U29 Gun Order Expansion ---
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        setup.TrySelectScenario(new ResourceId("ps", "scenario", "apprentice"));
        setup.TrySetSkipIntro(true, true);
        setup.SelectDifficulty(new ResourceId("ps", "difficulty", "normal"));
        using var run = GameRun.Create(setup.CreateRequest(), content);
        var runtime = new ProbablyOverhaul.Runtime.ItemRuntimeContext(bus);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        shop.SetShutterOpen(true);

        // PickUnownedChip skips chips memorized in IProgrammablePrintChip
        var progChip = factory.Create(StockItem.Item("programmable_printer_chip"));
        shop.RestoreItem(progChip, ShopArea.Storage);
        var prog = progChip.Get<IProgrammablePrintChip>();
        foreach (string chipKey in GunOrderItemReward.DefaultGunsmithChipIds)
        {
            if (chipKey == "printer_chip_barrel") continue;
            var owned = factory.Create(StockItem.Item(chipKey));
            if (chipKey == "printer_chip_pistol")
            {
                ItemPossession.Transfer(owned, run.Player.HeldItems);
                check(prog.TryScan(owned), "scan pistol chip into programmable chip");
                owned.Destroy();
            }
            else
            {
                shop.RestoreItem(owned, ShopArea.Storage);
            }
        }
        check(GunOrderItemReward.PickUnownedChip(shop)?.Id == "printer_chip_barrel",
            "PickUnownedChip skips owned chips and programmable chip memory");

        // Item reward conversion & faction discount/reputation math
        check(GunOrderItemReward.ToItemReward(100) == 115, "item reward 115% conversion");
        check(GunOrderItemReward.ApplyFactionDiscount(100, accepted: true) == 75, "faction deal 25% discount");
        check(GunOrderItemReward.ComputeFactionReputation(260, accepted: true) == 3 &&
              GunOrderItemReward.ComputeFactionReputation(10, accepted: true) == 1, "faction rep 1% min 1");

        // Synthetic faction order visit: mutually exclusive with itemReward, 25% discount + rep on delivery
        var factionVisit = new ShopVisit(new ResourceId("ps", "customer", "ll_gun_buyer"));
        factionVisit.Data[EquipmentCommission.StateSlotKey] = new JObject
        {
            ["greeting"] = 0,
            ["extraPay"] = 0,
            ["spec"] = "probablystolen::equipment_order/basic_general",
            ["faction"] = FactionRanks.Security.FullId,
            ["itemReward"] = true
        };
        shop.QueueCustomer(factionVisit, next: true);
        shop.TryCallNextCustomer();
        var factionOrder = factionVisit.Get<IEquipmentOrder>();
        check(factionOrder.IsFactionOrder && !factionOrder.IsItemReward, "faction order forces itemReward=false");
        check(factionVisit.TryGet<ICustomerFaction>(out var custFac) && custFac.Faction.Equals(FactionRanks.Security), "faction order updates ICustomerFaction");
        check(factionVisit.TryGet<ICustomerIdentity>(out var custId) && custId.IsSecurityOfficer, "security faction order marks IsSecurityOfficer");
        string resolvedSpeaker = shop.CurrentCustomerName.ResolveIn(shop.Texts, shop.Text);
        check(resolvedSpeaker == "Security Officer",
            $"faction order sets visit DisplayName (got '{resolvedSpeaker}')");
        var handGun = factory.Create(StockItem.Item("glock_receiver"));
        handGun.Get<IEquipmentGrade>().Grade = EquipmentGrade.Good;
        shop.RestoreItem(handGun, ShopArea.Counter);
        long fullPay = factionOrder.Payment(handGun).Value;
        factionOrder.SetFactionDeal(true);
        check(factionOrder.GetFactionReputationReward(null) >= 1, "GetFactionReputationReward(null) returns base estimate");
        long discPay = factionOrder.Payment(handGun).Value;
        check(discPay < fullPay && Math.Abs(discPay - GunOrderItemReward.ApplyFactionDiscount(fullPay, true)) <= 5,
            $"faction deal reduces payment by 25% per line (full={fullPay}, disc={discPay})");
        double repBefore = run.Player.Reputation.ForFaction(FactionRanks.Security).Amount;
        int expectedRep = factionOrder.GetFactionReputationReward(handGun);
        check(expectedRep >= 1, "expected rep computed");
        factionOrder.Delivered(handGun);
        check(run.Player.Reputation.ForFaction(FactionRanks.Security).Amount >= repBefore + expectedRep, "faction rep awarded on delivery");
        handGun.Destroy();
        while (shop.Conversation.IsActive) shop.Conversation.Advance();
        shop.TryDismissCustomer();
        while (shop.Conversation.IsActive) shop.Conversation.Advance();
        shop.TryDismissCustomer();

        // Synthetic item-reward order visit: lays out stock, pays 0 credits, lets player claim goods up to allowance, cleans up on dismiss
        var rewardVisit = new ShopVisit(new ResourceId("ps", "customer", "ul_gun_buyer"));
        rewardVisit.Data[EquipmentCommission.StateSlotKey] = new JObject
        {
            ["greeting"] = 0,
            ["extraPay"] = 0,
            ["spec"] = "probablystolen::equipment_order/high_general",
            ["itemReward"] = true
        };
        shop.QueueCustomer(rewardVisit, next: true);
        shop.TryCallNextCustomer();
        while (shop.Conversation.IsActive) shop.Conversation.Advance();
        var rewardOrder = rewardVisit.Get<IEquipmentOrder>();
        check(rewardOrder.IsItemReward && shop.CustomerStock.Any(), "item reward lays out customer stock after greeting");
        var smg = factory.Create(StockItem.Item("smg"));
        var gl = factory.Create(StockItem.Item("gl"));
        smg.Get<IItemSockets>().Sockets[3].TryInstall(gl);
        var modCals = GunOrderItemReward.GetModCalibers(shop, smg);
        check(modCals.Count == 1 && modCals[0].Id == "launcher", "gl installed yields launcher mod caliber");
        check(rewardOrder.Payment(smg) == 0 && rewardOrder.GetItemRewardAllowance(smg) > 0, "item reward pays 0 credits with positive allowance");
        rewardOrder.Delivered(smg);
        check(rewardOrder.IsRewardPickOpen && rewardOrder.RewardAllowance > 0, "reward pick opens on delivery");
        check(!shop.CurrentCustomer.Trade.AllowsBargainingOn(rewardVisit), "bargaining stays disabled during reward pick");
        var firstGood = shop.CustomerStock.First(i => GunOrderItemReward.GetGoodsValue(i) <= rewardOrder.RewardAllowance);
        long beforeAllow = rewardOrder.RewardAllowance;
        long goodVal = GunOrderItemReward.GetGoodsValue(firstGood);
        check(rewardOrder.TryTakeRewardItems(new[] { firstGood }) && rewardOrder.RewardAllowance == beforeAllow - goodVal,
            "TryTakeRewardItems transfers item and decrements allowance");
        check(run.Player.HeldItems.Contains(firstGood), "claimed reward item owned by player");
        // Verify merged follow-up predicate accepts launcher ammo AND melee AND munition together
        var orderState = (JObject)rewardVisit.Data[EquipmentCommission.StateSlotKey];
        orderState["pendingFollowUp"] = new JObject
        {
            ["ammo"] = "probablystolen::cartridge_family/heavy_pistol",
            ["modAmmo"] = new JArray("probablystolen::cartridge_family/launcher"),
            ["wantsMelee"] = true,
            ["wantsMunition"] = true,
            ["budget"] = 300
        };
        while (shop.Conversation.IsActive) shop.Conversation.Advance();
        bool stayed = ((ICounterDismissal)rewardOrder).Intercept(shop, rewardVisit);
        check(stayed && !rewardOrder.IsRewardPickOpen && !shop.CustomerStock.Any(), "dismissing reward pick removes leftover stock and triggers follow-up");
        check(shop.CurrentCustomer.Trade.AllowsBargainingOn(rewardVisit), "bargaining enables after reward pick transitions to follow-up");
        var grenadeRound = factory.Create(StockItem.Item("grenade_ammo"));
        var knife = factory.Create(StockItem.Item("combat_knife"));
        var grenade = factory.Create(StockItem.Item("smoke_grenade"));
        check(rewardOrder.Bid(grenadeRound).HasValue, "follow-up accepts 25mm launcher ammo");
        check(rewardOrder.Bid(knife).HasValue, "follow-up retains melee weapon acceptance alongside modCalibers");
        check(rewardOrder.Bid(grenade).HasValue, "follow-up retains munition acceptance alongside modCalibers");
        grenadeRound.Destroy();
        knife.Destroy();
        grenade.Destroy();
        smg.Destroy();

        // Extensibility via ContentMod
        using var modBus = new EventBus(e => throw e);
        var modContent = new ContentRegistration(new ItemRegistry(), modBus);
        modContent.Load(new ContentMod[] { new BaseGameContent(), new SyntheticGunMod() });
        var modPlacements = modContent.Results.Get(BuiltInFlows.GunModPlacements);
        check(modPlacements.Find("double_barrel_shotgun", "barrel")?.X == 99 &&
              modPlacements.Find("double_barrel_shotgun", "barrel")?.Layer == -2,
            "ContentMod contributes gun mod placement via BuiltInFlows.GunModPlacements");
    }
}
