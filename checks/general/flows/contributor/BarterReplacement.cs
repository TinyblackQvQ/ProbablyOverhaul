using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace Orchard;

public sealed class BarterReplacement : ContentMod
{
    public static readonly ResourceId Visitor = ResourceId.Parse("ps::customer/normalFoodBarter");
    public static readonly ResourceId Marker = ResourceId.Parse("ps::item/wire");

    private readonly bool replaceGoods;
    public BarterReplacement(bool replaceGoods = false) : base("orchard_barter", "ps") => this.replaceGoods = replaceGoods;

    public int CollectCalls { get; private set; }
    public int StockDraws { get; private set; }

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, writer => writer.Register(IndependentBox.Definition(IndependentBox.DefinitionId)));
        plan.OnPostRegister(BuiltInFlows.MachineSectionTypes, writer =>
            writer.Register(new MachineSectionType(MachineSectionTypes.OutputId, isOutput: false, isService: true)));
        plan.OnPostRegister(BuiltInFlows.BarterStock, writer =>
        {
            writer.Get(ResourceId.Parse("ps::barter_stock/normalFoodBarter/tickets")).ChancePercent = 0;
            writer.Register(new BarterStockOption(ResourceId.Parse("orchard_barter::barter_stock/test_stock"),
                Visitor, 999, 100, new[] { Marker }, drawState: _ => new Newtonsoft.Json.Linq.JObject { ["draw"] = ++StockDraws },
                configureItem: (item, state) => item.CustomName = "external roll " + state.Value<int>("draw")));
        });
        plan.OnPostRegister(BuiltInFlows.Customers, writer =>
        {
            writer.Edit(writer.Shop.CollectBarterReward).Replace(_ => { CollectCalls++; return true; });
            if (replaceGoods)
                writer.RegisterVisitState<ICounterBarterGoods>(OrchardBarterGoods.Id, _ => new OrchardBarterGoods());
            writer.OnPreparedVisit(assembly =>
            {
                var visit = assembly.Visit;
                if (!visit.Customer.Equals(Visitor)) return;
                if (!replaceGoods) visit.Set<ICounterBarter>(new Offer(assembly.Shop, visit));
                else if (!visit.TryGet<ICounterBarterGoods>(out var goods) || goods is not OrchardBarterGoods)
                    visit.Set<ICounterBarterGoods>(new OrchardBarterGoods());
            });
        });
    }

    public sealed class Offer : ICounterBarterOffer
    {
        private readonly ShopSession shop;
        private readonly ICounterBarterGoods goods;
        public Offer(ShopSession shop, ShopVisit visit)
        {
            this.shop = shop;
            goods = CounterBarterGoods.For(shop, visit);
        }

        public IGameItem Reward { get; private set; }
        public bool Introduced => Reward != null;
        public bool Pending => Introduced && !goods.Completed && goods.Items.Count != 0;
        public bool IsFreeReward => true;
        public string Prompt => "A wire";
        public int OfferIndex => 0;
        public int OfferCount => 1;
        public bool CanAccept => Pending;
        public int Version { get; private set; }
        public bool AcceptsPayment(IGameItem item) => false;
        public bool TryCycleOffer(int offset) => false;

        public bool InstantiateOffer()
        {
            if (Introduced) return Pending;
            var item = shop.ItemFactory.Create(Marker);
            if (!goods.TryShow(new[] { item }))
            {
                item.Destroy();
                return false;
            }
            Reward = item;
            Version++;
            return true;
        }

        public bool TryAccept() => CanAccept && shop.Get<ShopCounterTrade>().TryAcceptCounterBarter();
        public void Cancel() => goods.Withdraw();
    }
}
