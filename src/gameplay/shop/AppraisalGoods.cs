using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

internal sealed class RibwichEvidence : ItemComponent,IInspectionLayers,IAppraisalValue,IAppraisalBreakdown,IItemStateComponent
{
    private int year=425,month=1,facility=1,logo=-1,brand,bun,pickles,wrap,estimate=150;
    private bool doubleMeat, barcode=true, facilityMark=true;
    public int Estimate { get => estimate; set { if (estimate == value) return; estimate = value; MarkDataChanged(); } }
    private int Period => month is <1 or >12 ? 0 : year is >=425 and <=429 ? 1 : year is >=432 and <=438 ? 2 : 0;
    public int TrueValue
    {
        get
        {
            if (wrap != 0 || Period == 0 || facility is <1 or >35 || brand != 0 || !barcode || !facilityMark ||
                logo != (Period == 1 ? -1 : 0) || bun != pickles) return 40;
            int factoryBonus = facility switch { 1 or 2 or 5 or 8 or 21 or 34 => 50, 7 or 15 or 18 or 26 or 31 => -50, _ => 0 };
            bool endMonth=year==425 && month==1 || year==438 && month==12;
            return 150+(doubleMeat?800:0)+(bun==1?300:0)+(endMonth?50:0)+(Period==1?80:0)+factoryBonus;
        }
    }
    public void WriteBreakdown(ICollection<AppraisalBreakdownEntry> entries)
    {
        if (entries == null) throw new ArgumentNullException(nameof(entries));
        if (wrap != 0) { entries.Add(new AppraisalBreakdownEntry("damaged_wrap", 40, AppraisalBreakdownKind.Fixed)); return; }
        if (Period == 0 || facility is <1 or >35 || brand != 0 || !barcode || !facilityMark ||
            logo != (Period == 1 ? -1 : 0) || bun != pickles)
        {
            entries.Add(new AppraisalBreakdownEntry("counterfeit", 40, AppraisalBreakdownKind.Fixed));
            return;
        }
        int total = 0;
        void Add(string key, int amount) { if (amount == 0) return; entries.Add(new AppraisalBreakdownEntry(key, amount)); total += amount; }
        Add("base", 150);
        if (doubleMeat) Add("double_meat", 800);
        if (bun == 1) Add("deluxe_edition", 300);
        if (year == 425 && month == 1 || year == 438 && month == 12) Add("end_month", 50);
        if (Period == 1) Add("first_run", 80);
        int factoryBonus = facility switch { 1 or 2 or 5 or 8 or 21 or 34 => 50, 7 or 15 or 18 or 26 or 31 => -50, _ => 0 };
        Add("facility", factoryBonus);
        if (total < 40) entries.Add(new AppraisalBreakdownEntry("minimum", 40, AppraisalBreakdownKind.Minimum));
    }
    internal void Generate(Random random)
    {
        bool Chance(int percent) => random.Next(100)<percent;
        month=random.Next(1,13); year=Chance(50)?random.Next(425,430):random.Next(432,439);
        facility=random.Next(1,36); logo=Period==1?-1:0;
        if (Chance(10)) { bun=pickles=1; wrap=Chance(50)?1:2; return; }
        if (Chance(15))
        {
            if (Chance(20)) bun=pickles=1;
            if (bun==1 && Chance(25)) { if(Chance(50)) bun=0; else pickles=0; }
            else if (Chance(20)) brand=Math.Max(1,random.Next(8));
            else if (Chance(5)) barcode=false;
            else if (Chance(5)) facilityMark=false;
            else if (Chance(20))
            {
                if (Chance(20)) month=random.Next(13,16);
                else { int age=random.Next(100); year=age<33?random.Next(420,425):age<66?random.Next(430,432):random.Next(439,444); }
            }
            else facility=random.Next(36,46);
            return;
        }
        if (Chance(5)) doubleMeat=true;
        else if (Chance(15)) bun=pickles=1;
    }
    public void Compose(IInspectionLayerWriter layers)
    {
        void Mark(int order,string part,string text=null) => layers.Add(order,new ResourceId("ps","inspection_layer","ribwich/"+part),text);
        Mark(0,"bottom");
        if (!doubleMeat) { Mark(10,"meat"); Mark(20,"pickles/"+pickles); Mark(30,"bun/"+bun); }
        else Mark(40,"double");
        Mark(50,"wrap/"+wrap); Mark(60,"brand/"+brand);
        if (logo>=0) Mark(70,"logo/"+logo);
        if (barcode) Mark(80,"batch",month+"/ \n"+year);
        if (facilityMark) Mark(90,"facility","#"+facility);
    }
    public string StateKey => "ps::component/ribwich_evidence";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["year"]=year,["month"]=month,["facility"]=facility,["logo"]=logo,["brand"]=brand,
        ["bun"]=bun,["pickles"]=pickles,["wrap"]=wrap,["double"]=doubleMeat,["batch"]=barcode,["factory"]=facilityMark,["estimate"]=Estimate };
    public void ReadData(JObject data,int version)
    {
        if (version != SchemaVersion) throw new ArgumentException("Unsupported ribwich evidence version.",nameof(version));
        year=(int)data["year"]; month=(int)data["month"]; facility=(int)data["facility"]; logo=(int)data["logo"]; brand=(int)data["brand"];
        bun=(int)data["bun"]; pickles=(int)data["pickles"]; wrap=(int)data["wrap"]; doubleMeat=(bool)data["double"];
        barcode=(bool)data["batch"]; facilityMark=(bool)data["factory"]; Estimate=(int)data["estimate"];
    }
}

