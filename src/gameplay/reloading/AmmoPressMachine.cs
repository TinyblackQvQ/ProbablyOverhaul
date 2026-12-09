using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Reloading;

/// <summary>Executes overnight ammunition assembly and spent-casing cleaning with a shared single cycle power draw.</summary>
public class AmmoPressMachine : ItemComponent, IAmmoPress, IMachinePowerDraw, ICheckedItemProcessor,
    ITurboBoostTarget, IRechargeableMachine, IMaterialUpgradeTarget, IItemUnitValue, IItemInfoProvider, IItemStateComponent
{
    private static readonly ResourceId ScrapMetal = StockItem.Item("scrap_metal");
    private static readonly ResourceId CommonElectronic = StockItem.Item("common_electronic");
    private const int MaxLoopsPerCycle = 1000;

    private readonly AmmoPressTrays trays;
    private readonly AmmoPressDefinition definition;
    private readonly IItemFactory factory;
    private readonly IItemRegistry items;
    private readonly PublishedDefinitions<ReloadRecipeDefinition> recipes;

    private int speedUpgrades;
    private int powerUpgrades;
    private long addedValue;
    private ResourceId? activeOutputId;
    private int workProgress;
    private int workTarget;
    private ResourceId? activeCleanOutputId;
    private int cleanUses;
    private int cleanProgress;
    private int cleanTarget;

    private readonly struct RoundPlan
    {
        public readonly IGameItem Projectile;
        public readonly IGameItem Casing;
        public readonly IGameItem Primer;
        public readonly List<(IGameItem Item, int Count)> PowderDraws;
        public readonly ResourceId OutputAmmoId;
        public int WorkRequired { get; }

        public RoundPlan(IGameItem projectile, IGameItem casing, IGameItem primer,
            List<(IGameItem Item, int Count)> powderDraws, ResourceId outputAmmoId, int workRequired)
        {
            Projectile = projectile;
            Casing = casing;
            Primer = primer;
            PowderDraws = powderDraws;
            OutputAmmoId = outputAmmoId;
            WorkRequired = workRequired;
        }
    }

    public int SpeedUpgrades => speedUpgrades;
    public int PowerUpgrades => powerUpgrades;
    public int Speed => definition.SpeedHandler.Value(speedUpgrades);
    public int PowerDraw => definition.PowerCostHandler.Value(speedUpgrades, powerUpgrades);
    public bool IsWorking => activeOutputId.HasValue;
    public bool IsCleaning => activeCleanOutputId.HasValue;
    public ResourceId? ActiveOutputId => activeOutputId;
    public ResourceId? ActiveCleanOutputId => activeCleanOutputId;
    public float ProgressRatio => !IsWorking ? 0f : workTarget > 0 ? Math.Clamp((float)workProgress / workTarget, 0f, 1f) : 1f;
    public float CleaningRatio => !IsCleaning ? 0f : cleanTarget > 0 ? Math.Clamp((float)cleanProgress / cleanTarget, 0f, 1f) : 1f;
    public long UnitValue
    {
        get
        {
            long baseValue = Owner?.Definition.DefaultUnitValue ?? 150L;
            if (baseValue > 0 && addedValue > long.MaxValue - baseValue) return long.MaxValue;
            return Math.Max(0L, baseValue + addedValue);
        }
    }

    public AmmoPressMachine(AmmoPressTrays trays, AmmoPressDefinition definition, IItemFactory factory,
        IItemRegistry items, PublishedDefinitions<ReloadRecipeDefinition> recipes)
    {
        this.trays = trays ?? throw new ArgumentNullException(nameof(trays));
        this.definition = definition ?? throw new ArgumentNullException(nameof(definition));
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        this.items = items ?? throw new ArgumentNullException(nameof(items));
        this.recipes = recipes;
    }

    public bool CanUpgradeSpeed() => speedUpgrades < definition.MaxSpeedUpgrades;
    public bool CanUpgradeEfficiency() => powerUpgrades < definition.MaxPowerUpgrades;
    public int GetCleanedUses(int usedUses) => definition.CleanYieldHandler.Value(usedUses, speedUpgrades);

    public ItemDropResult UseMaterial(IGameItem material, ItemDropPhase phase)
    {
        if (material == null || Owner == null || Owner.Lifecycle != ItemLifecycle.Alive) return ItemDropResult.Pass;
        if (Owner.Components.Possession is not { } holder || !holder.Contains(material)) return ItemDropResult.Pass;
        bool isSpeed = material.Definition.Id.Equals(ScrapMetal);
        bool isEfficiency = !isSpeed && material.Definition.Id.Equals(CommonElectronic);
        if (!isSpeed && !isEfficiency) return ItemDropResult.Pass;
        if (isSpeed && !CanUpgradeSpeed() || isEfficiency && !CanUpgradeEfficiency()) return ItemDropResult.Reject;
        if (phase == ItemDropPhase.Preview) return ItemDropResult.Accept;
        Owner.Runtime?.RequireMainThread();
        if (isSpeed) speedUpgrades++;
        else powerUpgrades++;
        addedValue = checked(addedValue + material.UnitValue);
        UpgradeMaterial.Consume(material);
        MarkDataChanged();
        return ItemDropResult.Accept;
    }

    public void Recharge(int amount) => PowerCharging.ChargeBattery(trays.GetSlot(AmmoPressSlots.Battery).Item, amount);
    public ProcessCheck CheckProcess(ItemProcessTrigger trigger) => Process(execute: false);
    public ProcessCheck TryProcess(ItemProcessTrigger trigger) => Process(execute: true);
    public bool ProcessOnce(ItemProcessTrigger trigger) => TryProcess(trigger).CanRun;

    private ProcessCheck Process(bool execute)
    {
        Owner.Runtime?.RequireMainThread();
        if (trays.Busy) return ProcessCheck.BlockedKey("ammo_press_busy");
        if (Speed <= 0) return ProcessCheck.BlockedKey("ammo_press_speed");
        var battery = trays.GetSlot(AmmoPressSlots.Battery).Item;
        if (battery == null || !battery.TryGet<IItemPower>(out var power) || !power.CanSupply(PowerDraw))
            return ProcessCheck.BlockedKey("ammo_press_power");
        bool hasWork = IsWorking || IsCleaning || TryFindRound(out _) || FindUsedCasing() != null;
        if (!hasWork) return ProcessCheck.BlockedKey("ammo_press_idle");
        if (!execute) return ProcessCheck.Ready();

        trays.Busy = true;
        try
        {
            bool powered = false;
            bool changed = false;
            RunPressing(power, ref powered, ref changed);
            RunCleaning(power, ref powered, ref changed);
            if (changed) MarkDataChanged();
            return changed ? ProcessCheck.Ready() : ProcessCheck.BlockedKey("ammo_press_power");
        }
        finally
        {
            trays.Busy = false;
        }
    }

    private void RunPressing(IItemPower power, ref bool powered, ref bool changed)
    {
        int budget = Speed;
        int cost = PowerDraw;
        for (int i = 0; i < MaxLoopsPerCycle && budget > 0; i++)
        {
            if (!IsWorking)
            {
                if (!TryFindRound(out var round) || (!powered && !power.TrySupply(cost)))
                    break;
                powered = true;
                changed = true;
                StartRound(round);
            }
            int step = Math.Min(budget, Math.Max(0, workTarget - workProgress));
            if (step > 0)
            {
                if (!powered && !power.TrySupply(cost))
                    break;
                powered = true;
                changed = true;
                workProgress += step;
                budget -= step;
            }
            if (workProgress < workTarget) break;
            PlacePressedOutput();
            activeOutputId = null;
            workProgress = 0;
            workTarget = 0;
            changed = true;
        }
    }

    private void RunCleaning(IItemPower power, ref bool powered, ref bool changed)
    {
        int budget = Speed;
        int cost = PowerDraw;
        for (int i = 0; i < MaxLoopsPerCycle && budget > 0; i++)
        {
            if (!IsCleaning)
            {
                var used = FindUsedCasing();
                if (used == null || (!powered && !power.TrySupply(cost)))
                    break;
                powered = true;
                changed = true;
                StartCleaning(used);
            }
            int step = Math.Min(budget, Math.Max(0, cleanTarget - cleanProgress));
            if (step > 0)
            {
                if (!powered && !power.TrySupply(cost))
                    break;
                powered = true;
                changed = true;
                cleanProgress += step;
                budget -= step;
            }
            if (cleanProgress < cleanTarget) break;
            PlaceCleanedOutput();
            activeCleanOutputId = null;
            cleanUses = 0;
            cleanProgress = 0;
            cleanTarget = 0;
            changed = true;
        }
    }

    private bool TryFindRound(out RoundPlan plan)
    {
        plan = default;
        var primer = FindComponent(AmmoPressSlots.Primer, ReloadComponentKind.Primer);
        var powderSources = new List<(IGameItem Item, int Available)>();
        long totalPowder = 0;
        foreach (var item in ReloadComponent.ItemsInGridOrder(trays.Slots, AmmoPressSlots.Powder))
        {
            if (!item.TryGet<IReloadComponent>(out var comp) || comp.Kind != ReloadComponentKind.Powder) continue;
            int available = ReloadComponent.GetUsesLeft(item);
            if (available <= 0) continue;
            powderSources.Add((item, available));
            totalPowder += available;
        }
        if (totalPowder == 0) return false;

        foreach (var item in ReloadComponent.ItemsInGridOrder(trays.Slots, AmmoPressSlots.Projectile))
        {
            if (ReloadComponent.GetUsesLeft(item) <= 0) continue;
            if (!TryResolveProjectile(item, out int caliber, out var outputId, out int work, out bool requiresPrimer, out int powderUses))
                continue;
            if (requiresPrimer && primer == null) continue;
            if (totalPowder < powderUses) continue;
            if (!items.TryGet(outputId, out _)) continue;
            var casing = FindComponent(AmmoPressSlots.Casing, ReloadComponentKind.Casing, caliber);
            if (casing == null) continue;
            var draws = new List<(IGameItem Item, int Count)>();
            int remaining = powderUses;
            for (int i = 0; i < powderSources.Count && remaining > 0; i++)
            {
                int take = Math.Min(remaining, powderSources[i].Available);
                draws.Add((powderSources[i].Item, take));
                remaining -= take;
            }
            plan = new RoundPlan(item, casing, requiresPrimer ? primer : null, draws, outputId, work);
            return true;
        }
        return false;
    }

    private bool TryResolveProjectile(IGameItem item, out int caliber, out ResourceId outputId,
        out int work, out bool requiresPrimer, out int powderUses)
    {
        if (recipes != null)
        {
            foreach (var recipe in recipes)
            {
                if (recipe.ProjectileItemId.Equals(item.Definition.Id))
                {
                    caliber = recipe.Caliber;
                    outputId = recipe.OutputAmmoId;
                    work = recipe.WorkRequired;
                    requiresPrimer = recipe.RequiresPrimer;
                    powderUses = recipe.PowderUses;
                    return true;
                }
            }
        }
        if (item.TryGet<IReloadProjectile>(out var projectile))
        {
            caliber = projectile.Caliber;
            outputId = projectile.OutputAmmoId;
            work = projectile.WorkRequired;
            requiresPrimer = projectile.RequiresPrimer;
            powderUses = projectile.PowderUses;
            return true;
        }
        caliber = 0; outputId = default; work = 0; requiresPrimer = false; powderUses = 0;
        return false;
    }

    private IGameItem FindComponent(SlotGrid grid, ReloadComponentKind kind, int caliber = -1)
    {
        foreach (var item in ReloadComponent.ItemsInGridOrder(trays.Slots, grid))
        {
            if (!item.TryGet<IReloadComponent>(out var comp) || comp.Kind != kind) continue;
            if (ReloadComponent.GetUsesLeft(item) <= 0) continue;
            if (caliber >= 0 && comp.Caliber != caliber) continue;
            return item;
        }
        return null;
    }

    private IGameItem FindUsedCasing()
    {
        foreach (var item in ReloadComponent.ItemsInGridOrder(trays.Slots, AmmoPressSlots.CleanInput))
        {
            if (!item.TryGet<IUsedCasing>(out var casing)) continue;
            if (ReloadComponent.GetUsesLeft(item) <= 0 || !items.TryGet(casing.CleanCasingId, out _)) continue;
            return item;
        }
        return null;
    }

    private void StartRound(in RoundPlan plan)
    {
        ReloadComponent.ConsumeOne(plan.Projectile);
        ReloadComponent.ConsumeOne(plan.Casing);
        for (int i = 0; i < plan.PowderDraws.Count; i++)
            ReloadComponent.ConsumeUses(plan.PowderDraws[i].Item, plan.PowderDraws[i].Count);
        if (plan.Primer != null)
            ReloadComponent.ConsumeOne(plan.Primer);
        activeOutputId = plan.OutputAmmoId;
        workProgress = 0;
        workTarget = Math.Max(1, plan.WorkRequired);
    }

    private void StartCleaning(IGameItem used)
    {
        var casing = used.Get<IUsedCasing>();
        int uses = Math.Max(1, ReloadComponent.GetUsesLeft(used));
        int target = (int)Math.Clamp((long)uses * Math.Max(1, casing.WorkPerUse), 1L, int.MaxValue);
        used.Destroy();
        activeCleanOutputId = casing.CleanCasingId;
        cleanUses = uses;
        cleanProgress = 0;
        cleanTarget = target;
    }

    private void PlacePressedOutput()
    {
        if (activeOutputId is not ResourceId outputId || !items.TryGet(outputId, out _)) return;
        using var handoff = ItemPossession.BeginTransfer();
        var made = factory.Create(outputId);
        ItemPossession.Transfer(made, Owner.Components.Possession);
        if (!ReloadComponent.TryPlaceOrOverflow(Owner, trays.Slots, AmmoPressSlots.Output, made))
            made.Destroy();
    }

    private void PlaceCleanedOutput()
    {
        if (activeCleanOutputId is not ResourceId cleanId) return;
        int produced = GetCleanedUses(cleanUses);
        if (produced <= 0) return;
        ReloadComponent.AddUsesToGrid(Owner, trays.Slots, AmmoPressSlots.CleanOutput, factory, items, cleanId, produced);
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        var shop = context.Host as ShopSession;
        if (activeOutputId is ResourceId outId)
            output.Add(new ItemInfoEntry(ReloadComponent.FormatMechanic(shop, "mech_ammo_press_tooltip_pressing",
                "Pressing: {0}", ReloadComponent.ItemLabel(shop, outId)), ProgressRatio, 1.0));
        if (activeCleanOutputId is ResourceId cleanId)
            output.Add(new ItemInfoEntry(ReloadComponent.FormatMechanic(shop, "mech_ammo_press_tooltip_cleaning",
                "Cleaning: {0} ({1}%)", ReloadComponent.ItemLabel(shop, cleanId), (int)Math.Floor(CleaningRatio * 100f)), CleaningRatio, 1.0));
        string scrapName = ReloadComponent.ItemLabel(shop, ScrapMetal);
        string elecName = ReloadComponent.ItemLabel(shop, CommonElectronic);
        output.Add(new ItemInfoEntry(ReloadComponent.FormatMechanic(shop, "mech_ammo_press_tooltip_upgrade_speed",
            "Progress Speed ({0}): {1}/{2}", scrapName, speedUpgrades, definition.MaxSpeedUpgrades)));
        output.Add(new ItemInfoEntry(ReloadComponent.FormatMechanic(shop, "mech_ammo_press_tooltip_clean_yield",
            "Cleaning Yield: {0} casings per {1} used casings", GetCleanedUses(10), 10)));
        output.Add(new ItemInfoEntry(ReloadComponent.FormatMechanic(shop, "mech_fridge_tooltip_upgrade_efficiency",
            "Power Efficiency ({0}): {1}/{2}", elecName, powerUpgrades, definition.MaxPowerUpgrades)));
    }

    public string StateKey => "ps::component/ammo_press";
    public int SchemaVersion => 1;

    public JObject SaveData()
    {
        var data = new JObject
        {
            ["speedUpgrades"] = speedUpgrades,
            ["powerUpgrades"] = powerUpgrades,
            ["addedValue"] = addedValue
        };
        if (activeOutputId is ResourceId outId)
        {
            data["output"] = outId.FullId;
            data["workProgress"] = workProgress;
            data["workTarget"] = workTarget;
        }
        if (activeCleanOutputId is ResourceId cleanId)
        {
            data["cleanOutput"] = cleanId.FullId;
            data["cleanUses"] = cleanUses;
            data["cleanProgress"] = cleanProgress;
            data["cleanTarget"] = cleanTarget;
        }
        return data;
    }

    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data == null) throw new ArgumentException("Invalid ammo press state.");
        speedUpgrades = Math.Clamp(data.Value<int>("speedUpgrades"), 0, definition.MaxSpeedUpgrades);
        powerUpgrades = Math.Clamp(data.Value<int>("powerUpgrades"), 0, definition.MaxPowerUpgrades);
        addedValue = Math.Max(0L, data.Value<long>("addedValue"));
        string outStr = data.Value<string>("output");
        if (!string.IsNullOrEmpty(outStr))
        {
            activeOutputId = ResourceId.Parse(outStr);
            workTarget = Math.Max(1, data.Value<int>("workTarget"));
            workProgress = Math.Clamp(data.Value<int>("workProgress"), 0, workTarget);
        }
        else
        {
            activeOutputId = null;
            workProgress = 0;
            workTarget = 0;
        }
        string cleanStr = data.Value<string>("cleanOutput");
        if (!string.IsNullOrEmpty(cleanStr))
        {
            activeCleanOutputId = ResourceId.Parse(cleanStr);
            cleanUses = Math.Max(1, data.Value<int>("cleanUses"));
            cleanTarget = Math.Max(1, data.Value<int>("cleanTarget"));
            cleanProgress = Math.Clamp(data.Value<int>("cleanProgress"), 0, cleanTarget);
        }
        else
        {
            activeCleanOutputId = null;
            cleanUses = 0;
            cleanProgress = 0;
            cleanTarget = 0;
        }
        MarkDataChanged();
    }
}
