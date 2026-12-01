using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

internal sealed class FoodStamp : ItemAppraisal, ICommissaryStamp, IItemUnitValue, IEditableItemLabel, IInspectionLayers, IItemStateComponent, IItemInfoProvider
{
    private static readonly IReadOnlyList<ItemAppraisalOption> issues = ItemAppraisalOption.Issues("lettering","logo","seal","value","chip");
    private static readonly IReadOnlyList<ItemLabelChoice> labels = Array.AsReadOnly(new ItemLabelChoice[] {
        new("counterfeit",new DialogueText("Mechanic","mech_condition_counterfeit"),-90),
        new("genuine",new DialogueText("Mechanic","mech_condition_genuine"),0) });
    private readonly TextRef credit;
    private readonly TextRef redeemHint;
    internal FoodStamp(TextRef credit,TextRef redeemHint) { this.credit = credit; this.redeemHint=redeemHint; }
    public void WriteInfo(IGameItem item,ItemInfoView view,IItemInfoWriter writer) =>
        writer.Add(new ItemInfoEntry(redeemHint.Value,null,Presentation.ItemHintStyle.Action));
    public int FaceValue { get; private set; } = 40;
    private int logo, chip, lettering, seal = -1;
    private bool changedAmount, advertised = true, exposed;
    public long UnitValue => advertised ? 3L * FaceValue / 4 : 8;
    public override IReadOnlyList<ItemAppraisalOption> InspectionItems => issues;
    public override string ClaimedState => advertised ? "genuine" : "counterfeit";
    public override string ActualState => logo == 0 && chip == 0 && lettering == 0 && !changedAmount &&
        seal == (FaceValue >= 160 ? 0 : -1) ? "genuine" : "counterfeit";
    protected override string CorrectChallengeLine => "ins_stamp_confront_correct";
    protected override bool ResolveOnLastLine => true;
    protected override string DiscountLine => "ins_stamp_confront_lower_price";
    public ResourceId LabelId { get; } = new("ps","label","stamp_authenticity");
    public DialogueText Title { get; } = new("Mechanic","item_feature_category_stamp");
    public IReadOnlyList<ItemLabelChoice> Choices => labels;
    public string SelectedId => ClaimedState;
    public bool TrySelect(string id)
    {
        if (id is not ("genuine" or "counterfeit")) return false;
        advertised = id == "genuine"; MarkDataChanged(); return true;
    }
    public void Issue(int amount, bool genuine)
    {
        if (amount <= 0 || amount > int.MaxValue - 10) throw new ArgumentOutOfRangeException(nameof(amount));
        FaceValue = amount;
        seal = amount >= 160 ? 0 : -1; logo = chip = lettering = 0;
        changedAmount = exposed = Confronted = false; advertised = true;
        var rng = GameplayRandom.Current;
        bool Roll(int pct) => rng.Next(100) < pct;
        int Wrong(int n) { int draw = rng.Next(n); return draw == 0 ? -1 : draw; }
        while (!genuine && ActualState == "genuine")
        {
            if (Roll(20)) logo = Wrong(6);
            if (Roll(20)) chip = Wrong(4);
            if (Roll(20)) lettering = Wrong(9);
            if (Roll(12)) { changedAmount = true; FaceValue = amount + 10; }
            seal = FaceValue >= 160 ? 0 : -1;
            if (Roll(10)) seal = ~seal;
        }
        MarkDataChanged();
    }
    public override bool HasProblem(ItemAppraisalOption o) => o?.Id switch
    {
        "lettering" => lettering != 0, "logo" => logo != 0, "seal" => seal != (FaceValue >= 160 ? 0 : -1),
        "value" => changedAmount, "chip" => chip != 0, _ => false
    };
    protected override void Reveal() { exposed = true; TrySelect(ActualState); }
    public DialogueText ActionName => PlayerConsumable.UseLabel;
    public bool CanUse(Player player) => (player.HeldItems.Contains(Owner) || player.TryGet<PlayerOuting>(out var outing) && outing.Destination?.Equals(OutingEvents.Commissary) == true && outing.IsOnGround(Owner)) && (!exposed || ActualState == "genuine");
    public bool TryUse(Player player)
    {
        if (!CanUse(player)) return false;
        if (ActualState != "genuine") { Reveal(); return true; }
        int balance = player.Properties.Get(CommissaryStock.Credit);
        if (balance > int.MaxValue - FaceValue) return false;
        int value = FaceValue; Owner.Destroy();
        player.Properties.Set(CommissaryStock.Credit, balance + value);
        return true;
    }
    public void Compose(IInspectionLayerWriter layers)
    {
        void Part(int order, string part, int variant)
        {
            if (variant >= 0) layers.Add(order,new ResourceId("ps","inspection_layer","stamp/" + part + "/" + variant));
        }
        layers.Add(0, new ResourceId("ps","inspection_layer","stamp/paper"));
        layers.Add(1, new ResourceId("ps","inspection_layer","stamp/image"));
        Part(10,"lettering",lettering); Part(20,"logo",logo); Part(30,"seal",seal); Part(40,"chip",chip);
        layers.Add(50, new ResourceId("ps","inspection_layer","stamp/amount"),credit.Format(FaceValue));
    }
    public string StateKey => "ps::component/food_stamp";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["amount"]=FaceValue,["logo"]=logo,["chip"]=chip,["lettering"]=lettering,["seal"]=seal,
        ["changedAmount"]=changedAmount,["claim"]=advertised,["confronted"]=Confronted,["exposed"]=exposed };
    public void ReadData(JObject d, int version)
    {
        if (version != 1 || (int)d["amount"] <= 0) throw new ArgumentException("Invalid food stamp.");
        FaceValue=(int)d["amount"]; logo=(int)d["logo"]; chip=(int)d["chip"]; lettering=(int)d["lettering"]; seal=(int)d["seal"];
        changedAmount=(bool)d["changedAmount"]; advertised=(bool)d["claim"]; Confronted=(bool)d["confronted"]; exposed=(bool)d["exposed"];
        MarkDataChanged();
    }
}

