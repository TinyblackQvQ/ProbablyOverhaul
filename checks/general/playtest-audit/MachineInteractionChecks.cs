using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity.Visuals;
using UnityEngine;

internal static class MachineInteractionChecks
{
    private static void CheckActionAudio(ContentRegistration catalog, ItemRuntimeContext runtime, List<string> heard,
        JObject native, string output)
    {
        var rows = new List<string> { "action\tcues" };
        using var dispenser = catalog.ItemFactory.Create(StockItem.Item("livestock_feed_dispenser"));
        dispenser.Mount(runtime);
        var blender = dispenser.Get<IFeedBlender>();
        heard.Clear();
        Require(!blender.Blend() && heard.Count == 0, "empty feed intake stays silent");
        using var feed = catalog.ItemFactory.Create(StockItem.Item("industrial_fish_feed"));
        Require(dispenser.Storage.TryPutItem(feed, 0) && blender.Blend(), "blend registered food through dispenser");
        AssertCues("feedBlend");
        blender.SetAutoBlend(true);
        AssertCues("feedMode");
        using var sequencer = catalog.ItemFactory.Create(StockItem.Item("desequencer"));
        sequencer.Mount(runtime);
        using var chip = catalog.ItemFactory.Create(StockItem.Item("crypto_module_sec"));
        var slots = sequencer.Storage;
        int socket = slots.FindInput(chip);
        Require(socket >= 0 && slots.TryPutItem(chip, socket) &&
            slots.TryExportItem(socket, out var removed) && ReferenceEquals(chip, removed), "move actual crypto chip");
        AssertCues("cryptoChip");
        File.WriteAllLines(Path.Combine(output, "machine-action-audio.tsv"), rows);

        void AssertCues(string action)
        {
            var expected = native[action].Values<string>();
            Require(heard.SequenceEqual(expected), action + " expected " + string.Join("/", expected) +
                ", heard " + string.Join("/", heard));
            rows.Add(action + "\t" + string.Join(",", heard));
            heard.Clear();
        }
    }

    internal sealed class Sprites : ISpriteLayerSource
    {
        private readonly Texture texture = (Texture)RuntimeHelpers.GetUninitializedObject(typeof(Texture2D));
        internal string LastSprite;
        public void Prepare(ResourceId id) { }
        public RenderLayerContent GetLayer(ResourceId id)
        {
            LastSprite = id.Id;
            return new RenderLayerContent(texture);
        }
    }

    internal static void Verify(ContentRegistration catalog, EventBus events, IEnumerable<ItemDefinition> definitions, Sprites sprites, string output)
    {
        var reference = JObject.Parse(File.ReadAllText(Path.Combine(output, "battery-sockets.json")));
        var expected = reference["cues"].Values<string>().ToArray();
        var machines = definitions.ToDictionary(def => def.Id);
        var runtime = new ItemRuntimeContext(events);
        var heard = new List<string>();
        using var listen = events.GetSource<ItemSound>().Subscribe(cue => heard.Add(cue.Clip.Id));
        var report = new List<string> { "native_item\tpo_socket\tinsert\tremove" };
        foreach (string name in reference["machines"].Values<string>().Append("recharger"))
        {
            if (!machines.TryGetValue(StockItem.Item(name), out var def))
            {
                Require(name == "box_dispenser", "missing previously registered REV13 machine " + name);
                report.Add(name + "\tPO item absent\t\t");
                continue;
            }
            using var host = catalog.ItemFactory.Create(def.Id);
            host.Mount(runtime);
            using var cell = catalog.ItemFactory.Create(StockItem.Item("energy_credit"));
            using var blocked = catalog.ItemFactory.Create(StockItem.Item("energy_credit"));
            var tray = host.Get<IItemMachine>();
            int slot = host.Storage.FindInput(cell);
            if (host.Get<IItemInventoryPanel>() is IMachineInventoryPanel panel && name != "recharger")
            {
                int section = Enumerable.Range(0, panel.SectionCount).First(i =>
                    panel.SocketBackdrop(i)?.Id.Id.EndsWith("/battery100", StringComparison.Ordinal) == true);
                slot = panel.Region(section).Start;
            }
            Require(slot >= 0, name + " registered power input");
            heard.Clear();
            Require(!tray.TryExportItem(slot, out _) && tray.TryPutItem(cell, slot), name + " empty socket and insert");
            Require(!tray.TryPutItem(blocked, slot) && tray.TryExportItem(slot, out var removed) && ReferenceEquals(cell, removed), name + " occupied socket and export");
            Require(heard.SequenceEqual(expected), name + " expected " + string.Join("/", expected) + ", heard " + string.Join("/", heard));
            report.Add(string.Join("\t", name, slot, heard[0], heard[1]));
        }
        File.WriteAllLines(Path.Combine(output, "battery-sockets.tsv"), report);
        CheckActionAudio(catalog, runtime, heard, (JObject)reference["actions"], output);
        VerifyFaceplate(catalog, runtime, sprites);
        int clicks = 0;
        bool interactive = true;
        var skin = new WindowControlSkin { ClickSound = () => clicks++ };
        using var window = new WindowLifetime(skin, () => interactive);
        Require(window.TryClick(null) && clicks == 1, "enabled control plays the skin cue once");
        Require(!window.TryClick(new WindowValue<bool>(() => false)) && clicks == 1, "disabled control is silent");
        interactive = false;
        Require(!window.TryClick(null) && clicks == 1, "inactive window is silent");
        interactive = true;
        window.Dispose();
        Require(!window.TryClick(null) && clicks == 1, "closed window is silent");
    }

