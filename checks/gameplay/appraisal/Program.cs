using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;

internal static class Program
{
    private static ResourceId Id(string id) => ResourceId.Parse("ps::"+id);
    private static void Require(bool valid,string message) { if (!valid) throw new Exception(message); }
    private static void Finish(ShopSession shop)
    {
        for (int i=0;i<32 && shop.Conversation.IsActive;i++) Require(shop.Conversation.Advance(),"conversation stopped");
        Require(!shop.Conversation.IsActive,"conversation did not finish");
    }
    private sealed class Hallmark : ItemComponent,IInspectionLayers
    {
        public void Compose(IInspectionLayerWriter writer)
        {
            writer.Add(15,ResourceId.Parse("example::inspection_layer/hallmark"));
            writer.Add(-1,ResourceId.Parse("example::inspection_layer/paper"));
        }
    }
    private sealed class SampleMod : ContentMod
    {
        internal SampleMod() : base("example","ps") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.InspectionGraphics,w=>
            {
                foreach (string name in new[]{"hallmark","paper"}) w.Register(new InspectionGraphic(
                    ResourceId.Parse("example::inspection_layer/"+name),(_,_,_)=>{}));
            });
            plan.OnPostRegister(BuiltInFlows.Items, w =>
            {
                foreach (var id in new[] { "item/hand", "item/hand_guide" })
                    w.Items.Get(Id(id)).Extend(b => b.Add<Hallmark>(new Hallmark()));
            });
            plan.OnRegister(BuiltInFlows.AppraisalTypes,w => w.Register(new AppraisalTypeDefinition(
                ResourceId.Parse("example::appraisal_type/marked_hand"),0,ctx=>ctx.Factory.Create(Id("item/hand")))));
        }
    }
    static void Main()
    {
        using var bus=new EventBus(error=>throw error);
        var content=new ContentRegistration(new ItemRegistry(),bus);
        content.Load(new ContentMod[]{new SampleMod(),new BaseGameContent()});
        var setup=new NewGameSetup(content.NewGame,content.Perks,false);
        setup.TrySelectScenario(Id("scenario/apprentice")); setup.SelectDifficulty(Id("difficulty/normal"));
        var runtime=new ItemRuntimeContext(bus);
        using var run=GameRun.Create(setup.CreateRequest(),content);
        var shop=run.Shop; run.Mount(runtime); shop.Mount(runtime);
        for (int level=1; level<=4; level++)
        {
            using var certificate = shop.ItemFactory.Create(Id("item/cert"+level));
            Require(ItemWindows.Build(certificate) is ItemServiceWindow service &&
                service.Id.Equals(Id("window/appraisal_types")) && !service.OpenBesideItem,
                "every owned certificate opens the same centred settings window");
        }
        var flags = shop.Player.Get<StoryFlags>();
        var handType = shop.Catalog.Results.Get(BuiltInFlows.AppraisalTypes)[AppraisalContent.HandType];
        Require(!AppraisalGuild.TrySetAllowed(shop,handType,false),"newly unlocked types are mandatory");
        flags.Set("appraisal.rank",3);
        var types = AppraisalGuild.Unlocked(shop);
        foreach (var type in types.Skip(1))
            Require(AppraisalGuild.TrySetAllowed(shop,type,false),"master may exclude "+type.Id);
        Require(AppraisalGuild.Pool(shop).Single()==types[0] && !AppraisalGuild.TrySetAllowed(shop,types[0],false),
            "the last allowed type cannot be excluded");
        foreach (var type in types.Skip(1))
            Require(AppraisalGuild.TrySetAllowed(shop,type,true),"master may re-enable "+type.Id);
        flags.Set("appraisal.rank",0);
        var glass = shop.ItemFactory.Create(Id("item/magnifier"));
        var guide = shop.ItemFactory.Create(Id("item/hand_guide"));
        var inspection = glass.Get<IItemInspectionTool>();
        Require(inspection.CanInspect(guide) && inspection.TryInspect(guide), "magnifier inspects independent mod evidence on an ordinary item");
        var hostedGlass = ItemWindows.Build(glass) as ItemHostedWindow;
        Require(hostedGlass is { ReadOnly: true }, "magnifier opens independent mod evidence read-only on an ordinary item");
        using var cigs = shop.ItemFactory.Create(Id("item/packet_red_cigarette"));
        Require(cigs.Get<IInspectionView>().BuildInspection().ReadOnly, "cigarette inspection view defaults to read-only");
        using var bag = shop.ItemFactory.Create(Id("item/satchel"));
        Require(ItemWindows.Build(bag) is ItemInventoryWindow { ReadOnly: true }, "item inventory window defaults to read-only");
        ItemWindowContent docWin = new ItemDocumentWindow(Id("document/test"));
        ItemWindowContent pageWin = new ItemPageWindow(1, (_, _) => { });
        ItemWindowContent serviceWin = new ItemServiceWindow(Id("window/test"));
        ItemWindowContent panelWin = new ItemPanelWindow(10, 10, _ => { });
        ItemWindowContent hostedDefault = new ItemHostedWindow(hostedGlass.Window);
        Require(docWin.ReadOnly && pageWin.ReadOnly && !serviceWin.ReadOnly && !panelWin.ReadOnly && !hostedDefault.ReadOnly,
            "ItemWindowContent.ReadOnly base defaults match read-only vs writable window semantics");
        panelWin.ReadOnly = true;
        Require(panelWin.ReadOnly, "ItemWindowContent.ReadOnly is assignable on the base contract");
        guide.Destroy();
        glass.Destroy();
        shop.SetConsoleDay(8);
        using (shop.GeneratingCustomers.Subscribe(day=>day.Enqueue(new ShopVisit(Id("customer/appraisalBoardIntro")),next:true))) shop.SetShutterOpen(true);
        Require(shop.TryCallNextCustomer(),"invite");
        for (int i=0;i<7;i++) Require(shop.Conversation.Advance(),"guild introduction");
        Require(shop.Conversation.Choose(2),"join guild"); Finish(shop);
        Require(shop.OwnedItems().Any(it=>it.Definition.Id.Equals(Id("item/cert1"))),"certificate issued");
        shop.SetConsoleDay(9);
        using (shop.GeneratingCustomers.Subscribe(day=>day.Enqueue(new ShopVisit(Id("customer/scavAppraisal")),next:true))) shop.SetShutterOpen(true);
        Require(shop.TryCallNextCustomer(),"commission visit"); Finish(shop);
        var hands=shop.CustomerStock.ToArray();
        Require(hands.Length==2,"initial commission");
        var layerIds=ItemInspection.Compose(hands[0]).Select(l=>l.Artwork.Value).ToArray();
        Require(layerIds.First().Source=="example" && layerIds.Skip(1).Any(id=>id.Source==ResourceId.VanillaSource) &&
            layerIds.Contains(ResourceId.Parse("example::inspection_layer/hallmark")),"independent evidence layers");
        Require(shop.Catalog.Results.Get(BuiltInFlows.AppraisalTypes).ContainsKey(ResourceId.Parse("example::appraisal_type/marked_hand")),"public type registration");
        var external=layerIds.Where(id=>id.Source=="example");
        Require(external.All(id=>content.Shop.Results.Get(BuiltInFlows.InspectionGraphics).ContainsKey(id)),"graphics registration");
        var before=run.Player.Credits;
        Require(shop.Get<ShopAppraisal>().TrySubmitEstimate(hands[0],hands[0].Get<IAppraisalValue>().TrueValue),"submit first");
        var paid=run.Player.Credits;
        Require(paid>before && !shop.Get<ShopAppraisal>().TrySubmitEstimate(hands[0],1),"no duplicate fee");
        using var resumed=GameRun.Restore(run.SaveData(),content);
        resumed.Mount(runtime); resumed.Shop.Mount(runtime);
        Require(resumed.Shop.Conversation.IsActive,"resume actual acceptance response");
        var remaining=resumed.Shop.CustomerStock.Single();
        Require(resumed.Player.Credits==paid && resumed.Shop.Get<ShopAppraisal>().TrySubmitEstimate(remaining,0),"quote the second item during the first acceptance response");
        Finish(resumed.Shop);
        Require(resumed.Shop.IsCustomerStock(remaining) && resumed.Player.Credits==paid,"retained commission");
        Require(resumed.Shop.Get<ShopAppraisal>().TrySubmitEstimate(remaining,remaining.Get<IAppraisalValue>().TrueValue),"accept re-estimate");
        Require(remaining.Lifecycle==ItemLifecycle.Destroyed && resumed.Shop.Conversation.IsActive &&
            resumed.Shop.FrontCounter.Placed.Count(p=>p.Item.Definition.Id.Id=="slip" && p.Item.Get<ISlipText>().Body.Length>0)==2,
            "the accepted object is removed and its slip is issued before the response finishes");
        Finish(resumed.Shop);
        Require(resumed.Shop.CurrentVisit==null && resumed.Shop.FrontCounter.Placed.Count(p=>
            p.Item.Definition.Id.Id=="slip" && p.Item.Get<ISlipText>().Body.Length>0)==2,"receipts and departure");
        Console.WriteLine("Appraisal flow passed: guild, two overlapping providers, accepted and refused quotes, receipt, restored visit and departure.");
    }
}
