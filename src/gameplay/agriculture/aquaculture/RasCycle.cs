using System;
using System.Collections.Generic;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Machines;

public sealed partial class RasMachine : IRechargeableMachine, ICheckedItemProcessor, IItemInfoProvider
{
    private MachineStatusText statusInfo;
    public static ItemInfo BuildDefaultInfo(RasMachine machine) => machine.statusInfo.Build(machine.Owner, machine);
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
    var item = context.Item; var view = context.View;
        BuildDefaultInfo(this).Write(view, output);
        if (item == null || view != ItemInfoView.Details) return;
        int live = 0, dead = 0;
        long needMl = 0, powerGen = 0;
        foreach (var p in Storage.Contents)
        {
            if (!p.IsGrid || !SlotsDefinition.Tank.ContainsIndex(p.OriginIndex) || !p.Item.TryGet<IAquaticStock>(out var fish)) continue;
            if (fish.Dead) dead++;
            else { live++; needMl += fish.WaterLoad.WaterDemandMl; powerGen += fish.GeneratedPower; }
        }
        var waterItem = GetSlot(1).Item;
        if (waterItem == null || !waterItem.TryGet<ILiquidContainer>(out var liquid))
        {
            output.Add(new ItemInfoEntry("<color=#E87070>" + Ras.Texts.NoWaterTank.Value + "</color>"));
        }
        else
        {
            long waterMl = liquid.Contents.Volume / 1000;
            string waterColor = needMl == 0 || waterMl >= needMl ? "#9EE8E8" : waterMl >= needMl * 0.5f ? "#E8D055" : "#E87070";
            output.Add(new ItemInfoEntry($"<color={waterColor}>{Ras.Texts.Water.Format(waterMl, needMl)}</color>"));
            float wastePct = liquid.Contents.Volume == 0 || !liquid.Contents.Catalog.TryGet(RasWaterCycle.WasteId, out var wasteChem)
                ? 0f : liquid.Contents.GetAmount(wasteChem) * 100f / liquid.Contents.Volume;
            string wasteColor = wastePct < 3f ? "#9EE8E8" : wastePct < 8f ? "#E8D055" : "#E87070";
            output.Add(new ItemInfoEntry($"<color={wasteColor}>{Ras.Texts.Waste.Format(wastePct.ToString("0.0"))}</color>"));
        }
        string stockLine = dead > 0 ? Ras.Texts.StockDead.Format(live, dead) : Ras.Texts.Stock.Format(live);
        output.Add(new ItemInfoEntry($"<color={(dead > 0 ? "#E8D055" : "#9EE8E8")}>{stockLine}</color>"));
        if (powerGen > 0) output.Add(new ItemInfoEntry($"<color=#8EC8E8>{Ras.Texts.EelPower.Format(powerGen)}</color>"));
        if (GetSlot(SlotsDefinition.DispenserIndex).Item?.TryGet<IFeedDispenser>(out var dispenser) == true)
            output.Add(new ItemInfoEntry($"<color=#9EE8E8>{Ras.Texts.DispenserStored.Format(dispenser.StoredCalories, dispenser.CapacityCalories)}</color>"));
        output.Add(new ItemInfoEntry($"<color=#9EE8E8>{Ras.Texts.Upgrades.Value}</color>"));
        output.Add(new ItemInfoEntry($"<color=#9EE8E8>{Ras.Texts.StorageUpgrade.Format(Ras.Texts.ScrapMetal.Value, WidthUpgrades, Ras.MaxWidthUpgrades)}</color>"));
        output.Add(new ItemInfoEntry($"<color=#9EE8E8>{Ras.Texts.StorageUpgrade.Format(Ras.Texts.MetalIngot.Value, HeightUpgrades, Ras.MaxHeightUpgrades)}</color>"));
        output.Add(new ItemInfoEntry($"<color=#9EE8E8>{Ras.Texts.EfficiencyUpgrade.Format(Ras.Texts.Electronics.Value, PowerUpgrades, Ras.MaxPowerUpgrades)}</color>"));
    }

    public void Recharge(int amount) => PowerCharging.ChargeBattery(GetSlot(0).Item, amount);
    public AnimalEnclosure Enclosure => new AnimalEnclosure(Storage, SlotsDefinition.Tank);
    public void GetTankCondition(out bool hasWaterTank, out float waterRatio, out float wastePercent, out bool powered)
    {
        var waterItem = GetSlot(1).Item;
        hasWaterTank = waterItem != null;
        ILiquidContainer liquid = null;
        waterItem?.TryGet(out liquid);
        long waterMl = liquid?.Contents.Volume / 1000 ?? 0;
        long demand = 0;
        foreach (var p in Storage.Contents)
            if (p.IsGrid && SlotsDefinition.Tank.ContainsIndex(p.OriginIndex) &&
                p.Item.TryGet<IAquaticStock>(out var fish) && !fish.Dead)
                demand += fish.WaterLoad.WaterDemandMl;
        waterRatio = demand == 0 ? 1f : waterMl / (float)demand;
        wastePercent = liquid == null || liquid.Contents.Volume == 0 || !liquid.Contents.Catalog.TryGet(RasWaterCycle.WasteId, out var wasteChem)
            ? 0f : liquid.Contents.GetAmount(wasteChem) * 100f / liquid.Contents.Volume;
        var battery = GetSlot(0).Item;
        powered = battery?.TryGet<IItemPower>(out var power) == true && power.CanSupply(PowerUse);
    }
    private bool processing;
    public void ProcessEarly(ItemProcessTrigger trigger)
    {
        if (trigger != ItemProcessTrigger.Overnight) return;
        RequireRuntimeMutation();
        long output = 0;
        foreach (var item in Enclosure.Residents())
            if (item.TryGet<IAquaticStock>(out var fish)) output += fish.GeneratedPower;
        if (output <= 0) return;
        int generated = (int)Math.Min(output, int.MaxValue);
        Recharge(generated);
        PowerCharging.ChargeAdjacent(Owner, generated);
    }

    public ProcessCheck CheckProcess(ItemProcessTrigger trigger) => EvaluateTank(trigger, false);
    public ProcessCheck TryProcess(ItemProcessTrigger trigger) => EvaluateTank(trigger, true);
    public bool ProcessOnce(ItemProcessTrigger trigger) => TryProcess(trigger).CanRun;

    private ProcessCheck EvaluateTank(ItemProcessTrigger trigger, bool execute)
    {
        if (trigger != ItemProcessTrigger.Overnight) return ProcessCheck.Blocked("The RAS only runs overnight.", "ras_overnight_only");
        if (Owner?.Lifecycle != ItemLifecycle.Alive) return ProcessCheck.Blocked("The RAS is unavailable.", "ras_unavailable");
        if (processing) return ProcessCheck.Blocked("The RAS is busy.", "ras_busy");
        RequireRuntimeMutation();
        processing = true;
        try { return ((RasDefinition)Definition).ProcessTankHandler.Value(new RasProcessContext(this, trigger, execute)); }
        finally { processing = false; }
    }

    public ProcessCheck ProcessTank(bool execute)
    {
        bool hasStock = false, hasLive = false;
        float carcassWaste = 0;
        foreach (var placement in Storage.Contents)
        {
            if (!placement.IsGrid || !SlotsDefinition.Tank.ContainsIndex(placement.OriginIndex) ||
                !placement.Item.TryGet<IAquaticStock>(out var fish)) continue;
            hasStock = true;
            if (!fish.Dead) { hasLive = true; break; }
            if (!execute) carcassWaste += fish.WaterLoad.WasteMl;
        }
        if (!hasStock) return TankResult(false, 0, "");
        var waterItem = GetSlot(1).Item;
        ILiquidContainer water = null;
        waterItem?.TryGet(out water);
        // Take the residents before drawing power: a modded power source can move items during the draw.
        var tank = Enclosure;
        var stock = execute ? tank.Residents() : null;
        bool powered = false;
        string message = "";
        if (!hasLive) message = Ras.Texts.Carcasses.Value;
        else if (water == null || water.Contents.Volume == 0) message = Ras.Texts.NoWater.Value;
        else
        {
            var battery = GetSlot(0).Item;
            powered = battery?.TryGet<IItemPower>(out var power) == true &&
                (execute ? power.TrySupply(PowerUse) : power.CanSupply(PowerUse));
            if (!powered) message = Ras.Texts.NoPower.Value;
        }
        if (!execute) return TankResult(hasLive, carcassWaste, message);
        var gains = new Dictionary<IGameItem, float>(ItemReferenceComparer.Instance);
        if (!powered)
            foreach (var item in stock)
                if (tank.Contains(item) && item.TryGet<IAquaticStock>(out var fish) && !fish.Dead) fish.OnPowerLoss();

        Action<IGameItem, float> recordGain = (item, grams) => gains[item] = grams;
        foreach (var item in stock)
            if (tank.Contains(item) && item.TryGet<IAquaticStock>(out var fish) && !fish.Dead && item.TryGet<IAquaticGrowth>(out var growth))
                growth.Grow(tank, factory, recordGain);

        IFeedDispenser dispenser = null;
        GetSlot(SlotsDefinition.DispenserIndex).Item?.TryGet(out dispenser);
        foreach (var item in tank.Residents())
            if (tank.Contains(item) && item.TryGet<IAquaticStock>(out var fish) && !fish.Dead && item.TryGet<IAquaticGrowth>(out var growth))
                growth.Feed(tank, dispenser, gains.TryGetValue(item, out var grams) ? grams : null);

        stock = tank.Residents();
        float waste = 0, remediation = 0;
        long demand = 0;
        foreach (var item in stock)
        {
            if (!item.TryGet<IAquaticStock>(out var fish)) continue;
            var load = fish.WaterLoad;
            waste += load.WasteMl;
            if (fish.Dead) continue;
            if (fish is not FishStock fishStock || fishStock.Species.UsesStandardRemediation)
                remediation += load.RemediationMl;
            demand += load.WaterDemandMl;
        }
        int tankCapacity = waterItem?.TryGet<ILiquidCapacity>(out var limit) == true ? limit.Microlitres : int.MaxValue;
        float wastePercent = water == null ? 0 : ((RasDefinition)Definition).TreatWaterHandler.Value(
            new RasTreatmentContext(this, water, waste, remediation, powered, tankCapacity, stock));
        float ratio = demand == 0 ? 1 : (water?.Contents.Volume / 1000 ?? 0) / (float)demand;
        foreach (var item in stock)
            if (tank.Contains(item) && item.TryGet<IAquaticStock>(out var fish) && !fish.Dead)
                fish.ApplyWaterConditions(ratio, wastePercent, powered);
        foreach (var item in stock)
            if (tank.Contains(item) && item.TryGet<IAquaticStock>(out var fish) && !fish.Dead && item.TryGet<IAquaticReproduction>(out var brood))
                brood.TryLayEggs(tank, factory);
        foreach (var item in tank.Residents())
            if (tank.Contains(item) && item.TryGet<IAquaticStock>(out var fish) && !fish.Dead && item.TryGet<IAquaticGrowth>(out var growth))
                growth.Move(tank);
        return TankResult(hasLive, waste, message);
    }

    private static ProcessCheck TankResult(bool hasLive, float waste, string message) =>
        hasLive || waste > 0 ? ProcessCheck.Ready(message) : ProcessCheck.Blocked("There is no stock or waste to process.", "ras_empty");
}

public static class RasWaterCycle
{
    public static readonly ResourceId WaterId = Id("water"), WasteId = Id("organic_waste");
    internal static readonly IReadOnlyList<RasRemediationRule> DefaultRules = Array.AsReadOnly(new[]
    {
        Rule("heavy_metal", 25, 100),
        Rule("chemical_contaminant", 16, 50),
        Rule("physical_contaminant", 7, 10)
    });

