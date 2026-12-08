using System;
using System.Collections.Generic;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Machines;

/// <summary>Progress of the current operation. A ready machine has no outstanding work.</summary>
public interface IMachineWorkProgress : IItemComponent
{
    int Progress { get; }
    int Required { get; }
}

public abstract class ProcessingWorkstation : Workstation, IMachinePowerDraw, IItemProcessor, IMachineWorkProgress, ITurboBoostTarget, IRechargeableMachine,
    IModuleBreakdownReceiver, ISocketStorage, IItemInfoProvider
{
    public static readonly SlotGrid Modules = new(1,7,5);
    protected readonly IItemFactory Factory;
    private readonly I18n.TextRef readyText, workText;
    public int Progress { get; protected set; }
    public int Required { get; protected set; }
    protected bool Active => Required != 0;
    protected ProcessingWorkstation(WorkstationDefinition definition, IItemFactory factory, int count, Func<IGameItem,int,bool> accepts,
        I18n.TextRef ready, I18n.TextRef work, bool observeContents, params SlotGrid[] regions)
        : base(definition, factory, count, accepts, null, regions, observeContents)
    { Factory = factory; readyText = ready; workText = work; }

    public void Bind(ItemBuilder b, params FarmPanel.Section[] sections)
    {
        BindModuleBay(b, Modules);
        b.Add<IItemMachine>(this); b.Add<IWorkstationAccess>(this); b.Add<ISocketStorage>(this); b.Add<IItemContents>(this);
        b.Add<IItemProcessor>(this); b.Add<ITurboBoostTarget>(this); b.Add<IRechargeableMachine>(this);
        b.Add<IMachinePowerDraw>(this);
        var panel = FarmPanel.Create(() => Storage, () => this, sections);
        b.Add<IMachineWorkProgress>(this); b.Add<IItemInventoryPanel>(panel); b.Add<IMachineSectionLayout>(panel);
    }
    protected override bool IsBatterySocket(int index) => index == 0;
    protected IGameItem At(int index) => GetSlot(index)?.Item;
    protected bool Powered(int amount) => At(0)?.TryGet<IItemPower>(out var power) == true && power.CanSupply(amount);
    protected bool Draw(int amount) => At(0)?.TryGet<IItemPower>(out var power) == true && power.TrySupply(amount);
    public void Recharge(int amount) => PowerCharging.ChargeBattery(At(0),amount);
    public abstract int PowerDraw { get; }
    public abstract bool ProcessOnce(ItemProcessTrigger trigger);
    public virtual bool IsSocketSlot(int slot) => !Modules.ContainsIndex(slot);
    protected override bool CanExport(int index,string side) => base.CanExport(index,side) && (!Modules.ContainsIndex(index) || CanRemoveInstalledModule(index));
    bool IModuleBreakdownReceiver.TryReplaceModule(IGameItem installed, IGameItem replacement) =>
        Storage.TryGetPlacement(installed,out var pos) && Modules.ContainsIndex(pos.OriginIndex) &&
        replacement.TryGet<IMachineModule>(out _) && Storage.TryReplaceGridItem(installed,replacement);
    public virtual void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (Active)
        {
            var line = workText?.Format(Progress,Required);
            if (line != null) output.Add(new ItemInfoEntry(line, Progress, Math.Max(1, Required), null, Presentation.ItemHintStyle.Progress));
        }
        else if (readyText != null) output.Add(new ItemInfoEntry(readyText.Value));
    }
    protected static FarmPanel.Section Socket(int index,string title,string atlas = null,string sprite = null) =>
        new(FarmPanel.Socket(index),title,sprite == null ? null : new ShopSpriteReference(atlas,sprite));
    public static void Register(ItemWriter w, WorkstationDefinition def, string name,int value,string atlas,string sprite)
    {
        FarmArtwork.Stock(def,name,value,atlas,sprite);
        foreach (var category in new[] { "machine", "container", "manufacture", "standard_machine" })
            def.AddCategory(w.Categories.Get(StockItem.Category(category)));
        w.Register(def); w.SetWindowBuilder(def.Id,ItemInventoryWindow.FromItem);
    }
}
