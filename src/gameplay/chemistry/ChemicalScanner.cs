using System;
using System.Collections.Generic;
using System.Text;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Chemistry;

internal sealed class ChemicalScanner : WaterInspectionTool, IMeasuredLabelTool, IItemTargetTool, IItemInspectionTool, ITargetToolWindow
{
    internal readonly LaboratoryText Text;
    private readonly TextRef[] names, waterGrades, chemGrades;
    private readonly Chemical therapy, contraceptive;
    private WeakReference<IGameItem> sample;
    private ChemicalScanner(ChemicalCatalog catalog,LaboratoryText text, TextRef[] names, TextRef[] waterGrades, TextRef[] chemGrades)
        : base(catalog.Get(new ResourceId("ps","chemical","water")))
    {
        Text = text; this.names = names; this.waterGrades = waterGrades; this.chemGrades = chemGrades;
        therapy = catalog.Get(new ResourceId("ps","chemical","synaprest"));
        contraceptive = catalog.Get(new ResourceId("ps","chemical","contraceptive"));
    }
    internal static void Register(ItemWriter w)
    {
        var catalog = w.Chemicals;
        var names = new TextRef[catalog.Count];
        for (int i = 0; i < names.Length; i++)
        {
            var id = catalog.GetAt(i).Id;
            names[i] = w.Texts.ForSource(id.Source).Bind(id,"name",id.Id.Replace('_',' '));
        }
        TextRef[] Grades(string[] grades,string kind) => Array.ConvertAll(grades,grade =>
            w.Texts.ForSource(w.Source).Bind(new ResourceId(w.Source,kind,grade),"name",grade.Replace('_',' ')));
        var water = Grades(WaterQualityLabel.Grades,"water_grade");
        var products = Grades(ShopChemicalProduct.Grades,"chemical_grade");
        var fields = new List<(string,string)> { ("tested","Tested"),("claimed","Label"),("total","Total: {0}"),
            ("toxic","Toxic"),("lethal","Lethal"),("weak","Weak"),("mild","Mild"),("strong","Strong"),("extreme","Extreme"),
            ("therapy","Anti-addiction"),("contraceptive","Contraceptive") };
        foreach (string reason in new[]{"higher","starch","junk","cut","street","near_pharma","pharma","incorrect"})
        {
            fields.Add((reason+"_player","The measured grade differs from the label."));
            fields.Add((reason+"_customer","I will adjust the price."));
        }
        var texts = new LaboratoryText(w,StockItem.Item("chem_scanner"),fields.ToArray());
        StockItem.Define(w,"chem_scanner","Chemical Scanner",400,StockItem.Art("chem_scanner"),2,3,b =>
        {
            ShabbyItemCondition.AttachTo(b);
            var scanner = new ChemicalScanner(catalog,texts,names,water,products);
            b.Add<IItemTargetTool>(scanner); b.Add<IItemInspectionTool>(scanner);
            b.Add<IItemWindow>(scanner); b.Add<IMeasuredLabelTool>(scanner);
        },"chemical_equipment");
    }
    public bool CanInspect(IGameItem item) => item?.Lifecycle == ItemLifecycle.Alive &&
        (item.TryGet<ILiquidContainer>(out _) || item.TryGet<IFinishedChemical>(out _));
    public bool CanUseOn(IGameItem target) => CanInspect(target);
    public bool TryInspect(IGameItem target)
    {
        if (!CanInspect(target)) return false;
        if (sample == null) sample = new WeakReference<IGameItem>(target); else sample.SetTarget(target);
        if (target.TryGet<IWaterScanRecord>(out var water)) water.RecordScan(Read(target));
        return true;
    }
    public bool TryUseOn(IGameItem target) => TryInspect(target);
    public bool HasResult(IGameItem tool) => sample != null && sample.TryGetTarget(out var item) && CanInspect(item);
    public ItemWindowContent Build(IGameItem owner) => sample != null && sample.TryGetTarget(out var target) && CanInspect(target)
        ? new ItemHostedWindow(new Unity.ChemicalScannerWindow(this,target)) : null;

