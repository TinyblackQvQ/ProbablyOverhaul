using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;

namespace SupplyPack;

public sealed partial class FieldRationCharge : ItemComponent, IRationCharge, IItemStateComponent
{
    private readonly TextRef remainingText;
    private readonly ModifiableProperty<int, int> maxCharges;

    public FieldRationCharge(int baseMaxCharges, TextRef remainingText)
    {
        if (baseMaxCharges <= 0) throw new ArgumentOutOfRangeException(nameof(baseMaxCharges));
        this.remainingText = remainingText;
        maxCharges = new ModifiableProperty<int, int>(
            baseMaxCharges,
            (_, current, bonus) => current + bonus,
            validate: total => { if (total <= 0) throw new ArgumentOutOfRangeException(nameof(total)); });
        ChargesLeft = maxCharges.Value;
    }

    public int ChargesLeft { get; private set; }
    public IModifiableProperty<int, int> MaxCharges => maxCharges;

    public bool TryConsume()
    {
        if (ChargesLeft <= 0) return false;
        ChargesLeft--;
        MarkDataChanged();
        return true;
    }

    public string StateKey => "supplypack:ration_charge";
    public int SchemaVersion => 1;

    public JObject SaveData() => new() { ["chargesLeft"] = ChargesLeft };

    public void ReadData(JObject data, int schemaVersion)
    {
        int saved = data.Value<int?>("chargesLeft") ?? maxCharges.Value;
        ChargesLeft = Math.Max(0, Math.Min(saved, maxCharges.Value));
    }
}
