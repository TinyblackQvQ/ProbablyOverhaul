using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Salvage;

namespace ProbablyOverhaul.Shop;

internal static class RuinedMachineLayoutCommand
{
    internal const string Usage = "/rmlayout item <external|internal> | templates | template <resource-id> | sample <size 0-2> <section> <count 1-100> | rules <size 0-2> <section>";

    internal static string Read(ShopSession shop, IGameItem pointer, string arguments)
    {
        var args = arguments.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var layouts = shop.Catalog.Results.Get(BuiltInFlows.RuinedMachineLayouts);
        if (args.Length == 1 && args[0] == "templates")
            return string.Join("\n", layouts.Select(layout => $"{layout.Id}  [{layout.Section}, size {layout.Size}]"));
        if (args.Length == 2 && args[0] == "item")
        {
            if (pointer?.Lifecycle != ItemLifecycle.Alive || !pointer.TryGet<IRuinedMachineLayoutInspection>(out var view))
                throw new InvalidOperationException("Point at a ruined machine before opening the console.");
            return Format(pointer.DisplayName, view.AnalyzeLayout(Internal(args[1])));
        }
        var reader = new RuinedMachineLayoutReports(shop.ItemFactory, shop.Catalog.Results.Get(BuiltInFlows.Items));
        if (args.Length == 2 && args[0] == "template")
        {
            var id = ResourceId.Parse(args[1]);
            if (!layouts.TryGet(id, out var layout)) throw new KeyNotFoundException("Unknown layout " + id);
            return Format(layout.LayoutId, reader.AnalyzeTemplate(layout));
        }
        if (args.Length >= 3 && int.TryParse(args[1], out int size) && size is >= 0 and <= 2)
        {
            bool inner = Internal(args[2]);
            if (args.Length == 3 && args[0] == "rules") return Rules(size, inner);
            if (args.Length == 4 && args[0] == "sample" && int.TryParse(args[3], out int n) && n is >= 1 and <= 100)
            {
                var stats = reader.SampleGenerated(size, inner, n);
                var text = new StringBuilder($"Generated {args[2]} section, size {size}\nSamples: {stats.Samples}, unsolvable: {stats.Unsolvable}");
                text.Append($"\nValue (min / avg / max): {Number(stats.ValueMin)} / {Number(stats.ValueAverage)} / {Number(stats.ValueMax)}, sum: {Number(stats.ValueSum)}");
                foreach (var metric in stats.Metrics)
                    text.Append($"\n{metric.Key} (min / avg / max): {metric.Value.Min} / {Number((double)metric.Value.Sum / stats.Samples)} / {metric.Value.Max}, sum: {metric.Value.Sum}");
                return text.ToString();
            }
        }
        throw new FormatException(Usage);
    }

    private static bool Internal(string section) => section switch
    {
        "internal" => true,
        "external" => false,
        _ => throw new FormatException(Usage)
    };

    private static string Number(double? value) => value?.ToString("0.##", CultureInfo.InvariantCulture) ?? "unavailable";

    private static string Format(string name, RuinedMachineLayoutAnalyzer.AnalysisReport report)
    {
        var text = new StringBuilder($"{name} — {(report.IsInternal ? "internal" : "external")}, size {report.Size}");
        text.Append($"\nExpected salvage value: {Number(report.Value)} (includes cache: {Number(report.CacheValue)})");
        text.Append($"\nSolvable: {report.Solvable}");
        foreach (var pair in report.Counts) text.Append($"\n{pair.Key}: {pair.Value}");
        Append("Solution", report.Solution);
        Append("Errors", report.Errors);
        Append("Warnings", report.Warnings);
        return text.ToString();

        void Append(string heading, List<string> lines)
        {
            text.Append($"\n{heading} ({lines.Count})");
            foreach (string line in lines) text.Append("\n  " + line);
        }
    }

    private static string Rules(int size, bool inner)
    {
        var r = RuinedMachineLayoutParams.ForSize(size);
        string grid = $"Grid {9 + size}x{7 + size}. Empty cells are sealed as plating.";
        if (!inner) return grid + $"\nOne central 3x3 access panel with a screw on each side.\nPlating: {r.ExternalPlatingMin}–{r.ExternalPlatingMax} plates (3x2).\nLoose module: {r.ExternalModuleChance}%. External sections have no circuits.";
        return grid + $"\nGuards: {r.Guards}. Trunk: {r.TrunkMin}–{r.TrunkMax} wires ending at a prize." +
            $"\nPrize: {r.PrizeModuleChance}% random module, otherwise a salvage module." +
            $"\nFeed: 0–{r.FeedMax} wires. Double feed: {r.DoubleFeedChance}%. Shared power bus: {r.PowerBusChance}%." +
            $"\nExtended cells: {r.ExtendedCellChance}%. Charge: {r.ChargePercentMin}–{r.ChargePercentMax}%." +
            $"\nPrize plating: {r.PlatingChance}% for 1–{r.PlatingMax} plates." +
            $"\nSmall electronics: {r.ElectronicsMin}–{r.ElectronicsMax}, one in five a turbo booster. Salvage modules: {r.SalvageChance}% each. Internal modules: 75% stuck." +
            $"\nScrew pairs: 0–{r.ScrewPairsMax}, holding a cell or prize clear of wires and devices." +
            $"\nCache panel: {r.CacheChance}%. Cache swiper: {r.CacheSwiperChance}%." +
            "\nA guard can be disabled by removing its only cell or cutting the neck wire leading to all its cells.";
    }
}
