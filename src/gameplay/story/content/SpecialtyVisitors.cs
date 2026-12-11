using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using System.Globalization;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Story.Content;

internal static class SpecialtyVisitors
{
    private static readonly ResourceId ShivId = StockItem.Item("glass_shard_shiv");

    internal static void Register(RegistrationPlan plan)
    {
        ItemCategoryDefinition food = null, brevage = null, treat = null, alcohol = null,
            accessCard = null, supplyCrate = null, poison = null, chemicalSupplies = null;
        CustomerInterests foodieInterests = null, caseInterests = null,
            nellisTreatFood = null, nellisTreatAlcohol = null, poisonInterests = null;

        plan.OnRegister(BuiltInFlows.Customers, (_, results) =>
        {
            var cat = results.Get(BuiltInFlows.Categories);
            ItemCategoryDefinition Cat(string id) => cat.Get(StockItem.Category(id));
            food = Cat("food"); brevage = Cat("brevage"); treat = Cat("treat"); alcohol = Cat("alcohol");
            accessCard = Cat("access_card"); supplyCrate = Cat("supply_crate");
            poison = Cat("poison"); chemicalSupplies = Cat("chemical_supplies");

            foodieInterests = new CustomerInterests(new[] { food, brevage });
            caseInterests = new CustomerInterests(new[] { accessCard, supplyCrate });
            nellisTreatFood = new CustomerInterests(new[] { treat, food });
            nellisTreatAlcohol = new CustomerInterests(new[] { treat, alcohol });
            poisonInterests = new CustomerInterests(new[] { poison, chemicalSupplies });
        });

        RegisterFoodie(plan, () => foodieInterests);
        RegisterCaseEnjoyer(plan, () => accessCard, () => supplyCrate, () => caseInterests);
        RegisterNellis(plan, () => nellisTreatFood, () => nellisTreatAlcohol);
        RegisterScalper(plan);
        RegisterPoisonBuyer(plan, () => poisonInterests);
    }

    private static void RegisterFoodie(RegistrationPlan plan, Func<CustomerInterests> getInterests)
    {
        new StoryVisit("customer/foodie_tourist", "foodieTourist", "Foodie Tourist", null,
            StoryVisit.Lines("name_foodie_tourist", "dialog_foodie_", 4, (line, shop, _) =>
            {
                if (line == 4) shop.Player.Get<StoryFlags>().Set("foodie.returnDay", shop.Day + 2);
            }),
            assemble: visit => visit.Set<IArrestConversation>(FoodieArrestConversation.Instance))
            .Register(plan, CustomerPortraits.Fixed("waffle_enjoyer"));

        CustomerTrade returningTrade = new((_, item) => getInterests().Accepts(item) ? TradeValue.Of(item) : (long?)null,
            _ => 750, requireVariety: true, acceptsRetailMarkup: true);

        new StoryVisit("customer/foodie_tourist_returning", "foodieTouristReturning", "Foodie Tourist",
            (shop, _) =>
            {
                var flags = shop.Player.Get<StoryFlags>();
                if (flags.Get<bool>("foodie.returned") || flags.Get<int?>("foodie.returnDay") is not int day || shop.Day < day)
                    return false;
                flags.Set("foodie.returned", true);
                return true;
            },
            StoryVisit.Lines("name_foodie_tourist", "dialog_foodie_returning_", 4),
            trade: returningTrade, dismissable: true,
            assemble: visit =>
            {
                var interests = getInterests();
                visit.Set<ICustomerInterests>(interests);
                visit.Set<IArrestConversation>(FoodieArrestConversation.Instance);
                visit.Set<ICounterItemObserver>(new FoodiePlacedObserver(interests));
            }).Register(plan, CustomerPortraits.Fixed("waffle_enjoyer"));
    }

