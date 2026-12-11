using ProbablyOverhaul.Players;
using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;
using static ProbablyOverhaul.Gameplay.StockItem;

namespace ProbablyOverhaul.Story.Content;

internal static class CharacterConclusions
{
    private static StoryFlags Flags(ShopSession shop) => shop.Player.Get<StoryFlags>();
    private static readonly ResourceId EleanorFirstBuyer = OpeningSchedule.Customer("eleanor6"),
        EleanorScavenger = OpeningSchedule.Customer("eleanorScav");
    private static readonly DialogueText Eleanor = StoryVisit.Name("name_eleanor");
    private static void Give(ShopSession shop, string id, int count = 1, Action<IGameItem> prepare = null)
    {
        for (int i = 0; i < count; i++) shop.GiveCounterItem(Item(id), ShopArea.FrontCounter, prepare: prepare);
    }

    internal static void Register(RegistrationPlan plan)
    {
        RegisterLun(plan);
        RegisterSerpico(plan);
        IItemRegistry items = null;
        ItemCategoryDefinition weapon = null;
        plan.OnRegister(BuiltInFlows.StoryEvents, (writer, results) =>
        {
            items = results.Get(BuiltInFlows.Items);
            weapon = results.Get(BuiltInFlows.Categories).Get(Category("weapon"));
            writer.Register(StoryEventDefinition.Listen(new ResourceId("ps", "story", "eleanor/savings"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.Player.Get<ITradeAbility>().Purchased, receipt =>
                {
                    if (receipt.Seller is not ShopVisit visit || !visit.Customer.Equals(EleanorFirstBuyer) && !visit.Customer.Equals(EleanorScavenger)) return;
                    var flags = Flags(shop);
                    int remaining = Math.Max(0, 800 - flags.Get<int>("eleanor.savings"));
                    if (remaining == 0) return;
                    int amount = (int)Math.Min(receipt.Price, remaining);
                    flags.Set("eleanor.savings", 800 - remaining + amount);
                    if (amount == remaining) flags.Set("eleanor.savingsDoneDay", shop.Day);
                });
            }, initiallyActive: true));
        });

        void Seller(string id, string prefix, int count, int discount, string dayKey, Action<ShopSession> stock, bool recurring = false)
        {
            new StoryVisit("eleanor/" + id, id, "Eleanor", null, (shop, _, key) =>
            {
                int n = int.Parse(key);
                var line = id == "eleanor6" && n == 4 ? StoryVisit.Text(prefix + key, 800) :
                    id == "eleanorScav" && n == 2 ? StoryVisit.Text(prefix + key, 800 - Flags(shop).Get<int>("eleanor.savings")) : StoryVisit.Text(prefix + key);
                return new DialogueLine(Eleanor, line, n == count ? null : (n + 1).ToString());
            }, onArrival: (shop, _) => { if (dayKey != null) Flags(shop).Set(dayKey, shop.Day); },
                onEnd: (shop, _) => stock(shop), trade: new CustomerTrade { StaysAfterFailedBargain = true }, recurring: recurring, dismissable: true,
                assemble: visit =>
                {
                    visit.Set<IWholesaleOffer>(new WholesaleOffer(discount));
                    if (id == "eleanor5") EleanorRelief.CrateTrap.Attach(visit, 5);
                }).Register(plan, CustomerPortraits.Fixed("eleanor_scav"), depart: id == "eleanor5" ? EleanorRelief.CrateTrap.ClearHeat : null);
        }
        void Scavenge(ShopSession shop) =>
            OpeningVisitors.OfferScavengerStock(shop, items, shop.ItemFactory, shop.Catalog.Results.Get(ShopLoot.Tables)[ShopLoot.PackedFood]);
        Seller("eleanor5", "dialog_eleanor5_", 11, 33, null, shop =>
        {
            var ctx = CrateLoot.Context(shop);
            for (int i = 0; i < 7; i++)
            {
                var item = shop.Catalog.Results.Get(ShopLoot.Tables)[i < 4 ? DumpingGroundLoot.Junk : DumpingGroundLoot.Material].Roll(ctx);
                if (item == null) continue;
                try { ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(item, queueWhenFull: true); }
                finally { if (!shop.FrontCounter.Owns(item)) item.Destroy(); }
            }
        });
        Seller("eleanor6", "dialog_eleanor6_", 6, 30, "eleanor.planDay", Scavenge);
        Seller("eleanorScav", "dialog_eleanor_scav_", 3, 30, "eleanor.scavDay", Scavenge, true);
        new StoryVisit("eleanor/drive", "eleanor7", "Eleanor", null, StoryVisit.Lines("name_eleanor", "dialog_eleanor7_", 13),
            onArrival: (shop, _) => Flags(shop).Set("eleanor.driveDay", shop.Day)).Register(plan, CustomerPortraits.Fixed("eleanor_scav"));
        new StoryVisit("eleanor/decision", "eleanor8", "Eleanor", null, (shop, _, key) =>
        {
            if (key == "1") return new DialogueLine("PLAYER", StoryVisit.Text("dialog_eleanor8_player"), "2");
            if (key == "5") return new DialogueLine(Eleanor, StoryVisit.Text("dialog_eleanor8_4"), choices: new[] {
                new DialogueChoice(StoryVisit.Text("dialog_eleanor8_choice_return"), "return_1", () => Choice(1)),
                new DialogueChoice(StoryVisit.Text("dialog_eleanor8_choice_leak"), "leak_1", () => Choice(2)) });
            void Choice(int choice)
            {
                Flags(shop).Set("eleanor.driveChoice", choice);
                Flags(shop).Set("eleanor.choiceDay", shop.Day);
                if (choice == 1) shop.Player.Get<IPlayerWallet>().Add(300);
                else shop.Get<ShopCalendar>().AddCalendarNote(shop.Day + 1, shop.Text("Mechanic", "event_eleanor_leak_news"));
            }
            if (int.TryParse(key, out int n)) return new DialogueLine(Eleanor, StoryVisit.Text("dialog_eleanor8_" + (n - 1)), (n + 1).ToString());
            return new DialogueLine(Eleanor, StoryVisit.Text("dialog_eleanor8_" + key), key switch {
                "return_1" => "return_2", "leak_1" => "leak_2", "leak_2" => "leak_3", _ => null });
        }).Register(plan, CustomerPortraits.Fixed("eleanor_scav"));

