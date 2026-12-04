using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.I18n;

namespace ProbablyOverhaul.Agriculture;

public sealed class AnimalDrug
{
    public ResourceId Id { get; }
    public int DailyLoss { get; }
    public TextRef Name { get; }
    public IReadOnlyList<(ResourceId Gene, float Fraction)> Effects { get; }
    public AnimalDrug(ResourceId id, int dailyLoss, TextRef name, params (ResourceId Gene, float Fraction)[] effects)
    {
        if (dailyLoss <= 0) throw new ArgumentOutOfRangeException(nameof(dailyLoss));
        Id = id; DailyLoss = dailyLoss; Name = name;
        Effects = Array.AsReadOnly(effects.GroupBy(e => e.Gene)
            .Select(group => (group.Key, group.Sum(e => e.Fraction))).ToArray());
    }
}

public interface IAnimalIngester : IItemComponent
{
    bool Accepts(AnimalDrug drug);
    int Amount(AnimalDrug drug);
    bool Inject(AnimalDrug drug, int microlitres);
    void AdvanceDay();
}

public sealed class AnimalIngester : ItemComponent, IAnimalIngester, IItemStateComponent, IItemInfoProvider
{
    private readonly Dictionary<ResourceId, AnimalDrug> drugs = new();
    // The dose instance is the modifier source, even when two ingesters share the same drug definition.
    private sealed class Dose { internal int Amount { get; set; } }
    private readonly Dictionary<ResourceId, Dose> active = new();
    private readonly IAnimalGeneHost genes;
    private readonly TextRef readout;
    public AnimalIngester(IAnimalGeneHost genes, TextRef readout, params AnimalDrug[] drugs)
    {
        this.genes = genes; this.readout = readout;
        foreach (var drug in drugs) Register(drug);
    }
    public void Register(AnimalDrug drug)
    {
        if (Owner != null) throw new InvalidOperationException("Assemble animal drugs before attachment.");
        drugs.Add(drug.Id, drug);
    }
    public bool Accepts(AnimalDrug drug) => drug != null && drugs.TryGetValue(drug.Id, out var supported) && supported == drug;
    public int Amount(AnimalDrug drug) => active.TryGetValue(drug.Id, out var dose) ? dose.Amount : 0;
    public bool Inject(AnimalDrug drug, int microlitres)
    {
        if (!Accepts(drug) || microlitres <= 0) return false;
        SetAmount(drug, checked(Amount(drug) + microlitres));
        MarkDataChanged(); return true;
    }
    public void AdvanceDay()
    {
        if (active.Count == 0) return;
        foreach (var drug in drugs.Values)
            if (active.TryGetValue(drug.Id, out var dose))
                SetAmount(drug, Math.Max(0, dose.Amount - drug.DailyLoss));
        MarkDataChanged();
    }
    private void SetAmount(AnimalDrug drug, int amount)
    {
        if (active.TryGetValue(drug.Id, out var dose))
        {
            dose.Amount = amount;
            if (amount != 0) return;
            active.Remove(drug.Id);
        }
        else
        {
            if (amount == 0) return;
            dose = new Dose { Amount = amount };
            active.Add(drug.Id, dose);
        }
        for (int i = 0; i < drug.Effects.Count; i++)
        {
            var effect = drug.Effects[i];
            if (!genes.TryGetTrait(effect.Gene, out var trait)) continue;
            if (amount > 0) trait.TemporaryPercent.SetModifier(dose, effect.Fraction);
            else trait.TemporaryPercent.RemoveModifier(dose);
        }
    }
    protected override void OnDestroyed()
    {
        if (active.Count > 0)
            foreach (var drug in drugs.Values) SetAmount(drug, 0);
    }
    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output)
    {
        foreach (var drug in drugs.Values)
            if (Amount(drug) is int amount && amount > 0)
                output.Add(new ItemInfoEntry(readout.Format(drug.Name.Value, amount, drug.DailyLoss)));
    }
    public string StateKey => "ps::component/ingester";
    public int SchemaVersion => 1;
    public JObject SaveData()
    {
        var data = new JObject();
        foreach (var pair in active) data[pair.Key.FullId] = pair.Value.Amount;
        return data;
    }
    public void ReadData(JObject data, int version)
    {
        if (version != 1) throw new ArgumentException("Invalid ingester state.");
        var next = new Dictionary<ResourceId,int>();
        foreach (var field in data.Properties())
        {
            var id = ResourceId.Parse(field.Name);
            if (!drugs.ContainsKey(id) || field.Value.Type != JTokenType.Integer || (int)field.Value <= 0) throw new ArgumentException("Invalid animal drug.");
            next.Add(id, (int)field.Value);
        }
        foreach (var drug in drugs.Values)
        {
            next.TryGetValue(drug.Id, out int amount);
            SetAmount(drug, amount);
        }
    }
}

