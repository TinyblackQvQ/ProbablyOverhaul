using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Players;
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
        for (int i=0;i<32 && shop.Get<DialogueSession>().IsActive;i++) Require(shop.Get<DialogueSession>().Advance(),"conversation stopped");
        Require(!shop.Get<DialogueSession>().IsActive,"conversation did not finish");
    }
    private static readonly ResourceId Customer = ResourceId.Parse("example::customer/appraisal");
    private static void Call(ShopSession shop, ResourceId customer)
    {
        var visit = new ShopVisit(customer);
        shop.Get<ShopVisitQueue>().Enqueue(visit, next: true);
        Require(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == visit, "call " + customer);
    }
    private static void JoinGuild(ShopSession shop)
    {
        for (int guard = 0; guard < 64 && shop.Get<DialogueSession>().Current is { } line; guard++)
        {
            if (line.Choices.Count == 0) { Require(shop.Get<DialogueSession>().Advance(), "advance invitation"); continue; }
            for (int i = 0; i < line.Choices.Count; i++)
                if (line.Choices[i].Next == "join" && line.Choices[i].Available)
                {
                    Require(shop.Get<DialogueSession>().Choose(i), "select guild membership");
                    Finish(shop);
                    return;
                }
            break;
        }
        throw new Exception("Guild membership was not offered.");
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
            plan.OnRegister(BuiltInFlows.Customers, w =>
            {
                var visitor = CustomerDefinition.Invited(Customer, "Appraisal client", shop =>
                {
                    for (int i = 0; i < 2; i++)
                        Require(shop.Get<ShopCounterTrade>().PlaceCustomerProperty(shop.ItemFactory.Create(Id("item/hand"))), "place a commission");
                });
                visitor.Trade = new CustomerTrade { AllowsBargaining = false };
                visitor.Extend(visit => visit.Set<IAppraisalClient>(new AppraisalClient(visit)));
                w.Register(visitor);
            });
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
        shop.Player.Get<PlayerProperties>().Set(ShopPlayerProperties.AppraisalEnrollmentCost, 29);
        long fee = 29 * shop.Get<RunOpening>().Difficulty.AppraisalFeeMultiplier;
        shop.Player.Get<IPlayerWallet>().SetBalance(fee + 10);
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        Call(shop, Id("customer/appraisalBoardIntro"));
        JoinGuild(shop);
        Require(shop.Player.Get<IPlayerWallet>().Balance == 10 && shop.OwnedItems().Any(it => it.TryGet<IAppraisalCertificate>(out _)),
            "enrollment charges the configured fee and issues an owned certificate");
        Call(shop, Customer);
        var hands=VisitTradeStock.Items(shop.CurrentVisit).ToArray();
        Require(hands.Length==2,"initial commission");
        var layerIds=ItemInspection.Compose(hands[0]).Select(l=>l.Artwork.Value).ToArray();
        Require(layerIds.First().Source=="example" && layerIds.Skip(1).Any(id=>id.Source==ResourceId.VanillaSource) &&
            layerIds.Contains(ResourceId.Parse("example::inspection_layer/hallmark")),"independent evidence layers");
        Require(shop.Catalog.Results.Get(BuiltInFlows.AppraisalTypes).ContainsKey(ResourceId.Parse("example::appraisal_type/marked_hand")),"public type registration");
        var external=layerIds.Where(id=>id.Source=="example");
        Require(external.All(id=>content.Shop.Results.Get(BuiltInFlows.InspectionGraphics).ContainsKey(id)),"graphics registration");
        var before=run.Player.Get<IPlayerWallet>().Balance;
        var appraiser = shop.Get<ShopAppraisal>();
        int estimate = hands[0].Get<IAppraisalValue>().TrueValue;
        Require(appraiser.TryPreviewEstimate(hands[0], estimate, out var first) && first.Accepted &&
            first.TotalPayout > 0 && appraiser.TrySubmitEstimate(hands[0], estimate), "submit first");
        var paid=run.Player.Get<IPlayerWallet>().Balance;
        Require(paid==before+first.TotalPayout && !shop.Get<ShopAppraisal>().TrySubmitEstimate(hands[0],1),"no duplicate fee");
        using var resumed=GameRun.Restore(run.SaveData(),content);
        resumed.Mount(runtime); resumed.Shop.Mount(runtime);
        Require(resumed.Shop.Get<DialogueSession>().IsActive,"resume actual acceptance response");
        var remaining=VisitTradeStock.Items(resumed.Shop.CurrentVisit).Single();
        var resumedAppraiser = resumed.Shop.Get<ShopAppraisal>();
        Require(resumed.Player.Get<IPlayerWallet>().Balance == paid && resumedAppraiser.TryPreviewEstimate(remaining, 0, out var refused) &&
            !refused.Accepted && resumedAppraiser.TrySubmitEstimate(remaining, 0),
            "quote the second item during the first acceptance response");
        Finish(resumed.Shop);
        Require(VisitTradeStock.Contains(resumed.Shop.CurrentVisit, remaining) && resumed.Player.Get<IPlayerWallet>().Balance==paid,"retained commission");
        estimate = remaining.Get<IAppraisalValue>().TrueValue;
        Require(resumedAppraiser.TryPreviewEstimate(remaining, estimate, out var second) && second.Accepted &&
            second.TotalPayout > 0 && resumedAppraiser.TrySubmitEstimate(remaining, estimate) &&
            resumed.Player.Get<IPlayerWallet>().Balance == paid + second.TotalPayout, "accept re-estimate and pay the quoted fee");
        Require(remaining.Lifecycle==ItemLifecycle.Destroyed && resumed.Shop.Get<DialogueSession>().IsActive &&
            resumed.Shop.FrontCounter.Placed.Count(p=>p.Item.Definition.Id.Id=="slip" && p.Item.Get<ISlipText>().Body.Length>0)==2,
            "the accepted object is removed and its slip is issued before the response finishes");
        Finish(resumed.Shop);
        Require(resumed.Shop.CurrentVisit==null && resumed.Shop.FrontCounter.Placed.Count(p=>
            p.Item.Definition.Id.Id=="slip" && p.Item.Get<ISlipText>().Body.Length>0)==2,"receipts and departure");
        Console.WriteLine("Appraisal flow passed: guild, two overlapping providers, accepted and refused quotes, receipt, restored visit and departure.");
    }
}