internal static class InspectionSupplies
{
    internal static void OfferStamp(ShopSession shop)
    {
        var rng = GameplayRandom.Current;
        shop.OfferCounterItem(StockItem.Item("food_stamp"), item =>
        {
            bool real = rng.Next(100) < 75;
            int amount = 40;
            if (rng.Next(100) < 33) amount = 80;
            if (rng.Next(100) < 25) amount = 120;
            if (rng.Next(100) < 20) amount = 160;
            if (rng.Next(100) < 15) amount = 200;
            item.Get<ICommissaryStamp>().Issue(amount, real);
        });
    }

    internal const string InjectorsIntroduced = "injectors.introduced";
    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            var texts = w.Texts.ForSource(w.Source);
            var mechanic = new ResourceId("ps","localization","Mechanic");
            var credit = texts.Bind(mechanic,"ins_stamp_credits","{0} credits");
            var name = texts.Bind(mechanic,"ins_stamp_name","Food stamp ({0})");
            var fake = texts.Bind(mechanic,"mech_suffix_counterfeit","(Counterfeit)");
            var redeemHint=texts.Bind(StockItem.Item("food_stamp"),"redeem_hint","Redeem at the commissary.");
            var def = StockItem.Define(w,"food_stamp","Food stamp",30,"Items/items_misc","food_stamp",2,2,b =>
            {
                var stamp = new FoodStamp(credit,redeemHint);
                b.Add<ICommissaryStamp>(stamp); b.Add<IItemAppraisal>(stamp); b.Add<IEditableItemLabel>(stamp);
                b.Add<IPlayerItemUse>(stamp); b.Add<IItemUnitValue>(stamp); b.Add<IInspectionLayers>(stamp);
            });
            var baseName = texts.Bind(def.Id,"name",def.DefaultName);
            def.NameSource = i => i.Get<IItemAppraisal>().ClaimedState == "genuine" ?
                name.Format(i.Get<ICommissaryStamp>().FaceValue) : baseName.Value + " " + fake.Value;
            void Paper(string id, string sprite, int size)
            {
                var doc = new ReadableDocument(StockItem.Document(id));
                StockItem.Define(w,id,id.Replace('_',' '),50,"Items/items_misc",sprite,size,size,
                    b => b.Add<ReadableDocument>(doc),"document","protected_property","dossier_item");
                w.SetWindowBuilder(StockItem.Item(id),ItemDocumentWindow.FromItem);
            }
            Paper("stamp_guide","guide3",2); Paper("injector_guide","guide5",2); Paper("logo_checker","republic_logo_checker",1);
        });
        new StoryVisit("supplier/stamp", "scavStamp", "Scavenger", null, StoryVisit.Lines("name_scav","dialog_stamp_seller_",1),
            onEnd:(shop,_) =>
            {
                var rng = GameplayRandom.Current;
                Offer();
                if (rng.Next(100)<50) Offer();
                if (shop.Day>=20 && rng.Next(100)<50) Offer();
                if (shop.Day>=50 && rng.Next(100)<50) Offer();
                void Offer() => OfferStamp(shop);
            }, trade:new CustomerTrade(), dismissable:true, recurring:true).Register(plan,CustomerPortraits.Scavenger);
        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(
            ResourceId.Parse("ps::story/inspection/guides"),ShopSession.StoreScene,scope =>
            {
                var shop=scope.Scene<ShopSession>();
                if (shop.SkipIntro) return;
                scope.On(shop.ShutterOpened, opened =>
                {
                    var flags=shop.Player.Get<StoryFlags>();
                    if (opened.Day == 11 && !flags.Get<bool>(ShopStoryContent.StampsIntroduced) && shop.Player.Properties.Get(ShopPlayerProperties.CommissaryAccess))
                    {
                        ShopStoryContent.GiveMentorPage(shop,"stamp"); ShopStoryContent.GiveMentorPage(shop,"commissary");
                        shop.RestoreItem(shop.ItemFactory.Create(StockItem.Item("stamp_guide")), ShopArea.FrontCounter);
                        shop.RestoreItem(shop.ItemFactory.Create(StockItem.Item("logo_checker")), ShopArea.Storage);
                        flags.Set(ShopStoryContent.StampsIntroduced,true);
                    }
                    if (opened.Day == 25 && !flags.Get<bool>(InjectorsIntroduced))
                    {
                        shop.RestoreItem(shop.ItemFactory.Create(StockItem.Item("injector_guide")),ShopArea.FrontCounter);
                        flags.Set(InjectorsIntroduced,true);
                    }
                });
            }, initiallyActive:true)));
    }
}