    internal static void Configure(Content.RegistrationPlan plan) =>
        plan.OnRegister(AgricultureFlows.RasRemediations, writer =>
        {
            foreach (var rule in DefaultRules)
                writer.Register(new RasRemediationRule(rule.Id, rule.ChemicalId, rule.FloorBasisPoints, rule.Priority));
        });

    private static RasRemediationRule Rule(string name, int floor, int priority)
    {
        var rule = new RasRemediationRule(new ResourceId(ResourceId.VanillaSource, "ras_remediation", name), Id(name), floor, priority);
        rule.Freeze();
        return rule;
    }

    private static ResourceId Id(string name) => new ResourceId(ResourceId.VanillaSource, "chemical", name);

    public static float Treat(RasTreatmentContext context) =>
        Treat(context, context.Machine is IItemOwnedComponent { Owner.Definition: RasDefinition definition }
            ? definition.RemediationRules : DefaultRules);

    internal static float Treat(RasTreatmentContext context, IReadOnlyList<RasRemediationRule> rules) => context.Liquid == null ? 0 :
        Treat(context.Liquid, context.WasteMl, context.RemediationMl, context.Machine, context.Powered,
            context.TankCapacityMicrolitres, context.Residents, rules);

    public static float Treat(ILiquidContainer liquid, float wasteMl, float remediationMl, RasMachine machine,
        bool powered, int tankCapacity, IReadOnlyList<IGameItem> residents = null) =>
        Treat(new RasTreatmentContext(machine, liquid, wasteMl, remediationMl, powered, tankCapacity, residents));