internal sealed class PlasmaEvidence : ItemComponent,IInspectionLayers,IAppraisalValue,IAppraisalBreakdown,IItemStateComponent
{
    private bool cracked,uncovered,reinforced;
    private int wear,estimate=300;
    private string grade="Standard",seal="";
    public int Estimate { get => estimate; set { if (estimate == value) return; estimate = value; MarkDataChanged(); } }
    public int TrueValue
    {
        get
        {
            int bonus=seal switch {
                "LL" when grade!="HighQuality" => 60,
                "ZhongHua" when wear==0 && !cracked && !uncovered && grade=="Standard" => 120,
                "Republic" when !cracked && grade=="Standard" => 120,
                "IgnitionLab" when !reinforced && wear==0 && !cracked && !uncovered && grade=="HighQuality" => 750,
                _ => 0 };
            int fuel=grade switch { "HighQuality"=>150,"Poor1" or "Poor2"=>-150,_=>0 };
            return Math.Max(90,300+bonus+fuel-45*wear-(cracked?150:0)-(uncovered?30:0)+(reinforced?60:0));
        }
    }
    public void WriteBreakdown(ICollection<AppraisalBreakdownEntry> entries)
    {
        if (entries == null) throw new ArgumentNullException(nameof(entries));
        int total = 0;
        void Add(string key, int amount) { if (amount == 0) return; entries.Add(new AppraisalBreakdownEntry(key, amount)); total += amount; }
        Add("base", 300);
        if (wear == 1) Add("wear", -45);
        else if (wear > 1) Add("heavy_wear", -45 * wear);
        if (cracked) Add("crack", -150);
        if (uncovered) Add("screw", -30);
        if (reinforced) Add("reinforced", 60);
        if (grade is "Poor1" or "Poor2") Add("poor_color", -150);
        else if (grade == "HighQuality") Add("high_color", 150);
        if (seal == "LL" && grade != "HighQuality") Add("wld", 60);
        else if (seal == "ZhongHua" && wear == 0 && !cracked && !uncovered && grade == "Standard") Add("zhs", 120);
        else if (seal == "Republic" && !cracked && grade == "Standard") Add("rnr", 120);
        else if (seal == "IgnitionLab" && !reinforced && wear == 0 && !cracked && !uncovered && grade == "HighQuality") Add("ign", 750);
        if (total < 90) entries.Add(new AppraisalBreakdownEntry("minimum", 90, AppraisalBreakdownKind.Minimum));
    }
    internal void Generate(Random random)
    {
        bool Chance(int p)=>random.Next(100)<p;
        if (Chance(6)) { seal="IgnitionLab"; grade="HighQuality"; return; }
        string type=Chance(25)?"LL":Chance(20)?"Republic":Chance(20)?"ZhongHua":"random";
        if (type=="ZhongHua") { seal=type; reinforced=!Chance(75); return; }
        cracked=type!="Republic" && !Chance(75); uncovered=!Chance(75); reinforced=!Chance(75);
        wear=Chance(33)?0:Chance(33)?1:2;
        if (type=="Republic") { seal=type; return; }
        if (type=="LL") { seal=type; grade=Chance(33)?"Standard":Chance(33)?"Poor1":"Poor2"; return; }
        grade=Chance(25)?"Standard":Chance(25)?"HighQuality":Chance(25)?"Poor1":"Poor2";
        seal=Chance(25)?"":Chance(25)?"ZhongHua":Chance(25)?"Republic":"IgnitionLab";
    }
    public void Compose(IInspectionLayerWriter layers)
    {
        void Mark(int order,string path) => layers.Add(order,new ResourceId("ps","inspection_layer","fuel/"+path));
        Mark(0,"Color/Color"+grade); Mark(10,"Casing/CasingStandard");
        if (cracked) Mark(20,"Condition/ConditionCrack");
        if (wear>0) Mark(21,wear==1?"Condition/ConditionWear":"Condition/ConditionWearHeavy");
        if (reinforced) Mark(22,"Condition/ConditionReinforced");
        if (uncovered) Mark(23,"Condition/ConditionUncovered");
        if (seal.Length>0) Mark(30,"Seal/Seal"+seal);
        Mark(40,"Serial");
    }
    public string StateKey=>"ps::component/plasma_evidence";
    public int SchemaVersion=>1;
    public JObject SaveData()=>new() {["crack"]=cracked,["uncovered"]=uncovered,["reinforced"]=reinforced,
        ["wear"]=wear,["grade"]=grade,["seal"]=seal,["estimate"]=Estimate};
    public void ReadData(JObject data,int version)
    {
        if (version != SchemaVersion) throw new ArgumentException("Unsupported plasma evidence version.",nameof(version));
        cracked=(bool)data["crack"]; uncovered=(bool)data["uncovered"]; reinforced=(bool)data["reinforced"]; wear=(int)data["wear"];
        grade=(string)data["grade"]; seal=(string)data["seal"]; Estimate=(int)data["estimate"];
    }
}