    private static void RegisterCaseEnjoyer(RegistrationPlan plan,
        Func<ItemCategoryDefinition> getAccessCard, Func<ItemCategoryDefinition> getSupplyCrate,
        Func<CustomerInterests> getInterests)
    {
        new StoryVisit("customer/case_enjoyer", "caseEnjoyer", "Case Enjoyer",
            (shop, _) =>
            {
                var flags = shop.Player.Get<StoryFlags>();
                if (shop.Day <= 1 || flags.Get<bool>("caseEnjoyer.visited")) return false;
                var card = getAccessCard(); var crate = getSupplyCrate();
                int count = 0;
                foreach (var item in shop.OwnedItems())
                    if (item.Categories.Contains(card) || item.Categories.Contains(crate))
                        if (++count >= 2) break;
                if (count < 2) return false;
                flags.Set("caseEnjoyer.visited", true);
                flags.Set("caseEnjoyer.returnDay", shop.Day + 7);
                return true;
            },
            StoryVisit.Lines("name_case_enjoyer", "dialog_case_enjoyer_", 3))
            .Register(plan, CustomerPortraits.Fixed("case_enjoyer"));

        CustomerTrade returningTrade = new((_, item) => getInterests().Accepts(item) ? TradeValue.Of(item) : (long?)null,
            _ => 1000, acceptsRetailMarkup: true);

        new StoryVisit("customer/case_enjoyer_returning", "caseEnjoyerReturning", "Case Enjoyer",
            (shop, _) =>
            {
                var flags = shop.Player.Get<StoryFlags>();
                if (flags.Get<bool>("caseEnjoyer.returned") || flags.Get<int?>("caseEnjoyer.returnDay") is not int day || shop.Day < day)
                    return false;
                flags.Set("caseEnjoyer.returned", true);
                return true;
            },
            StoryVisit.Lines("name_case_enjoyer", "dialog_case_enjoyer_returning_", 1),
            trade: returningTrade, dismissable: true,
            assemble: visit =>
            {
                visit.Set<ICustomerInterests>(getInterests());
                var ordinary = visit.TryGet<ITradeConversation>(out var existing) ? existing : null;
                var scene = new CaseOpeningScene(ordinary);
                visit.Set<ICounterDismissal>(scene);
                visit.Set<ITradeConversation>(scene);
            }).Register(plan, CustomerPortraits.Fixed("case_enjoyer"));
    }

