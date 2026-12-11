using System;
using System.Collections.Generic;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Salvage;

public static partial class RuinedMachineGenerator
{
    public static bool Roll(int percent, Random random = null)
    {
        if (percent <= 0) return false;
        if (percent >= 100) return true;
        return (random ?? GameplayRandom.Current).Next(100) < percent;
    }

    public static bool RollFloat(float percent, Random random = null)
    {
        if (percent <= 0f) return false;
        if (percent >= 100f) return true;
        return (random ?? GameplayRandom.Current).NextDouble() * 100.0 < percent;
    }

    /// <summary>Matches upstream ModuleHelper.GetRandomModuleId roll probabilities.</summary>
    public static string RollRandomModuleId(Random random = null)
    {
        var rng = random ?? GameplayRandom.Current;
        if (Roll(23, rng)) return "system_module_performance";
        if (Roll(23, rng)) return "system_module_efficiancy";
        if (Roll(23, rng)) return "system_module_quality";
        if (Roll(10, rng)) return "system_module_overclock";
        if (Roll(10, rng)) return "system_module_eco";
        if (Roll(10, rng)) return "system_module_fineness";
        return "system_module_performance";
    }

    public static IGameItem SpawnModuleOrItem(IItemFactory factory, IItemRegistry registry, string rawId, Random random = null)
    {
        var rng = random ?? GameplayRandom.Current;
        bool rollModule = false;
        string id = rawId;
        switch (rawId)
        {
            case "@random_module":
                id = RollRandomModuleId(rng);
                rollModule = id is "system_module_performance" or "system_module_efficiancy" or "system_module_quality";
                break;
            case "random_performance_module":
                id = "system_module_performance";
                rollModule = true;
                break;
            case "random_efficiency_module":
                id = "system_module_efficiancy";
                rollModule = true;
                break;
            case "random_quality_module":
                id = "system_module_quality";
                rollModule = true;
                break;
            case "random_node":
                id = "node_medium";
                rollModule = true;
                break;
        }
        var rid = id.IndexOf("::", StringComparison.Ordinal) >= 0 ? ResourceId.Parse(id) : StockItem.Item(id);
        if (!registry.TryGet(rid, out _)) return null;
        var item = factory.Create(rid);
        try
        {
            if (rollModule && item.TryGet<IModuleLootRoll>(out var lootRoll))
                lootRoll.Roll(rng, withAffixes: true);
            return item;
        }
        catch { item.Destroy(); throw; }
    }

    public static void SetCellChargePercent(IGameItem cell, int percent)
    {
        if (cell == null || !cell.TryGet<IStoredItemPower>(out var stored)) return;
        int clamped = Math.Clamp(percent, 1, 100);
        int target = Math.Max(1, stored.Capacity * clamped / 100);
        if (stored.Charge > target) stored.TrySupply(stored.Charge - target);
        else if (stored.Charge < target && cell.TryGet<IRechargeablePower>(out var recharger))
            recharger.Recharge(target - stored.Charge);
    }

    public static void RollCellCharge(IGameItem cell, int size, Random random = null)
    {
        var rules = RuinedMachineLayoutParams.ForSize(size);
        var rng = random ?? GameplayRandom.Current;
        SetCellChargePercent(cell, rng.Next(rules.ChargePercentMin, rules.ChargePercentMax + 1));
    }

    /// <summary>Rolls hidden Cache loot matching upstream RuinedMachineHelper.RollCacheLoot weights and caps.</summary>
    public static List<IGameItem> RollCacheLoot(int score, int size, IItemFactory factory, IItemRegistry registry, Random random = null)
    {
        var rng = random ?? GameplayRandom.Current;
        var rare = new List<string>();
        if (RollFloat(0.1f * score, rng)) rare.Add("system_capped_neural_core");
        if (RollFloat(0.2f * score, rng)) rare.Add("module_extractor_advanced");
        if (RollFloat(0.2f * score, rng)) rare.Add("turbo_booster_adv");
        // Cross-unit item registered in U15; skipped cleanly while absent from the active catalog.
        if (RollFloat(0.2f * score, rng)) rare.Add("module_programmer");
        if (RollFloat(1f * score, rng)) rare.Add("energy_credit_breeder");
        if (RollFloat(1f * score, rng)) rare.Add("module_bay_expansion_kit");
        if (RollFloat(2f * score, rng)) rare.Add("energy_credit_ext");
        if (Roll(5 * score, rng)) rare.Add("module_extractor");
        if (RollFloat(2.5f * score, rng)) rare.Add("@random_module");
        if (Roll(5 * score, rng)) rare.Add("random_node");

        var filler = new List<string>
        {
            "turbo_booster", "turbo_booster", "turbo_booster",
            "common_electronic", "common_electronic", "common_electronic"
        };
        for (int i = filler.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (filler[i], filler[j]) = (filler[j], filler[i]);
        }

        int cap = Math.Max(0, 2 + 2 * size);
        var chosen = new List<string>(cap);
        for (int i = 0; i < rare.Count && chosen.Count < cap; i++)
            chosen.Add(rare[i]);
        for (int i = 0; i < filler.Count && chosen.Count < cap; i++)
            chosen.Add(filler[i]);

        var result = new List<IGameItem>(chosen.Count);
        try
        {
            for (int i = 0; i < chosen.Count; i++)
            {
                var spawned = SpawnModuleOrItem(factory, registry, chosen[i], rng);
                if (spawned != null) result.Add(spawned);
            }
            return result;
        }
        catch
        {
            foreach (var item in result) item.Destroy();
            throw;
        }
    }

    public static void PopulateCache(RuinedMachineTrays trays, SlotGrid cacheGrid, int score, int size,
        IItemFactory factory, IItemRegistry registry, Random random = null)
    {
        var rng = random ?? GameplayRandom.Current;
        var items = RollCacheLoot(score, size, factory, registry, rng);
        for (int i = 0; i < items.Count; i++)
            RuinedMachinePlacement.PlaceAtRandom(trays, cacheGrid, items[i], null, null, rng, latchWires: false);
    }

}