public interface ILivestockSerum : IItemComponent {
    AnimalDrug Drug { get; }
    int Doses { get; }
    void SetDoses(int doses);
}

internal sealed class LivestockSerum : ItemComponent, ILivestockSerum, IItemTargetTool, IItemUnitValue, IItemStateComponent, IItemInfoProvider
{
    private readonly AnimalDrug drug;
    public AnimalDrug Drug => drug;
    public int Doses { get; private set; } = 10;
    public long UnitValue => 10 * Doses;
    internal LivestockSerum(AnimalDrug drug) => this.drug = drug;
    public void SetDoses(int doses)
    {
        if ((uint)doses > 10) throw new ArgumentOutOfRangeException(nameof(doses));
        Doses = doses; MarkDataChanged();
    }
    public bool CanUseOn(IGameItem target)
    {
        if (Doses == 0 || target == null || Owner == target || Owner?.Components.Possession is not { } holder || !holder.Contains(target)) return false;
        if (Owner.Definition == target.Definition && target.TryGet<ILivestockSerum>(out var vial)) return vial.Doses < 10;
        return target.TryGet<ILivestockAnimal>(out var animal) && !animal.Dead && target.TryGet<IAnimalIngester>(out var body) && body.Accepts(drug);
    }
    public bool TryUseOn(IGameItem target)
    {
        if (!CanUseOn(target)) return false;
        if (Owner.Definition == target.Definition && target.TryGet<ILivestockSerum>(out var vial))
        {
            int moved = Math.Min(Doses,10-vial.Doses);
            Doses -= moved;
            vial.SetDoses(vial.Doses+moved);
            MarkDataChanged(); return true;
        }
        if (!target.Get<IAnimalIngester>().Inject(drug,20)) return false;
        Doses--;
        MarkDataChanged();
        return true;
    }
    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output) => output.Add(new ItemInfoEntry(Doses + "/10"));
    public string StateKey => "ps::component/serum";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["doses"] = Doses };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data["doses"]?.Type != JTokenType.Integer) throw new ArgumentException("Invalid dose count.");
        SetDoses((int)data["doses"]);
    }
    internal static AnimalDrug[] Register(ItemWriter w)
    {
        AnimalDrug Add(string id, string compound, string name, string sprite, params (ResourceId,float)[] effects)
        {
            var drug = new AnimalDrug(new ResourceId(w.Source,"chemical",compound), 5, w.Texts.ForSource(w.Source).Bind(StockItem.Item(id),"name",name),effects);
            StockItem.Define(w,id,name,100,"Items/items_medical",sprite,1,2,b =>
            {
                var serum = new LivestockSerum(drug);
                b.Add<ILivestockSerum>(serum); b.Add<IItemTargetTool>(serum); b.Add<IItemUnitValue>(serum);
            }, "medical");
            return drug;
        }
        return new[] { Add("serum_red","livestock_steroid","Livestock Steroid","red_serum",(Rat.Growth,.2f),(Rat.Immunity,-.4f),(Rat.HungerRate,.25f)),
            Add("serum_green","livestock_immunity","Livestock Immunity Serum","green_serum",(Rat.Immunity,.75f),(Rat.HungerRate,.25f)) };
    }
}
