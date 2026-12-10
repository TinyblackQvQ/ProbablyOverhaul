using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

/// <summary>A cartridge family shared by equipment and ammunition definitions.</summary>
public interface ICartridgeFamily : ISharableComponent { ResourceId Family { get; } }

internal static partial class EquipmentOrderContent
{
    internal static readonly ResourceId Light = new("ps", "cartridge_family", "light_pistol"), Heavy = new("ps", "cartridge_family", "heavy_pistol");
    private static readonly ResourceId weapon = StockItem.Category("weapon"), firearm = StockItem.Category("firearm");
    private static readonly ResourceId scenario = new("ps", "scenario", "gunsmith");
    private static readonly ResourceId[] buyers = Array.ConvertAll(new[] { "ll_gun_buyer", "merc_gun_buyer", "ul_gun_buyer" },
        key => new ResourceId("ps", "customer", key));
    private sealed class CartridgeFamily : ICartridgeFamily
    {
        public ResourceId Family { get; }
        internal CartridgeFamily(ResourceId id) => Family = id;
    }
    private sealed class Display : IDisplayVisitor, ISharableComponent
    {
        private readonly int tier;
        public ResourceId Customer => buyers[tier];
        internal Display(int tier) => this.tier = tier;
        public int Chance(ShopSession shop)
        {
            int basis = tier == 0 ? 50 : tier == 1 ? 40 : 35;
            int missed = Math.Min(6, shop.MissedDisplayVisits(Customer));
            var calendar = shop.GetMarket();
            long market = calendar == null ? 0 : (long)calendar.CategoryPricePercent(weapon) + calendar.CategoryPricePercent(firearm);
            return (int)Math.Clamp(decimal.Round(Math.Min(100, basis * (2 + missed) / 2) * Math.Max(0, 100m + market) / 100), 0, 100);
        }
    }