    private static void VerifyFaceplate(ContentRegistration content, ItemRuntimeContext runtime, Sprites sprites)
    {
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using var run = GameRun.Create(setup.CreateRequest(), content);
        run.Mount(runtime);
        run.Shop.Mount(runtime);
        using var host = content.ItemFactory.Create(StockItem.Item("recharger"));
        var tray = host.Get<IItemMachine>();
        var face = host.Get<IRechargerDisplay>().Face;
        using var a = content.ItemFactory.Create(StockItem.Item("energy_credit"));
        using var b = content.ItemFactory.Create(StockItem.Item("energy_credit_ext"));
        var layers = host.Get<IRenderAssets>().Layers;
        Require(!host.TryGet<IReplacesBaseSprite>(out _) && host.Get<ShopSpriteReference>().Id.Id.EndsWith("/recharger_base"), "separate native base");
        Require(layers[0].Id == "battery0" && layers[8].Id == "cover" && layers[9].Id == "light0", "battery / cover / indicator stacking order");
        string Layer(int index, Rect? expected = null)
        {
            var layer = layers[index];
            sprites.LastSprite = null;
            var state = layer.SelectState?.Invoke(host);
            Require(state == null || ReferenceEquals(state, face), "visual binding uses face state");
            var draw = layer.Content.Resolve(host, state);
            if (expected.HasValue) Require(draw.Bounds.Equals(expected), "faceplate bounds at " + layer.Id);
            return sprites.LastSprite?.Split('/').Last();
        }
        Require(Layer(0) == null && Layer(8) == "recharger_top" && Layer(9) == null, "empty charger");
        Require(run.Shop.Counter.PlaceInFirstSpace(host) && face.Powered, "powered counter");
        Require(tray.TryPutItem(a, 2, 1) && tray.TryPutItem(b, 0), "sparse rotated and upright cells");
        Require(Layer(0, new Rect(0, 0, .25f, 1)) == "battery100" && Layer(1) == "battery_ext100", "upright artwork in insertion order");
        Require(Layer(9, new Rect(7/64f, 21/32f, 3/64f, 3/32f)) == "recharger_g", "full indicator");
        int repaints = 0;
        face.Changed += () => repaints++;
        Require(a.Get<IItemPower>().TrySupply(80) && repaints > 0 && Layer(0) == "battery20" && Layer(9) == "recharger_o", "installed battery change repaints orange");
        Require(tray.TryExportItem(2, out _) && tray.TryPutItem(a, 3, 0) && Layer(0) == "battery_ext100" && Layer(1) == "battery20", "export and reinstall appends after remaining batteries");
        int clicksOnRestore = 0;
        using var sound = runtime.Events.Subscribe<ItemSound>(_ => clicksOnRestore++);
        using var restored = content.ItemFactory.Restore(content.ItemFactory.Save(host));
        Require(restored.Get<IRechargerDisplay>().Face.Battery(0).Definition.Id.Equals(b.Definition.Id), "restore keeps faceplate order");
        Require(clicksOnRestore == 0 && run.Shop.Counter.PlaceInFirstSpace(restored), "restored tray starts without insertion sounds");
        var restoredCell = (StoredItemPower)restored.Get<IRechargerDisplay>().Face.Battery(1).Get<IItemPower>();
        var processor = restored.Get<IItemProcessor>();
        Require(processor.ProcessOnce(ItemProcessTrigger.Overnight) && restoredCell.Charge == 23, "restored charger delivers three units");
        run.Player.Get<IPlayerWallet>().SetBalance(10000);
        Require(run.Shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(ChargingEquipment.Commercial) && processor.ProcessOnce(ItemProcessTrigger.Overnight) &&
                restoredCell.Charge == 29, "commercial power delivers six units");
        run.Shop.Get<NetworkAccount>().GrantNetworkAccess(ChargingEquipment.Hijack2);
        var powerService = run.Shop.Get<ShopNightServices>();
        var tariff = run.Shop.Get<IShopElectricityAccount>().RateMultiplier;
        Require(powerService.IncludedGridPower.Value && tariff.Value == .75m, "scenario network access updates the shop tariff immediately");
        using (var replayPlayer = ProbablyOverhaul.Players.Player.Restore(content.Perks, run.Player.SaveData(), content.ItemFactory))
        using (var replay = new ShopSession(replayPlayer, content.ItemFactory, content.Shop))
        {
            replay.ReadData(run.Shop.SaveData());
            Require(replay.Get<ChargingRules>().TrayCharge.Value == 6 && replay.Get<IShopElectricityAccount>().RateMultiplier.Value == .75m,
                "restoring purchased and granted connections rebinds their effects to the new shop");
            Require(replay.Get<ShopNightServices>().IncludedGridPower.Value, "restored bypass supplies grid power");
        }
        run.Player.Get<PlayerProperties>().Set(LocalPower.OffGrid, true);
        int before = repaints;
        face.OnFixedUpdate(.02);
        face.OnFixedUpdate(.02);
        Require(repaints == before + 1 && Layer(9) == null && Layer(10) == null, "loss of shop power repaints visible indicators once");
        run.Player.Get<PlayerProperties>().Set(LocalPower.OffGrid, false);
        face.OnFixedUpdate(.02);
        Require(Layer(9) == "recharger_g" && Layer(10) == "recharger_o", "restoring power relights existing batteries");
        before = repaints;
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int i = 0; i < 10_000; i++) face.OnFixedUpdate(.02);
        var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Require(repaints == before, "unchanged supply does not repaint");
        Console.WriteLine($"Recharger face, 10,000 powered idle updates: {elapsed.TotalMilliseconds:F2} ms, {allocated} managed bytes, 0 redraws (offline).");
    }

    private static void Require(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException("Machine interaction audit: " + detail);
    }
}
