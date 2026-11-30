using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

internal static class ExchangeGoods
{
    private delegate void Pay(Rewards rewards, IReadOnlyList<IGameItem> payments);
    private sealed class Rewards
    {
        internal readonly ShopSession Shop;
        private readonly ICollection<IGameItem> output;
        private readonly IItemRegistry catalog;
        internal Rewards(ShopSession shop, IItemRegistry catalog, ICollection<IGameItem> output) { Shop = shop; this.catalog = catalog; this.output = output; }
        internal void Give(string id, int count = 1, Action<IGameItem> init = null)
        {
            for (int i = 0; i < count; i++) output.Add(Shop.ItemFactory.Create(catalog.Get(StockItem.Item(id)), init));
        }
        internal void Credit(int value) => Give("energy_credit", init: item => item.Get<IItemPower>().TrySupply(100 - value));
        internal void Crate(string type) => output.Add(Shop.Catalog.LootTables[new ResourceId("ps","loot_table","loot_crate_" + type)].Roll(CrateLoot.Context(Shop)));
        internal void Injector(InjectorCondition condition, int count = 1) => Give("large_purple_injector", count, item => item.Get<IImmunivax>().SetCondition(condition));
    }
    private static bool Roll(int percent) => GameplayRandom.Current.Next(100) < percent;
    private static double Purity(IGameItem item) => item.TryGet<IFinishedChemical>(out var product) && product.Composition.Volume > 0
        ? 100d * product.Composition.GetAmount(product.ActiveIngredient) / product.Composition.Volume : 0;

