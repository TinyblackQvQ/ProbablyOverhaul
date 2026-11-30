using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Machines;

public interface IWineIngredient : IItemComponent
{
    int Condition { get; }
}

/// <summary>A berry's per-item contribution to the fermentation score.</summary>
public class WineIngredient : ItemComponent, IWineIngredient, IItemStateComponent
{
    public int Condition { get; protected set; }
    public string StateKey => "probablystolen::component/wine_ingredient";
    public int SchemaVersion => 1;

    public WineIngredient(int condition) { Condition = condition; }
    public virtual JObject SaveData() => new JObject { ["condition"] = Condition };

    public virtual void ReadData(JObject data, int schemaVersion)
    {
        if (schemaVersion != SchemaVersion || data?["condition"]?.Type != JTokenType.Integer)
            throw new ArgumentException("Invalid wine ingredient state.", nameof(data));
        Condition = data.Value<int>("condition");
    }
}

public interface IWineYeast : IItemComponent
{
    int Power { get; }
    bool Counterfeit { get; }
    bool Reusable { get; }
}

/// <summary>Definition-level fermentation effects shared by instances of the same yeast.</summary>
public sealed class WineYeast : IWineYeast, ISharableComponent
{
    public int Power { get; }
    public bool Counterfeit { get; }
    public bool Reusable { get; }

    public WineYeast(int power, bool counterfeit = false, bool reusable = false)
    {
        if (power <= 0) throw new ArgumentOutOfRangeException(nameof(power));
        Power = power;
        Counterfeit = counterfeit;
        Reusable = reusable;
    }
}
