using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity.Visuals;

namespace ProbablyOverhaul.Machines;

public sealed class WineRackDefinition : MachineDefinition
{
    public static readonly SlotGrid Modules = new(1, 7, 5);
    public static readonly SlotGrid Bottles = new(36, 6, 4);
    public const int Battery = 0, Manual = 60;
    public int BasePower { get; }
    public HandlerSlot<Func<IGameItem, bool>> AcceptsBottle { get; }
    public HandlerSlot<Action<IGameItem, ulong>> AgeBottle { get; }
    public HandlerSlot<Func<IGameItem, bool>> AcceptsManual { get; }
    public WineRackDefinition(ResourceId id, ShapeGrid shape, Func<IGameItem, bool> acceptsManual, int basePower = 24) : base(id, shape)
    {
        if (basePower <= 0) throw new ArgumentOutOfRangeException(nameof(basePower));
        BasePower = basePower;
        AcceptsManual = CreateHandler("input/manual", acceptsManual);
        AcceptsBottle = CreateHandler<Func<IGameItem, bool>>("input/wine", item =>
            item.TryGet<IWineBottle>(out var wine) && wine.Stage == WineStage.Finished && !wine.IsCounterfeit);
        AgeBottle = CreateHandler<Action<IGameItem, ulong>>("age", (item, days) => item.Get<IWineBottle>().AdvanceAge(days));
    }
    internal bool Accepts(IGameItem item, int slot) => slot switch
    {
        Battery => item.TryGet<IItemPower>(out _),
        Manual => AcceptsManual.Value(item),
        _ when Modules.ContainsIndex(slot) => item.TryGet<IMachineModule>(out _),
        _ => Bottles.ContainsIndex(slot) && AcceptsBottle.Value(item)
    };
    protected override void AssembleComponents(ItemBuilder b)
    {
        b.Add<IItemShape>(new ItemShape(BodyShape));
        var rack = new WineRackMachine(this, b.Factory);
        rack.BindModuleBay(b, Modules);
        b.Add<IWorkstationAccess>(rack);
        b.Add<IMachinePowerDraw>(rack);
        b.Add<IItemMachine>(rack);
        b.Add<IItemContents>(rack);
        b.Add<IItemProcessor>(rack);
        b.Add<IRechargeableMachine>(rack);
        var panel = new MachineServicePanel(() => rack.Slots, Modules, Bottles, Manual, "mech_evaporator_label_container", processType: MachineSectionTypes.Container, transfer: () => rack);
        b.Add<IItemInventoryPanel>(panel);
        b.Add<IMachineSectionLayout>(panel);
        b.Add<IWineRackDisplay>(rack.Display);
    }
}

internal interface IWineRackDisplay : IItemComponent, IRenderState { int VisibleBottles { get; } }

internal sealed class WineRackDisplay : IWineRackDisplay
{
    public int VisibleBottles { get; private set; }
    public event Action Changed;
    internal void Show(int count)
    {
        if (count == VisibleBottles) return;
        VisibleBottles = count;
        Changed?.Invoke();
    }
}

internal sealed class WineRackMachine : Workstation, IMachinePowerDraw, IItemProcessor, IRechargeableMachine, IModuleBreakdownReceiver, ISocketStorage
{
    private readonly WineRackDefinition rack;
    private int layoutRevision = -1;
    internal WineRackDisplay Display { get; } = new();
    internal WineRackMachine(WineRackDefinition def, IItemFactory factory)
        : base(def, factory, WineRackDefinition.Manual + 1, def.Accepts,
            null, new[] { WineRackDefinition.Modules, WineRackDefinition.Bottles }, true)
    { rack = def; PreferredOutput = WineRackDefinition.Bottles; }
    protected override bool IsBatterySocket(int index) => index == WineRackDefinition.Battery;
    public bool IsSocketSlot(int index) => index is WineRackDefinition.Battery or WineRackDefinition.Manual;
    public void Recharge(int amount) => PowerCharging.ChargeBattery(GetSlot(WineRackDefinition.Battery).Item, amount);
    protected override bool CanExport(int index, string side) => base.CanExport(index, side) &&
        (!WineRackDefinition.Modules.ContainsIndex(index) || CanRemoveInstalledModule(index));
    public bool TryReplaceModule(IGameItem installed, IGameItem product) =>
        Storage.TryGetPlacement(installed, out var p) && WineRackDefinition.Modules.ContainsIndex(p.OriginIndex) &&
        rack.Accepts(product, p.OriginIndex) && Storage.TryReplaceGridItem(installed, product);
    protected override void OnCreated()
    {
        base.OnCreated();
        Owner.Components.InformationChanged += RefreshDisplay;
        RefreshDisplay();
    }
    protected override void OnDestroyed()
    {
        if (Owner != null) Owner.Components.InformationChanged -= RefreshDisplay;
        base.OnDestroyed();
    }
    private void RefreshDisplay()
    {
        if (layoutRevision == Storage.Version) return;
        layoutRevision = Storage.Version;
        int count = 0;
        foreach (var slot in Storage.Contents)
            if (WineRackDefinition.Bottles.ContainsIndex(slot.OriginIndex) && ++count == 6) break;
        Display.Show(count);
    }
    private int Cost(ModuleStats stats)
    {
        long basePower = rack.BasePower;
        long efficient = (long)(basePower - (basePower * stats.Efficiency / 2) / 100m);
        return (int)Math.Clamp(efficient - basePower * stats.Performance / 2 / 100, 1, int.MaxValue);
    }
    public int PowerDraw => Cost(ModuleStats.FromBay(Storage, WineRackDefinition.Modules));
    public bool ProcessOnce(ItemProcessTrigger trigger)
    {
        RequireRuntimeMutation();
        if (Busy || trigger != ItemProcessTrigger.Overnight || GetSlot(WineRackDefinition.Battery).Item?.TryGet<IItemPower>(out var power) != true)
            return false;
        Busy = true;
        try
        {
            List<IGameItem> bottles = null;
            ModuleStats stats = default;
            foreach (var slot in Storage.Contents)
            {
                if (WineRackDefinition.Modules.ContainsIndex(slot.OriginIndex)) stats += slot.Item.Get<IMachineModule>().Contribution;
                else if (WineRackDefinition.Bottles.ContainsIndex(slot.OriginIndex) && rack.AcceptsBottle.Value(slot.Item))
                    (bottles ??= new()).Add(slot.Item);
            }
            if (bottles == null) return false;
            int cost = Cost(stats);
            if (!power.TrySupply(cost)) return false;
            ulong days = (ulong)(1 + Math.Max(0, stats.Quality) / 125);
            foreach (var bottle in bottles)
                if (bottle.Lifecycle == ItemLifecycle.Alive && Storage.ContainsItem(bottle)) rack.AgeBottle.Value(bottle, days);
            ModuleAffixes.AfterRun(Storage, WineRackDefinition.Modules);
            return true;
        }
        finally { Busy = false; }
    }
}
