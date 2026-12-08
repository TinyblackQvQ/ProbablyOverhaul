using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;

namespace ProbablyOverhaul.Machines;

/// <summary>An owned item component holding rechargeable reserve energy that offsets metered electricity bills at closing.</summary>
public interface IStoredElectricityProvider : IItemComponent
{
    int StoredEnergy { get; }
    int MaxStoredEnergy { get; }
    int DrawStoredEnergy(int amount);
}

public enum ReactorUpgradeEffect
{
    Decay,
    Charge,
    JunkLoss,
    PowerOutput,
    Generation
}

public sealed class ReactorUpgradeNode
{
    public string Id { get; }
    public ReactorUpgradeEffect Effect { get; }
    public int MaxLevel { get; }
    public int AmountPerLevel { get; }
    public IReadOnlyList<string> ConnectedFrom { get; }
    public int CellX { get; }
    public int CellY { get; }
    public string NameField { get; }
    public string RankLabel { get; }
    public string IconAtlas { get; }
    public string IconSprite { get; }

    public ReactorUpgradeNode(
        string id,
        ReactorUpgradeEffect effect,
        int maxLevel,
        int amountPerLevel,
        int cellX,
        int cellY,
        string nameField,
        string rankLabel,
        string iconAtlas,
        string iconSprite,
        params string[] connectedFrom)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Node id is required.", nameof(id));
        if (maxLevel <= 0) throw new ArgumentOutOfRangeException(nameof(maxLevel));
        if (amountPerLevel <= 0) throw new ArgumentOutOfRangeException(nameof(amountPerLevel));
        Id = id;
        Effect = effect;
        MaxLevel = maxLevel;
        AmountPerLevel = amountPerLevel;
        CellX = cellX;
        CellY = cellY;
        NameField = nameField ?? throw new ArgumentNullException(nameof(nameField));
        RankLabel = rankLabel ?? "";
        IconAtlas = iconAtlas ?? "";
        IconSprite = iconSprite ?? "";
        ConnectedFrom = connectedFrom ?? Array.Empty<string>();
    }
}

/// <summary>Read/write contract for a makeshift micro nuclear reactor and its upgrade graph.</summary>
public interface ILocalReactor : IReactorIntegrity, IStoredElectricityProvider
{
    int Integrity { get; }
    int MaxIntegrity { get; }
    int Decay { get; }
    int ChargePerNight { get; }
    int GenerationPerNight { get; }
    int JunkMaxLoss { get; }
    int UpgradePoints { get; }
    int AssignedLevels { get; }
    int TotalLevels { get; }
    bool ProvidesPower { get; }
    bool PowerOutputDoubled { get; }
    bool WillExplodeNextNight { get; }
    int GetNodeLevel(string nodeId);
    bool IsNodeAvailable(string nodeId);
    bool CanSpendPoint(string nodeId);
    bool TrySpendPoint(string nodeId);
    bool CanAddPowerCell(IGameItem cell);
    bool TryAddPowerCell(IGameItem cell);
}

/// <summary>Canonical 12-node / 36-level upgrade graph for the makeshift reactor (100-rev16).</summary>
public static class ReactorUpgradeGraph
{
    private const string AtlasMaterial = "Items/items_material";
    private const string AtlasTool = "Items/items_tool";
    private const string AtlasTool2 = "Items/items_tool2";

    public static readonly IReadOnlyList<ReactorUpgradeNode> Nodes = new[]
    {
        new ReactorUpgradeNode("integrity_1", ReactorUpgradeEffect.Decay, 5, 1, 0, 1, "node_integrity", "I", AtlasMaterial, "scrap_metal"),
        new ReactorUpgradeNode("integrity_2", ReactorUpgradeEffect.Decay, 5, 1, 1, 1, "node_integrity", "II", AtlasMaterial, "scrap_metal", "integrity_1"),
        new ReactorUpgradeNode("integrity_3", ReactorUpgradeEffect.Decay, 5, 1, 2, 1, "node_integrity", "III", AtlasMaterial, "scrap_metal", "integrity_2"),
        new ReactorUpgradeNode("integrity_4", ReactorUpgradeEffect.Decay, 3, 1, 3, 1, "node_integrity", "IV", AtlasMaterial, "scrap_metal", "integrity_3"),
        new ReactorUpgradeNode("charge_1", ReactorUpgradeEffect.Charge, 1, 1, 0, 2, "node_charge", "I", AtlasTool, "battery20", "integrity_1"),
        new ReactorUpgradeNode("charge_2", ReactorUpgradeEffect.Charge, 1, 1, 1, 2, "node_charge", "II", AtlasTool, "battery60", "integrity_2"),
        new ReactorUpgradeNode("charge_3", ReactorUpgradeEffect.Charge, 1, 1, 2, 2, "node_charge", "III", AtlasTool, "battery100", "integrity_3"),
        new ReactorUpgradeNode("generation_1", ReactorUpgradeEffect.Generation, 3, 5, 0, 3, "node_generation", "I", AtlasTool2, "current_converter", "charge_1"),
        new ReactorUpgradeNode("generation_2", ReactorUpgradeEffect.Generation, 3, 10, 1, 3, "node_generation", "II", AtlasTool2, "current_converter", "charge_2"),
        new ReactorUpgradeNode("generation_3", ReactorUpgradeEffect.Generation, 3, 20, 2, 3, "node_generation", "III", AtlasTool2, "current_converter", "charge_3"),
        new ReactorUpgradeNode("junk_repair", ReactorUpgradeEffect.JunkLoss, 5, 1, 0, 0, "node_junk", "", AtlasMaterial, "scrap_metal_2", "integrity_1"),
        new ReactorUpgradeNode("power_output", ReactorUpgradeEffect.PowerOutput, 1, 1, 3, 2, "node_power", "", AtlasTool, "powerblock_on", "integrity_4")
    };

    private static readonly Dictionary<string, ReactorUpgradeNode> ById = BuildLookup();
    public static int TotalLevels { get; } = SumLevels();

    private static Dictionary<string, ReactorUpgradeNode> BuildLookup()
    {
        var map = new Dictionary<string, ReactorUpgradeNode>(Nodes.Count, StringComparer.Ordinal);
        foreach (var node in Nodes) map[node.Id] = node;
        return map;
    }

    private static int SumLevels()
    {
        int sum = 0;
        foreach (var node in Nodes) sum += node.MaxLevel;
        return sum;
    }

    public static ReactorUpgradeNode Find(string id) =>
        !string.IsNullOrEmpty(id) && ById.TryGetValue(id, out var node) ? node : null;

    internal static int FillEffect(Dictionary<string, int> levels, ReactorUpgradeEffect effect, int wanted)
    {
        int total = 0;
        foreach (var node in Nodes)
        {
            if (node.Effect != effect) continue;
            levels.TryGetValue(node.Id, out int lv);
            total += lv * node.AmountPerLevel;
        }
        foreach (var node in Nodes)
        {
            if (node.Effect != effect) continue;
            levels.TryGetValue(node.Id, out int lv);
            while (total < wanted && lv < node.MaxLevel)
            {
                lv++;
                total += node.AmountPerLevel;
            }
            if (lv > 0) levels[node.Id] = lv;
        }
        return total;
    }
}