        var terms = new CustomerTrade((visit, item) => (bool?)visit.Data["buyWeapon"] == true && item.Categories.Contains(weapon) ? TradeValue.Of(item) : null,
            shop => Flags(shop).Get<int>("eleanor.driveChoice") == 2 ? 350 : 0);
        new StoryVisit("eleanor/farewell", "eleanor9", "Eleanor", null, (shop, _, key) =>
        {
            bool leak = Flags(shop).Get<int>("eleanor.driveChoice") == 2;
            string prefix = leak ? "rev" : "free";
            int n = int.Parse(key);
            string suffix = n <= 3 ? prefix + "_" + n : n switch { 4 => "thanks", 5 => prefix + "_gift", 6 => leak ? "rev_gun" : "free_gift_2",
                7 => prefix + "_bye", _ => "farewell_" + (n - 7) };
            return new DialogueLine(Eleanor, StoryVisit.Text("dialog_eleanor9_" + suffix), n == (leak ? 6 : 10) ? null : (n + 1).ToString(),
                n == 4 ? () => Give(shop, "self_refilling_neuroactive_perfume", prepare: item => item.Get<ISecondHandItem>().SetSecondHand(true)) : null) { AllowsTrade = leak && n >= 6 };
        }, onArrival: (shop, _) =>
        {
            Flags(shop).Set("eleanor.conclusionDay", shop.Day);
        }, onEnd: (shop, _) => { if (Flags(shop).Get<int>("eleanor.driveChoice") != 2) shop.TryDismissCustomer(); }, trade: terms).Register(plan, null, (shop, visit) =>
        {
            bool leak = Flags(shop).Get<int>("eleanor.driveChoice") == 2;
            visit.Data["buyWeapon"] = leak;
            if (leak)
            {
                var farewell = new EleanorFarewell();
                visit.Set<ICounterDismissal>(farewell);
                visit.Set<ITradeConversation>(farewell);
            }
            CustomerPortraits.Fixed(leak ? "eleanor_rev" : "eleanor_scav")(visit);
        });

