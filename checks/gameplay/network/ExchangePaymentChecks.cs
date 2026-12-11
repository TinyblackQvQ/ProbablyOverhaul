using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Trading;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

internal static class ExchangePaymentChecks
{
    private static readonly ResourceId Physical = new("testpay", "item", "receipt");
    private static readonly ResourceId Key = new("testpay", "item", "key");
    private static readonly ResourceId LegacyKey = new("testpay", "item", "legacy");
    private static readonly CrateLockType Lock = new("testpay-key");
    private static readonly ResourceId BuyerFaction = new("testpay", "faction", "union");
    private sealed class SelectLast : Random
    {
        public override int Next(int maxValue) => maxValue == 100 ? 0 : maxValue - 1;
    }

    private sealed class Legacy : ItemComponent, IMultiLockKeycard
    {
        internal bool Accept;
        internal int ChargesUsed;
        public bool StaysInInput => false;
        public void SetStaysInInput(bool _) { }
        public IReadOnlyDictionary<string, int> Charges => new Dictionary<string, int> { [Lock.Id] = GetCharges(Lock.Id) };
        public int GetCharges(CrateLockType type) => GetCharges(type.Id);
        public int GetCharges(string key) => key == Lock.Id ? 1 - ChargesUsed : 0;
        public bool TryConsumeExact(string key)
        {
            if (!Accept || GetCharges(key) == 0) return false;
            ChargesUsed++;
            return true;
        }
        public bool CanOpen(CrateLockType type) => GetCharges(type) != 0;
        public bool TryConsumeFor(CrateLockType type, out CrateLockType used)
        {
            used = type;
            return TryConsumeExact(type.Id);
        }
        public bool CanAbsorb(IGameItem _) => false;
        public bool TryAbsorb(IGameItem _) => false;
        public bool CanWriteOutput(ResourceId _) => false;
        public bool TryRecordWrittenOutput(ResourceId _) => false;
        public event Action Changed { add { } remove { } }
    }

