using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Machines;

internal sealed class LocalReactor : ItemComponent, ILocalReactor, INightPowerGenerator, IEarlyItemProcessor,
    IItemDropTarget, IItemInfoProvider, IItemStateComponent
{
    internal const int StartMaxEnergy = 250;
    internal const int BaseGeneration = 10;
    internal const int StartIntegrity = 100;
    internal const int BaseDecay = 18;
    internal const int PowerThreshold = 25;
    internal const int BaseCharge = 1;
    internal const int BaseJunkMaxLoss = 5;
    internal const int DamagePerWaste = 160;

    private static readonly ResourceId WasteId = StockItem.Item("nuclear_waste");
    private static readonly ResourceId EndingId = new("ps", "ending", "reactor");
    private static readonly ResourceId EnergyCellId = StockItem.Item("energy_credit");
    private static readonly ResourceId ExtendedCellId = StockItem.Item("energy_credit_ext");

    private readonly ItemDefinition electronics;
    private readonly IReadOnlyDictionary<string, TextRef> text;
    private readonly Dictionary<string, int> nodeLevels = new(StringComparer.Ordinal);
    private int health = StartIntegrity;
    private int capacity = StartIntegrity;
    private int wasteProgress;
    private int upgradePoints;
    private int storedEnergy;
    private int maxStoredEnergy = StartMaxEnergy;
    private string[] cachedLines;
    private long cachedRevision = -1;

    public ItemDropHandlers OnDropItem { get; }
    public int Integrity => health;
    public int MaxIntegrity => capacity;
    public int Decay => Math.Max(0, BaseDecay - EffectTotal(ReactorUpgradeEffect.Decay));
    public int ChargePerNight => BaseCharge + EffectTotal(ReactorUpgradeEffect.Charge);
    public int StoredEnergy => storedEnergy;
    public int MaxStoredEnergy => maxStoredEnergy;
    public int GenerationPerNight => BaseGeneration + EffectTotal(ReactorUpgradeEffect.Generation);
    public int JunkMaxLoss => Math.Max(0, BaseJunkMaxLoss - EffectTotal(ReactorUpgradeEffect.JunkLoss));
    public int UpgradePoints => upgradePoints;
    public int TotalLevels => ReactorUpgradeGraph.TotalLevels;
    public bool ProvidesPower => health > PowerThreshold;
    public bool PowerOutputDoubled => EffectTotal(ReactorUpgradeEffect.PowerOutput) > 0;
    public bool WillExplodeNextNight => Decay > 0 && health - Decay <= 0;

    public int AssignedLevels
    {
        get
        {
            int sum = 0;
            foreach (var node in ReactorUpgradeGraph.Nodes)
                if (nodeLevels.TryGetValue(node.Id, out int lv)) sum += lv;
            return sum;
        }
    }

    internal LocalReactor(ItemDefinition electronics, IReadOnlyDictionary<string, TextRef> text)
    {
        this.electronics = electronics;
        this.text = text;
        OnDropItem = new ItemDropHandlers(this, TryDropMaterial, CanDropMaterial);
    }

    protected override void OnCreated() => UpdateState();

    private void UpdateState()
    {
        cachedLines = null;
        if (Owner != null)
        {
            LocalPower.Supplying.SetActive(Owner, ProvidesPower);
            LocalPower.DoubledOutput.SetActive(Owner, PowerOutputDoubled);
            LocalPower.HasStoredEnergy.SetActive(Owner, storedEnergy > 0);
        }
        ChargingEquipment.ShopOf(Owner)?.Get<ShopNightServices>().InvalidateNightServiceQuotes();
        MarkDataChanged();
    }

    private int EffectTotal(ReactorUpgradeEffect effect)
    {
        int sum = 0;
        foreach (var node in ReactorUpgradeGraph.Nodes)
            if (node.Effect == effect && nodeLevels.TryGetValue(node.Id, out int lv))
                sum += lv * node.AmountPerLevel;
        return sum;
    }

    public int GetNodeLevel(string nodeId) =>
        ReactorUpgradeGraph.Find(nodeId) is { } node && nodeLevels.TryGetValue(node.Id, out int lv)
            ? Math.Clamp(lv, 0, node.MaxLevel) : 0;

    public bool IsNodeAvailable(string nodeId)
    {
        var node = ReactorUpgradeGraph.Find(nodeId);
        if (node == null) return false;
        if (node.ConnectedFrom.Count == 0) return true;
        for (int i = 0; i < node.ConnectedFrom.Count; i++)
        {
            var parent = ReactorUpgradeGraph.Find(node.ConnectedFrom[i]);
            if (parent != null && GetNodeLevel(parent.Id) >= parent.MaxLevel) return true;
        }
        return false;
    }

    public bool CanSpendPoint(string nodeId) =>
        ReactorUpgradeGraph.Find(nodeId) is { } node &&
        upgradePoints > 0 &&
        IsNodeAvailable(node.Id) &&
        GetNodeLevel(node.Id) < node.MaxLevel;

    public bool TrySpendPoint(string nodeId)
    {
        Owner?.Runtime?.RequireMainThread();
        if (!CanSpendPoint(nodeId)) return false;
        var node = ReactorUpgradeGraph.Find(nodeId);
        nodeLevels[node.Id] = GetNodeLevel(node.Id) + 1;
        upgradePoints--;
        UpdateState();
        ItemSound.Play(Owner, GameAudio.Ratchet);
        return true;
    }

    private bool CanAddUpgradePoint(IGameItem material) =>
        material != null && material.Definition == electronics && AssignedLevels + upgradePoints < TotalLevels;

    private static bool TryGetStoredPower(IGameItem cell, out IStoredItemPower stored)
    {
        if (cell.TryGet<IStoredItemPower>(out stored)) return true;
        if (cell.TryGet<IItemPower>(out var power) && power is IStoredItemPower fallback)
        {
            stored = fallback;
            return true;
        }
        stored = null;
        return false;
    }

    public bool CanAddPowerCell(IGameItem cell) =>
        cell != null && cell != Owner && cell.Lifecycle == ItemLifecycle.Alive &&
        (cell.Definition.Id.Equals(EnergyCellId) || cell.Definition.Id.Equals(ExtendedCellId)) &&
        TryGetStoredPower(cell, out var stored) && stored.Capacity > 0 &&
        maxStoredEnergy <= int.MaxValue - stored.Capacity;

    public bool TryAddPowerCell(IGameItem cell)
    {
        Owner?.Runtime?.RequireMainThread();
        if (!CanAddPowerCell(cell) || !TryGetStoredPower(cell, out var stored)) return false;
        int addCap = stored.Capacity;
        int addCharge = Math.Clamp(stored.Charge, 0, addCap);
        maxStoredEnergy += addCap;
        storedEnergy = (int)Math.Min(maxStoredEnergy, (long)storedEnergy + addCharge);
        cell.Destroy();
        UpdateState();
        ItemSound.Play(Owner, GameAudio.Ratchet);
        return true;
    }

    private bool CanDropMaterial(IGameItem material) => CanAddUpgradePoint(material) || CanAddPowerCell(material);

    private bool TryDropMaterial(IGameItem material)
    {
        if (CanAddUpgradePoint(material))
        {
            upgradePoints++;
            UpgradeMaterial.Consume(material);
            UpdateState();
            ItemSound.Play(Owner, GameAudio.Ratchet);
            return true;
        }
        return TryAddPowerCell(material);
    }

    public int DrawStoredEnergy(int amount)
    {
        Owner?.Runtime?.RequireMainThread();
        if (amount <= 0 || storedEnergy <= 0) return 0;
        int drawn = Math.Min(amount, storedEnergy);
        storedEnergy -= drawn;
        UpdateState();
        return drawn;
    }

    public bool CanRepair(int restored, int lost) => restored > 0 && lost >= 0 && health < capacity;

    public bool TryRepair(int restored, int lost)
    {
        Owner?.Runtime?.RequireMainThread();
        if (!CanRepair(restored, lost)) return false;
        int effectiveLoss = lost > 0 ? Math.Max(0, lost - EffectTotal(ReactorUpgradeEffect.JunkLoss)) : 0;
        capacity = Math.Max(0, capacity - effectiveLoss);
        health = (int)Math.Min(capacity, (long)health + restored);
        UpdateState();
        return true;
    }

    public void SettleNightPower()
    {
        var shop = ChargingEquipment.ShopOf(Owner);
        if (shop == null) return;
        int lost = Math.Min(health, Decay);
        health -= lost;
        wasteProgress += lost;
        while (wasteProgress >= DamagePerWaste)
        {
            wasteProgress -= DamagePerWaste;
            HeavyEquipment.ReturnProduct(Owner, shop, shop.ItemFactory.Create(WasteId));
        }
        if (health == 0)
        {
            UpdateState();
            shop.FinishRun(EndingId);
            return;
        }
        var night = shop.Get<ShopNightServices>();
        if (!ProvidesPower) night.AddNightReportLine(text["no_power"]);
        if (WillExplodeNextNight) night.AddNightReportLine(text["critical"]);
        if (ProvidesPower) storedEnergy = (int)Math.Min(maxStoredEnergy, (long)storedEnergy + GenerationPerNight);
        UpdateState();
    }

    public void ProcessEarly(ItemProcessTrigger trigger)
    {
        if (trigger == ItemProcessTrigger.Overnight && ProvidesPower)
            PowerCharging.ChargeAdjacent(Owner, ChargePerNight);
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        var anchor = text["integrity"];
        if (cachedLines == null || cachedRevision != anchor.Revision)
        {
            cachedRevision = anchor.Revision;
            var lines = new List<string>(10)
            {
                anchor.Format(health, capacity)
            };
            if (!ProvidesPower) lines.Add(text["no_power"].Value);
            if (WillExplodeNextNight) lines.Add(text["critical"].Value);
            lines.Add(text["decay"].Format(Decay));
            lines.Add(text["upgrades"].Format(AssignedLevels, TotalLevels));
            if (upgradePoints > 0) lines.Add(text["points"].Format(upgradePoints));
            if (ChargePerNight > 0) lines.Add(text["charge"].Format(ChargePerNight));
            lines.Add(text["energy"].Format(storedEnergy, maxStoredEnergy));
            lines.Add(text["generation"].Format(ProvidesPower ? GenerationPerNight : 0));
            if (JunkMaxLoss != BaseJunkMaxLoss) lines.Add(text["junk_loss"].Format(JunkMaxLoss));
            if (PowerOutputDoubled) lines.Add(text["node_power_desc"].Format(100));
            cachedLines = lines.ToArray();
        }
        for (int i = 0; i < cachedLines.Length; i++) output.Add(new ItemInfoEntry(cachedLines[i]));
    }

    public string StateKey => "probablystolen::component/local_reactor";
    public int SchemaVersion => 2;

    public JObject SaveData()
    {
        var nodes = new JObject();
        foreach (var node in ReactorUpgradeGraph.Nodes)
            if (nodeLevels.TryGetValue(node.Id, out int lv) && lv > 0)
                nodes[node.Id] = lv;
        return new JObject
        {
            ["health"] = health,
            ["capacity"] = capacity,
            ["waste"] = wasteProgress,
            ["points"] = upgradePoints,
            ["energy"] = storedEnergy,
            ["maxEnergy"] = maxStoredEnergy,
            ["nodes"] = nodes
        };
    }

    public void ReadData(JObject data, int version)
    {
        if (data == null || data["health"]?.Type != JTokenType.Integer ||
            data["capacity"]?.Type != JTokenType.Integer || data["waste"]?.Type != JTokenType.Integer)
            throw new ArgumentException("Invalid reactor state.");
        int cap = (int)data["capacity"];
        int hp = (int)data["health"];
        int progress = (int)data["waste"];
        if ((uint)cap > StartIntegrity || hp < 0 || hp > cap || (uint)progress >= DamagePerWaste)
            throw new ArgumentException("Invalid reactor state.");

        var loadedNodes = new Dictionary<string, int>(StringComparer.Ordinal);
        int points = 0;
        int energy = 0;
        int maxEnergy = StartMaxEnergy;

        if (version == 1)
        {
            if (data["upgrades"]?.Type != JTokenType.Integer) throw new ArgumentException("Invalid legacy reactor state.");
            int legacyUpgrades = (int)data["upgrades"];
            if ((uint)legacyUpgrades > BaseDecay) throw new ArgumentException("Invalid legacy reactor upgrades.");
            if (legacyUpgrades > 0)
            {
                int wantedCharge = Math.Min(4, 1 + legacyUpgrades / 5) - 1;
                int leftover = legacyUpgrades - ReactorUpgradeGraph.FillEffect(loadedNodes, ReactorUpgradeEffect.Decay, legacyUpgrades);
                ReactorUpgradeGraph.FillEffect(loadedNodes, ReactorUpgradeEffect.Charge, wantedCharge);
                if (leftover > 0) points = leftover;
            }
        }
        else if (version == 2)
        {
            if (data["points"]?.Type != JTokenType.Integer || data["energy"]?.Type != JTokenType.Integer ||
                data["maxEnergy"]?.Type != JTokenType.Integer || data["nodes"] is not JObject nodes)
                throw new ArgumentException("Invalid reactor v2 state.");
            points = (int)data["points"];
            energy = (int)data["energy"];
            maxEnergy = (int)data["maxEnergy"];
            if (points < 0 || maxEnergy < StartMaxEnergy || energy < 0 || energy > maxEnergy)
                throw new ArgumentException("Invalid reactor energy or points.");
            int assigned = 0;
            foreach (var prop in nodes.Properties())
            {
                var node = ReactorUpgradeGraph.Find(prop.Name);
                if (node == null || prop.Value.Type != JTokenType.Integer)
                    throw new ArgumentException("Invalid reactor node entry.");
                int lv = (int)prop.Value;
                if (lv < 0 || lv > node.MaxLevel) throw new ArgumentException("Invalid reactor node level.");
                if (lv > 0) { loadedNodes[node.Id] = lv; assigned += lv; }
            }
            if (assigned + points > TotalLevels) throw new ArgumentException("Reactor upgrade total exceeds graph limit.");
        }
        else
        {
            throw new ArgumentException("Unsupported reactor state version.");
        }

        capacity = cap;
        health = hp;
        wasteProgress = progress;
        upgradePoints = points;
        storedEnergy = energy;
        maxStoredEnergy = maxEnergy;
        nodeLevels.Clear();
        foreach (var pair in loadedNodes) nodeLevels[pair.Key] = pair.Value;
        UpdateState();
    }
}