    internal enum Metric { Firepower, Style, Reliability, Recoil, Ergonomics, Accuracy, Size, Suppressed }
    internal readonly struct Requirement
    {
        internal Metric Metric { get; }
        internal int Threshold { get; }
        internal int Bonus { get; }
        internal Requirement(Metric metric, int threshold, int bonus = 0) { Metric = metric; Threshold = threshold; Bonus = bonus; }
        internal static int Value(IGameItem item, IEquipmentRatings ratings, Metric metric) => metric switch
        {
            Metric.Size => item.Shape.Grid.OccupiedCount,
            Metric.Suppressed => (int)ratings.Suppression,
            _ => ratings.Rating((EquipmentRating)metric)
        };
        internal bool Met(IGameItem item, IEquipmentRatings ratings) => Value(item, ratings, Metric) > Threshold;
    }
    internal sealed class Spec
    {
        internal readonly ResourceId Id;
        internal readonly TextRef Request;
        internal readonly Requirement[] Rules;
        internal int Reward { get; }
        internal readonly ResourceId? Cartridge;
        internal Spec(ResourceId id, TextRef request, int reward, ResourceId? cartridge, Requirement[] rules)
        { Id = id; Request = request; Reward = reward; Cartridge = cartridge; Rules = rules; }
    }
    internal static void Register(RegistrationPlan plan)
    {
        GunOrderItemReward.RegisterVanillaDefaults(plan);
        plan.OnPostRegister(BuiltInFlows.Items, w =>
        {
            void Mark(ResourceId family, params string[] items)
            {
                var capability = new CartridgeFamily(family);
                foreach (string id in items) w.Items.Get(StockItem.Item(id)).Extend(b => b.Add<ICartridgeFamily>(capability));
            }
            Mark(Light, "printed_gun", "handmade_pistol", "stinger_smg", "small_pistol_ammo", "small_pistol_ammo_p", "small_pistol_ammo_nl");
            Mark(Heavy, "heavy_handmade_pistol", "glock_receiver", "smg", "decker_smg", "heavy_pistol_ammo", "heavy_pistol_ammo_p", "heavy_pistol_ammo_nl");
            Mark(new ResourceId("ps","cartridge_family","revolver"), "revolver");
            Mark(new ResourceId("ps","cartridge_family","shotgun"), "shotgun", "double_barrel_shotgun", "shotgun_ammo", "shotgun_ammo_p", "shotgun_ammo_nl");
            Mark(new ResourceId("ps","cartridge_family","launcher"), "grenade_ammo", "grenade_ammo_p", "grenade_ammo_nl", "grenade_ammo_s");
            for (int tier = 0; tier < 3; tier++)
            {
                var sign = new Display(tier);
                w.Items.Get(StockItem.Item("permit_gun_" + (tier + 1))).Extend(b => b.Add<IDisplayVisitor>(sign));
            }
        });
        plan.OnRegister(BuiltInFlows.Customers, w =>
        {
            var words = new OrderText(w);
            var definitions = Definitions(w);
            string[][] models = { new[] { "handmade_pistol", "printed_gun" }, new[] { "heavy_handmade_pistol", "glock_receiver", "revolver", "double_barrel_shotgun", "stinger_smg" }, new[] { "smg", "shotgun", "decker_smg" } };
            for (int i = 0; i < buyers.Length; i++)
            {
                int tier = i + 1;
                var id = buyers[i];
                var specs = definitions[i];
                var choices = Array.ConvertAll(models[i], key => w.Items.Get(StockItem.Item(key)));
                var name = w.Texts.Bind(id, "name");
                var customer = CustomerDefinition.Invited(id, "Workshop customer", _ => { },
                    depart: shop => shop.CurrentVisit.Get<IEquipmentOrder>().Cancel());
                customer.LocalizedName = name;
                customer.Trade = new CustomerTrade((visit, item) => visit.Get<IEquipmentOrder>().Bid(item),
                    acceptsRetailMarkup: true, refuseContrabandChance: _ => 0,
                    agreedPayment: (visit, item) => visit.Get<IEquipmentOrder>().Payment(item))
                {
                    AllowsBargaining = false,
                    AllowsBargainingFor = visit => visit.TryGet<IEquipmentOrder>(out var order) && !order.Pending && !order.IsRewardPickOpen
                };
                CustomerReception.Configure(customer);
                customer.Extend(i == 0 ? CustomerPortraits.Scavenger : i == 1 ? CustomerPortraits.Mercenary : CustomerPortraits.Upper);
                customer.Extend((shop, visit) =>
                {
                    var order = new EquipmentCommission(shop, visit, tier, specs, choices, name, words);
                    visit.Set<IServiceSaleMaterials>(order);
                    visit.Set<IEquipmentOrder>(order); visit.Set<ICounterCommission>(order); visit.Set<ICounterDismissal>(order); visit.Set<ITradeConversation>(order);
                    visit.Set<IConversation>(order.Greeting());
                });
                w.Register(customer);
            }
        });
        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(
            new ResourceId("ps", "story", "equipment_orders"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.GeneratingCustomers, day =>
                {
                    if (shop.SkipIntro && scenario.Equals(shop.StartingScenarioId) && day.Day is 1 or 4 && !day.Contains(buyers[0]))
                        day.TryEnqueue(new ShopVisit(buyers[0]));
                });
                scope.On(shop.TradeCompleted, sale =>
                {
                    if (sale.Direction == TradeDirection.PlayerSells && sale.Visit.TryGet<IEquipmentOrder>(out var order))
                        order.Delivered(sale.Item);
                });
            }, initiallyActive: true)));
    }

    internal sealed class OrderText
    {
        internal readonly TextRef[] Stats, Greetings;
        internal readonly TextRef Best, BestGoods, Service, LightName, HeavyName, Caliber, Accept, Fee, FollowAmmo, FollowLauncherAmmo, FollowMelee, FollowMunition, More, Stay, Munition,
            Mandatory, Bonus, MarketPrice, Premium, Parts, Market, ItemRewardOffer, ItemRewardPick, FactionOffer1, FactionOffer2;
        internal OrderText(DefinitionWriter<CustomerDefinition> w)
        {
            var id = new ResourceId("ps", "interface", "equipment_order");
            TextRef Field(string field, string english) => w.Texts.ForSource(id.Source).Bind(id, field, english);
            Munition = w.Texts.Bind(StockItem.Category("munition"), "name");
            Stats = Array.ConvertAll((Metric[])Enum.GetValues(typeof(Metric)), m => Field(m.ToString().ToLowerInvariant(), m.ToString()));
            Greetings = new TextRef[5];
            for (int i = 0; i < Greetings.Length; i++) Greetings[i] = Field("greeting_" + (i + 1), "I have a custom order.");
            Best = Field("best", "Bring me your best {0}.");
            BestGoods = Field("best_goods", "Give me your best {0}.");
            Service = Field("service", "Can you work on my {0}?");
            LightName = Field("light", ".22 SR"); HeavyName = Field("heavy", "10mm");
            Caliber = Field("caliber", "Caliber"); Accept = Field("accept", "Deliver order"); Fee = Field("fee", "Payment");
            Mandatory = Field("mandatory", "Base requirements"); Bonus = Field("bonus", "Bonus requirements");
            MarketPrice = Field("market_price", "Market price"); Premium = Field("premium", "Best of its kind, +{0}%");
            Parts = Field("parts", "Your parts on the gun"); Market = Field("market", "Market");
            FollowAmmo = Field("follow_ammo", "Got {0} ammo for it?");
            FollowLauncherAmmo = Field("follow_launcher_ammo", "I need {0} ammo for the launcher too.");
            FollowMelee = Field("follow_melee", "I also want a backup for close quarters.");
            FollowMunition = Field("follow_munition", "Got any {0} or explosives?");
            More = Field("budget", "I can spend {0} more."); Stay = Field("stay", "Hold on. Got a melee weapon? I can spend {0}.");
            ItemRewardOffer = Field("item_reward_offer", "How about I pay for the gun with goods?");
            ItemRewardPick = Field("item_reward_pick", "That is the one. Take what you want from my goods, up to {0} Credits' worth.");
            FactionOffer1 = Field("faction_offer_1", "If you take {0}% off the price.");
            FactionOffer2 = Field("faction_offer_2", "I will make sure {0} hears how well you treated one of theirs.");
        }
    }
}
