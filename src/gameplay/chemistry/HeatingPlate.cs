using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using static ProbablyOverhaul.Presentation.WindowUI;

namespace ProbablyOverhaul.Chemistry;

public enum HeatingMode { Off, Low, High }
public interface IHeatingPlate : IItemComponent
{
    HeatingMode Mode { get; }
    int Target { get; }
    void SetMode(HeatingMode mode);
    bool SetTarget(int celsius);
}

internal sealed class HeatingPlate : LaboratoryStation, IHeatingPlate, IEnvironmentTemperature, IItemInfoProvider
{
    private int selectedTemperature = 99;
    public HeatingMode Mode { get; private set; }
    public int Target => ModuleCount switch { 0 => 99, 1 => 160, _ => selectedTemperature };
    internal static void Register(ItemWriter w)
    {
        var texts = new LaboratoryText(w,StockItem.Item("heating_plate"),("container","Container"),("modules","Modules"),
            ("control","Control"),("off","Off"),("low","Low"),("high","High"),("target","Target"),("maximum","Maximum {0} °C"),
            ("slow","Slow heating"),("fast","Fast heating"),("very_fast","Very fast heating"));
        LaboratoryEquipment.Register(w,"heating_plate",250,texts,(d,b) =>
        {
            var plate = new HeatingPlate(d,b,texts);
            b.Add<IHeatingPlate>(plate); b.Add<IEnvironmentTemperature>(plate);
            return plate;
        });
    }
    private HeatingPlate(WorkstationDefinition d,ItemBuilder b,LaboratoryText t)
        : base(d,b,17,ChemistrySlot,t,new[]{Modules},ModuleSection,BottleSection) { }
    public void SetMode(HeatingMode mode)
    {
        RequireRuntimeMutation();
        if (mode < HeatingMode.Off || mode > HeatingMode.High) throw new ArgumentOutOfRangeException(nameof(mode));
        if (Mode != mode) { Mode = mode; MarkDataChanged(); }
    }
    public bool SetTarget(int celsius)
    {
        RequireRuntimeMutation();
        if (ModuleCount < 2 || celsius < 26 || celsius > 160 || selectedTemperature == celsius) return false;
        selectedTemperature = celsius;
        MarkDataChanged();
        return true;
    }
    public TemperatureConditions? AtSlot(int index)
    {
        if (index != 0 || Mode == HeatingMode.Off || Liquid?.Contents is not { Volume: > 0 } sample) return null;
        int target = Target;
        double difference = target - sample.Temperature;
        if (difference < 0) return null;
        int multiplier = ModuleCount >= 4 ? 16 : ModuleCount == 3 ? 4 : 1;
        double speed = 1 + difference * (Mode == HeatingMode.High ? 30 : 10) * multiplier / 350.0;
        return new TemperatureConditions(target,speed);
    }
    public override ItemWindowContent Build(IGameItem item)
    {
        var change = HusbandryWindows.ItemChanges(item);
        var adjustable = new WindowValue<bool>(() => ModuleCount >= 2, change);
        return new ItemInventoryWindow(Panel,null,Texts.Get,c => c.SectionRow(Inventory(0),Inventory(1),
            new MachineSection(_ => Column(4,RadioGroup(new[]{Texts.Caption("off"),Texts.Caption("low"),Texts.Caption("high")},
                new WindowValue<int>(() => (int)Mode,change), n => SetMode((HeatingMode)n)),
                ReactiveText(new WindowValue<double?>(() => Liquid?.Contents.Temperature,change),
                    (_,value) => value.HasValue ? $"{value.Value:F1} °C" : "—")), "control"),
            new MachineSection(_ => Row(3,
                ShowWhen(adjustable, Button("−5",() => SetTarget(Math.Max(26,Target-5)),new WindowValue<bool>(() => ModuleCount>=2 && Target>26,change))),
                ReactiveText(new WindowValue<int>(() => Target,change),(_,v) => $"{v} °C"),
                ShowWhen(adjustable, Button("+5",() => SetTarget(Math.Min(160,Target+5)),new WindowValue<bool>(() => ModuleCount>=2 && Target<160,change)))), "target")));
    }
    public void WriteInfo(IGameItem item,ItemInfoView view,IItemInfoWriter output)
    {
        output.Add(new ItemInfoEntry(Texts["maximum"].Format(ModuleCount==0 ? 99 : 160)));
        output.Add(new ItemInfoEntry(Texts.Get(ModuleCount < 3 ? "slow" : ModuleCount == 3 ? "fast" : "very_fast")));
    }
    public override JObject SaveData(IItemFactory operation)
    {
        var data = base.SaveData(operation);
        data["mode"] = (int)Mode; data["target"] = selectedTemperature;
        return data;
    }
    public override void ReadData(JObject data,int version,IItemFactory operation)
    {
        if ((int?)data?["mode"] is not int mode || mode is < 0 or > 2 || (int?)data["target"] is not int target || target is < 26 or > 160)
            throw new ArgumentException("Invalid heating plate settings.");
        base.ReadData(data,version,operation); Mode = (HeatingMode)mode; selectedTemperature = target;
    }
}
