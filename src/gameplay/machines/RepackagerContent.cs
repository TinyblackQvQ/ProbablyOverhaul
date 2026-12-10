using System;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Machines;

/// <summary>Registers the repackager definition and item (ps::item/repackager, 101-rev2).</summary>
public static class RepackagerContent
{
    public static readonly ResourceId ItemId = StockItem.Item("repackager");

    public static void Configure(RegistrationPlan plan)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));
        plan.OnRegister(BuiltInFlows.RepackagerDefinitions, static writer =>
            writer.Register(new RepackagerDefinition(RepackagerDefinition.DefaultId)));

        plan.OnRegister(BuiltInFlows.Items, static writer =>
        {
            var texts = new RepackagerTexts(writer.Texts.ForSource(ItemId.Source), ItemId);
            var config = writer.Results.Get(BuiltInFlows.RepackagerDefinitions)[RepackagerDefinition.DefaultId];
            var art = new ShopSpriteReference("Items/items_tool2", "repackager");
            var def = new WorkstationDefinition(ItemId, ShapeGrid.Rectangle(3, 2), (b, d) =>
            {
                var machine = new Repackager(d, config, b.Factory, texts);
                var panel = FarmPanel.Create(() => machine.Slots, () => machine,
                    new FarmPanel.Section(FarmPanel.Socket(Repackager.BatterySlot), null, FarmPanel.Battery, FarmPanel.Power, MachineSectionTypes.Power));
                ShabbyItemCondition.AttachTo(b, () => machine.UnitValue);
                b.Add<ShopSpriteReference>(art);
                b.Add<IItemMachine>(machine);
                b.Add<IWorkstationAccess>(machine);
                b.Add<IItemContents>(machine);
                b.Add<ISocketStorage>(machine);
                b.Add<IRepackager>(machine);
                b.Add<IItemDropTarget>(machine);
                b.Add<IMaterialUpgradeTarget>(machine);
                b.Add<IMachinePowerDraw>(machine);
                b.Add<IRechargeableMachine>(machine);
                b.Add<IItemProcessor>(machine);
                b.Add<IItemInventoryPanel>(panel);
                b.Add<IMachineSectionLayout>(panel);
            })
            {
                DefaultName = "Repackager",
                DefaultUnitValue = config.BaseUnitValue,
                DefaultDescription = "Reduces the Heat of adjacent stolen items overnight."
            };
            def.AddCategory(writer.Categories.Get(StockItem.Category("tool")));
            def.AddCategory(writer.Categories.Get(StockItem.Category("container")));
            writer.Register(def);
            writer.SetWindowBuilder(ItemId, ItemInventoryWindow.FromItem);
        });
    }
}
