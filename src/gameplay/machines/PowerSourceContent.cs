using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

internal static class PowerSourceContent
{
    internal static void Configure(RegistrationPlan plan, System.Func<ResourceId, string, string, string, I18n.TextRef> bind)
    {
        plan.OnRegister(BuiltInFlows.Categories, w => { w.RegisterCategory("power_source").ShowInTooltip = false; w.RegisterCategory("energy_cell"); });
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            var labelId = new ResourceId(w.Source, "tooltip", "item");
            var charge = bind?.Invoke(labelId, "charge", "tooltip_charge", "Charge") ?? w.Texts.ForSource(w.Source).Bind(labelId, "charge", "Charge");
            var disposableHint = w.Texts.ForSource(w.Source).Bind(StockItem.Item("energy_credit_dis"), "disposable",
                "Disposable: cannot be recharged");
            var handling = new ItemHandlingSound(new ResourceId("ps", "sound", "battery_drag"), new ResourceId("ps", "sound", "battery_drop"));
            void Battery(string id, string name, int capacity, int baseValue, string atlas, string sprite, int recharge = 0, bool disposable = false)
            {
                var recovery=recharge>0 ? w.Texts.ForSource(w.Source).Bind(StockItem.Item(id),"recovery","Self-recharges {0} per night.") : null;
                int valuePercent = disposable ? 33 : 100;
                var levels = System.Array.ConvertAll(new[] { 0, 10, 20, 40, 60, 80, 100 },
                    level => new ShopSpriteReference(atlas, sprite + level));
                var shape = ShapeGrid.Rectangle(1, 2);
                var cell = new ItemDefinition(new ResourceId(w.Source, "item", id), shape, b =>
                {
                    StoredItemPower power;
                    if (disposable) power = new StoredItemPower(capacity, capacity);
                    else
                    {
                        var battery = new ItemPower(capacity, capacity);
                        power = battery;
                        b.Add<IRechargeablePower>(battery);
                        if (recharge != 0) b.Add<IEarlyItemProcessor>(new Recharge(battery, recharge));
                    }
                    b.Add<IStoredItemPower>(power);
                    b.Add<IReservableItemPower>(power);
                    b.Add<IItemPower>(power);
                    var gauge = new EnergyCreditGauge(charge, baseValue, valuePercent, disposable ? disposableHint : null) { Recovery=recovery, Rate=recharge };
                    b.Add<IItemSpriteVariant>(new Agriculture.FarmArtwork(item =>
                    {
                        var installed = item.Get<IStoredItemPower>();
                        long percent = installed.Capacity > 0 ? (long)installed.Charge * 100 / installed.Capacity : 0;
                        return levels[percent switch { <= 0 => 0, < 10 => 1, < 30 => 2, < 50 => 3, < 70 => 4, < 90 => 5, _ => 6 }];
                    }));
                    b.Add<IItemHandlingSound>(handling);
                    b.Add<IItemUnitValue>(gauge);
                }) { DefaultName = name, DefaultUnitValue = baseValue + capacity * valuePercent / 100 };
                cell.AddCategory(w.Categories.Get(StockItem.Category("power_source")));
                cell.AddCategory(w.Categories.Get(StockItem.Category("energy_cell")));
                if (disposable) Contraband.Mark(cell, w.Categories.Get(StockItem.Category("contraband")), 1);
                w.Register(cell);
            }
            Battery("energy_credit", "Energy Credit", 100, 10, "Items/items_tool", "battery");
            Battery("energy_credit_dis", "Disposable Battery", 1000, 1, "Items/items_tool", "battery_dis", disposable: true);
            Battery("energy_credit_ext", "Extended Energy Credit", 250, 30, "Items/items_tool", "battery_ext");
            Battery("energy_credit_breeder", "Breeder Energy Credit", 100, 400, "Items/items_tool2", "sbattery", 4);
        });
    }

    private sealed class Recharge : IEarlyItemProcessor
    {
        private readonly ItemPower cell;
        private readonly int amount;
        internal Recharge(ItemPower cell, int amount) { this.cell = cell; this.amount = amount; }
        public void ProcessEarly(ItemProcessTrigger trigger) { if (trigger == ItemProcessTrigger.Overnight) cell.Recharge(amount); }
    }

    private sealed class EnergyCreditGauge : ItemComponent, IItemUnitValue, IItemInfoProvider
    {
        internal I18n.TextRef Recovery;
        internal int Rate { get; set; }
        private readonly I18n.TextRef hint;
        private readonly int baseValue, valuePercent;
        private int lastCapacity = -1;
        private int lastCharge = -1;
        private ItemInfoEntry reading;
        private long recoveryLocale;
        private ItemInfoEntry recoveryLine;
        private readonly I18n.TextRef title;
        internal EnergyCreditGauge(I18n.TextRef title, int baseValue, int valuePercent, I18n.TextRef hint)
        { this.title = title; this.baseValue = baseValue; this.valuePercent = valuePercent; this.hint = hint; }
        public long UnitValue => baseValue + (long)Owner.Get<IStoredItemPower>().Charge * valuePercent / 100;
        public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
        {
            var power = Owner.Get<IStoredItemPower>();
            if (lastCharge != power.Charge || lastCapacity != power.Capacity)
            {
                lastCharge = power.Charge;
                lastCapacity = power.Capacity;
                reading = new ItemInfoEntry($"{lastCharge}/{power.Capacity}", lastCharge, power.Capacity);
            }
            output.Add(reading.WithTitle(title.Value));
            if (hint != null) output.Add(new ItemInfoEntry(hint.Value));
            if (Recovery != null)
            {
                if (recoveryLine.Text == null || recoveryLocale != Recovery.Revision)
                {
                    recoveryLine = new ItemInfoEntry(Recovery.Format(Rate+" kJ"),null,Presentation.ItemHintStyle.Recovery);
                    recoveryLocale = Recovery.Revision;
                }
                output.Add(recoveryLine);
            }
        }
    }
}
