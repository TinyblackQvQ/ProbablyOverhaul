using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;

internal sealed class UpgradeHintChecks
{
    private readonly string locale;
    private readonly CultureInfo culture;
    private readonly JObject translations, english;
    private readonly ShopItemInfoRows rows = new();
    private string target;
    private int assertions;

    internal UpgradeHintChecks(string locale, CultureInfo culture, JObject translations, JObject english)
    {
        this.locale = locale;
        this.culture = culture;
        this.translations = translations;
        this.english = english;
    }
    private string Native(string key, params object[] arguments)
    {
        string value = (string)translations[key];
        if (string.IsNullOrEmpty(value)) value = (string)english[key] ?? throw new InvalidOperationException("Missing installed text " + key);
        if (arguments.Length == 0) return value;
        return value.Contains(":plural:", StringComparison.Ordinal)
            ? UnityEngine.Localization.SmartFormat.Smart.Format(culture, value, arguments)
            : string.Format(culture, value, arguments);
    }
    private string Mechanic(string key, params object[] args) => Native("Mechanic:" + key, args);
    private string Item(string id) => Native("Item:item_" + id + "_name");
    private static string Plain(string value) => Regex.Replace(value ?? "", "<[^>]+>", "").Trim();
    private void Read(IGameItem item)
    {
        target = item.Definition.Id.Id;
        rows.Read(item, ItemInfoView.Details);
    }
    private IEnumerable<ItemInfoEntry> Lines => Enumerable.Range(0, rows.Count).Select(i => rows[i]);
    private void Assert(bool matches, string expectation)
    {
        if (!matches) throw new InvalidOperationException(locale + " / " + target + " expected " + expectation + " in " +
            string.Join(" | ", Lines.Select(r => r.Title + " " + r.Text)));
        assertions++;
    }
    private void Contains(string text, bool expected = true) =>
        Assert(Lines.Any(r => Plain(r.Text) == Plain(text) || Plain(r.Title) == Plain(text)) == expected, (expected ? "" : "absence of ") + text);
    private void Gauge(string text, double value, double maximum) =>
        Assert(Lines.Any(r => Plain(r.Text) == Plain(text) && r.Gauge == (value, maximum)), text + " and its progress bar");

