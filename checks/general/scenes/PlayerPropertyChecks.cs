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

internal sealed class PlayerPropertyChecks : ContentMod
{
    private static readonly PlayerPropertyKey<bool> License = new("test::player_property/license");
    private static readonly ResourceId MarkupId = ResourceId.Parse("test::perk/markup");
    internal PlayerPropertyChecks() : base("test") { }

    private sealed class Markup : PerkDefinition
    {
        public Markup() : base(MarkupId) { }
        public override void Attach(Player player) => player.Properties.SetModifier(ShopPlayerProperties.SaleMultiplier, this, 1.25m);
        public override void Detach(Player player) => player.Properties.RemoveModifier(ShopPlayerProperties.SaleMultiplier, this);
    }
    private interface IScore : IComponent { int Score { get; } }
    private sealed class ScoreState : IScore, IHostStateComponent, IHostComponentLifetime
    {
        public int Score { get; set; }
        public int Releases, Reads, Writes;
        public string StateKey => "test::component/score";
        public JObject SaveState(IItemFactory factory) { Writes++; return new JObject { ["score"] = Score }; }
        public void RestoreState(JObject state, IItemFactory factory) { Score = (int)state["score"]; Reads++; }
        public void OnRemoved() => Releases++;
    }
    private static readonly ResourceId ScoreGuest = ResourceId.Parse("test::customer/score");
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
        plan.OnRegister(BuiltInFlows.Perks, w => w.Register(new Markup()));
        plan.OnRegister(BuiltInFlows.OutsideDestinations, w => w.Register(new OutsideDestinationDefinition(
            ResourceId.Parse("test::outside_destination/failed_entry"), "Test failed entry", _ => throw new ApplicationException("Test arrival"))));
    }

    internal static void Run(ContentRegistration content)
    {
        void Check(bool ok) { if (!ok) throw new InvalidOperationException("Player property and quotation contract"); }
        using var first = Player.CreateNew(content.Perks, new[] { MarkupId });
        using var second = Player.CreateNew(content.Perks);
        var visit = new ShopVisit(ResourceId.Parse("test::customer/buyer"));
        visit.Set<ITradeAbility>(new CustomerTradeAbility(visit, 1, new CustomerTrade((v,i) => 100, acceptsRetailMarkup:true), 20));
        using var item = content.ItemFactory.Create(ResourceId.Parse("ps::item/common_electronic"));
        long Quote(Player player)
        {
            var trade = new TradeSession(player, visit, _ => true);
            try { return TradeSystem.TryQuote(trade, visit, item, null, false, out var line) ? line.Price : -1; }
            finally { trade.Close(); }
        }
        Check(content.PlayerProperties.TryResolve<bool>(License.Id, out var license) && ReferenceEquals(license, License));
        Check(!content.PlayerProperties.TryResolve<int>(License.Id, out _));
        Check(Quote(first) == 150 && Quote(second) == 120);
        first.Properties.Set(ShopPlayerProperties.SaleMultiplier, 2m);
        first.Properties.Set(license, true);
        first.Properties.SetModifier(license, item, true);
        first.Properties.Set(license, false);
        Check(first.Properties.Get(license) && !second.Properties.Get(license));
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
            shop.QueueCustomer(queued);
            var score = (ScoreState)queued.Get<IScore>();
            score.Score = 37;
            using var otherShop = new ShopSession(restoredOwner, content.ItemFactory, content.Shop);
            otherShop.ReadData(shop.SaveData());
            Check(JToken.DeepEquals(otherShop.SaveData()["waiting"], shop.SaveData()["waiting"]));
            otherShop.SetShutterOpen(true);
            Check(otherShop.TryCallNextCustomer());
            var resumed = (ScoreState)otherShop.CurrentVisit.Get<IScore>();
            Check(resumed.Score == 37 && resumed.Reads == 1 && otherShop.TryDismissCustomer() && resumed.Releases == 1);
            shop.Dispose();
            Check(score.Releases == 1);
        }
        var snapshot = first.SaveData();
        snapshot["components"]["properties"]["missingmod::player_property/original"] = 34;
        IWritableBaseProperty<decimal> bound = null;
        using var restored = Player.Restore(content.Perks, JObject.Parse(snapshot.ToString()), assemble: player =>
            bound = player.Properties.GetProperty(ShopPlayerProperties.SaleMultiplier));
        Check(ReferenceEquals(bound, restored.Properties.GetProperty(ShopPlayerProperties.SaleMultiplier)) &&
            bound.BaseValue == 2m && bound.Value == 2.5m);
        Check(!restored.Properties.Get(license) && Quote(restored) == 300 && Quote(first) == 300);
        Check(restored.SaveData()["components"]["properties"].Value<int>("missingmod::player_property/original") == 34);
        Check(first.TryRemovePerk(MarkupId) && Quote(first) == 240 && Quote(restored) == 300);
        Check(second.TryAddPerk(MarkupId) && Quote(second) == 150);
        first.Properties.RemoveModifier(license, item);
        Check(!first.Properties.Get(license));
        const decimal precise = 1.0000000000000000000000000001m;
        first.Properties.Set(ShopPlayerProperties.SaleMultiplier, precise);
        using var exact = Player.Restore(content.Perks, JObject.Parse(first.SaveData().ToString()));
        Check(exact.Properties.Get(ShopPlayerProperties.SaleMultiplier) == precise);
    }
}
