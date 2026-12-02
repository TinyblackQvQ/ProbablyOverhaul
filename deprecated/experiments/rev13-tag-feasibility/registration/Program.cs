using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

internal static class Program
{
    private const string Source = "registration-probe", Key = "custom";
    private class BareItem : global::GameItem
    {
        internal BareItem() : base("sample") { }
        public override void Validate() { }
        public override void Destroy() { }
    }
    private class DifficultyImport : ContentMod
    {
        internal DifficultyImport() : base(SourceId) { }
        private const string SourceId = Program.Source;
        public override void ConfigureRegistration(RegistrationPlan plan) =>
            plan.OnRegister(BuiltInFlows.Difficulties, writer => {
                var native = Difficulty.Get(Key);
                if(native.source != Program.Source) throw new Exception("Wrong owner");
                writer.Register(new DifficultyDefinition(new ResourceId(writer.Source, "difficulty", native.id),
                    retailMarkupPercent: native.rules.retailMarkup) { PowerMultiplier = native.rules.powerCostMultiplier });
            });
    }
    private static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
        Console.WriteLine("PASS " + label);
    }
    private static void Main()
    {
        int calls=0;
        ModHelper.AddDifficulty(Source,Key,95,()=>"X",()=>"Y",rules=>{
            calls++; rules.retailMarkup=37; rules.powerCostMultiplier=4;
        });
        try
        {
            using var events=new EventBus(e=>throw e);
            var content=new ContentRegistration(new ItemRegistry(),events);
            content.Load(new ContentMod[]{new BaseGameContent(liquidSprites:content.Assets),new DifficultyImport()});
            var selected=content.NewGame.GetDifficulty(new ResourceId(Source,"difficulty",Key));
            Check(calls==1 && selected.RetailMarkupPercent==37 && selected.PowerMultiplier==4,"native configure runs once; two rule fields appear in PO catalog");
            ModHelper.ModifyDifficulty(Key,d=>d.rules.powerCostMultiplier=7);
            Check(Difficulty.Get(Key).rules.powerCostMultiplier==7 && selected.PowerMultiplier==4,"post-publication edit is visible only to REV13 with a one-time import");
            var item=new BareItem();
            using var bottle=content.ItemFactory.Create(ResourceId.Parse("ps::item/bottled_water_premium"));
            var provenance=bottle.Get<IStolenGoods>();
            StolenHelper.SetHeat(item,75); provenance.SetHeat(75);
            Check(provenance.IsStolen==StolenHelper.IsStolenItem(item) && provenance.Heat==StolenHelper.GetFoundChance(item),"positive heat matches");
            StolenHelper.SetHeat(item,0); provenance.SetHeat(0);
            Check(StolenHelper.IsStolenItem(item) && StolenHelper.GetFoundChance(item)==0 && !provenance.IsStolen,"REV13 retains stolen flag at zero after SetHeat(0); PO clears it");
            StolenHelper.RemoveStolenStatus(item);
            Check(!StolenHelper.IsStolenItem(item) && item.IsTag("STOLEN_VALUE_INT"),"original removal clears stolen flag but leaves numeric tag enabled");
            StolenHelper.SetHeat(item,10);
            StolenHelper.UpdateStolenItem(item);
            Check(!StolenHelper.IsStolenItem(item) && StolenHelper.GetFoundChance(item)==0,"ordinary overnight decay clears the stolen flag at zero");
            using var player=ProbablyOverhaul.Players.Player.CreateNew(content);
            using var shop=new ShopSession(player,content.ItemFactory);
            using var bag=content.ItemFactory.Create(ResourceId.Parse("ps::item/backpack_small"));
            Check(shop.Storage.Place(bag,0,0) && bag.Storage.TryPutItem(bottle,0),"player-owned nested stock");
            StolenHelper.SetHeat(item,25);
            provenance.SetHeat(25);
            for(int night=0;night<2;night++)
            {
                shop.RunNightNormal();
                StolenHelper.UpdateStolenItem(item);
                Check(provenance.Heat==StolenHelper.GetFoundChance(item) && provenance.IsStolen==StolenHelper.IsStolenItem(item),
                    "owned goods after night " + (night+1) + ": heat " + provenance.Heat);
            }
            ContrabandHelper.InitContrabandItem(item,4);
            StolenHelper.SetHeat(item,25);
            StolenHelper.UpdateStolenItem(item);
            Check(StolenHelper.GetFoundChance(item)==7,"native initialized critical contraband also loses 18 heat");
        }
        finally { ModHelper.RemoveDifficulties(Source); }
    }
}
