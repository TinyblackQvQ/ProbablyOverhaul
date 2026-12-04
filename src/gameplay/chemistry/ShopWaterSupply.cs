using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Chemistry;

public sealed class ShopWaterSupply : IHostStateComponent
{
    private static readonly ResourceId State = new("ps","component","water_supply");
    internal static readonly ResourceId Fixture = StockItem.Item("faucet");
    internal static readonly ResourceId DrainFixture = StockItem.Item("drain");
    internal static readonly ResourceId Gutter = new("ps","network_upgrade","gutterflow_tap");
    internal static readonly ResourceId Rust = new("ps","network_upgrade","rustwater_tap");
    ResourceId IHostStateComponent.StateId => State;
    public IModifiableProperty<int> Tier { get; } = new ModifiableProperty<int>(0, Math.Max);
    private int sampledDay = 1, gutterPurity = 8000, rustPurity = 9000;

    public int Purity => Tier.Value >= 2 ? rustPurity : gutterPurity;

    private void StartDay(int day)
    {
        if (day != sampledDay)
        {
            gutterPurity = GameplayRandom.Current.Next(8000,9000);
            rustPurity = GameplayRandom.Current.Next(9000,9151);
            sampledDay = day;
        }
    }

    JObject IHostStateComponent.SaveState(IItemFactory factory) =>
        new() { ["day"]=sampledDay, ["gutter"]=gutterPurity, ["rust"]=rustPurity };
    void IHostStateComponent.RestoreState(JObject data, IItemFactory factory)
    {
        int day = data.Value<int>("day"), gutter = data.Value<int>("gutter"), rust = data.Value<int>("rust");
        if (day <= 0 || gutter is < 8000 or > 8999 || rust is < 9000 or > 9150)
            throw new ArgumentException("Invalid daily tap water.");
        sampledDay = day; gutterPurity = gutter; rustPurity = rust;
    }

    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.NetworkUpgrades, w =>
        {
            w.OnShopCreated(shop =>
            {
                var supply = new ShopWaterSupply();
                shop.Set(supply);
                shop.NightEnding += s => supply.StartDay(checked(s.Day + 1));
            });
            void Add(ResourceId id,int price,ResourceId prerequisite,int tier) =>
                w.Register(new NetworkUpgradeDefinition(id,w.Texts.Bind(id,"title"),price,prerequisites:new[] { prerequisite },
                    whileHeld:b => b.Contribute(b.Shop.Get<ShopWaterSupply>().Tier,tier), applyToShop:Install));
            Add(Gutter,250,Agriculture.FarmConnections.Water,1);
            Add(Rust,350,Gutter,2);
        });
        plan.OnRegister(BuiltInFlows.StartingScenarios,w => w.OnRunCreated(run => run.DayReady += InstallDrain));
        plan.OnRegister(BuiltInFlows.Items,w =>
        {
            StockItem.Define(w,"drain","Drain",0,"Items/items_furniture","drain",8,2,b =>
            {
                var drain = new Drain();
                b.Add<IShopFixture>(drain);
                b.Add<IItemDropTarget>(drain);
            },"protected_property");
            StockItem.Define(w,"faucet","Faucet",0,"Items/items_furniture","faucet1",10,5,b =>
            {
                var tap = new Tap();
                b.Add<IShopFixture>(tap);
                b.Add<IItemDropTarget>(tap);
            },"protected_property");
        });
    }

    private static void InstallDrain(GameRun run)
    {
        run.Shop.Get<ShopFacilities>().TryInstall(DrainFixture);
        run.DayReady -= InstallDrain;
    }

    private sealed class Drain : ItemComponent, IShopFixture, IItemDropTarget
    {
        private static readonly ResourceId Sound = new("ps","sound","dump_water");
        public bool CanRelocate => false;
        public ItemDropHandlers OnDropItem { get; }
        internal Drain() => OnDropItem = new ItemDropHandlers(this,Empty,CanEmpty);

        private bool CanEmpty(IGameItem item) => Owner?.Components.Possession?.Owner is Player player &&
            player.HeldItems.Contains(item) && (item.TryGet<ILiquidDiscardSource>(out var source)
                ? source.CanDiscard : item.TryGet<ILiquidContainer>(out var bottle) && bottle.Contents.Volume > 0);

        private bool Empty(IGameItem item)
        {
            if (!CanEmpty(item)) return false;
            if (item.TryGet<ILiquidDiscardSource>(out var source))
            {
                if (!source.TryDiscard()) return false;
            }
            else
            {
                var bottle = item.Get<ILiquidContainer>();
                if (!bottle.SetContents(new GameLiquid(bottle.Contents.Catalog,bottle.Contents.Temperature))) return false;
            }
            if (item.TryGet<IWaterQualityLabel>(out var label)) label.SetLabel(9850,false);
            ItemSound.Play(item,Sound);
            return true;
        }
    }

    internal static void Install(ShopSession shop) => shop.Get<ShopFacilities>().TryInstall(Fixture);

    private sealed class Tap : ItemComponent, IShopFixture, IItemDropTarget
    {
        private static readonly ResourceId Sound = new("ps","sound","use_faucet");
        public bool CanRelocate => false;
        public ItemDropHandlers OnDropItem { get; }
        internal Tap() => OnDropItem = new ItemDropHandlers(this,Fill,CanFill);
        private ShopSession Shop => (Owner?.Components.Possession?.Owner as Player)?.Inventory?.Session;
        private bool CanFill(IGameItem item) => Shop is {} shop && shop.Get<ShopWaterSupply>().Tier.Value > 0 &&
            shop.Player.HeldItems.Contains(item) && LiquidTransfer.AcceptsPour(item) &&
            item.TryGet<ILiquidContainer>(out var bottle) && item.TryGet<ILiquidCapacity>(out var cap) &&
            bottle.Contents.Volume < cap.Microlitres && WaterStock.Supports(bottle.Contents.Catalog);

        private bool Fill(IGameItem item)
        {
            if (!CanFill(item)) return false;
            var shop = Shop;
            var bottle = item.Get<ILiquidContainer>();
            var current = bottle.Contents;
            int free = checked((int)(item.Get<ILiquidCapacity>().Microlitres-current.Volume));
            var sample = WaterStock.SampleAtPurity(current.Catalog,free,1,shop.Get<ShopWaterSupply>().Purity);
            long declared = sample.GetAmount(sample.Catalog.Get(WaterStock.Water)) * 10000L;
            long volumeBeforeFilter = current.Volume + free;
            bool labeled = item.TryGet<IWaterQualityLabel>(out var label);
            if (labeled) declared += current.Volume * label.DisplayPurity;
            var wear = LiquidTransfer.FilterIncoming(item,sample);
            var mixed = LiquidThermodynamics.Mix(current,sample);
            if (!bottle.SetContents(mixed,() => { wear?.Invoke(); return true; })) return false;
            if (labeled) label.SetLabel(wear == null ? WaterStock.Purity(mixed) : (int)(declared / volumeBeforeFilter),false);
            ItemSound.Play(item,Sound);
            return true;
        }
    }
}