internal static class UpperRankCommissions
{
    internal static void Register(RegistrationPlan plan)
    {
        Register("ribwich",1,"Ribwich",150,"Items/items_food","ribwich",3,2,"ribwich_guide","manual4",
            () => new RibwichEvidence(),(it,rng)=>it.Generate(rng));
        Register("plasma_fuel",2,"Plasma fuel",300,"Items/items_ship","plasma_fuel_cell",4,2,"fuel_guide","manual1",
            () => new PlasmaEvidence(),(it,rng)=>it.Generate(rng));
        void Register<T>(string id,int rank,string name,int price,string atlas,string sprite,int width,int height,
            string guide,string cover,Func<T> construct,Action<T,Random> generate) where T : ItemComponent,IAppraisalValue,IAppraisalBreakdown,IInspectionLayers
        {
            plan.OnRegister(BuiltInFlows.Items,w=>
            {
                StockItem.Define(w,id,name,price,atlas,sprite,width,height,b=>
                {
                    var evidence=construct();
                    b.Add<T>(evidence); b.Add<IAppraisalValue>(evidence); b.Add<IAppraisalBreakdown>(evidence); b.Add<IInspectionLayers>(evidence);
                });
                var reader=new ReadableDocument(StockItem.Document(guide));
                StockItem.Define(w,guide,name+" guide",50,"Items/items_misc",cover,2,3,b=>b.Add<ReadableDocument>(reader),"document");
                w.SetWindowBuilder(StockItem.Item(guide),ItemDocumentWindow.FromItem);
            });
            plan.OnRegister(BuiltInFlows.AppraisalTypes,w=>w.Register(new AppraisalTypeDefinition(new ResourceId("ps","appraisal_type",id),rank,ctx=>
            {
                var item=ctx.Factory.Create(StockItem.Item(id));
                try { if (item.TryGet<T>(out var evidence)) generate(evidence,ctx.Random); return item; }
                catch { item.Destroy(); throw; }
            }) {Name=new DialogueText("Item","item_"+id+"_name"),Guide=StockItem.Item(guide)}));
        }
    }
}
