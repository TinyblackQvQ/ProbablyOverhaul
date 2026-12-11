using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Shop;

internal static class DisposableChargeGaugeChecks
{
    private sealed class Meter : IStoredItemPower
    {
        public int Capacity { get; set; } = int.MaxValue;
        public int Charge { get; set; } = int.MaxValue;
        public int Available => Charge;
        public bool CanSupply(int amount) => amount >= 0 && Charge >= amount;
        public bool TrySupply(int amount)
        {
            if (!CanSupply(amount)) return false;
            Charge -= amount;
            return true;
        }
        public int TrySupplyUpTo(int maximum)
        {
            int draw = Math.Min(Charge, maximum);
            TrySupply(draw);
            return draw;
        }
    }

    private sealed class Meters : ContentMod
    {
        public Meters() : base("meters") { }
        public override void ConfigureRegistration(RegistrationPlan plan) =>
            plan.OnPostRegister(BuiltInFlows.Items, w => w.Items.Get(StockItem.Item("energy_credit_dis")).Extend(b =>
            {
                var meter = new Meter();
                b.Set<IItemPower>(meter);
                b.Set<IStoredItemPower>(meter);
            }));
    }

    private sealed class Info : IItemInfoWriter
    {
        public List<string> Text { get; } = new();
        public void Add(ItemInfoEntry entry) => Text.Add(entry.Text);
    }

    public static void Run(Action<bool, string> check)
    {
        using var events = new EventBus(e => throw e);
        var content = new ContentRegistration(new ItemRegistry(), events);
        content.Load(new ContentMod[] { new BaseGameContent(), new Meters() });
        using var item = content.ItemFactory.Create(StockItem.Item("energy_credit_dis"));
        var meter = (Meter)item.Get<IStoredItemPower>();
        var art = item.Get<IItemSpriteVariant>();
        var value = item.Get<IItemUnitValue>();
        var fullArt = art.Art;
        var fullValue = value.UnitValue;
        check(meter.TrySupply(meter.Charge), "external battery meter can deliver its full charge");
        item.Components.NotifyInformationChanged();
        check(!ReferenceEquals(fullArt, art.Art) && fullValue > value.UnitValue,
            "the disposable battery shows and prices the charge supplied by the installed meter");

        var info = new Info();
        ItemInformation.Write(item, ItemInfoView.Details, info);
        meter.Capacity = 9;
        item.Components.NotifyInformationChanged();
        info.Text.Clear();
        ItemInformation.Write(item, ItemInfoView.Details, info);
        check(info.Text.Exists(text => text?.Contains("0/9") == true),
            "changing only an external meter's capacity refreshes the charge reading");
    }
}
