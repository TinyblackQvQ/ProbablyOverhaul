using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

/// <summary>A displayed item's contribution to the opening visitor pool. Called once per display customer kind.</summary>
public interface IDisplayVisitor : IItemComponent
{
    ResourceId Customer { get; }
    /// <summary>Choose the visitor shown on the forecast and invited on opening. Customer identifies the rule for duplicate displays.</summary>
    ResourceId SelectCustomer(ShopSession shop) => Customer;
    int Chance(ShopSession shop);
    /// <summary>Optional suffix appended after the displayed percentage (for example <c>"*"</c> when missed-day pity boosts odds).</summary>
    string ChanceSuffix(ShopSession shop) => string.Empty;
}

/// <summary>Marks an appraisal guild membership certificate whose display slot attracts appraisal clients.</summary>
public interface IAppraisalCertificate : IDisplayVisitor { }

internal sealed class AppraisalCertificate : IAppraisalCertificate, ISharableComponent
{
    internal static readonly AppraisalCertificate Instance = new();
    private static readonly int[] chances = {33,42,48,55};
    public ResourceId Customer { get; } = OpeningSchedule.Customer("scavAppraisalRandom");
    public int Chance(ShopSession shop) => Math.Min(100,chances[AppraisalClient.Rank(shop)] *
        (2 + Math.Min(shop.MissedDisplayVisits(Customer), 10)) / 2);
    public string ChanceSuffix(ShopSession shop) => shop.MissedDisplayVisits(Customer) > 0 ? "*" : string.Empty;
}