    private sealed class OfferMod : ContentMod
    {
        public OfferMod() : base("testpay") { }
        internal IGameItem LastReward;
        internal Action OnReward;
        internal IGameItem InvalidReward;
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Factions, w => w.Register(new FactionDefinition(BuyerFaction, "Union")));
            plan.OnRegister(BuiltInFlows.GunOrderFactions, w => w.Register(new GunOrderFactionDefinition(
                BuyerFaction, (_, visit) => visit.DisplayName = "Union quartermaster")));
            plan.OnRegister(BuiltInFlows.Items, w =>
            {
                foreach (var id in new[] { Physical, Key, LegacyKey })
                {
                    var def = new ItemDefinition(id, ShapeGrid.Rectangle(1, 1));
                    if (id.Equals(LegacyKey)) def.Extend(b => b.Add<IMultiLockKeycard>(new Legacy()));
                    w.Register(def);
                }
            });
            plan.OnRegister(BuiltInFlows.KeycardLockMappings, w => w.Register(new KeycardLockMappingDefinition(
                new ResourceId("testpay", "keycard_lock_mapping", "key"), Key, Lock, 90)));
            plan.OnRegister(UndergroundExchangeOffer.Definitions, w =>
            {
                var id = new ResourceId("testpay", "exchange_offer", "multi");
                w.Register(new UndergroundExchangeOffer(id, int.MaxValue, false, w.Texts.ForSource(id.Source).Bind(id, "description", "offer"),
                    new Predicate<IGameItem>[] { it => it.Definition.Id.Equals(Physical), _ => false, _ => false },
                    (shop, _, rewards) =>
                    {
                        LastReward = shop.ItemFactory.Create(Physical);
                        rewards.Add(LastReward);
                        if (InvalidReward != null) rewards.Add(InvalidReward);
                        OnReward?.Invoke();
                    }, requiredItemIds: new ResourceId?[] { null, Key, Key }));
            });
        }
    }

    internal static void Run(Action<bool, string> check)
    {
        using var bus = new EventBus(e => throw e);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        var mod = new OfferMod();
        content.Load(new ContentMod[] { new BaseGameContent(), mod });
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        check(setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice")), "select exchange test scenario");
        setup.TrySetSkipIntro(true, true);
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using var otherRun = GameRun.Create(setup.CreateRequest(), content);
        var foreign = content.ItemFactory.Create(Physical);
        otherRun.Shop.RestoreItem(foreign, ShopArea.Storage);
        foreach (string scenario in new[] { "foreign", "input", "decline", "success" })
        {
            bool reject = scenario != "success";
            using var run = GameRun.Create(setup.CreateRequest(), content);
            var runtime = new ItemRuntimeContext(bus);
            run.Mount(runtime);
            var shop = run.Shop;
            shop.Mount(runtime);
            var exchange = shop.Get<UndergroundExchange>();
            exchange.Unlocked = true;
            var standing = shop.Player.Reputation.ForFaction(FactionRanks.Market);
            var before = standing.Amount;
            var trash = shop.GetGrid(ShopArea.Trash);
            var receipt = content.ItemFactory.Create(Physical);
            var oldCard = content.ItemFactory.Create(LegacyKey);
            var legacy = (Legacy)oldCard.Get<IMultiLockKeycard>();
            legacy.Accept = !reject;
            var card = content.ItemFactory.Create(HackedKeycardContent.ItemId);
            var access = card.Get<IMultiLockKeycard>();
            check(access.TryRecordWrittenOutput(Key), "load one independently mapped key");
            if (!reject)
            {
                var refusesFirst = content.ItemFactory.Create(LegacyKey);
                shop.RestoreItem(refusesFirst, ShopArea.Trash);
            }
            foreach (var item in new[] { receipt, oldCard, card }) shop.RestoreItem(item, ShopArea.Trash);
            check(ProbablyOverhaul.Shop.GunOrderItemReward.RollOrderFaction(shop, new SelectLast())?.Equals(BuyerFaction) == true,
                "the registered faction participates in real order selection");
            if (!reject)
            {
                var visit = new ShopVisit(ResourceId.Parse("ps::customer/ll_gun_buyer"));
                visit.Data[EquipmentCommission.StateSlotKey] = new JObject
                {
                    ["greeting"] = 0, ["extraPay"] = 0, ["spec"] = "probablystolen::equipment_order/basic_general", ["faction"] = BuyerFaction.FullId
                };
                shop.SetShutterOpen(true);
                while (shop.CurrentVisit != null && shop.TryDismissCustomer()) { }
                shop.QueueCustomer(visit, next: true);
                check(shop.TryCallNextCustomer(), "the open shop calls the queued faction order");
                check(visit.Get<IEquipmentOrder>().FactionId?.Equals(BuyerFaction) == true &&
                    visit.Get<ICustomerFaction>().Faction.Equals(BuyerFaction) && shop.CurrentCustomerName.ResolveIn(shop.Texts, shop.Text) == "Union quartermaster",
                    "real issued orders assemble the registered speaker and faction");
            }
            mod.InvalidReward = scenario == "foreign" ? foreign : scenario == "input" ? receipt : null;
            if (mod.InvalidReward != null)
            {
                try { exchange.Settle(shop, trash); throw new Exception("Expected invalid reward rejection"); }
                catch (ArgumentException) { }
                check(otherRun.Player.HeldItems.Contains(foreign) && trash.Contains(receipt) && mod.LastReward.Lifecycle == ItemLifecycle.Destroyed &&
                    standing.Amount == before && access.GetCharges(Lock.Id) == 1 && legacy.ChargesUsed == 0,
                    "invalid reward keeps both shops' property and discards only the factory's detached output");
                continue;
            }
            bool attempted = false;
            mod.OnReward = () => { attempted = true; check(!access.TryConsumeExact(Lock.Id), "prepared charge stays unavailable during reward staging"); };
            bool notified = false;
            access.Changed += () =>
            {
                notified = true;
                check(legacy.ChargesUsed == 1 && receipt.Lifecycle == ItemLifecycle.Destroyed && standing.Amount > before,
                    "card notification observes every payment and reputation already committed");
                throw new InvalidOperationException("receipted card observer");
            };
            if (reject)
            {
                var deliveries = exchange.Settle(shop, trash);
                check(attempted && !notified && deliveries.Count == 0 && standing.Amount == before &&
                    access.GetCharges(Lock.Id) == 1 && legacy.ChargesUsed == 0 && trash.Contains(receipt) &&
                    mod.LastReward.Lifecycle == ItemLifecycle.Destroyed,
                    "a refusing legacy card cancels the whole mixed offer and releases reservations");
            }
            else
            {
                try { exchange.Settle(shop, trash); throw new Exception("missing observer exception"); }
                catch (AggregateException errors) when (errors.Flatten().InnerExceptions.Any(e => e.Message == "receipted card observer")) { }
                check(notified && access.GetCharges(Lock.Id) == 0 && trash.Contains(mod.LastReward) && trash.Contains(card) &&
                    exchange.Settle(shop, trash) == null, "completed trade delivers once and retains the reusable card after an observer fails");
            }
        }
    }
}
