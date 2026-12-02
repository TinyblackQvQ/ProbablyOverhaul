using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using ProbablyOverhaul.Adapters.Vanilla;

internal static class Program
{
    private static double Time(Action install)
    {
        long start = Stopwatch.GetTimestamp();
        install();
        return (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
    }

    private static void Main()
    {
        using var liquid = new VanillaItemTargets(new ProbablyOverhaul.Items.CategoryRegistry());
        Action queries = VanillaRunQueries.Install;
        Action tag = liquid.Install;
        var order = Environment.GetEnvironmentVariable("PO_PROFILE_FIRST");
        double queryTime, tagTime;
        _ = Stopwatch.GetTimestamp();
        if (order == "queries")
        {
            queryTime = Time(queries);
            tagTime = Time(tag);
        }
        else
        {
            tagTime = Time(tag);
            queryTime = Time(queries);
        }
        var installed = Harmony.GetAllPatchedMethods().ToArray();
        int queryCount = installed.Count(m => Harmony.GetPatchInfo(m).Owners.Contains("tinyblack.probablyoverhaul.run-queries"));
        int tagCount = installed.Count(m => Harmony.GetPatchInfo(m).Owners.Contains("tinyblack.probablyoverhaul.liquid-tag-reads"));
        if (queryCount != 7 || tagCount != 1) throw new InvalidOperationException("Unexpected patch counts.");
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "first={0} queries7_ms={1:F3} tag1_ms={2:F3}", order, queryTime, tagTime));
        VanillaRunQueries.Uninstall();
    }
}
