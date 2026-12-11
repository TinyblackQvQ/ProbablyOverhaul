using System;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Salvage;
using ProbablyOverhaul.Shop;

internal static class LayoutValuationChecks
{
    private sealed class CountingRoll : Random
    {
        internal int ChargeRolls;
        public override int Next(int low, int high)
        {
            ChargeRolls++;
            return low;
        }
    }

    private sealed class CommonCacheRoll : Random
    {
        public override double NextDouble() => 0.99;
        public override int Next(int maxValue) => maxValue - 1;
    }

    internal static void Run(ContentRegistration content, EventBus bus, SalvageExtensionMod probes, Action<bool, string> check)
    {
        var factory = content.ItemFactory;
        IGameItem Item(string id) => factory.Create(StockItem.Item(id));
        double Credit(string id) { using var item = Item(id); return item.BaseUnitValue; }
        var machine = Item("ruined_machine_small");
        using var disposable = machine;
        var rm = machine.Get<IRuinedMachine>();
        var trays = rm.Trays;
        using var loot = Item("zerochew");
        ((IItemValueOverride)loot).CustomUnitValue = 111;
        ((ItemUnitCount)loot.Get<IItemUnitCount>()).SetCount(3);
        var grid = trays.Internal;
        check(trays.TryInsertInternal(loot, grid, 0, 0, 0) &&
            trays.TryInsertInternal(Item("rm_screw_set"), grid, 3, 0, 0) &&
            trays.TryInsertInternal(Item("rm_wire_set"), grid, 5, 0, 0) &&
            trays.TryInsertInternal(Item("rm_reinforced_panel"), grid, 0, 3, 0), "install salvage and independently priced live loot");
        var before = factory.Save(machine);
        var live = machine.Get<IRuinedMachineLayoutInspection>().AnalyzeLayout(true);
        double expected = 333 + 0.25 * Credit("nuts_metal") + 0.35 * Credit("wire");
        check(Math.Abs(live.Value.Value - expected) < 0.0001 && live.CacheValue == 0 &&
            JToken.DeepEquals(before, factory.Save(machine)) && !rm.IsInternalRevealed,
            "live report reads instance value and unit count, ignores reinforced parts and leaves the hidden section intact");

        var roll = new CountingRoll();
        var reader = new RuinedMachineLayoutReports(factory, content.Items, roll);
        RuinedMachineLayoutDefinition Template(params RuinedMachineLayoutEntry[] rows) =>
            new(ResourceId.Parse("test::ruined_machine_layout/estimate"), "estimate", 0, "internal", 1, true, 0, "", rows);
        RuinedMachineLayoutEntry Row(string id, int x, string opt = "") => new() { Id = id, X = x, Opt = opt };
        using var cell = Item("energy_credit");
        var fixedReport = reader.AnalyzeTemplate(Template(Row("energy_credit", 0, "92")));
        RuinedMachineGenerator.SetCellChargePercent(cell, 92);
        check(fixedReport.Value == cell.BaseUnitValue && roll.ChargeRolls == 0, "fixed template cell uses its actual specified charge");
        var randomCell = reader.AnalyzeTemplate(Template(Row("energy_credit", 0), Row("energy_credit", 2)));
        RuinedMachineGenerator.SetCellChargePercent(cell, RuinedMachineLayoutParams.ForSize(0).ChargePercentMin);
        check(randomCell.Value == 2 * cell.BaseUnitValue && roll.ChargeRolls == 30, "unfixed cells use one set of 30 charge rolls per type and size");
        var panel = Row("rm_access_panel_small", 0);
        probes.TraceValuation = true;
        try
        {
            var module = reader.AnalyzeTemplate(Template(Row("@random_module", 0)));
            check(module.Value > 0 && module.Counts[RuinedMachineLayoutAnalyzer.MetricModules] == 1 &&
                probes.ValuationProbes.Count == 151 && probes.ValuationProbes.All(i => i.Lifecycle == ItemLifecycle.Destroyed),
                "a module template prices its preview using 150 real sampled modules and releases every instance");
            probes.ValuationProbes.Clear();
            var cacheReader = new RuinedMachineLayoutReports(factory, content.Items, new CommonCacheRoll());
            var commonCache = cacheReader.AnalyzeTemplate(Template(panel));
            check(probes.ValuationProbes.Count == 120 && probes.ValuationProbes.All(i => i.Lifecycle == ItemLifecycle.Destroyed) &&
                commonCache.CacheValue == 2 * Credit("turbo_booster"), "sixty two-item cache rolls use actual loot values and release every sample");
        }
        finally { probes.TraceValuation = false; probes.ValuationProbes.Clear(); }
        var noLock = reader.AnalyzeTemplate(Template(panel));
        var loose = reader.AnalyzeTemplate(Template(panel, Row("rm_card_swiper", 6, RuinedMachineLocks.Command)));
        check(noLock.CacheValue > 0 && noLock.CacheValue == loose.CacheValue &&
            Math.Abs(noLock.Value.Value - noLock.CacheValue.Value - Credit("scrap_metal")) < 0.0001,
            "cache is included once and a nonadjacent swiper does not change its score");
        double weighted = 0;
        int total = 0;
        foreach (var (id, weight) in RuinedMachineLocks.CacheLocks)
        {
            var locked = reader.AnalyzeTemplate(Template(panel, Row("rm_card_swiper", 2, id)));
            weighted += weight * locked.CacheValue.Value;
            total += weight;
        }
        var unknown = reader.AnalyzeTemplate(Template(panel, Row("rm_card_swiper", 2)));
        check(Math.Abs(unknown.CacheValue.Value - weighted / total) < 0.0001,
            "unspecified adjacent swiper uses score-weighted cache samples across all eligible locks");
        using var external = factory.Create(SalvageExtensionMod.Indicator);
        var externalTemplate = reader.AnalyzeTemplate(Template(Row(SalvageExtensionMod.Indicator.FullId, 0)));
        check(externalTemplate.Value == external.BaseUnitValue && externalTemplate.Counts[RuinedMachineLayoutAnalyzer.MetricLoot] == 1,
            "external template item is resolved and priced from the active item catalog");
        var invalid = reader.AnalyzeTemplate(Template(Row("missing_unregistered_item", 0)));
        check(invalid.Errors.Count > 0 && invalid.Value == 0, "unbuildable template reports the omitted placement");
        var stats = reader.SampleGenerated(0, false, 3);
        check(stats.Samples == 3 && stats.Unsolvable == 0 && stats.ValueMin <= stats.ValueAverage + 0.0001 &&
            stats.ValueAverage <= stats.ValueMax + 0.0001 && stats.Metrics[RuinedMachineLayoutAnalyzer.MetricAccessPanel] == (1, 1, 3),
            $"three external sections: {stats.Samples} samples, {stats.Unsolvable} unsolvable, value {stats.ValueMin}/{stats.ValueAverage}/{stats.ValueMax}, panels {stats.Metrics[RuinedMachineLayoutAnalyzer.MetricAccessPanel]}");

        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, factory);
        var commands = new ShopConsoleCommands(shop, new ItemRuntimeContext(bus));
        string itemReport = commands.Execute("/rmlayout item internal", machine);
        string templateReport = commands.Execute("/rmlayout template " + SalvageExtensionMod.SampleLayoutId, null);
        string samples = commands.Execute("/rmlayout sample 0 external 2", null);
        check(itemReport.Contains(expected.ToString("0.##", CultureInfo.InvariantCulture)) &&
            itemReport.Contains("cache") && itemReport.Contains("Solvable") && itemReport.Contains("Solution") &&
            itemReport.Contains("Errors") && itemReport.Contains("Warnings") &&
            templateReport.Contains("sample_internal") && samples.Contains("min / avg / max") &&
            commands.Execute("/rmlayout templates", null).Contains(SalvageExtensionMod.SampleLayoutId.ToString()),
            "developer console resolves pointed items, registered templates and sampled layout reports");
    }
}