    private static float Treat(ILiquidContainer liquid, float wasteMl, float remediationMl, IRasMachine machine,
        bool powered, int tankCapacity, IReadOnlyList<IGameItem> residents, IReadOnlyList<RasRemediationRule> rules)
    {
        var current = liquid.Contents;
        var catalog = current.Catalog;
        var water = catalog.Get(WaterId);
        var waste = catalog.Get(WasteId);
        var sample = new GameLiquid(catalog); sample.CopyFrom(current);
        int Convert(Chemical from, Chemical to, int requested)
        {
            int amount = Math.Min(requested, Math.Min(sample.GetAmount(from), int.MaxValue - sample.GetAmount(to)));
            if (amount <= 0 || from == to) return 0;
            sample.SetAmount(from, sample.GetAmount(from) - amount);
            sample.SetAmount(to, sample.GetAmount(to) + amount);
            return amount;
        }
        int produced = AnimalChance.Round(wasteMl * 1000);
        int converted = Math.Min(produced, sample.GetAmount(water));
        Convert(water, waste, converted);
        int extra = Math.Min(produced - converted, tankCapacity - sample.GetAmount(waste));
        if (extra > 0) sample.SetAmount(waste, sample.GetAmount(waste) + extra);
        int clean = sample.GetAmount(water), capacity = AnimalChance.Round(remediationMl * 1000);
        if (capacity > 0 && clean > 0)
            for (int i = 0; i < rules.Count; i++)
            {
                var rule = rules[i];
                if (!catalog.TryGet(rule.ChemicalId, out var matter) ||
                    !catalog.TryGet(rule.ReplacementChemicalId, out var replacement)) continue;
                int available = sample.GetAmount(matter);
                if (available <= 0) continue;
                int amount = rule.RemediateHandler.Value(new RasRemediationStepContext(
                    rule, sample, matter, replacement, clean, available, capacity));
                if (amount > 0) Convert(matter, replacement, amount);
            }
        if (residents != null)
            for (int i = 0; i < residents.Count; i++)
                if (residents[i].TryGet<FishStock>(out var fishStock) && !fishStock.Dead)
                    fishStock.Species.TankTreatHandler.Value(new FishTankTreatmentContext(
                        fishStock, sample, Convert, powered, tankCapacity));
        Action consumeFilterWear = null;
        if (powered)
            for (int i = 0; i < machine.SlotsDefinition.FilterCount; i++)
            {
                var item = machine.GetSlot(machine.SlotsDefinition.Index(RasSlotRole.Filter, i))?.Item;
                if (item == null || !item.TryGet<IWaterFilter>(out var filter)) continue;
                consumeFilterWear += filter.Prepare(sample, (substance, amount) => Convert(substance, water, amount));
            }
        liquid.SetContents(sample, consumeFilterWear == null ? null : () => { consumeFilterWear(); return true; });
        var actual = liquid.Contents;
        return actual.Volume == 0 ? 0 : actual.GetAmount(waste) * 100f / actual.Volume;
    }
}
