using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Story.Content;

internal static partial class OccasionalVisitors
{
    private static readonly ResourceId Bailey = new("ps", "wanted_notice", "wanted1"), Li = new("ps", "wanted_notice", "wanted6");
    private static readonly ResourceId BaileyReturn = OpeningSchedule.Customer("wanted1_return"),
        LiSupply = OpeningSchedule.Customer("wanted6_supply"), LiFinale = OpeningSchedule.Customer("wanted6_finale");
    private static readonly string BaileyMet = new ResourceId("ps", "story_flag", "bailey_met_day").FullId,
        LiNextDay = new ResourceId("ps", "story_flag", "li_return_day").FullId,
        LiNextVisit = new ResourceId("ps", "story_flag", "li_return_visit").FullId;
    private static readonly ResourceId commonSupply = StockItem.Item("common_chemical"), restrictedSupply = StockItem.Item("restricted_chemical"),
        injector = StockItem.Item("pink_alt_injector");

    private static void ScheduleLi(ShopSession shop, ResourceId next, int delay)
    {
        var flags = shop.Player.Get<StoryFlags>();
        if (shop.CurrentVisit.Data.Value<bool>("security.resolved") || flags.Get<bool>("arrested/" + Li.FullId)) return;
        flags.Set(LiNextVisit, next.FullId);
        flags.Set(LiNextDay, (int)Math.Min(int.MaxValue, (long)shop.Day + delay));
    }

    // The customer's completed purchases are already saved with the visit, including zero-credit transfers.
    private static int LiDelay(ShopVisit visit)
    {
        int delay = 17;
        if (visit.Purchases != null)
            foreach (var sale in visit.Purchases.Sales)
            {
                delay -= sale.Item.Definition.Id.Equals(restrictedSupply) ? 7 : 4;
                if (delay <= 2) return 2;
            }
        return delay;
    }