    private static long PoisonCredit(ShopSession shop, IGameItem item)
    {
        decimal rate = 100m + (shop.Market?.PricePercent(item) ?? 0) + TradeRestrictions.MarketPercent(item, shop.Player, false);
        return (long)Math.Clamp(decimal.Round(TradeValue.Of(item) * rate / 100m), 0, 100);
    }

    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(UndergroundExchangeOffer.Definitions, w =>
        {
            var text = w.Texts.ForSource(w.Source);
            var catalog = w.Items;
            var chinese = new Dictionary<string,string>();
            Predicate<IGameItem> Item(string name)
            {
                var id = StockItem.Item(name); return it => it.Definition.Id.Equals(id);
            }
            Predicate<IGameItem> Category(string name)
            {
                var type = w.Categories.Get(StockItem.Category(name)); return it => it.Categories.Contains(type);
            }
            void Add(string name, int priority, bool weekly, string english, string zh, Pay pay, Predicate<IGameItem> condition, int count = 1,
                Predicate<IGameItem> extra = null, int extraCount = 0, double rep = 0)
            {
                var id = new ResourceId("ps", "exchange_offer", name);
                var description = text.Bind(id,"description",english);
                chinese[description.LocalKey] = zh;
                var inputs = Enumerable.Repeat(condition,count).Concat(Enumerable.Repeat(extra,extraCount));
                w.Register(new UndergroundExchangeOffer(id,priority,weekly,description,inputs,(shop,items,rewards) => pay(new Rewards(shop,catalog,rewards),items),rep));
            }
            Add("filters",1,false,"3 water filters → 1 fresh filter","3 个滤水器 → 1 个全新滤水器",(r,_) => r.Give("water_filter",init: it => it.Get<IWaterFilterWear>().SetRemaining(400)),Item("water_filter"),3);
            Add("modules",1,false,"2 modules → 1 different module","2 个模块 → 1 个其他模块",Modules,Category("module"),2);
            Add("dream_dust",2,false,"2 packs of dream dust → assorted goods, depending on purity","2 包梦尘 → 随纯度而定的杂货",DreamDust,Item("dream_dust"),2);
            Add("command_card",1,false,"1 command keycard → 2 departmental keycards","1 张指挥门禁卡 → 2 张部门门禁卡",(r,_) =>
            {
                string[] cards = { "sec_keycard","eng_keycard","med_keycard" };
                for (int i=0;i<2;i++) r.Give(cards[GameplayRandom.Current.Next(cards.Length)]);
            },Item("cmd_keycard"));
            Add("poison",1,false,"2 poisons → charged energy credit","2 份毒药 → 充能的能量币",(r,items) =>
                r.Credit((int)Math.Min(100,items.Sum(x => x.TryGet<IFinishedChemical>(out _) ? (int)Purity(x) / 2L : PoisonCredit(r.Shop,x)))),Category("poison"),2);
            Add("ammunition",1,false,"2 ammunition items → food and drinks","2 份弹药 → 食品和饮料",(r,items) =>
            {
                int n = 2 + items.Sum(it => it.TryGet<IContraband>(out var rule) ? rule.Level : 0);
                for (int i=0;i<n;i++) r.Give(Roll(20)?"cat_bar":Roll(20)?"processed_meat":Roll(20)?"soda_red":Roll(20)?"processed_milk":"galaxy_blend");
            },Category("ammunition"),2);
            Add("smuggler",10,false,"Smuggler bay + 8 pink injectors → modified smuggler bay","走私舱 + 8 支粉色注射剂 → 改装走私舱",
                (r,_)=>r.Give("smuggler_bay_mod"), Item("smuggler_bay"),1,Item("pink_injector"),8);
            Add("medical_supplies",4,true,"4 packs of dream dust → medical supplies scaled by purity","4 包梦尘 → 随纯度而定的医疗物资",MedicalPayout,Item("dream_dust"),4);
            Add("security",2,true,"3 security keycards → security crate","3 张安保门禁卡 → 安保货箱",(r,_)=>r.Crate("security"),Item("sec_keycard"),3);
            Add("medical",8,true,"4 medical keycards → medical crate","4 张医疗门禁卡 → 医疗货箱",(r,_)=>r.Crate("medical"),Item("med_keycard"),4);
            Add("engineering",2,true,"4 engineering keycards → engineering crate","4 张工程门禁卡 → 工程货箱",(r,_)=>r.Crate("engineering"),Item("eng_keycard"),4);
            Add("seeds",2,true,"5 seeds → fully charged energy credit","5 粒种子 → 满电的能量币",(r,_)=>r.Credit(100),Category("seed"),5);
            Add("market_favor",2,true,"1 scavenger token → black-market reputation","1 个拾荒者代币 → 黑市声望",(r,_)=>{},Item("scav_token"),rep:25);
            Add("immunivax",1,true,"2 pink injectors → genuine Immunivax","2 支粉色注射剂 → 正品免疫疫苗",(r,_)=>r.Injector(InjectorCondition.Genuine),Item("pink_injector"),2);
            text.Register("zh", chinese);
        });
    }

    private static readonly (string Id, int Weight)[] modules =
    {
        ("system_module_performance",100),("system_module_efficiancy",100),("system_module_quality",100),
        ("system_module_overclock",33),("system_module_eco",33),("system_module_fineness",33)
    };
    private static void Modules(Rewards rewards, IReadOnlyList<IGameItem> payments)
    {
        if (Roll(1)) { rewards.Give("system_capped_neural_core"); return; }
        var options = modules.Where(m => !payments.Any(it => it.Definition.Id.Equals(StockItem.Item(m.Id)))).ToArray();
        int roll = GameplayRandom.Current.Next(options.Sum(m=>m.Weight));
        foreach (var option in options)
        {
            roll -= option.Weight;
            if (roll < 0) { rewards.Give(option.Id); return; }
        }
    }
    private static void DreamDust(Rewards r, IReadOnlyList<IGameItem> items)
    {
        int purity = items.Sum(x => (int)Purity(x));
        if (purity < 60) return;
        bool high = purity >= 120;
        if (Roll(15)) r.Give("water_filter",init: it=>it.Get<IWaterFilterWear>().SetRemaining(400));
        else if (Roll(15)) r.Give("small_raw_meat");
        else if (Roll(15)) r.Give("metal_ingot",init: it=>it.Get<IMetalMaterial>().Purity=MetalPurity.Fair);
        else if (Roll(1) && high) r.Give("energy_credit_breeder");
        else if (Roll(1) && high) r.Give("scav_token");
        else if (Roll(8)) r.Give("common_electronic",high?2:1);
        else if (Roll(5)) { if (high) r.Give("kitchen_cleaver"); r.Give("kitchen_knife"); }
        else if (Roll(8)) r.Give("common_medical",high?2:1);
        else if (Roll(2)) { r.Give("birth_control_pill",2); if (high) r.Give("pack_condom"); }
        else if (r.Shop.Player.Properties.Get(ShopPlayerProperties.CommissaryAccess) && Roll(10)) r.Give("food_stamp",init: it=>it.Get<ICommissaryStamp>().Issue(80,true));
        else if (Roll(4) && high) r.Credit(100);
        else if (Roll(10)) r.Give("blood_bag",high?2:1);
        else r.Give("processed_meat",high?3:1);
    }
    private static void MedicalPayout(Rewards r, IReadOnlyList<IGameItem> items)
    {
        var bundles = items.Average(Purity) switch
        {
            < 30 => lowest, < 45 => low, < 60 => medium, < 80 => good, < 90 => high, < 99 => best, _ => pure
        };
        int pick = GameplayRandom.Current.Next(100);
        foreach (var bundle in bundles)
        {
            pick -= bundle.Weight;
            if (pick >= 0) continue;
            foreach (var item in bundle.Items)
                if (item.Id == "genuine") r.Injector(InjectorCondition.Genuine,item.Count);
                else if (item.Id == "expired") r.Injector(InjectorCondition.Expired,item.Count);
                else r.Give(item.Id,item.Count);
            return;
        }
    }
    private sealed class Bundle
    {
        internal readonly int Weight;
        internal readonly (string Id,int Count)[] Items;
        internal Bundle(int weight, params (string,int)[] items) { Weight=weight; Items=items; }
    }
    private static readonly Bundle[] lowest = {new(100,("bandage_item",2))};
    private static readonly Bundle[] low = {new(40,("bandage_item",1),("hemostatic_bandage_item",1),("topical_bandage_item",1)),new(35,("common_medical",1)),new(25,("pink_injector",1))};
    private static readonly Bundle[] medium = {new(35,("pink_injector",2)),new(25,("common_medical",2)),new(20,("expired",1)),new(15,("blood_bag",3)),new(5,("genuine",1))};
    private static readonly Bundle[] good = {new(44,("pink_injector",3)),new(14,("common_medical",5)),new(12,("expired",1),("blood_bag",2)),new(11,("blood_bag",5)),new(7,("genuine",1)),new(6,("black_injector",1)),new(6,("blue_blood_bag",1))};
    private static readonly Bundle[] high = {new(30,("genuine",1),("pink_injector",3)),new(20,("common_medical",5),("salve",1)),new(20,("blue_blood_bag",1),("blood_bag",1)),new(15,("surgery_tool",1),("blood_bag",2)),new(15,("black_injector",1))};
    private static readonly Bundle[] best = {new(30,("black_injector",1)),new(25,("genuine",2),("salve",1)),new(20,("blue_blood_bag",1),("pink_injector",2)),new(15,("surgery_tool",1),("genuine",1)),new(10,("black_injector",1),("blue_blood_bag",1))};
    private static readonly Bundle[] pure = {new(40,("black_injector",1),("genuine",1)),new(30,("blue_blood_bag",2)),new(20,("genuine",3)),new(10,("black_injector",2))};
}
