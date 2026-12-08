using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

internal static class Program
{
    // Only the native getters are under comparison. None of these getters creates or examines Unity objects.
    private sealed class ReferenceItem : global::GameItem
    {
        internal ReferenceItem(string tag) : base("parity") { modifiedState.EnableTag(tag); }
        public override void Destroy() { }
        public override void Validate() { }
        internal void Set(string tag,string value) => modifiedState.GetTag(tag).Enable().SetString(value);
        internal void Set(string tag,int value) => modifiedState.GetTag(tag).Enable().SetInt(value);
    }
    static int Reference(string id,JObject state)
    {
        if (id=="hand")
        {
            var item=new ReferenceItem("HAND_TAG");
            item.Set("HAND_MATERIAL",new[]{"ALUMINUM_ALLOY","CARBON_COMPOSITE","GOLD_PLATED"}[(int)state["material"]]);
            item.Set("HAND_INTERFACE",new[]{"UNSPECIFIED","EMG","EMG_PLUS","NEURAL"}[1+(int)state["connector"]]);
            item.Set("HAND_CONDITION",new[]{"NONE","WEAR","DAMAGE"}[(int)state["condition"]]);
            item.Set("HAND_ADDON_ARMORED",(bool)state["armor"]?"ARMORED":"NONE");
            item.Set("HAND_ADDON_BLADED",(bool)state["blade"]?"BLADED":"NONE");
            return AppHandHelper.GetCorrectValue(item);
        }
        if (id=="ribwich")
        {
            var item=new ReferenceItem("RIBWICH_TAG");
            foreach(var (field,tag) in new[]{("year","PRODUCTION_YEAR"),("month","PRODUCTION_MONTH"),("facility","FACILITY_NUMBER"),
                ("brand","DAVRE_LOGO"),("logo","RIBWICH_LOGO"),("bun","BUN"),("pickles","PICKLES"),("wrap","WRAP")})
                item.Set("RIBWICH_"+tag+"_TAG",(int)state[field]);
            item.Set("RIBWICH_PRODUCTION_TAG",(bool)state["batch"]?0:-1); item.Set("RIBWICH_FACILITY_TAG",(bool)state["factory"]?0:-1);
            item.Set("RIBWICH_MEAT_TAG",(bool)state["double"]?1:0);
            return RibwichHelper.GetCorrectValue(item);
        }
        var fuel=new ReferenceItem("PLASMA_CELL_TAG");
        fuel.Set("PLASMA_CASING_CONDITION_CRACK",(bool)state["crack"]?"CRACK":"NONE");
        fuel.Set("PLASMA_CASING_CONDITION_REINFORCED",(bool)state["reinforced"]?"REINFORCED":"NONE");
        fuel.Set("PLASMA_CASING_CONDITION_UNCOVERED",(bool)state["uncovered"]?"UNCOVERED":"NONE");
        fuel.Set("PLASMA_CASING_CONDITION_WEAR",new[]{"NONE","WEAR","WEAR_HEAVY"}[(int)state["wear"]]);
        fuel.Set("PLASMA_COLOR",(string)state["grade"]=="HighQuality"?"HIGH_QUALITY":((string)state["grade"]).ToUpperInvariant());
        fuel.Set("PLASMA_SEAL",(string)state["seal"]=="IgnitionLab"?"IGNITION_LAB":((string)state["seal"]).ToUpperInvariant());
        return PlasmaHelper.GetCorrectValue(fuel);
    }
    static void Main()
    {
        using var bus=new EventBus(error=>throw error);
        var content=new ContentRegistration(new ItemRegistry(),bus);
        content.Load(new[]{new BaseGameContent()});
        var ctx=new ItemLootContext(content.ItemFactory,new Random(410),25,true);
        foreach (var type in content.Shop.Results.Get(BuiltInFlows.AppraisalTypes).Values)
        {
            for (int i=0;i<128;i++)
            {
                using var item=type.Create.Value(ctx);
                var quote=item.Get<IAppraisalValue>();
                int native=Reference(item.Definition.Id.Id,((IItemStateComponent)quote).SaveData());
                if (quote.TrueValue!=native) throw new Exception(item.Definition.Id+" framework "+quote.TrueValue+" native "+native);
                if (!item.TryGet<IAppraisalBreakdown>(out var breakdown)) throw new Exception(item.Definition.Id+" missing IAppraisalBreakdown");
                var entries=new List<AppraisalBreakdownEntry>();
                breakdown.WriteBreakdown(entries);
                int sum=0;
                foreach (var entry in entries)
                {
                    sum=entry.Kind switch
                    {
                        AppraisalBreakdownKind.Fixed => entry.Amount,
                        AppraisalBreakdownKind.Minimum => Math.Max(sum, entry.Amount),
                        _ => sum + entry.Amount
                    };
                }
                if (entries.Count==0 || sum!=quote.TrueValue) throw new Exception(item.Definition.Id+" breakdown "+sum+" true "+quote.TrueValue);
            }
            Console.WriteLine(type.Id+" 128 generated items matched the REV13 pricing method.");
        }
    }
}