    private static void RegisterLiAndBailey(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(
            new ResourceId("ps", "story", "customers/li_returns"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                var flags = shop.Player.Get<StoryFlags>();
                scope.On(shop.GeneratingOpeningCustomers, opening =>
                {
                    int due = flags.Get<int>(LiNextDay);
                    if (due <= 0 || opening.Queue.Day < due) return;
                    if (!flags.Get<bool>("arrested/" + Li.FullId))
                        opening.Queue.TryEnqueue(new ShopVisit(ResourceId.Parse(flags.Get<string>(LiNextVisit))), next: true);
                    flags.Set(LiNextDay, 0);
                });
            }, initiallyActive: true)));

        plan.OnRegister(BuiltInFlows.Customers, (w, results) =>
        {
            var items = results.Get(BuiltInFlows.Items);
            var texts = w.Texts.ForSource(LiSupply.Source);
            var none = texts.Bind(LiSupply, "none", "Okay, I'll come back in a week. Please have some chemical supplies ready by then.");
            texts.Register("zh", new Dictionary<string, string> { [none.LocalKey] = "好，我一周后再来。到时候请准备一些化学物资。" });
            var donations = new CustomerInterests(null, items: new[] { items.Get(commonSupply), items.Get(restrictedSupply) });
            var terms = new CustomerTrade((_, item) => donations.Accepts(item) ? TradeValue.Of(item) : (long?)null,
                acceptsRetailMarkup: true) { AcceptsDonations = true, RecordsSaleEvidence = false };
            var noteFields = new[] { "heading_1","body_1","heading_2","body_2","heading_3","body_3",
                "heading_4","body_4","appendix_4","heading_5","body_5" }.Select(field => w.Texts.Bind(Li, field)).ToArray();
            var noteName = w.Texts.Bind(Li, "formula_name");
            var noteHeading = w.Texts.Bind(injector, "name");
            var signature = w.Texts.Bind(Li, "name");

            void Register(ResourceId id, ResourceId poster, int bounty, CustomerTrade trade, int[] script,
                Action<ShopSession, ShopVisit> assemble = null, Action<ShopSession, ShopVisit> finish = null,
                Action<ShopSession> depart = null, Action<ShopSession, ShopVisit> enterLast = null)
            {
                var name = w.Texts.Bind(id, "name");
                var lines = script.Select(n => w.Texts.Bind(id, "line_" + n)).ToArray();
                var guest = CustomerDefinition.Invited(id, id.Id, _ => { }, depart,
                    shop => shop.Player.Properties.Get(ShopPlayerProperties.PostedFugitivesVisit) &&
                        !shop.Player.Get<StoryFlags>().Get<bool>("arrested/" + poster.FullId));
                guest.Trade = trade;
                CustomerReception.Configure(guest);
                guest.LocalizedName = name;
                guest.Extend(CustomerPortraits.Fixed(poster.Id));
                guest.Extend((shop, visit) =>
                {
                    visit.Set(new WantedNoticeReference(poster));
                    visit.Set<IWantedCustomer>(new WantedCustomer(visit, bounty));
                    ConfigureFugitive(shop, visit, id.Id);
                    assemble?.Invoke(shop, visit);
                    visit.Set<IConversation>(new Conversation("0", cursor =>
                    {
                        int index = int.Parse(cursor);
                        bool last = index == lines.Length - 1;
                        return new DialogueLine(name, lines[index], last ? null : (index + 1).ToString(),
                            last && finish != null ? () => finish(shop, visit) : null)
                            { Enter = last && enterLast != null ? () => enterLast(shop, visit) : null };
                    }, allowsDismiss: true));
                });
                w.Register(guest);
            }

            Register(BaileyReturn, Bailey, 300, new CustomerTrade(), new[] { 1, 2, 3 }, (_, visit) =>
            {
                visit.Set<IWholesaleOffer>(new WholesaleOffer(33));
                visit.Set<ITradeConversation>(new TradeReplies(visit, w.Texts.Bind(BaileyReturn, "name"), true, false));
            }, finish: StockBailey);

            Register(LiSupply, Li, 400, terms, new[] { 1, 3, 4, 2, 5, 6 }, (_, visit) =>
            {
                visit.Set<ICustomerInterests>(donations);
                var farewell = new LiFarewell(visit, new TradeReplies(visit, w.Texts.Bind(LiSupply, "name"), false, true), introductory: false);
                visit.Set<ICounterDismissal>(farewell);
                visit.Set<ITradeConversation>(farewell);
            }, depart: shop =>
            {
                int delay = LiDelay(shop.CurrentVisit);
                if (delay == 17) ScheduleLi(shop, LiSupply, 7);
                else ScheduleLi(shop, LiFinale, delay);
            });

            Register(LiFinale, Li, 400, null, new[] { 1, 2, 3, 4 },
                finish: (shop, _) => { shop.Conversation.Close(); shop.TryDismissCustomer(); },
                enterLast: (shop, visit) =>
                {
                    int gifts = visit.Data.Value<int>("gifts");
                    if (gifts < 1)
                    {
                        var note = shop.ItemFactory.Create(ShopStoryContent.PaperNote);
                        note.CustomName = noteName.Value;
                        ((IItemValueOverride)note).CustomUnitValue = 400;
                        note.Get<HandwrittenNote>().Write(noteHeading.Value, string.Join("\n", noteFields.Select(t => t.Value)), signature.Value);
                        shop.RestoreItem(note, ShopArea.FrontCounter);
                        visit.Data["gifts"] = ++gifts;
                    }
                    while (gifts < 3)
                    {
                        var item = shop.ItemFactory.Create(items.Get(injector), it =>
                        {
                            var product = it.Get<IFinishedChemical>();
                            var batch = new GameLiquid(product.Composition.Catalog);
                            ShopChemicalProduct.RollBatch(batch, product.ActiveIngredient, checked((int)product.Composition.Volume), 99, 100);
                            product.SetBatch(batch);
                        });
                        if (!shop.WithholdsContraband || item.LevelFor(shop.Player) == 0) shop.RestoreItem(item, ShopArea.FrontCounter);
                        else item.Destroy();
                        visit.Data["gifts"] = ++gifts;
                    }
                });
        });
    }

    private static void StockBailey(ShopSession shop, ShopVisit visit)
    {
        if (visit.Data.Value<bool>("stockDelivered")) return;
        visit.Data["stockDelivered"] = true;
        var random = GameplayRandom.Current;
        int chance = (int)Math.Min(100, 35L + shop.Day);
        shop.OfferCounterItem(StockItem.Item("stun_baton"));
        if (random.Next(100) < chance) shop.OfferCounterItem(StockItem.Item("glock_receiver"), it => it.Get<IEquipmentGrade>().Grade = EquipmentGrade.Fair);
        if (random.Next(100) < chance) shop.OfferCounterItem(StockItem.Item("sec_keycard"));
        if (random.Next(100) < chance) CrateLoot.Offer(shop, random.Next(2) == 0 ? "security" : "evidence", stolen: false);
        if (random.Next(100) < chance) shop.OfferCounterItem(StockItem.Item("stun_gun"));
        int ammo = random.Next(3, 7);
        for (int i = 0; i < ammo; i++) shop.OfferCounterItem(StockItem.Item("heavy_pistol_ammo"));
    }

    private static string LiThanks(ShopVisit visit)
    {
        if (visit.Data.Value<bool>("thanked")) return null;
        visit.Data["thanked"] = true;
        return "thanks";
    }

    private sealed class LiFarewell : ICounterDismissal, ITradeConversation
    {
        private readonly ShopVisit visit;
        private readonly bool introductory;
        private readonly ITradeConversation trade;
        internal LiFarewell(ShopVisit visit, ITradeConversation trade, bool introductory)
        {
            this.visit = visit;
            this.introductory = introductory;
            this.trade = trade;
        }
        public bool Intercept(ShopSession shop, ShopVisit customer)
        {
            if (visit.Data.Value<bool>("farewellDone") || introductory && visit.Data.Value<bool>("thanked")) return false;
            Open(shop, introductory ? "thanks" : LiDelay(visit) == 17 ? "none" : "leave");
            return true;
        }
        public void Accepted(ShopSession shop, TradeDirection direction)
        {
            if (!introductory && LiDelay(visit) == 2) Open(shop, "enough");
            else trade.Accepted(shop, direction);
        }
        private void Open(ShopSession shop, string field)
        {
            visit.Data["farewell"] = field;
            visit.Get<IConversation>().Finished = true;
            shop.Conversation.Close();
            Resume(shop);
        }
        public void Resume(ShopSession shop)
        {
            if (visit.Data.Value<string>("farewell") is not string first) { trade.Resume(shop); return; }
            if (shop.CurrentVisit != visit || shop.Conversation.IsActive) return;
            shop.Conversation.Open(new Conversation(first, key =>
            {
                string next = key == "enough" ? "leave" : null;
                return new DialogueLine(shop.CurrentCustomer.LocalizedName, shop.Texts.Bind(visit.Customer, key), next,
                    next == null ? null : () => visit.Data["farewell"] = next);
            }), () =>
            {
                visit.Data.Remove("farewell");
                visit.Data["farewellDone"] = true;
                if (shop.CurrentVisit == visit) shop.TryDismissCustomer();
            });
        }
    }
}
