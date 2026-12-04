using System;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Chemistry;

internal sealed class Evaporator : LaboratoryStation, IMachinePowerDraw, IItemProcessor, ITurboBoostTarget, IRechargeableMachine, IModuleBreakdownReceiver
{
    private const int Battery = 17, Collector = 18, Note = 19;
    private static readonly Resources.ResourceId manual = StockItem.Item("postit");
    internal static void Register(ItemWriter w)
    {
        var t = new LaboratoryText(w,StockItem.Item("evaporator"),("container","Container"),("modules","Modules"),("collector","Distillate"));
        LaboratoryEquipment.Register(w,"evaporator",300,t,(d,b) =>
        {
            var machine = new Evaporator(d,b,t);
            b.Add<IMachinePowerDraw>(machine);
            b.Add<IItemProcessor>(machine); b.Add<ITurboBoostTarget>(machine); b.Add<IRechargeableMachine>(machine);
            return machine;
        });
    }
    private Evaporator(WorkstationDefinition d,ItemBuilder b,LaboratoryText t)
        : base(d,b,20,Accept,t,new[]{Modules},new FarmPanel.Section(FarmPanel.Socket(Battery),backdrop:FarmPanel.Battery,icon:FarmPanel.Power),
            ModuleSection,BottleSection,new FarmPanel.Section(FarmPanel.Socket(Collector),"collector",BottleSection.Backdrop),
            new FarmPanel.Section(FarmPanel.Socket(Note),backdrop:FarmPanel.Note,icon:FarmPanel.NoteIcon)) { }
    protected override bool IsBatterySocket(int index) => index == Battery;
    private static bool Accept(IGameItem item,int slot) => slot switch
    {
        Battery => item.TryGet<IItemPower>(out _),
        0 or Collector => item.TryGet<ILiquidContainer>(out _),
        Note => item.Definition.Id.Equals(manual),
        _ => Modules.ContainsIndex(slot) && (item.TryGet<IMachineModule>(out _) || item.TryGet<ISolventRecovery>(out _))
    };
    protected override bool IsModuleSocket(int index) => Modules.ContainsIndex(index);
    public override bool IsSocketSlot(int index) => !Modules.ContainsIndex(index);
    public void Recharge(int amount) => PowerCharging.ChargeBattery(GetSlot(Battery).Item,amount);
    bool IModuleBreakdownReceiver.TryReplaceModule(IGameItem installed,IGameItem product) =>
        Storage.TryGetPlacement(installed,out var old) && Modules.ContainsIndex(old.OriginIndex) &&
        Accept(product,old.OriginIndex) && Storage.TryReplaceGridItem(installed,product);

    private static int Cost(ModuleStats stats) => (int)Math.Clamp(6 - 6L * stats.Efficiency / 100, 0, int.MaxValue);
    private ModuleStats InstalledStats()
    {
        ModuleStats stats = default;
        foreach (var p in Storage.Contents)
        {
            if (!Modules.ContainsIndex(p.OriginIndex)) continue;
            if (p.Item.TryGet<IMachineModule>(out var universal)) stats += universal.Contribution;
            else if (p.Item.TryGet<ISolventRecovery>(out var filter)) stats += filter.Contribution;
        }
        return stats;
    }
    public int PowerDraw => Cost(InstalledStats());
    public bool ProcessOnce(ItemProcessTrigger trigger)
    {
        RequireRuntimeMutation();
        if (Busy || Liquid is not { } input || GetSlot(Battery).Item?.TryGet<IItemPower>(out var power) != true) return false;
        var current = input.Contents;
        var volatileParts = current.Catalog.VolatileChemicals;
        long total = 0;
        foreach (var chemical in volatileParts) total += current.GetAmount(chemical);
        if (total == 0) return false;
        var stats = InstalledStats();
        int cost = Cost(stats);
        long budget = Math.Min(total,Math.Max(0,300000L*(100L+stats.Performance)/100));
        if (budget == 0 || !power.CanSupply(cost)) return false;
        var remaining = new GameLiquid(current.Catalog);
        remaining.CopyFrom(current);
        var distillate = new GameLiquid(current.Catalog,current.Temperature);
        var bottle = GetSlot(Collector).Item;
        ILiquidContainer receiver = null;
        bottle?.TryGet(out receiver);
        long capacity = bottle?.TryGet<ILiquidCapacity>(out var limit) == true ? limit.Microlitres : int.MaxValue;
        long room = receiver == null || receiver.Contents.Catalog != current.Catalog ? 0 : Math.Max(0,capacity-receiver.Contents.Volume);
        int quality = Math.Clamp(stats.Quality,0,100);
        long cumulative = 0, removed = 0;
        foreach (var chemical in volatileParts)
        {
            int amount = current.GetAmount(chemical);
            if (amount == 0) continue;
            cumulative += amount;
            long through = (long)((decimal)budget*cumulative/total);
            int loss = (int)(through-removed);
            removed = through;
            remaining.SetAmount(chemical,amount-loss);
            if (room == 0 || quality == 0) continue;
            bool keep = true;
            foreach (var p in Storage.Contents)
                if (Modules.ContainsIndex(p.OriginIndex) && p.Item.TryGet<ISolventRecovery>(out var filter) && !filter.Recovers(chemical))
                { keep = false; break; }
            if (!keep) continue;
            int collect = (int)Math.Min(room,Math.Round((long)loss*quality/100d));
            if (collect > 0) { distillate.SetAmount(chemical,collect); room -= collect; }
        }
        var collected = distillate.Volume > 0 ? LiquidThermodynamics.Mix(receiver.Contents,distillate) : null;
        Busy = true;
        try
        {
            bool Commit() => collected == null ? power.TrySupply(cost) : receiver.SetContents(collected,() => power.TrySupply(cost));
            if (!input.SetContents(remaining,Commit)) return false;
            ModuleAffixes.AfterRun(Storage,Modules);
            return true;
        }
        finally { Busy = false; }
    }
}
