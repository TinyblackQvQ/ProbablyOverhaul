using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Items;

/// <summary>Explicit item capability. Temperatures are in °C. If this component also implements
/// IFixedUpdatable, its clock runs after heat exchange, including during the overnight thermal simulation.</summary>
public interface IItemTemperature : IItemComponent
{
    double Temperature { get; }
    bool HasThermalMass { get; }
    /// <summary>Fraction of the temperature difference remaining after one second in ambient air, in [0, 1].</summary>
    double AmbientRetentionPerSecond { get; }
    bool SetTemperature(double celsius);
}

/// <summary>Conditions at the origin of a placement. Return null to use the session environment.
/// The session-wide provider receives slot -1. Providers must be side-effect free.</summary>
public interface IEnvironmentTemperature : IComponent
{
    TemperatureConditions? AtSlot(int originIndex);
}

public readonly struct TemperatureConditions
{
    public double Target { get; }
    /// <summary>Active heating or cooling speed. Zero uses the body's ambient retention.</summary>
    public double DegreesPerSecond { get; }
    /// <summary>Optional zone tag describing the thermal slot or fixture enclosing the body.</summary>
    public ResourceId? Zone { get; }
    /// <summary>Optional thermal energy budget in mJ/s supplied toward Target (0 derives energy from DegreesPerSecond or ambient retention).</summary>
    public double HeatMillijoulesPerSecond { get; }
    public TemperatureConditions(double target, double degreesPerSecond = 0, ResourceId? zone = null, double heatMillijoulesPerSecond = 0)
    {
        Validate(target);
        Validate(degreesPerSecond);
        Validate(heatMillijoulesPerSecond);
        if (degreesPerSecond < 0) throw new ArgumentOutOfRangeException(nameof(degreesPerSecond));
        if (heatMillijoulesPerSecond < 0) throw new ArgumentOutOfRangeException(nameof(heatMillijoulesPerSecond));
        if (zone.HasValue && zone.Value.Kind != "thermal_zone")
            throw new ArgumentException("Expected a thermal_zone resource ID.", nameof(zone));
        Target = target;
        DegreesPerSecond = degreesPerSecond;
        Zone = zone;
        HeatMillijoulesPerSecond = heatMillijoulesPerSecond;
    }
    internal static void Validate(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
    }
}

/// <summary>Well-known thermal zone tags published by built-in thermal fixtures.</summary>
public static class ThermalZones
{
    public static readonly ResourceId FridgeChill = new(ResourceId.VanillaSource, "thermal_zone", "fridge_chill");
    public static readonly ResourceId FridgeFreeze = new(ResourceId.VanillaSource, "thermal_zone", "fridge_freeze");
    public static readonly ResourceId HeatingPlate = new(ResourceId.VanillaSource, "thermal_zone", "heating_plate");
}

/// <summary>A uniform ambient environment, suitable for a shop or a whole container.</summary>
public sealed class AmbientTemperature : IEnvironmentTemperature, ISharableComponent
{
    private readonly TemperatureConditions conditions;
    public AmbientTemperature(double celsius) => conditions = new TemperatureConditions(celsius);
    public TemperatureConditions? AtSlot(int originIndex) => conditions;
}

/// <summary>Optional temperature for ordinary items. The definition chooses both the initial temperature
/// and the time in seconds for half the difference to ambient air to dissipate.</summary>
public sealed class ItemTemperature : ItemComponent, IItemTemperature, IItemStateComponent
{
    private bool released;
    public double Temperature { get; private set; }
    public bool HasThermalMass => true;
    public double AmbientRetentionPerSecond { get; }
    public ItemTemperature(double celsius, double halfLifeSeconds)
    {
        TemperatureConditions.Validate(celsius);
        TemperatureConditions.Validate(halfLifeSeconds);
        if (halfLifeSeconds <= 0) throw new ArgumentOutOfRangeException(nameof(halfLifeSeconds));
        Temperature = celsius;
        AmbientRetentionPerSecond = Math.Exp(-Math.Log(2) / halfLifeSeconds);
    }
    public bool SetTemperature(double celsius)
    {
        if (released) throw new ObjectDisposedException(nameof(ItemTemperature));
        Owner?.Runtime?.RequireMainThread();
        TemperatureConditions.Validate(celsius);
        if (Temperature == celsius) return false;
        Temperature = celsius;
        MarkDataChanged();
        return true;
    }
    protected override void OnDestroyed() => released = true;
    public string StateKey => "ps::component/item_temperature";
    public int SchemaVersion => 1;
    public JObject SaveData() => new JObject { ["celsius"] = Temperature };
    public void ReadData(JObject data, int schemaVersion)
    {
        if (schemaVersion != SchemaVersion || data?["celsius"] is not JValue number ||
            (number.Type != JTokenType.Integer && number.Type != JTokenType.Float))
            throw new ArgumentException("Expected a temperature in degrees Celsius.");
        SetTemperature(number.Value<double>());
    }
}