internal static class AppraisalGuild
{
    private const string Member = "appraisal.member", ReturnDay = "appraisal.invitation";
    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.PlayerProperties,w =>
        {
            w.Define(ShopPlayerProperties.AppraisalEnrollmentCost,85,(a,b)=>a+b);
            w.OnShopCreated(shop => shop.Set(new ShopAppraisal(shop)));
        });
        plan.OnRegister(BuiltInFlows.Items,w =>
        {
            var guide = new ReadableDocument(StockItem.Document("hand_guide"));
            StockItem.Define(w,"hand_guide","Prosthetic hand guide",50,"Items/items_misc","manual5",2,3,
                b => b.Add<ReadableDocument>(guide),"document");
            w.SetWindowBuilder(StockItem.Item("hand_guide"),ItemDocumentWindow.FromItem);
            for (int i=1; i<=4; i++)
            {
                string id="cert"+i;
                StockItem.Define(w,id,"Appraisal certificate",0,"Items/items_misc",id,3,2,
                    b => { b.Add<IDisplayVisitor>(AppraisalCertificate.Instance); b.Add<IAppraisalCertificate>(AppraisalCertificate.Instance); },"document");
                w.SetWindowBuilder(StockItem.Item(id),_ => new ItemServiceWindow(Unity.ShopWindows.AppraisalTypes));
            }
        });
        new StoryVisit("appraisal/promotion","appraisalBoardPromotion","Appraisal Board Member",
            (shop,_) =>
            {
                var flags=shop.Player.Get<StoryFlags>();
                int day=flags.Get<int>("appraisal.promotionDay");
                return flags.Get<bool>(Member) && !flags.Get<bool>("appraisal.declined") && day>0 && day<=shop.Day;
            }, (shop,_,key)=>Promotion(shop,key),recurring:true).Register(plan,CustomerPortraits.Fixed("admin"));
        RegisterInvitation(false);
        RegisterInvitation(true);
        void RegisterInvitation(bool returning)
        {
            var id = returning ? "appraisalBoardIntro2" : "appraisalBoardIntro";
            new StoryVisit("appraisal/guild/"+id,id,"Appraisal Board Member",returning ?
                (shop,_) => shop.Player.Get<StoryFlags>().Get<int>(ReturnDay) is var due && due > 0 && due <= shop.Day : null,
                (shop,_,key) => Invite(shop,returning,key),recurring:true).Register(plan,CustomerPortraits.Fixed("admin"));
        }
        plan.OnRegister(BuiltInFlows.StoryEvents,w => w.Register(StoryEventDefinition.Listen(
            ResourceId.Parse("ps::story/appraisal/skipped_intro"),ShopSession.StoreScene,scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.GeneratingCustomers, day =>
                {
                    if (shop.SkipIntro && day.Day == 5) day.Enqueue(new ShopVisit(OpeningSchedule.Customer("appraisalBoardIntro")));
                });
            },initiallyActive:true)));
    }

    private static DialogueLine Promotion(ShopSession shop,string key)
    {
        var flags=shop.Player.Get<StoryFlags>();
        var visit=shop.CurrentVisit;
        visit.Data["appraisal.offeredRank"] ??= Math.Min(3,AppraisalClient.Rank(shop)+1);
        int rank=(int)visit.Data["appraisal.offeredRank"];
        long price=(long)Math.Round(shop.Player.Properties.Get(ShopPlayerProperties.AppraisalEnrollmentCost)*(shop.Difficulty?.AppraisalFeeMultiplier ?? 1)*(1m+rank*.25m));
        var types=shop.Catalog.Results.Get(BuiltInFlows.AppraisalTypes).Values.Where(t=>t.UnlockRank==rank).ToArray();
        var speaker=StoryVisit.Name("name_appraiser_board_member");
        DialogueText T(string key,params object[] args)=>StoryVisit.Text("dialog_"+key,args);
        void Accept()
        {
            if (AppraisalClient.Rank(shop)>=rank) return;
            shop.Player.AddCredits(-price);
            flags.Set("appraisal.rank",rank); flags.Set("appraisal.progress",0); flags.Set("appraisal.promotionDay",0);
            var certificates=shop.OwnedItems().Where(i=>i.TryGet<IDisplayVisitor>(out var rule) && rule is AppraisalCertificate).ToArray();
            var area=ShopArea.Storage;
            if (certificates.Length>0)
                foreach (var location in new[]{ShopArea.DisplayCase,ShopArea.Counter,ShopArea.FrontCounter,ShopArea.Dossier})
                    if (shop.GetGrid(location).Contains(certificates[0])) { area=location; break; }
            foreach(var old in certificates) old.Destroy();
            shop.Get<ShopAppraisal>().GiveOwnedItem(StockItem.Item("cert"+(rank+1)),area);
            foreach(var type in types)
                if (type.Guide is { } guide && !shop.OwnedItems().Any(i=>i.Definition.Id.Equals(guide)))
                    shop.Get<ShopAppraisal>().GiveOwnedItem(guide,ShopArea.FrontCounter);
        }
        return key switch
        {
            "1"=>new(speaker,T("appraisal_board2_intro_1"),"2"),
            "2"=>new(speaker,T("appraisal_promo_2"),"3"),
            "3"=>new(speaker,T("appraisal_promo_3",shop.Text("Mechanic","mech_appraisal_rank_"+new[]{"junior","appraiser","senior","master"}[rank])),"4"),
            "4"=>new(speaker,T("appraisal_promo_4"),types.Length>0?"items":"fee"),
            "items"=>new(speaker,T("appraisal_promo_items"),"fee"),
            "fee"=>new(speaker,T("appraisal_promo_fee",price),null,null,
                new DialogueChoice(T("chem_feedback_choice_accept",price),"yes",Accept,()=>shop.Player.Credits>=price),
                new DialogueChoice(T("landlord_vending_player_decline"),"later",()=>flags.Set("appraisal.promotionDay",shop.Day+7)),
                new DialogueChoice(T("appraisal_promo_choice_never"),"never",()=>flags.Set("appraisal.declined",true))),
            "yes"=>new("PLAYER",T("chem_feedback_choice_accept",price),"accept"),
            "accept"=>new(speaker,T("appraisal_promo_accept_1"),types.Length>0?"guides":"end"),
            "guides"=>new(speaker,T("appraisal_promo_accept_items"),"end"),
            "end"=>new(speaker,T("appraisal_promo_accept_2")),
            "later"=>new("PLAYER",T("landlord_vending_player_decline"),"retry"),
            "retry"=>new(speaker,T("appraisal_promo_later")),
            "never"=>new("PLAYER",T("appraisal_promo_choice_never"),"decline"),
            "decline"=>new(speaker,T("appraisal_promo_never_1"),"bye"),
            "bye"=>new(speaker,T("appraisal_promo_never_2")),
            _=>throw new ArgumentOutOfRangeException(nameof(key))
        };
    }

    private static DialogueLine Invite(ShopSession shop,bool returning,string key)
    {
        var flags = shop.Player.Get<StoryFlags>();
        long baseFee = (long)shop.Player.Properties.Get(ShopPlayerProperties.AppraisalEnrollmentCost) * (shop.Difficulty?.AppraisalFeeMultiplier ?? 1);
        int propPercent = Math.Max(0, shop.Player.Properties.GetOrDefault(ShopPlayerProperties.AppraisalJoinPricePercent));
        int specialistPercent = Perks.SpecialistRules.GetAppraisalJoinPricePercent(shop);
        int fee = (int)Math.Clamp(baseFee * propPercent / 100L * specialistPercent / 100L, 0, int.MaxValue);
        var name = StoryVisit.Name("name_appraiser_board_member");
        DialogueText Text(string suffix,params object[] args) => StoryVisit.Text("dialog_appraisal_board"+suffix,args);
        if (int.TryParse(key,out int i))
        {
            int length=returning ? 2 : 7;
            return new(name,Text((returning ? "2_intro_" : "_intro_")+i),i<length?(i+1).ToString():"fee");
        }
        return key switch
        {
            "fee" => new(name,Text(returning?"2_fee":"_fee",fee),null,null,
                new DialogueChoice(Text("_choice_decline"),"decline"),
                new DialogueChoice(Text("_choice_later"),"later"),
                new DialogueChoice(Text("_choice_join",fee),"join",allowed:()=>shop.Player.Credits >= fee)),
            "join" => new("PLAYER",Text("_choice_join",fee),"join1"),
            "join1" => new(name,Text("_join_1"),"join2",() =>
            {
                if (flags.Get<bool>(Member)) return;
                shop.Player.AddCredits(-fee);
                flags.Set(Member,true);
                flags.Set(ReturnDay,0);
                ShopStoryContent.GiveMentorPage(shop,"appraisal");
                foreach (var item in new[]{"hand_guide","magnifier","cert1"})
                    shop.Get<ShopAppraisal>().GiveOwnedItem(StockItem.Item(item),ShopArea.FrontCounter);
            }),
            "join2" => new(name,Text("_join_2"),"join3"),
            "join3" => new(name,Text("_join_3"),"join4"),
            "join4" => new(name,Text(returning?"2_join_4":"_join_4")),
            "decline" => new("PLAYER",Text("_choice_decline"),"decline1",()=>flags.Set(ReturnDay,0)),
            "decline1" => new(name,Text("_decline_1"),"decline2"),
            "decline2" => new(name,Text("_decline_2")),
            "later" => new("PLAYER",Text("_choice_later"),"later1"),
            "later1" => new(name,Text("_later_1"),leave:()=>flags.Set(ReturnDay,shop.Day+7)),
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        };
    }

    internal static AppraisalTypeDefinition[] Unlocked(ShopSession shop) =>
        shop.Catalog.Results.Get(BuiltInFlows.AppraisalTypes).Values.Where(t => t.UnlockRank <= AppraisalClient.Rank(shop)).ToArray();

    internal static bool CanBlock(ShopSession shop,AppraisalTypeDefinition type,AppraisalTypeDefinition[] unlocked) =>
        AppraisalClient.Rank(shop) >= 3 || type.UnlockRank < unlocked.Max(t=>t.UnlockRank);

    internal static bool Blocked(ShopSession shop,AppraisalTypeDefinition type,AppraisalTypeDefinition[] unlocked) =>
        CanBlock(shop,type,unlocked) && shop.Player.Get<StoryFlags>().Get<bool>("appraisal.blocked/"+type.Id.FullId);

    internal static bool TrySetAllowed(ShopSession shop,AppraisalTypeDefinition type,bool allowed)
    {
        var unlocked = Unlocked(shop);
        if (!unlocked.Contains(type) || !CanBlock(shop,type,unlocked) || (!allowed && !Blocked(shop,type,unlocked) && Pool(shop).Length <= 1))
            return false;
        shop.Player.Get<StoryFlags>().Set("appraisal.blocked/"+type.Id.FullId,!allowed);
        return true;
    }

    internal static AppraisalTypeDefinition[] Pool(ShopSession shop)
    {
        var unlocked=Unlocked(shop);
        var allowed=unlocked.Where(t=>!Blocked(shop,t,unlocked)).ToArray();
        return allowed.Length==0 ? unlocked : allowed;
    }
}
