using ProbablyOverhaul.Players;
using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Accumulates mislabelled retail sales across a store's installations until overnight settlement.</summary>
internal sealed class RetailSalesLedger : IHostStateComponent,IHostComponentLifetime
{
    internal static readonly ResourceId Fraud=new("ps","crime","fraud"), Endangerment=new("ps","crime","endangerment");
    internal static readonly ResourceId Fencing=new("ps","crime","fencing");
    private readonly ShopSession shop;
    private IDisposable subscription;
    private readonly I18n.TextRef report;
    private int count;
    private long fraud,harm;
    private decimal goods,upper,lower;
    internal RetailSalesLedger(ShopSession shop,I18n.TextRef report)
    { this.shop=shop; this.report=report; subscription=shop.NightCompleted.Subscribe(_=>Settle()); }
    public void OnRemoved() { subscription?.Dispose(); subscription=null; }
    internal void RecordMislabel(long value,bool dangerous)
    {
        count++; goods+=value/100m;
        if (dangerous) harm=(long)Math.Min(long.MaxValue,(decimal)harm+value);
        else fraud=(long)Math.Min(long.MaxValue,(decimal)fraud+value);
    }
    internal void RecordWater(long value,int claimed,int actual)
    {
        decimal weight=(actual,claimed) switch
        { (3,2)=>1,(3,1)=>2,(3,0)=>4,(2,1)=>1,(2,0)=>2,(1,0)=>1.5m,_=>0 };
        if (weight==0) return;
        decimal loss=weight*value/100m;
        decimal split=claimed==0?1:claimed==1?.5m:0;
        upper+=loss*split; lower+=loss*(1-split); count++;
    }
    private void Settle()
    {
        if (count==0) return;
        shop.Get<ShopInvestigation>().Record(shop.Player,Fraud,fraud); shop.Get<ShopInvestigation>().Record(shop.Player,Endangerment,harm);
        var ll=shop.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Lower); var ul=shop.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Upper);
        double l=Math.Max(0,ll.Amount),u=Math.Max(0,ul.Amount);
        decimal ratio=l+u>0?(decimal)(u/(l+u)):.5m;
        decimal llLoss=goods*(1-ratio)+lower,ulLoss=goods*ratio+upper;
        decimal loss=Math.Max(1,decimal.Round(llLoss+ulLoss));
        decimal top=decimal.Round(loss*(llLoss+ulLoss>0?ulLoss/(llLoss+ulLoss):ratio));
        ll.Change(-(double)Math.Min(20,loss-top)); ul.Change(-(double)Math.Min(20,top));
        shop.Get<ShopNightServices>().AddNightReportLine(report,count);
        count=0; fraud=harm=0; goods=upper=lower=0;
    }
    private static readonly ResourceId SnapshotId = new("ps", "component", "retail_sales");
    ResourceId IHostStateComponent.StateId => SnapshotId;
    public JObject SaveState(IItemFactory factory)=>new(){["count"]=count,["fraud"]=fraud,["harm"]=harm,["goods"]=goods,["upper"]=upper,["lower"]=lower};
    public void RestoreState(JObject data,IItemFactory factory)
    {
        int n=data.Value<int>("count"); long f=data.Value<long>("fraud"),h=data.Value<long>("harm");
        decimal g=data.Value<decimal>("goods"),u=data.Value<decimal>("upper"),l=data.Value<decimal>("lower");
        if (n<0 || f<0 || h<0 || g<0 || u<0 || l<0) throw new ArgumentException("Invalid retail receipts.");
        (count,fraud,harm,goods,upper,lower)=(n,f,h,g,u,l);
    }
}