    public bool CanCorrectLabel(IGameItem item, ShopSession shop) => CanCorrect(item,shop);
    public bool CorrectLabel(IGameItem item, ShopSession shop) => Correct(item,shop);
    internal bool CanCorrect(IGameItem target,ShopSession shop) => target.TryGet<IFinishedChemical>(out var product)
        ? shop.Player.HeldItems.Contains(target) && product.ActualGrade != product.LabelGrade : CanMatch(target,shop);
    internal bool Correct(IGameItem target,ShopSession shop) => CanCorrect(target,shop) &&
        (target.TryGet<IFinishedChemical>(out var product) ? product.MatchLabel() : Match(target,shop));
    internal bool CanChallenge(IGameItem target,ShopSession shop) => target.TryGet<IFinishedChemical>(out var product)
        ? VisitTradeStock.Contains(shop.CurrentVisit, target) && shop.Get<ShopCounterTrade>().CanDiscussTrade && !shop.Get<DialogueSession>().IsActive && !product.PurityExposed && product.LabelGrade != product.ActualGrade
        : CanConfront(target,shop);
    internal bool Challenge(IGameItem target,ShopSession shop)
    {
        if (!CanChallenge(target,shop)) return false;
        if (!target.TryGet<IFinishedChemical>(out var product)) return Confront(target,shop);
        bool higher = product.ActualGrade < product.LabelGrade;
        string reason = higher ? "higher" : product.ActualGrade switch
        { 6 => "starch", 5 => "junk", 4 => "cut", 3 => "street", 2 => "near_pharma", 1 => "pharma", _ => "incorrect" };
        var visit = shop.CurrentVisit;
        var speaker = shop.CurrentCustomerName;
        shop.Get<DialogueSession>().Open(new Conversation("player",key => key == "player"
            ? new DialogueLine(null,Text[reason+"_player"],"customer") { Position = DialogueSpeakerPosition.Player }
            : new DialogueLine(speaker,Text[reason+"_customer"])));
        product.MatchLabel();
        if (higher && visit.TryGet<ICustomerFaction>(out var faction)) faction.GetStanding(shop.Player)?.Change(3);
        VisitTradeStock.Find(shop.CurrentVisit)?.TryConsign(target,Trading.TradeValue.Of(target), applyMarket: true, adjustmentPercent: -15, adjustmentReason: Trading.TradePriceReasons.InspectionId);
        return true;
    }
    internal void Describe(IGameItem target,Action<string,string> label,Action<string,string> effect)
    {
        IComposableMatter mix;
        string actual = "", claimed = "";
        if (target.TryGet<IFinishedChemical>(out var product))
        {
            mix = product.Composition;
            if (mix.Volume > 0) actual = (100m*mix.GetAmount(product.ActiveIngredient)/mix.Volume).ToString("F2")+"%\n"+Grade(chemGrades,product.ActualGrade);
            claimed = Grade(chemGrades,product.LabelGrade);
        }
        else
        {
            mix = target.Get<ILiquidContainer>().Contents;
            if (Read(target) is int purity)
            {
                actual = (purity/100m).ToString("F2")+"%\n"+Grade(waterGrades,WaterTestStrip.Band(purity));
                if (target.TryGet<IWaterQualityLabel>(out var tag)) claimed = Grade(waterGrades,WaterTestStrip.Band(tag.DisplayPurity));
            }
        }
        label("tested",actual.Length == 0 ? "" : Text.Get("tested")+"\n"+actual);
        label("claimed",claimed.Length == 0 ? "" : Text.Get("claimed")+"\n"+claimed);
        label("volume",mix.Volume == 0 ? "" : Text["total"].Format(Amount(mix.Volume)));
        var lines = new StringBuilder();
        double toxic = 0, euphoria = 0;
        for (int i = 0; i < mix.Catalog.Count; i++)
        {
            var part = mix.Catalog.GetAt(i);
            int amount = mix.GetAmount(part);
            if (amount == 0) continue;
            toxic += amount*part.Toxicity; euphoria += amount*part.Euphoria;
            lines.Append(names[i].Value).Append(": ").Append(Amount(amount)).Append(" (")
                .Append((100m*amount/mix.Volume).ToString("F2")).AppendLine("%)");
        }
        label("composition",lines.ToString());
        effect("toxic",toxic >= 1000 ? Text.Get("lethal")+" (×"+(long)(toxic/1000)+")" : toxic >= 750 ? Text.Get("toxic") : null);
        effect("euphoria",euphoria >= 750 ? Text.Get(euphoria >= 2200 ? "extreme" : euphoria >= 1600 ? "strong" : euphoria >= 1000 ? "mild" : "weak") : null);
        effect("therapy",mix.GetAmount(therapy) >= 1000 ? Text.Get("therapy") : null);
        effect("contraceptive",mix.GetAmount(contraceptive) >= 50 ? Text.Get("contraceptive") : null);
    }
    private static string Grade(TextRef[] grades,int index) => (uint)index < grades.Length ? grades[index].Value : index.ToString();
    private static string Amount(long volume) => volume >= 1000000 ? (volume/1000000m).ToString("F2")+" L" :
        volume >= 1000 ? (volume/1000m).ToString("F2")+" mL" : volume+" µL";
}