        new StoryVisit("eleanor/warned", "eleanorWarned", "Eleanor", null, (shop, _, key) =>
        {
            if (key == "1") return new DialogueLine("PLAYER", StoryVisit.Text("dialog_eleanor_warned_player"), "2");
            int n = int.Parse(key) - 1;
            return new DialogueLine(Eleanor, StoryVisit.Text("dialog_eleanor_warned_" + n), n == 5 ? null : (n + 2).ToString());
        }, onArrival: (shop, _) => Flags(shop).Set("eleanor.warnedDay", shop.Day),
            onEnd: (shop, _) =>
            {
                if (shop.CurrentVisit?.TryGet<ICounterBarter>(out var barter) == true && barter is ICounterBarterOffer offer)
                    offer.InstantiateOffer();
            }, trade: new CustomerTrade { AllowsBargaining = false }, dismissable: true)
            .Register(plan, CustomerPortraits.Fixed("eleanor2"), (shop, visit) =>
            {
                var bundles = new[]
                {
                    RewardBundle("portable_water_purifier", 1, it => it.Get<IPortablePurifier>().SetRemaining(175)),
                    RewardBundle("pheromone_perfume", 1)
                };
                visit.TryGet<ICounterItemObserver>(out var innerObserver);
                visit.TryGet<ITradeConversation>(out var innerConversation);
                var barter = new CounterBarter(
                    shop,
                    visit,
                    Eleanor,
                    () => shop.Text("UI", "ui_eleanor_reward_body"),
                    bundles,
                    isFreeReward: true,
                    nearCenter: true,
                    completionLines: () => new[] { StoryVisit.Text("dialog_eleanor_warned_leave") },
                    innerObserver: innerObserver,
                    innerConversation: innerConversation);
                barter.Attach();
            });
    }

    private static void Shabby(IGameItem item) => item.Get<IItemCondition>().SetShabby(true);

    private sealed class EleanorFarewell : ICounterDismissal, ITradeConversation
    {
        public bool Intercept(ShopSession shop, ShopVisit visit)
        {
            if ((bool?)visit.Data["eleanor.farewellDone"] == true) return false;
            visit.Data["eleanor.farewell"] ??= 0;
            Resume(shop);
            return true;
        }

        public void Accepted(ShopSession shop, TradeDirection direction)
        {
            if (shop.Get<ShopCounterTrade>().CustomerBudget <= 0) Intercept(shop, shop.CurrentVisit);
        }

        public void Resume(ShopSession shop)
        {
            var visit = shop.CurrentVisit;
            if (shop.Get<DialogueSession>().IsActive || visit?.Data["eleanor.farewell"] == null) return;
            shop.Get<DialogueSession>().Open(new Conversation(visit.Data["eleanor.farewell"].ToString(), key =>
            {
                int i = int.Parse(key);
                return new DialogueLine(Eleanor, shop.Texts.Bind(visit.Customer, "farewell_" + i),
                    i == 3 ? null : (i + 1).ToString(), () => visit.Data["eleanor.farewell"] = i + 1);
            }), () =>
            {
                visit.Data.Remove("eleanor.farewell");
                visit.Data["eleanor.farewellDone"] = true;
                shop.TryDismissCustomer();
            });
        }
    }

    private static CounterBarterBundle RewardBundle(string id, int count, Action<IGameItem> prepare = null) =>
        new((shop, output) =>
        {
            for (int i = 0; i < count; i++)
            {
                var item = shop.ItemFactory.Create(Item(id));
                output.Add(item);
                prepare?.Invoke(item);
            }
        });

    private static void RegisterLun(RegistrationPlan plan)
    {
        void Seller(string id, string name, string speaker, string prefix, int lines, int discount, int bounty, Action<ShopVisit> portrait, params string[] stock)
        {
            new StoryVisit("lun/" + id, id, name, null, StoryVisit.Lines(speaker, prefix, lines), onEnd: (shop, _) =>
            {
                foreach (var item in stock) ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(Item(item));
            }, trade: new CustomerTrade(), dismissable: true, assemble: visit =>
            {
                visit.Set<IWholesaleOffer>(new WholesaleOffer(discount));
                visit.Set<IWantedCustomer>(new WantedCustomer(visit, bounty));
                if (id == "officerLunSurplus" && visit.TryGet<ICounterSecuritySubject>(out var behavior) && behavior.Profile is { } subject)
                    subject.Respond = c => { if (c.Outcome == SecurityOutcome.WantedCapture) Flags(c.Shop).Set("lun.arrested", true); };
            }).Register(plan, portrait);
        }
        Seller("lunCriminel", "Lower Levels Citizen", "name_lower_levels_citizen", "dialog_lun_crim_", 2, 25, 150, CustomerPortraits.BlackMarketMale,
            "stun_baton", "flashbang_grenade", "smoke_grenade", "heavy_pistol_ammo", "heavy_pistol_ammo");
        Seller("officerLunSurplus", "Officer Lun", "name_lun", "dialog_lun_surplus_", 5, 33, 100, CustomerPortraits.Fixed("officer_lun"),
            "glock_receiver", "flashbang_grenade", "heavy_pistol_ammo_p", "tazer");
    }

    private static void RegisterSerpico(RegistrationPlan plan)
    {
        new StoryVisit("serpico/conclusion", "serpicoConclusion", "Serpico", null, (shop, _, key) =>
        {
            int choice = Flags(shop).Get<int>("serpico.documentChoice");
            string branch = choice == 1 ? "rev" : choice == 3 ? "sec" : "bm";
            var actor = StoryVisit.Name("name_serpico");
            int n = int.Parse(key), last = choice == 2 ? 5 : 6;
            return n == last
                ? new DialogueLine(actor, StoryVisit.Text("dialog_serpico_end_bm_5"))
                : new DialogueLine(actor, StoryVisit.Text("dialog_serpico_end_" + branch + "_" + key), (n + 1).ToString());
        }, onArrival: (shop, _) =>
        {
            int choice = Flags(shop).Get<int>("serpico.documentChoice");
            var faction = choice == 1 ? FactionRanks.Revolution : choice == 3 ? FactionRanks.Security : FactionRanks.Market;
            shop.Player.Get<PlayerReputation>().ForFaction(faction).Change(12);
        }, onEnd: (shop, _) =>
        {
            if (shop.CurrentVisit?.TryGet<ICounterBarter>(out var barter) == true && barter is ICounterBarterOffer offer)
                offer.InstantiateOffer();
        }, trade: new CustomerTrade { AllowsBargaining = false }, dismissable: true).Register(plan, null, (shop, visit) =>
        {
            var actor = StoryVisit.Name("name_serpico");
            var bundles = new[]
            {
                RewardBundle("storage_bay_large", 1, Shabby),
                RewardBundle("module_bay_expansion_kit", 4, Shabby),
                RewardBundle("current_converter", 2, Shabby)
            };
            visit.TryGet<ICounterItemObserver>(out var innerObserver);
            visit.TryGet<ITradeConversation>(out var innerConversation);
            var barter = new CounterBarter(
                shop,
                visit,
                actor,
                () => shop.Text("UI", "ui_serpico_reward_body"),
                bundles,
                isFreeReward: true,
                nearCenter: true,
                completionLines: () => new DialogueText[]
                {
                    shop.Texts.Bind(visit.Customer, "reward_accepted"),
                    shop.Texts.Bind(visit.Customer, "reward_complete")
                },
                innerObserver: innerObserver,
                innerConversation: innerConversation);
            barter.Attach();
            int choice = Flags(shop).Get<int>("serpico.documentChoice");
            if (visit.Data["conclusion.branch"] != null) choice = (int)visit.Data["conclusion.branch"];
            else visit.Data["conclusion.branch"] = choice;
            var faction = choice == 1 ? FactionRanks.Revolution : choice == 3 ? FactionRanks.Security : FactionRanks.Market;
            CustomerPortraits.Fixed(choice == 1 ? "serpico_rev" : choice == 3 ? "serpico" : "serpico_scav")(visit);
            if (choice != 3)
            {
                visit.Set<IWantedCustomer>(new WantedCustomer(visit, 600));
                if (visit.TryGet<ICounterSecuritySubject>(out var security) && security.Profile is { } finale)
                {
                    finale.DegradeFactionOnGoodsReport = false;
                    finale.ReportFactionChange = 0;
                }
                var script = new StoryArrest(choice == 1 ?
                    new[] { "rev_client_1", "rev_officer_1", "rev_client_2", "rev_officer_2", "dispatch_1", "dispatch_2", "dispatch_3", "rev_officer_3" } :
                    new[] { "market_client_1", "market_officer_1", "dispatch_1", "dispatch_2", "dispatch_3", "market_officer_2" });
                visit.Set<IArrestConversation>(script);
                visit.Set<IShotConversation>(new StoryShot(5));
                visit.Set(new CounterAimReaction(s => new[] { new DialogueLine(null,s.Texts.Bind(CounterAimReaction.TextId,"serpico")) }));
            }
            if (visit.TryGet<ICounterSecuritySubject>(out var behavior) && behavior.Profile is { } subject)
            {
                subject.Arrestable = choice != 3;
                subject.NonShootable = choice == 3;
                subject.ShotCountsAsCapture = choice != 3;
                subject.HolsterResumesDialogue = choice != 3;
                subject.Respond = c =>
                {
                    if (c.Outcome != SecurityOutcome.WantedCapture) return;
                    shop.Player.Get<PlayerReputation>().ForFaction(faction).Change(-27);
                    Flags(shop).Set("serpico.documentChoice", 4);
                };
            }
        });
    }
}
