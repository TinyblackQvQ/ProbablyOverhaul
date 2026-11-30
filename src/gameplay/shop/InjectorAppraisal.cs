using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

internal sealed class Immunivax : ItemAppraisal, IImmunivax, IPlayerItemUse, IItemStateComponent, IInspectionLayers,
    IItemUnitValue, IEditableItemLabel, IItemNewInstanceInitializer
{
    private static readonly System.Collections.Generic.IReadOnlyList<ItemAppraisalOption> problems = ItemAppraisalOption.Issues("indicator","label","serial","body","color");
    private static readonly string[] names = { "genuine","expired","counterfeit","unusable" };
    private static readonly int[] prices = { 160, 80, 40, 16 };
    private static readonly IReadOnlyList<ItemLabelChoice> labels = Array.AsReadOnly(Array.ConvertAll(names,
        n => new ItemLabelChoice(n,new DialogueText("Mechanic","mech_condition_" + n))));
    private const string Maker = "Carmicheal Pharmaceutical", Model = "Immunivax";
    private static readonly int[] recalled = { 250,251,301,355,385,386,421 };
    private static readonly string[] fakeCompanies = { "Micheal Pharmaceutical","Carmicheal Inc.","Carmiicheal Phamaceutical","Carmicheal Pharmaceutical Ltd.","Crmichal Pharmaceutical","Carmicheal's Meds","Carmicheal","" };
    private static readonly string[] fakeModels = { "Immunivaxine","Immunovax","Imunivax","ImmuniPro","ImmuniVax 3000","Im univax","Immunivx","Immunevax","Imm nivax","" };
    public InjectorCondition Condition { get; private set; }
    private InjectorCondition claim;
    private int indicator, body, color = -1;
    private string serial, company, model, issue;
    public override string ActualState => names[(int)Condition];
    public override string ClaimedState => names[(int)claim];
    public override IReadOnlyList<ItemAppraisalOption> InspectionItems => problems;
    protected override bool CanAffirm => false;
    public override bool HasProblem(ItemAppraisalOption option) => option != null && option.Id == issue;
    protected override void Reveal() { claim = Condition; MarkDataChanged(); }
    public long UnitValue => prices[(int)claim];
    public ResourceId LabelId { get; } = new("ps","label","injector_condition");
    public DialogueText Title { get; } = new("Mechanic","item_feature_category_injector");
    public string SelectedId => ClaimedState;
    public IReadOnlyList<ItemLabelChoice> Choices => labels;
    public bool TrySelect(string id)
    {
        int index = Array.IndexOf(names,id);
        if (index < 0) return false;
        claim = (InjectorCondition)index; MarkDataChanged(); return true;
    }
    public DialogueText ActionName => PlayerConsumable.UseLabel;
    public bool CanUse(Player player) => player.HeldItems.Contains(Owner) && player.Properties.Get(ShopPlayerProperties.Sentinel);
    public bool TryUse(Player player)
    {
        if (!CanUse(player)) return false;
        if (Condition != InjectorCondition.Unusable)
            player.Properties.Set(ShopPlayerProperties.DaysSinceInjection, Condition switch
            { InjectorCondition.Genuine => 0, InjectorCondition.Expired => 3, _ => GameplayRandom.Current.Next(3,6) });
        Owner.Destroy(); return true;
    }
    public void InitializeNew() => SetCondition(InjectorCondition.Genuine);
    public void SetCondition(InjectorCondition value)
    {
        if ((uint)value >= names.Length) throw new ArgumentOutOfRangeException(nameof(value));
        Condition = claim = value; Confronted = false;
        var rng = GameplayRandom.Current;
        string Suffix() => rng.Next(1000,10000).ToString();
        int prefix = 133;
        for (int i=0; i<10; i++)
        {
            int pick = rng.Next(125,456);
            if (Array.IndexOf(recalled,pick) < 0) { prefix = pick; break; }
        }
        indicator = body = 0; color = -1; company = Maker; model = Model; serial = prefix + Suffix(); issue = null;
        bool Roll(int pct) => rng.Next(100)<pct;
        switch (value)
        {
            case InjectorCondition.Expired:
                indicator=1; issue="indicator"; break;
            case InjectorCondition.Unusable:
                if (Roll(33)) { indicator=3; issue="indicator"; }
                else if (Roll(50)) { body=rng.Next(1,4); issue="body"; }
                else { serial=recalled[rng.Next(recalled.Length - 1)] + Suffix(); issue="serial"; }
                break;
            case InjectorCondition.Counterfeit:
                if (Roll(25))
                {
                    serial = Roll(20) ? rng.Next(100000,1000000).ToString() : Roll(20) ? rng.Next(10000000,100000000).ToString() :
                        Roll(20) ? rng.Next(100,125) + Suffix() : Roll(20) ? rng.Next(456,1000) + Suffix() : "";
                    issue="serial";
                }
                else if (Roll(33)) { color=rng.Next(2); body=-1; issue="color"; }
                else if (Roll(50)) { model=fakeModels[rng.Next(fakeModels.Length)]; issue="label"; }
                else { company=fakeCompanies[rng.Next(fakeCompanies.Length)]; issue="label"; }
                break;
        }
        MarkDataChanged();
    }
    internal static void RandomOffer(IGameItem item)
    {
        var rng = GameplayRandom.Current;
        var condition = rng.Next(100)<20 ? InjectorCondition.Expired : rng.Next(100)<25 ? InjectorCondition.Unusable :
            rng.Next(100)<30 ? InjectorCondition.Counterfeit : InjectorCondition.Genuine;
        item.Get<IImmunivax>().SetCondition(condition);
        item.Get<IEditableItemLabel>().TrySelect("genuine");
    }
    public void Compose(IInspectionLayerWriter layers)
    {
        void Draw(int order,string key,string text=null) => layers.Add(order,new ResourceId("ps","inspection_layer","injector/" + key),text);
        Draw(0,color >= 0 ? "color/" + color : body > 0 ? "broken/" + (body-1) : "body");
        Draw(10,"display/" + indicator); Draw(20,"serial",serial); Draw(30,"company",company); Draw(40,"model",model);
    }
    public string StateKey => "ps::component/immunivax";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["condition"]=(int)Condition,["claim"]=(int)claim,["confronted"]=Confronted,
        ["display"]=indicator,["body"]=body,["color"]=color,["serial"]=serial,["company"]=company,["model"]=model,["issue"]=issue };
    public void ReadData(JObject d,int version)
    {
        if (version != 1 || (uint)(int)d["condition"] >= names.Length || (uint)(int)d["claim"] >= names.Length)
            throw new ArgumentException("Invalid injector.");
        Condition=(InjectorCondition)(int)d["condition"]; claim=(InjectorCondition)(int)d["claim"]; Confronted=(bool)d["confronted"];
        indicator=(int)d["display"]; body=(int)d["body"]; color=(int)d["color"];
        serial=(string)d["serial"]; company=(string)d["company"]; model=(string)d["model"]; issue=(string)d["issue"];
        MarkDataChanged();
    }
}
