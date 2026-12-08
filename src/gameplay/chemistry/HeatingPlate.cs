using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Machines;

namespace ProbablyOverhaul.Chemistry;

public enum HeatingMode { Off, Low, High }
public interface IHeatingPlate : IItemComponent
{
    HeatingMode Mode { get; }
    int Target { get; }
    int MaximumTarget { get; }
    bool CanAdjustTarget { get; }
    double? BottleTemperature { get; }
    void SetMode(HeatingMode mode);
    bool SetTarget(int celsius);
}

internal sealed partial class HeatingPlate : LaboratoryStation, IHeatingPlate, IEnvironmentTemperature, IItemInfoProvider
{
    private const int BasicTarget = 99, UpgradedTarget = 160;
    private int selectedTemperature = BasicTarget;
    public HeatingMode Mode { get; private set; }
    public int MaximumTarget => ModuleCount == 0 ? BasicTarget : UpgradedTarget;
    public bool CanAdjustTarget => ModuleCount >= 2;
    public int Target => CanAdjustTarget ? selectedTemperature : MaximumTarget;
    public double? BottleTemperature => Bottle?.TryGet<IItemTemperature>(out var temp) == true ? temp.Temperature : null;
    internal static void Register(ItemWriter w)
    {
        var texts = new LaboratoryText(w,StockItem.Item("heating_plate"),("container","Container"),("modules","Modules"),
            ("control","Control"),("off","Off"),("low","Low"),("high","High"),("current","Container temperature"),("target","Target"),("maximum","Maximum {0} °C"),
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
        if (!CanAdjustTarget || celsius < 0 || celsius > MaximumTarget || selectedTemperature == celsius) return false;
        selectedTemperature = celsius;
        MarkDataChanged();
        return true;
    }
    public TemperatureConditions? AtSlot(int index)
    {
        if (index != 0 || Mode == HeatingMode.Off || Bottle?.TryGet<IItemTemperature>(out var temp) != true || !temp.HasThermalMass) return null;
        int target = Target;
        double difference = target - temp.Temperature;
        if (difference < 0) return null;
        int multiplier = ModuleCount >= 4 ? 16 : ModuleCount == 3 ? 4 : 1;
        double speed = 1 + difference * (Mode == HeatingMode.High ? 30 : 10) * multiplier / 350.0;
        return new TemperatureConditions(target, speed, ThermalZones.HeatingPlate, 100_000.0 * speed);
    }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        output.Add(new ItemInfoEntry(Texts["maximum"].Format(MaximumTarget)));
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
        if ((int?)data?["mode"] is not int mode || mode is < 0 or > 2 || (int?)data["target"] is not int target || target is < 0 or > UpgradedTarget)
            throw new ArgumentException("Invalid heating plate settings.");
        base.ReadData(data,version,operation); Mode = (HeatingMode)mode; selectedTemperature = target;
    }
}
