using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;
using ProbablyOverhaul.Story.Content;

internal sealed class PlayerPropertyChecks : ContentMod
{
    private static readonly PlayerPropertyKey<bool> License = new("test::player_property/license");
    private static readonly ResourceId MarkupId = ResourceId.Parse("test::perk/markup");
    internal int GroundChecks { get; private set; }
    internal PlayerPropertyChecks() : base("test") { }

    private sealed class Markup : PerkDefinition
    {
        public Markup() : base(MarkupId) { }
        protected override void OnAttach(Player player) => player.Get<PlayerProperties>().SetModifier(ShopPlayerProperties.SaleMultiplier, this, 1.25m);
        protected override void OnDetach(Player player) => player.Get<PlayerProperties>().RemoveModifier(ShopPlayerProperties.SaleMultiplier, this);
    }
    private interface IScore : IComponent { int Score { get; } }
    private sealed class ScoreState : IScore, IHostStateComponent, IHostComponentLifetime
    {
        public int Score { get; set; }
        public int Releases, Reads, Writes;
        private static readonly ResourceId SnapshotId = new("test", "component", "score");
        ResourceId IHostStateComponent.StateId => SnapshotId;
        public JObject SaveState(IItemFactory factory) { Writes++; return new JObject { ["score"] = Score }; }
        public void RestoreState(JObject state, IItemFactory factory) { Score = (int)state["score"]; Reads++; }
        public void OnRemoved() => Releases++;
    }
    private static readonly ResourceId ScoreGuest = ResourceId.Parse("test::customer/score");
    internal sealed class TestSignal : ItemComponent, IDisplaySignal
    {
        public ResourceId Signal { get; private set; } = ResourceId.Parse("ps::customer/foodThief");
        public event Action SignalChanged;
        internal void Select(ResourceId channel) { Signal = channel; SignalChanged?.Invoke(); }
    }
    private sealed class IndependentLabel : ItemComponent, ProbablyOverhaul.Gameplay.IEditableItemLabel
    {
        public ResourceId LabelId => ResourceId.Parse("test::label/finish");
        public ProbablyOverhaul.Dialogue.DialogueText Title => "Finish";
        public System.Collections.Generic.IReadOnlyList<ProbablyOverhaul.Gameplay.ItemLabelChoice> Choices { get; } =
            new[] { new ProbablyOverhaul.Gameplay.ItemLabelChoice("matte","Matte"), new ProbablyOverhaul.Gameplay.ItemLabelChoice("gloss","Gloss") };
        public string SelectedId { get; private set; } = "matte";
        public bool TrySelect(string choice) { if (choice != "matte" && choice != "gloss") return false; SelectedId = choice; return true; }
    }
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, w => w.Register(new ItemDefinition(ResourceId.Parse("test::item/signal"), ShapeGrid.SingleCell,
            builder => builder.Add<IDisplaySignal>(new TestSignal()))));
        plan.OnRegister(BuiltInFlows.Items, w => w.Register(new ItemDefinition(ResourceId.Parse("test::item/labeled"), ShapeGrid.SingleCell,
            b => b.Add<ProbablyOverhaul.Gameplay.IEditableItemLabel>(new IndependentLabel()))));
        plan.OnRegister(BuiltInFlows.Customers, w => {
            var guest = new CustomerDefinition(ScoreGuest, "Score guest", _ => { });
            guest.Extend(visit => visit.Set<IScore>(new ScoreState()));
            w.Register(guest);
        });
        plan.OnRegister(BuiltInFlows.Customers, w => w.Register(new CustomerDefinition(ResourceId.Parse("test::customer/display_guest"),
            "Shop display visitor", _ => { }, available: shop => shop.GetGrid(ShopArea.DisplayCase).HasPlacedItems)));
        plan.OnRegister(BuiltInFlows.PlayerProperties, w => w.Define(License, false, (a,b) => a || b));
        plan.OnRegister(RegularVisitorWeight.Definitions, writer => writer.Register(new RegularVisitorWeight(ScoreGuest, 0, 0, 0)));
        plan.OnRegister(BuiltInFlows.Perks, w => w.Register(new Markup()));
        plan.OnPostRegister(BuiltInFlows.OutsideDestinations, writer =>
        {
            writer.Edit(writer.Shop.GroundAdmission).RegAfter(
                (ref FunctionCall<(ShopSession First, IGameItem Second), bool> call) =>
                {
                    GroundChecks++;
                    if (call.Arguments.Second.CustomName == "forbidden on ground") call.Result = false;
                });
            var dump = (ProbablyOverhaul.Scavenging.ScavengingDestination)writer.Get(ResourceId.Parse("ps::outside_destination/dumping_ground"));
            writer.Edit(dump.ToolDrops).RegAfter((ref FunctionCall<ProbablyOverhaul.Scavenging.SearchFind, ValueTuple> call) =>
                call.Arguments.Shop.Player.Get<PlayerOuting>().VisitData["test::scavenging/found"] = true, 500);
        });
        plan.OnRegister(BuiltInFlows.OutsideDestinations, w => w.Register(new OutsideDestinationDefinition(
            ResourceId.Parse("test::outside_destination/failed_entry"), "Test failed entry", _ => throw new ApplicationException("Test arrival"))));
    }

    private static void DirectClockWrites(ContentRegistration content)
    {
        void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
        using var player = Player.CreateNew(content.Perks);
        using var other = Player.CreateNew(content.Perks);
        var alcohol = ResourceId.Parse("ps::perk/alcohol_addiction");
        var narcotic = ResourceId.Parse("ps::perk/narcotic_addiction");
        var prices = player.Get<ITradePriceEffects>();
        var properties = player.Get<PlayerProperties>();
        var drink = properties.GetProperty(ShopPlayerProperties.DaysSinceAlcoholUse);
        var relief = properties.GetProperty(ShopPlayerProperties.DaysSinceNarcoticRelief);
        var days = properties.GetProperty(LotteryLuck.Days);
        var luck = properties.GetProperty(ShopPlayerProperties.Luck);
        properties.Set(ShopPlayerProperties.DaysSinceAlcoholUse, 3);
        Check(prices.PenaltyPercent == 0, "A clock alone cannot create an addiction.");
        player.Get<PlayerPerks>().TryAdd(alcohol);
        player.Get<PlayerPerks>().TryAdd(narcotic);
        properties.Set(ShopPlayerProperties.DaysSinceNarcoticUse, 4);
        Check(prices.PenaltyPercent == 16, "Owned addictions independently affect quotes.");
        int detailLines = 0;
        decimal reduction = 0;
        prices.ExplainPenalty(-1, line => { detailLines++; reduction += line.Amount; });
        Check(detailLines == 1 && reduction == -16, "Two independent addiction sources share one quote reason.");
        relief.SetBase(1);
        Check(prices.PenaltyPercent == 8, "Direct relief writes affect only the narcotic contribution.");
        relief.SetModifier(prices, 2);
        drink.SetModifier(prices, -2);
        Check(prices.PenaltyPercent == 8, "Effective clocks move in opposite directions.");
        player.AdvanceDay();
        Check(drink.BaseValue == 4 && drink.Value == 2 && relief.BaseValue == 2 && relief.Value == 4,
            "Day advancement must preserve temporary offsets.");
        drink.RemoveModifier(prices);
        Check(prices.PenaltyPercent == 16 && player.Get<PlayerPerks>().TryRemove(narcotic), "Removing one addiction releases its listener.");
        relief.RemoveModifier(prices);
        relief.SetBase(5);
        Check(prices.PenaltyPercent == 8, "A cured addiction cannot resume from clock writes.");

        using var a = content.ItemFactory.Create(ResourceId.Parse("ps::item/gamblers_coin"));
        using var b = content.ItemFactory.Create(a.Definition.Id);
        ItemPossession.Transfer(a, player.HeldItems);
        ItemPossession.Transfer(b, player.HeldItems);
        properties.Set(LotteryLuck.Days, 2);
        Check(luck.Value == 80, "Coins and the potion combine once each outside the store.");
        ItemPossession.Transfer(a, other.HeldItems);
        Check(luck.Value == 80 && other.Get<PlayerProperties>().Get(ShopPlayerProperties.Luck) == 5, "Two players track their own coins.");
        ItemPossession.Transfer(b, null);
        days.SetModifier(prices, 1);
        var lottery = player.Get<LotteryLuck>();
        Check(!lottery.AdvanceNight() && days.BaseValue == 1 && days.Value == 2 && luck.Value == 75, "Only stored days count down.");
        using var loaded = Player.Restore(content.Perks, player.SaveData());
        Check(loaded.Get<PlayerProperties>().Get(LotteryLuck.Days) == 1 && loaded.Get<PlayerProperties>().Get(ShopPlayerProperties.Luck) == 75 &&
            loaded.Get<ITradePriceEffects>().PenaltyPercent == 8, "Restore rebuilds active effects from base values and perks.");
        Check(!lottery.AdvanceNight() && days.BaseValue == 0 && luck.Value == 75, "A temporary day keeps the potion effect active.");
        days.RemoveModifier(prices);
        Check(luck.Value == 0 && loaded.Get<LotteryLuck>().AdvanceNight() && loaded.Get<PlayerProperties>().Get(ShopPlayerProperties.Luck) == 0,
            "Direct expiration and the last paid day release only the owner's potion effect.");
    }

    internal static void Run(ContentRegistration content)
    {
        void Check(bool ok) { if (!ok) throw new InvalidOperationException("Player property and quotation contract"); }
        Check(content.Results.Get(RegularVisitorWeight.Definitions)[ScoreGuest].Middle == 0);
        DirectClockWrites(content);
        using var first = Player.CreateNew(content.Perks, new[] { MarkupId });
        using var second = Player.CreateNew(content.Perks);
        var visit = new ShopVisit(ResourceId.Parse("test::customer/buyer"));
        var customer = new CustomerDefinition(visit.Customer, "Buyer", _ => { }) { Trade = new CustomerTrade((v,i) => 100, acceptsRetailMarkup:true) };
        visit.Set<ITradeAbility>(new CustomerTradeAbility(visit, 1, customer, 20));
        using var item = content.ItemFactory.Create(ResourceId.Parse("ps::item/common_electronic"));
        long Quote(Player player)
        {
            var trade = new TradeSession(player, visit, _ => true);
            try { return trade.TryQuote(visit, item, null, false, out var line) ? line.Price : -1; }
            finally { trade.Close(); }
        }
        Check(content.PlayerProperties.TryResolve<bool>(License.Id, out var license) && ReferenceEquals(license, License));
        Check(!content.PlayerProperties.TryResolve<int>(License.Id, out _));
        Check(Quote(first) == 150 && Quote(second) == 120);
        first.Get<PlayerProperties>().Set(ShopPlayerProperties.SaleMultiplier, 2m);
        first.Get<PlayerProperties>().Set(license, true);
        first.Get<PlayerProperties>().SetModifier(license, item, true);
        first.Get<PlayerProperties>().Set(license, false);
        Check(first.Get<PlayerProperties>().Get(license) && !second.Get<PlayerProperties>().Get(license));
        var basis = new ScoreState { Score = 8 };
        first.Set<IScore>(basis);
        first.Set(basis);
        var temporary = new ScoreState();
        var lower = first.Override<IScore>(temporary);
        var upper = first.Override<IScore>(temporary);
        lower.Dispose();
        Check(ReferenceEquals(first.Get<IScore>(), temporary) && temporary.Releases == 0);
        var playerSave = first.SaveData();
        Check(basis.Writes == 1 && temporary.Writes == 0);
        using (var loaded = Player.Restore(content.Perks, playerSave, assemble: p => p.Set<IScore>(new ScoreState())))
            Check(loaded.Get<IScore>().Score == 8 && ((ScoreState)loaded.Get<IScore>()).Reads == 1);
        upper.Dispose();
        Check(ReferenceEquals(first.Get<IScore>(), basis) && temporary.Releases == 1 && !first.Remove<IScore>(temporary));
        Check(first.Remove<IScore>(basis) && basis.Releases == 0 && first.Remove(basis) && basis.Releases == 1);

        using (var queueOwner = Player.CreateNew(content.Perks))
        using (var restoredOwner = Player.CreateNew(content.Perks))
        using (var shop = new ShopSession(queueOwner, content.ItemFactory, content.Shop))
        {
            var queued = new ShopVisit(ScoreGuest);
            shop.Get<ShopVisitQueue>().Enqueue(queued);
            var score = (ScoreState)queued.Get<IScore>();
            score.Score = 37;
            using var otherShop = new ShopSession(restoredOwner, content.ItemFactory, content.Shop);
            otherShop.ReadData(shop.SaveData());
            Check(JToken.DeepEquals(otherShop.SaveData()["waiting"], shop.SaveData()["waiting"]));
            otherShop.Get<ShopStorefront>().SetShutterOpen(true);
            Check(otherShop.Get<ShopVisitQueue>().TryCallNext());
            var resumed = (ScoreState)otherShop.CurrentVisit.Get<IScore>();
            Check(resumed.Score == 37 && resumed.Reads == 1 && otherShop.TryDismissCustomer() && resumed.Releases == 1);
            shop.Dispose();
            Check(score.Releases == 1);
        }
        var snapshot = first.SaveData();
        snapshot["components"]["probablystolen::component/properties"]["missingmod::player_property/original"] = 34;
        IWritableBaseProperty<decimal> bound = null;
        using var restored = Player.Restore(content.Perks, JObject.Parse(snapshot.ToString()), assemble: player =>
            bound = player.Get<PlayerProperties>().GetProperty(ShopPlayerProperties.SaleMultiplier));
        Check(ReferenceEquals(bound, restored.Get<PlayerProperties>().GetProperty(ShopPlayerProperties.SaleMultiplier)) &&
            bound.BaseValue == 2m && bound.Value == 2.5m);
        Check(!restored.Get<PlayerProperties>().Get(license) && Quote(restored) == 300 && Quote(first) == 300);
        var standing = restored.Get<PlayerReputation>().ForFaction(ResourceId.Parse("test::faction/neighbours"));
        var reputationState = (ProbablyOverhaul.Components.IHostStateComponent)restored.Get<PlayerReputation>();
        standing.ChangeRaw(15);
        var reputationSnapshot = reputationState.SaveState(null);
        standing.ChangeRaw(-6);
        reputationState.RestoreState(reputationSnapshot, null);
        reputationState.RestoreState(reputationSnapshot, null);
        Check(standing.Amount == 15);
        reputationState.RestoreState(new Newtonsoft.Json.Linq.JObject(), null);
        Check(standing.Amount == 0);
        Check(restored.SaveData()["components"]["probablystolen::component/properties"].Value<int>("missingmod::player_property/original") == 34);
        Check(first.Get<PlayerPerks>().TryRemove(MarkupId) && Quote(first) == 240 && Quote(restored) == 300);
        Check(second.Get<PlayerPerks>().TryAdd(MarkupId) && Quote(second) == 150);
        first.Get<PlayerProperties>().RemoveModifier(license, item);
        Check(!first.Get<PlayerProperties>().Get(license));
        const decimal precise = 1.0000000000000000000000000001m;
        first.Get<PlayerProperties>().Set(ShopPlayerProperties.SaleMultiplier, precise);
        using var exact = Player.Restore(content.Perks, JObject.Parse(first.SaveData().ToString()));
        Check(exact.Get<PlayerProperties>().Get(ShopPlayerProperties.SaleMultiplier) == precise);
    }
}