    private static void RegisterNellis(RegistrationPlan plan, Func<CustomerInterests> treatFood, Func<CustomerInterests> treatAlcohol)
    {
        void RegisterBuyer(string storyId, string customerId, string prefix, int lines, long budget,
            Func<CustomerInterests> getInterests)
        {
            CustomerTrade trade = new((_, item) => getInterests().Accepts(item) ? TradeValue.Of(item) : (long?)null, _ => budget, acceptsRetailMarkup: true);
            // Disabled in REV13 parity: CheckStoryLineNellis exists in upstream source but is never called by the daily scheduler.
            new StoryVisit(storyId, customerId, "Chief Engineer Nellis", null,
                StoryVisit.Lines("name_nellis", prefix, lines),
                trade: trade, dismissable: true,
                assemble: visit => visit.Set<ICustomerInterests>(getInterests()))
                .Register(plan, CustomerPortraits.Fixed("nellis"));
        }

        RegisterBuyer("nellis/visit_1", "nellis1", "dialog_nellis1_", 12, 120, treatFood);
        RegisterBuyer("nellis/visit_2", "nellis2", "dialog_nellis2_", 12, 140, treatAlcohol);

        new StoryVisit("nellis/visit_3", "nellis3", "Chief Engineer Nellis", null,
            StoryVisit.Lines("name_nellis", "dialog_nellis3_", 3, (line, shop, _) =>
            {
                if (line != 3) return;
                for (int i = 0; i < 3; i++) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item("system_module_corrupt"));
                for (int i = 0; i < 2; i++) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item("system_module_ruined"));
            }),
            trade: new CustomerTrade(), dismissable: true,
            assemble: visit => visit.Set<IWholesaleOffer>(new WholesaleOffer(50)))
            .Register(plan, CustomerPortraits.Fixed("nellis"));

        RegisterBuyer("nellis/visit_4", "nellis4", "dialog_nellis4_", 7, 160, treatAlcohol);
    }

    private static void RegisterScalper(RegistrationPlan plan)
    {
        var scalperTrade = new CustomerTrade(supplierMarkupPercent: shop =>
        {
            int? first = shop.Player.Get<StoryFlags>().Get<int?>("scalper.firstDay");
            int days = first.HasValue ? Math.Max(0, shop.Day - first.Value) : 0;
            int baseRate = shop.Get<RunOpening>().Difficulty?.ScalperMarkupBase ?? 15;
            float perDay = shop.Get<RunOpening>().Difficulty?.ScalperMarkupPerDay ?? 1f;
            return baseRate + (int)Math.Floor(perDay * days);
        });

        new StoryVisit("customer/scalper", "scalper", "Scalper",
            (shop, _) => shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.Sentinel) && shop.Day > 0 && shop.Day % 7 == 6,
            (shop, _, key) =>
            {
                var flags = shop.Player.Get<StoryFlags>();
                bool first = (bool?)shop.CurrentVisit.Data["scalper.first"] ?? !flags.Get<int?>("scalper.firstDay").HasValue;
                shop.CurrentVisit.Data["scalper.first"] ??= first;
                if (first && key == "1") flags.Set("scalper.firstDay", shop.Day);
                string prefix = first ? "dialog_scalper_first_" : "dialog_scalper_";
                return new DialogueLine(StoryVisit.Name("name_scalper"), StoryVisit.Text(prefix + key),
                    key == "1" ? "2" : null,
                    key == "2" ? () => ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(StockItem.Item("large_purple_injector"),
                        item => item.Get<IImmunivax>().SetCondition(InjectorCondition.Genuine)) : null);
            },
            trade: scalperTrade, dismissable: true, recurring: true)
            .Register(plan, CustomerPortraits.Fixed("shadyMerchant"));
    }

    private static void RegisterPoisonBuyer(RegistrationPlan plan, Func<CustomerInterests> getInterests)
    {
        plan.OnRegister(BuiltInFlows.Customers, w =>
        {
            var id = OpeningSchedule.Customer("poisonBuyer");
            var def = CustomerDefinition.Invited(id, "Shady Buyer", _ => { });
            def.LocalizedName = StoryVisit.Name("name_shady_buyer");
            def.Trade = new CustomerTrade(
                (_, item) => getInterests().Accepts(item) ? TradeValue.Of(item) : (long?)null,
                _ => GameplayRandom.Current.Next(150, 251),
                acceptsRetailMarkup: true);
            CustomerReception.Configure(def);
            def.Extend(CustomerPortraits.BlackMarket);
            def.Extend(visit =>
            {
                visit.Set<ICustomerInterests>(getInterests());
                visit.Set<IConversation>(new Conversation("1", key => new DialogueLine(
                    StoryVisit.Name("name_shady_buyer"),
                    StoryVisit.Text("dialog_poison_buyer_" + key),
                    key == "1" ? "2" : null)));
            });
            w.Register(def);
        });
    }

    private sealed class FoodieArrestConversation : IArrestConversation
    {
        internal static readonly FoodieArrestConversation Instance = new();
        public IConversation OpenArrest(ShopSession shop, ShopVisit visit, SecurityOutcome outcome, string cursor) =>
            new Conversation(cursor, key =>
            {
                if (key == "alarm") return new DialogueLine("SEC", "", "client", () => visit.Data["arrest.line"] = "client");
                bool client = key == "client";
                string next = client ? "sec" : null;
                return new DialogueLine(client ? "CLIENT" : "SEC",
                    StoryVisit.Text(client ? "dialog_foodie_arrest_client" : "dialog_foodie_arrest_sec"),
                    next, next == null ? null : () => visit.Data["arrest.line"] = next);
            });
    }

    private sealed class FoodiePlacedObserver : ICounterItemObserver
    {
        private readonly CustomerInterests interests;
        private IGameItem lastReacted;
        internal FoodiePlacedObserver(CustomerInterests interests) => this.interests = interests;
        public void OnCounterItem(ShopSession shop, ShopVisit visit, IGameItem item)
        {
            if (!shop.Counter.Contains(item) || VisitTradeStock.Contains(shop.CurrentVisit, item) || shop.Get<DialogueSession>().IsActive ||
                ReferenceEquals(lastReacted, item) || !interests.Accepts(item)) return;
            lastReacted = item;
            shop.Get<DialogueSession>().Open(new Conversation("0", _ => new DialogueLine(
                StoryVisit.Name("name_foodie_tourist"),
                StoryVisit.Text("dialog_foodie_item_placed")) { AllowsTrade = true }, allowsDismiss: true));
        }
    }

    private sealed class CaseOpeningScene : ICounterDismissal, ITradeConversation
    {
        private readonly ITradeConversation ordinary;
        internal CaseOpeningScene(ITradeConversation ordinary) => this.ordinary = ordinary;

        private static bool IsUnderSecurityEncounter(ShopVisit visit) =>
            visit == null || visit.Data["arrest.line"] != null || visit.Data.Value<bool>("arrest.shot");

        public bool Intercept(ShopSession shop, ShopVisit visit)
        {
            if ((bool?)visit.Data["case.sceneDone"] == true || IsUnderSecurityEncounter(visit)) return false;
            visit.Data["case.scene"] ??= "1";
            if (shop.Get<DialogueSession>().IsActive && shop.Get<DialogueSession>().Current.AllowsTrade)
                shop.Get<DialogueSession>().Close();
            Resume(shop);
            return true;
        }

        public void Accepted(ShopSession shop, TradeDirection direction)
        {
            if (shop.Get<ShopCounterTrade>().CustomerBudget <= 0)
            {
                Intercept(shop, shop.CurrentVisit);
                return;
            }
            ordinary?.Accepted(shop, direction);
        }

        public void Resume(ShopSession shop)
        {
            var visit = shop.CurrentVisit;
            if (visit == null || shop.Get<DialogueSession>().IsActive || IsUnderSecurityEncounter(visit)) return;
            if (visit.Data["case.scene"] == null)
            {
                ordinary?.Resume(shop);
                return;
            }
            if (visit.TryGet<ICounterSecuritySubject>(out var security))
            {
                security.Profile.NonShootable = true;
                security.Profile.Arrestable = false;
            }
            var speaker = StoryVisit.Name("name_case_enjoyer");
            shop.Get<DialogueSession>().Open(new Conversation(visit.Data["case.scene"].ToString(), key =>
            {
                int i = int.Parse(key, CultureInfo.InvariantCulture);
                string next = i < 4 ? (i + 1).ToString(CultureInfo.InvariantCulture) : null;
                return new DialogueLine(speaker, StoryVisit.Text("dialog_case_enjoyer_open_" + i), next, () =>
                {
                    if (i == 2 && !visit.Data.Value<bool>("case.shivGiven"))
                    {
                        if (!shop.GiveCounterItem(ShivId, ShopArea.FrontCounter))
                        {
                            var shiv = shop.ItemFactory.Create(ShivId);
                            try { shop.RestoreItem(shiv, ShopArea.Storage); }
                            catch { if (shiv.Lifecycle == ItemLifecycle.Alive && !shiv.IsHeld()) shiv.Destroy(); throw; }
                        }
                        visit.Data["case.shivGiven"] = true;
                    }
                    if (next != null) visit.Data["case.scene"] = next;
                });
            }), () =>
            {
                visit.Data.Remove("case.scene");
                visit.Data["case.sceneDone"] = true;
                shop.TryDismissCustomer();
            });
        }
    }
}
