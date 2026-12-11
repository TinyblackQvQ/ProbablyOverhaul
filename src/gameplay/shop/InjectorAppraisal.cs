using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

public interface IImmunivaxDetails : IItemComponent
{
    int Indicator { get; }
    int Body { get; }
    int ColorVariant { get; }
    string Serial { get; }
    string Company { get; }
    string ModelName { get; }
    string IssueId { get; }
}

internal sealed class Immunivax : ItemAppraisal, IImmunivax, IImmunivaxDetails, IPlayerItemUse, IItemStateComponent,
    IItemUnitValue, IEditableItemLabel, IItemNewInstanceInitializer
{
    private static readonly IReadOnlyList<ItemAppraisalOption> problems = CreateOptions();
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
    public int Indicator => indicator;
    public int Body => body;
    public int ColorVariant => color;
    public string Serial => serial;
    public string Company => company;
    public string ModelName => model;
    public string IssueId => issue;

    internal Immunivax(AppraisalProfileSnapshot profile = null)
    {
        if (profile != null) UseProfile(profile);
    }

    public override string ActualState => Condition != InjectorCondition.Genuine ? names[(int)Condition] :
        TryFindFailingOption(out var bad) ? bad.FailureState ?? "counterfeit" : "genuine";
    public override string ClaimedState => names[(int)claim];
    protected override IReadOnlyList<ItemAppraisalOption> DefaultInspectionItems => problems;
    protected override bool CanAffirm => false;

    private static void DrawLayer(IInspectionLayerWriter layers, int order, string key, string text = null) =>
        layers.Add(order, new ResourceId("ps", "inspection_layer", "injector/" + key), text);

    internal static AppraisalProfile RegisterProfile(AppraisalProfileWriter writer) =>
        writer.Define(StockItem.Item("large_purple_injector"), profile =>
        {
            foreach (var option in problems) profile.Add(option);
        });

    private static IImmunivaxDetails Self(IGameItem item) => item.TryGet<IImmunivaxDetails>(out var dose) ? dose : null;

    private static IReadOnlyList<ItemAppraisalOption> CreateOptions() => Array.AsReadOnly(new[]
    {
        ItemAppraisalOption.Issue("indicator",
            item => Self(item)?.IssueId == "indicator",
            (item, layers) => { if (Self(item) is { } dose) DrawLayer(layers, 10, "display/" + dose.Indicator); },
            item => Self(item) is { } dose ? $"display {dose.Indicator}" : null,
            order: 10),
        ItemAppraisalOption.Issue("label",
            item => Self(item)?.IssueId == "label",
            (item, layers) =>
            {
                if (Self(item) is not { } dose) return;
                DrawLayer(layers, 30, "company", dose.Company);
                DrawLayer(layers, 40, "model", dose.ModelName);
            },
            item => Self(item) is { } dose ? $"{dose.Company} / {dose.ModelName}" : null,
            order: 30),
        ItemAppraisalOption.Issue("serial",
            item => Self(item)?.IssueId == "serial",
            (item, layers) => { if (Self(item) is { } dose) DrawLayer(layers, 20, "serial", dose.Serial); },
            item => Self(item)?.Serial,
            order: 20),
        ItemAppraisalOption.Issue("body",
            item => Self(item)?.IssueId == "body",
            (item, layers) =>
            {
                if (Self(item) is not { } dose) return;
                if (dose.ColorVariant < 0)
                    DrawLayer(layers, 0, dose.Body > 0 ? "broken/" + (dose.Body - 1) : "body");
            },
            item => Self(item) is { } dose ? $"body {dose.Body}" : null,
            order: 0),
        ItemAppraisalOption.Issue("color",
            item => Self(item)?.IssueId == "color",
            (item, layers) =>
            {
                if (Self(item) is { ColorVariant: >= 0 } dose) DrawLayer(layers, 0, "color/" + dose.ColorVariant);
            },
            item => Self(item) is { ColorVariant: >= 0 } dose ? $"color {dose.ColorVariant}" : "standard",
            order: 0)
    });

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
    public DialogueText ActionName => ItemActionText.Use;
    public bool CanUse(Player player) => player.HeldItems.Contains(Owner) && player.Get<PlayerProperties>().Get(ShopPlayerProperties.Sentinel);
    public bool TryUse(Player player)
    {
        if (!CanUse(player)) return false;
        if (Condition != InjectorCondition.Unusable)
            player.Get<PlayerProperties>().Set(ShopPlayerProperties.DaysSinceInjection, Condition switch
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