    internal void Machine(IGameItem item, string part, int n)
    {
        Read(item);
        string header = Mechanic("mech_fridge_tooltip_upgrade_header");
        string Storage(string material,int tier,int cap) => Mechanic("mech_fridge_tooltip_upgrade_storage", Item(material), tier, cap);
        string Efficiency(int tier,int cap) => Mechanic("mech_fridge_tooltip_upgrade_efficiency", Item("common_electronic"), tier, cap);
        switch (target)
        {
            case "bottle_printer":
                Contains(Mechanic("mech_bottle_printer_tooltip_print_small", 4));
                Contains(Mechanic("mech_bottle_printer_tooltip_print_normal", 5), n >= 3);
                Contains(Mechanic("mech_bottle_printer_tooltip_print_large", 9), n == 9);
                if (n < 9) Contains(Mechanic("mech_bottle_printer_tooltip_upgrade", n < 3 ? n : n - 3, n < 3 ? 3 : 6));
                else
                    foreach (int cap in new[] { 3, 6 })
                        for (int tier = 0; tier <= cap; tier++)
                            Contains(Mechanic("mech_bottle_printer_tooltip_upgrade", tier, cap), false);
                break;
            case "vacuum_robot":
                Contains(Mechanic("mech_vacuum_upgrade_hint"), n == 0);
                Contains(Mechanic("mech_vacuum_incinerator_on"), n == 1);
                Contains(Mechanic("mech_vacuum_incinerator_desc"), n == 1);
                break;
            case "metal_scanner":
                Contains(Mechanic("mech_scav_scanner_chance", 15 + 5 * n));
                Contains(Mechanic("mech_scav_scanner_upgrade"), n < 17);
                break;
            case "current_converter":
                Contains(header); Contains(Efficiency(n, 5));
                break;
            case "fridge":
                Contains(header); Contains(Storage("scrap_metal", part == "scrap_metal" ? n : 0, 7));
                Contains(Efficiency(part == "common_electronic" ? n : 0, 7));
                break;
            case "animal_cage":
                int health = 100 + n * 20;
                Gauge($"({health}/{health})", health, health);
                Contains(Mechanic("husbandry_cage_durability")); Contains(Mechanic("husbandry_cage_fully_repaired"));
                if (n < 5) Contains(Mechanic("husbandry_cage_expand_hint", 5 - n));
                Contains(Mechanic("husbandry_cage_max_size"), n == 5);
                break;
            case "ras":
                Contains(header); Contains(Storage("scrap_metal", part == "scrap_metal" ? n : 0, 4));
                Contains(Storage("metal_ingot", part == "metal_ingot" ? n : 0, 4));
                Contains(Efficiency(part == "common_electronic" ? n : 0, 12));
                break;
            case "water_tank":
                int capacity = 20_000 + 2_000 * n;
                Gauge($"0mL/{capacity}mL", 0, capacity * 1000);
                Assert(item.Description == Native("Item:item_water_tank_desc"), "the native scrap/ingot description");
                break;
        }
    }
    internal void AdditionalEquipment(ShopSession shop,IItemFactory factory,EventBus events)
    {
        int scrapDrops=0, boosts=0;
        using var sounds=events.GetSource<ItemSound>().Subscribe(sound=>
        {
            if (sound.Clip.Id == "scrap_metal_drop") scrapDrops++;
            if (sound.Clip.Id == "turbo") boosts++;
        });
        IGameItem Create(string id) => factory.Create(StockItem.Item(id));
        void RetailDraw(int power, bool supplied = false)
        {
            string day = Mechanic("mech_machinery_required_energy") + Mechanic("mech_machinery_per_day",power);
            if (power != 2) day += Mechanic("mech_machinery_per_day_base", 2);
            Contains(day);
            Contains(Mechanic("mech_machinery_power_insufficient"), !supplied);
        }
        void Material(IGameItem item,string material,bool expected = true)
        {
            using var part = Create(material);
            var drop = item.Get<IItemDropTarget>().OnDropItem;
            bool preview = drop.Invoke(part, ItemDropPhase.Preview) == ItemDropResult.Accept;
            bool used = drop.Invoke(part, ItemDropPhase.Use) == ItemDropResult.Accept;
            Assert(preview == expected && used == expected && (part.Lifecycle == ItemLifecycle.Destroyed) == expected,
                "material handling for " + material);
        }
        foreach (bool fountain in new[] { false, true })
        {
            using var body = Create(fountain ? "vending_fountain" : "vending_machine");
            body.Get<IRetailFacility>().Install(0);
            var core = body.Storage.GetSlot(1).Item;
            for (int i = 0; i <= 17; i++)
            {
                Read(core);
                Contains(Mechanic("mech_fridge_tooltip_upgrade_header"));
                Contains(Mechanic("mech_vending_tooltip_attractiveness", 15 + 5 * i));
                Contains(Mechanic("mech_vending_tooltip_upgrade_attractiveness_count", Item("common_electronic"), i, 17));
                Contains(fountain ? Mechanic("mech_fountain_tooltip_upgrade_power", Item("common_electronic"), 2, 1) :
                    Mechanic("mech_vending_tooltip_upgrade_power", Item("metal_ingot"), 1));
                RetailDraw(fountain ? 2 + i / 2 : 2);
                Material(core,"common_electronic", i < 17);
            }
            if (fountain) Material(core, "metal_ingot", false);
            else for (int i = 0; i <= 10; i++)
            {
                Read(core);
                Contains(Mechanic("mech_fridge_tooltip_upgrade_storage", Item("metal_ingot"), i, 10));
                RetailDraw(2 + i);
                Material(core, "metal_ingot", i < 10);
            }
            using var cell = Create("energy_credit_hyp");
            Assert(body.Storage.TryPutItem(cell,0), "insert a sufficiently powerful cell");
            Read(core); RetailDraw(fountain ? 10 : 12, true);
        }
        using (var toolbox = Create("toolbox"))
        {
            Assert(shop.Counter.PlaceInFirstSpace(toolbox), "place toolbox");
            for (int slots = 3; slots <= 9; slots++)
            {
                Read(toolbox); Contains(Mechanic("mech_toolbox_tooltip_slots", slots, 9));
                Contains(Mechanic("mech_toolbox_tooltip_upgrade"), slots < 9);
                Material(toolbox, "scrap_metal", slots < 9);
                Assert(scrapDrops == Math.Min(6, slots - 2), "one scrap sound per added slot");
            }
        }
        using (var reactor = Create("makeshift_reactor"))
        {
            var r = reactor.Get<ILocalReactor>();
            string[] decayNodes = { "integrity_1", "integrity_2", "integrity_3", "integrity_4" };
            int nodeIdx = 0;
            for (int i = 0; i <= 18; i++)
            {
                Read(reactor); Contains(Mechanic("mech_reactor_tooltip_upgrades", i, ProbablyOverhaul.Machines.ReactorUpgradeGraph.TotalLevels));
                Contains(Mechanic("mech_reactor_tooltip_integrity", 100, 100));
                Contains(Mechanic("mech_reactor_tooltip_decay", 18 - i));
                Contains(Mechanic("mech_reactor_tooltip_charge", 1));
                if (i < 18)
                {
                    Material(reactor, "common_electronic", true);
                    while (!r.CanSpendPoint(decayNodes[nodeIdx])) nodeIdx++;
                    Assert(r.TrySpendPoint(decayNodes[nodeIdx]), "spend point on reactor decay node");
                }
            }
        }
        using (var cell = Create("energy_credit_hyp"))
            for (int i = 0; i <= 2; i++)
            {
                Read(cell); Contains(Mechanic("mech_hypertech_cell_output", 12 + 10 * i));
                Contains(Mechanic("mech_hypertech_cell_upgrade", 10, i));
                if (i < 2) Material(cell, "hypertech_electronic");
            }
        using (var mind = Create("mind_reprogrammer"))
            for (int i = 0; i <= 2; i++)
            {
                Read(mind); Contains(Mechanic("mech_mind_reprogrammer_charge", i));
                Contains(Mechanic("mech_mind_reprogrammer_charge_hint"));
                if (i < 2) Material(mind, "hypertech_electronic");
            }
        foreach (var (id,step) in new[] { ("storage_bay",2), ("storage_bay_large",1), ("storage_bay_gun",2), ("storage_bay_chem",2) })
        {
            using var bay = Create(id);
            for (int pages = 1;; pages = Math.Min(5, pages + step))
            {
                Read(bay); Contains(Mechanic("mech_storage_bay_tabs", pages, 5));
                using var kit = Create("storage_bay_expansion_kit");
                var tool = kit.Get<IItemTargetTool>();
                Assert(tool.CanUseOn(bay) == (pages < 5) && tool.TryUseOn(bay) == (pages < 5), id + " expandable below five pages");
                if (pages == 5) break;
            }
        }
        using (var fixedBay = Create("hypertech_bay"))
        using (var kit = Create("storage_bay_expansion_kit"))
        {
            Read(fixedBay);
            Contains(Mechanic("mech_storage_bay_tabs", 2, 2), false);
            Assert(!kit.Get<IItemTargetTool>().CanUseOn(fixedBay), "fixed two-page storage bay");
        }
        using (var purifier = Create("water_purifier"))
        {
            Assert(shop.Counter.PlaceInFirstSpace(purifier), "place the purifier");
            for (int level=0;level<=2;level++)
            {
                using var kit = Create("module_bay_expansion_kit");
                Assert(shop.Counter.PlaceInFirstSpace(kit), "place module bay kit");
                Assert(kit.Description == Native("Item:item_module_bay_expansion_kit_desc"), "native module bay expansion instructions");
                var tool = kit.Get<IItemTargetTool>();
                Assert(purifier.Get<IExpandableModuleBay>().ExpansionLevel == level && tool.CanUseOn(purifier) == (level<2)
                    && tool.TryUseOn(purifier) == (level<2), "module bay expansion stage " + level);
            }
        }
        foreach (var (purity, litres) in new[]{ (MetalPurity.VeryLow,6),(MetalPurity.Low,4),(MetalPurity.Fair,6),
            (MetalPurity.High,8),(MetalPurity.VeryHigh,10),(MetalPurity.Perfect,14) })
        {
            using var tank=Create("water_tank");
            using var ingot=Create("metal_ingot");
            Assert(shop.Counter.PlaceInFirstSpace(tank) && shop.Counter.PlaceInFirstSpace(ingot),"place tank and ingot");
            ingot.Get<IMetalMaterial>().Purity=purity;
            Assert(tank.Get<IItemDropTarget>().OnDropItem.Invoke(ingot, ItemDropPhase.Use) == ItemDropResult.Accept, "accept " + purity);
            Read(tank); Gauge($"0mL/{(20+litres)*1000}mL",0,(20+litres)*1_000_000);
        }
        using var advanced = Create("turbo_booster_adv");
        using var hyper = Create("turbo_booster_hypertech");
        Assert(shop.Counter.PlaceInFirstSpace(advanced) && shop.Counter.PlaceInFirstSpace(hyper), "place both boosters");
        Read(advanced);
        Contains(Mechanic("mech_turbo_booster_status", Mechanic("mech_turbo_booster_status_recharging")));
        Gauge(Mechanic("mech_turbo_booster_progress", 0, 15), 0, 15);
        Read(hyper); Contains(Mechanic("mech_turbo_hypertech_speed", 5, 1));
        Assert(advanced.Get<IItemTargetTool>().TryUseOn(hyper), "upgrade using the advanced booster");
        Assert(boosts == 1, "one turbo sound for the upgrade");
        using var power = Create("energy_credit_hyp");
        Assert(hyper.Storage.TryPutItem(power, 0), "insert booster power");
        foreach (int charge in new[] {0, 10, 20, 30})
        {
            Read(hyper);
            Gauge(Mechanic("mech_turbo_hypertech_charge", charge % 15, 15), charge % 15, 15);
            Contains(Mechanic("mech_turbo_booster_status", Mechanic(charge < 15 ? "mech_turbo_booster_status_recharging" : "mech_turbo_booster_status_ready")));
            Contains(Mechanic("mech_turbo_hypertech_stored", charge / 15), charge >= 15);
            Contains(Mechanic("mech_turbo_hypertech_speed", 10, 2));
            Contains(Mechanic("mech_turbo_hypertech_upgrade_hint"));
            if (charge < 30) Assert(hyper.Get<IItemProcessor>().ProcessOnce(ItemProcessTrigger.Overnight), "overnight booster charge");
        }
        Console.WriteLine($"{locale}: {assertions} upgrade material, tooltip text and gauge checks against installed REV13 text");
    }
}
