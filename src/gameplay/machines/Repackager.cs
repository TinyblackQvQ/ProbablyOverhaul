using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Machines;

/// <summary>Single-battery workstation that reduces the heat of orthogonally adjacent stolen items once per night (upstream 101-rev2 RepackagerHelper).</summary>
public class Repackager : Workstation, IRepackager, IItemDropTarget, IMaterialUpgradeTarget, IMachinePowerDraw,
    IRechargeableMachine, IItemProcessor, ISocketStorage, IItemUnitValue, IItemInfoProvider
{
    public const int BatterySlot = 0;

    private readonly RepackagerDefinition config;
    private readonly RepackagerTexts texts;
    private readonly IWritableBaseProperty<int> heatPerSide;
    private readonly IWritableBaseProperty<int> powerDraw;
    private readonly Dictionary<IGameItem, int> neighborSides = new(ItemReferenceComparer.Instance);
    private int heatUpgrades;
    private int powerUpgrades;
    private int addedUnitValue;

    public ItemDropHandlers OnDropItem { get; }
    public int HeatUpgrades => heatUpgrades;
    public int PowerUpgrades => powerUpgrades;
    public int MaxHeatUpgrades => config.MaxHeatUpgrades;
    public int MaxPowerUpgrades => config.MaxPowerUpgrades;
    public int MaxSidesCounted => config.MaxSidesCounted;
    public IModifiableProperty<int> HeatPerSide => heatPerSide;
    public IModifiableProperty<int> PowerDrawProperty => powerDraw;
    public int PowerDraw => Math.Max(config.MinPowerUse, powerDraw.Value);
    public int AddedUnitValue => addedUnitValue;
    public long UnitValue => Math.Max(0, (long)config.BaseUnitValue + addedUnitValue);
    public event Action<IGameItem, int> HeatReduced;

    public Repackager(MachineDefinition machineDef, RepackagerDefinition config, IItemFactory factory, RepackagerTexts texts)
        : base(machineDef, factory, 1, static (item, slot) => slot == BatterySlot && item.TryGet<IItemPower>(out _))
    {
        this.config = config ?? throw new ArgumentNullException(nameof(config));
        this.texts = texts ?? throw new ArgumentNullException(nameof(texts));
        heatPerSide = new ModifiableProperty<int>(config.BaseHeatPerSide, static (a, b) => checked(a + b));
        powerDraw = new ModifiableProperty<int>(Math.Max(config.MinPowerUse, config.BasePowerUse), static (a, b) => checked(a + b));
        OnDropItem = new ItemDropHandlers(this, TryApplyMaterial, AcceptsMaterial);
    }

    public bool IsSocketSlot(int slot) => slot == BatterySlot;
    public void Recharge(int amount) => PowerCharging.ChargeBattery(GetSlot(BatterySlot).Item, amount);
    public int ComputeHeatReduction(IGameItem target, int touchingSides) =>
        Math.Max(0, config.ComputeHeatReduction.Value(target, heatPerSide.Value, touchingSides));

    public bool AcceptsMaterial(IGameItem material)
        => TryGetUpgrade(material, out _, out _, out _, out _);

    private bool TryGetUpgrade(IGameItem material, out int nextHeat, out int nextPower, out int heatBase, out int powerBase)
    {
        nextHeat = heatUpgrades;
        nextPower = powerUpgrades;
        heatBase = powerBase = 0;
        if (Owner == null || Owner.Lifecycle != ItemLifecycle.Alive || material == null || material.Lifecycle != ItemLifecycle.Alive)
            return false;
        if (ReferenceEquals(material, Owner)) return false;
        var owner = Owner.Components.Possession?.Owner as Player;
        if (owner == null || !ReferenceEquals(material.Components.Possession?.Owner, owner)) return false;
        if (material.Definition.Id.Equals(config.HeatUpgradeMaterial))
        {
            if (nextHeat >= config.MaxHeatUpgrades) return false;
            nextHeat++;
        }
        else if (material.Definition.Id.Equals(config.PowerUpgradeMaterial))
        {
            if (nextPower >= config.MaxPowerUpgrades) return false;
            nextPower++;
        }
        else return false;
        return TryGetBases(nextHeat, nextPower, out heatBase, out powerBase);
    }

    public bool TryApplyMaterial(IGameItem material)
    {
        if (!TryGetUpgrade(material, out int nextHeat, out int nextPower, out int heatBase, out int powerBase)) return false;
        Owner.Runtime?.RequireMainThread();
        long valueGain = Trading.TradeValue.Of(material);
        heatUpgrades = nextHeat;
        powerUpgrades = nextPower;
        addedUnitValue += (int)Math.Clamp(valueGain, 0L, int.MaxValue - addedUnitValue);
        heatPerSide.SetBase(heatBase);
        powerDraw.SetBase(powerBase);
        UpgradeMaterial.Consume(material);
        ItemSound.Play(Owner, GameAudio.Ratchet);
        MarkDataChanged();
        Owner.Components.NotifyInformationChanged();
        return true;
    }

    ItemDropResult IMaterialUpgradeTarget.UseMaterial(IGameItem material, ItemDropPhase phase)
    {
        if (!AcceptsMaterial(material)) return ItemDropResult.Pass;
        if (phase == ItemDropPhase.Preview) return ItemDropResult.Accept;
        return TryApplyMaterial(material) ? ItemDropResult.Accept : ItemDropResult.Reject;
    }

    private bool TryGetBases(int heat, int power, out int heatBase, out int powerBase)
    {
        long h = config.BaseHeatPerSide + (long)heat * config.HeatUpgradePerSide;
        long p = Math.Max(config.MinPowerUse, config.BasePowerUse + (long)heat * config.HeatUpgradePowerIncrease - (long)power * config.PowerUpgradeReduction);
        if (h is < int.MinValue or > int.MaxValue || p > int.MaxValue)
        {
            heatBase = powerBase = 0;
            return false;
        }
        heatBase = (int)h;
        powerBase = (int)p;
        return true;
    }

    public bool ProcessOnce(ItemProcessTrigger trigger)
    {
        if (trigger != ItemProcessTrigger.Overnight) return false;
        if (Owner == null || Owner.Lifecycle != ItemLifecycle.Alive) return false;
        bool inStash = OutingStashScope.IsPowerSuppressed(Owner);
        var owner = Owner.Components.Possession?.Owner as Player;
        if (!inStash && owner == null) return false;
        var parentSlots = Owner.Slots();
        if (parentSlots == null) return false;
        parentSlots.CollectTouchingSides(Owner, neighborSides);
        if (neighborSides.Count == 0) return false;

        List<(IGameItem Item, IStolenGoods Goods, int Sides)> targets = null;
        foreach (var entry in neighborSides)
        {
            var candidate = entry.Key;
            if (entry.Value <= 0 || candidate.Lifecycle != ItemLifecycle.Alive) continue;
            if (inStash ? candidate.Components.Possession != null : !ReferenceEquals(candidate.Components.Possession?.Owner, owner)) continue;
            if (!candidate.TryGet<IStolenGoods>(out var goods) || !goods.IsStolen) continue;
            (targets ??= new()).Add((candidate, goods, entry.Value));
        }
        neighborSides.Clear();
        if (targets == null || targets.Count == 0) return false;

        var battery = GetSlot(BatterySlot).Item;
        if (battery == null || !battery.TryGet<IItemPower>(out var power) || !power.TrySupply(PowerDraw))
            return false;

        for (int i = 0; i < targets.Count; i++)
        {
            var (item, goods, sides) = targets[i];
            if (item.Lifecycle != ItemLifecycle.Alive || !goods.IsStolen) continue;
            int reduction = ComputeHeatReduction(item, sides);
            if (reduction <= 0) continue;
            int before = goods.Heat;
            goods.SetHeat(Math.Max(0, before - reduction));
            int delta = Math.Max(0, before - goods.Heat);
            if (delta > 0) HeatReduced?.Invoke(item, delta);
        }
        return true;
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        int perSide = Math.Max(0, heatPerSide.Value);
        int maxPerItem = (int)Math.Min(int.MaxValue, (long)perSide * Math.Max(0, config.MaxSidesCounted));
        output.Add(new ItemInfoEntry(texts.Rate.Format(perSide, maxPerItem), null,
            heatUpgrades > 0 ? Presentation.ItemHintStyle.Complete : Presentation.ItemHintStyle.Progress));
        output.Add(new ItemInfoEntry(" "));
        output.Add(new ItemInfoEntry(texts.UpgradeHeader.Value, null, Presentation.ItemHintStyle.Label));
        output.Add(new ItemInfoEntry(texts.UpgradeHeat.Format(texts.ScrapName.Value, heatUpgrades, config.MaxHeatUpgrades), null, Presentation.ItemHintStyle.Progress));
        output.Add(new ItemInfoEntry(texts.UpgradeEfficiency.Format(texts.ElectronicName.Value, powerUpgrades, config.MaxPowerUpgrades), null, Presentation.ItemHintStyle.Progress));
    }

    public override string StateKey => "ps::component/repackager";
    public override int SchemaVersion => 1;

    public override JObject SaveData(IItemFactory operation)
    {
        var data = base.SaveData(operation);
        data["heatUpgrades"] = heatUpgrades;
        data["powerUpgrades"] = powerUpgrades;
        data["addedValue"] = addedUnitValue;
        return data;
    }

    public override void ReadData(JObject data, int version, IItemFactory operation)
    {
        if (version != 1) throw new ArgumentException("Invalid repackager schema version.");
        int nextHeat = ReadNonNegativeInt(data, "heatUpgrades", config.MaxHeatUpgrades);
        int nextPower = ReadNonNegativeInt(data, "powerUpgrades", config.MaxPowerUpgrades);
        int nextAdded = ReadNonNegativeInt(data, "addedValue", int.MaxValue);
        if (!TryGetBases(nextHeat, nextPower, out int heatBase, out int powerBase))
            throw new ArgumentException("Repackager upgrade totals exceed the supported range.");
        base.ReadData(data, version, operation);
        heatUpgrades = nextHeat;
        powerUpgrades = nextPower;
        addedUnitValue = nextAdded;
        heatPerSide.SetBase(heatBase);
        powerDraw.SetBase(powerBase);
    }

    private static int ReadNonNegativeInt(JObject data, string key, int max)
    {
        var token = data?[key];
        if (token == null || token.Type == JTokenType.Null) return 0;
        if (token.Type != JTokenType.Integer) throw new ArgumentException($"Invalid repackager field '{key}'.");
        int value = (int)token;
        if (value < 0 || value > max) throw new ArgumentException($"Repackager field '{key}' out of range.");
        return value;
    }
}

/// <summary>Cached localization bindings for <see cref="Repackager"/> tooltips.</summary>
public sealed class RepackagerTexts
{
    public TextRef Rate { get; }
    public TextRef UpgradeHeader { get; }
    public TextRef UpgradeHeat { get; }
    public TextRef UpgradeEfficiency { get; }
    public TextRef ScrapName { get; }
    public TextRef ElectronicName { get; }

    public RepackagerTexts(TextCatalog texts, Resources.ResourceId itemId)
    {
        Rate = texts.Bind(itemId, "rate", "Heat Reduction: {0}% per side in contact, up to {1}% per item each night");
        UpgradeHeader = texts.Bind(itemId, "upgrade_header", "Upgrade:");
        UpgradeHeat = texts.Bind(itemId, "upgrade_heat", "Heat Reduction ({0}): {1}/{2}");
        UpgradeEfficiency = texts.Bind(itemId, "upgrade_efficiency", "Efficiency ({0}): {1}/{2}");
        ScrapName = texts.Bind(StockItem.Item("scrap_metal"), "name", "Scrap Metal");
        ElectronicName = texts.Bind(StockItem.Item("common_electronic"), "name", "Common Electronics");
    }
}
