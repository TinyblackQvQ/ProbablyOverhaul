using System;
using System.Collections.Generic;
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

public class ShopWaterSupply : IHostStateComponent, IShopWaterSourceSelector
{
    private static readonly ResourceId State = new("ps","component","water_supply");
    public static readonly ResourceId Fixture = StockItem.Item("faucet");
    public static readonly ResourceId DrainFixture = StockItem.Item("drain");
    public static readonly ResourceId Gutter = new("ps","network_upgrade","gutterflow_tap");
    public static readonly ResourceId Rust = new("ps","network_upgrade","rustwater_tap");
    public static int RustSourcePriority { get; } = 200;
    public static int GutterSourcePriority { get; } = 100;
    ResourceId IHostStateComponent.StateId => State;
    public IModifiableProperty<int> Tier { get; } = new ModifiableProperty<int>(0, Math.Max);
    public IWritableBaseProperty<int> GutterPurity { get; } = new ModifiableProperty<int>(8000, static (a, b) => checked(a + b));
    public IWritableBaseProperty<int> RustPurity { get; } = new ModifiableProperty<int>(9000, static (a, b) => checked(a + b));
    private readonly List<ShopWaterSourceEntry> sources = new();
    private ResourceId? selectedSource;
    private int sampledDay = 1;
    private I18n.I18n cachedTexts;
    private I18n.TextRef rustFixtureText, gutterFixtureText;

    private string ReadCachedText(I18n.I18n texts, bool rust)
    {
        if (texts == null) return "";
        if (!ReferenceEquals(cachedTexts, texts))
        {
            cachedTexts = texts;
            rustFixtureText = texts.Bind(Rust, "fixture");
            gutterFixtureText = texts.Bind(Gutter, "fixture");
        }
        return (rust ? rustFixtureText : gutterFixtureText)?.Value ?? "";
    }

    public event Action SourceChanged;
    public IReadOnlyList<ShopWaterSourceEntry> Sources => sources;
    public bool IsGutterflowSelected => ActiveEntry()?.Id.Equals(Gutter) == true;
    public ResourceId? ActiveSourceId => ActiveEntry()?.Id;
    public int Purity => ActiveEntry()?.ReadPurity() ?? GutterPurity.Value;

    public bool CanSwitch
    {
        get
        {
            int count = 0;
            for (int i = 0; i < sources.Count; i++)
                if (sources[i].IsAvailable() && ++count >= 2) return true;
            return false;
        }
    }

    public ShopWaterSupply() : this((I18n.I18n)null) { }

    public ShopWaterSupply(I18n.I18n texts)
    {
        if (texts != null) ReadCachedText(texts, true);
        sources.Add(new ShopWaterSourceEntry(Rust, () => RustPurity.Value, () => Tier.Value >= 2,
            t => ReadCachedText(t ?? cachedTexts, true)));
        sources.Add(new ShopWaterSourceEntry(Gutter, () => GutterPurity.Value, () => Tier.Value >= 1,
            t => ReadCachedText(t ?? cachedTexts, false)));
    }

    public ShopWaterSupply(ShopSession shop)
    {
        if (shop == null) throw new ArgumentNullException(nameof(shop));
        cachedTexts = shop.Texts;
        var registered = shop.Catalog.Results.Get(BuiltInFlows.ShopWaterSources);
        for (int i = 0; i < registered.Count; i++)
        {
            var def = registered[i];
            sources.Add(new ShopWaterSourceEntry(def.Id,
                () => def.ReadPurity.Value(shop),
                () => def.IsAvailable.Value(shop),
                _ => def.ReadFixtureText.Value(shop)));
        }
        GutterPurity.Changed += (_, _) => SourceChanged?.Invoke();
        RustPurity.Changed += (_, _) => SourceChanged?.Invoke();
    }

    public void RegisterSource(ShopWaterSourceEntry source)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        var activeBefore = ActiveSourceId;
        bool canSwitchBefore = CanSwitch;
        bool replaced = false;
        for (int i = 0; i < sources.Count; i++)
            if (sources[i].Id.Equals(source.Id)) { sources[i] = source; replaced = true; break; }
        if (!replaced) sources.Add(source);
        if ((replaced && activeBefore?.Equals(source.Id) == true) || !Nullable.Equals(activeBefore, ActiveSourceId) || canSwitchBefore != CanSwitch)
            SourceChanged?.Invoke();
    }

    public bool TrySelectSource(ResourceId sourceId)
    {
        ShopWaterSourceEntry match = null;
        for (int i = 0; i < sources.Count; i++)
            if (sources[i].Id.Equals(sourceId) && sources[i].IsAvailable()) { match = sources[i]; break; }
        if (match == null) return false;
        if (ActiveEntry()?.Id.Equals(match.Id) == true && selectedSource.HasValue) return true;
        selectedSource = match.Id;
        SourceChanged?.Invoke();
        return true;
    }

    public bool TryToggleSource()
    {
        var active = ActiveEntry();
        var available = new List<ShopWaterSourceEntry>(sources.Count);
        int currentIndex = -1;
        for (int i = 0; i < sources.Count; i++)
        {
            if (!sources[i].IsAvailable()) continue;
            if (ReferenceEquals(sources[i], active)) currentIndex = available.Count;
            available.Add(sources[i]);
        }
        if (available.Count < 2) return false;
        selectedSource = available[(currentIndex + 1) % available.Count].Id;
        SourceChanged?.Invoke();
        return true;
    }

    public string ReadActiveFixtureText(I18n.I18n texts) =>
        ActiveEntry()?.ReadFixtureText?.Invoke(texts) ?? "";

    internal void ResetToRustwater()
    {
        selectedSource = null;
        SourceChanged?.Invoke();
    }

    private ShopWaterSourceEntry ActiveEntry()
    {
        if (selectedSource is { } chosen)
        {
            for (int i = 0; i < sources.Count; i++)
                if (sources[i].Id.Equals(chosen) && sources[i].IsAvailable()) return sources[i];
        }
        for (int i = 0; i < sources.Count; i++)
            if (sources[i].IsAvailable()) return sources[i];
        return null;
    }

    private void StartDay(int day)
    {
        if (day != sampledDay)
        {
            GutterPurity.SetBase(GameplayRandom.Current.Next(8000,9000));
            RustPurity.SetBase(GameplayRandom.Current.Next(9000,9151));
            sampledDay = day;
        }
    }

    JObject IHostStateComponent.SaveState(IItemFactory factory)
    {
        var data = new JObject { ["day"]=sampledDay, ["gutter"]=GutterPurity.BaseValue, ["rust"]=RustPurity.BaseValue };
        if (selectedSource is { } chosen) data["source"] = chosen.FullId;
        return data;
    }
    void IHostStateComponent.RestoreState(JObject data, IItemFactory factory)
    {
        int day = data.Value<int>("day"), gutter = data.Value<int>("gutter"), rust = data.Value<int>("rust");
        if (day <= 0 || gutter is < 8000 or > 8999 || rust is < 9000 or > 9150)
            throw new ArgumentException("Invalid daily tap water.");
        string savedSource = data.Value<string>("source");
        selectedSource = string.IsNullOrEmpty(savedSource) ? null : ResourceId.Parse(savedSource);
        sampledDay = day;
        GutterPurity.SetBase(gutter);
        RustPurity.SetBase(rust);
    }

    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.ShopWaterSources, static w =>
        {
            var rustText = w.Texts.ForSource(Rust.Source).Bind(Rust, "fixture");
            var gutterText = w.Texts.ForSource(Gutter.Source).Bind(Gutter, "fixture");
            w.Register(new ShopWaterSourceDefinition(Rust, RustSourcePriority,
                static shop => shop.Get<ShopWaterSupply>().RustPurity.Value,
                static shop => shop.Get<ShopWaterSupply>().Tier.Value >= 2,
                _ => rustText.Value));
            w.Register(new ShopWaterSourceDefinition(Gutter, GutterSourcePriority,
                static shop => shop.Get<ShopWaterSupply>().GutterPurity.Value,
                static shop => shop.Get<ShopWaterSupply>().Tier.Value >= 1,
                _ => gutterText.Value));
        });
        plan.OnRegister(BuiltInFlows.NetworkUpgrades, w =>
        {
            w.OnShopCreated(shop =>
            {
                var supply = new ShopWaterSupply(shop);
                supply.SourceChanged += () =>
                {
                    if (shop.TryGet<ShopFacilities>(out var facilities) && facilities.TryGet(Fixture, out var fixture))
                        fixture.Components.NotifyInformationChanged();
                };
                shop.Set(supply);
                shop.Set<IShopWaterSourceSelector>(supply);
                shop.NightEnding += s => supply.StartDay(checked(s.Day + 1));
            });
            void Add(ResourceId id,int price,ResourceId prerequisite,int tier,Action<ShopSession> apply) =>
                w.Register(new NetworkUpgradeDefinition(id,w.Texts.Bind(id,"title"),price,prerequisites:new[] { prerequisite },
                    whileHeld:b => b.Contribute(b.Shop.Get<ShopWaterSupply>().Tier,tier), applyToShop:apply));
            Add(Gutter,250,Agriculture.FarmConnections.Water,1,Install);
            Add(Rust,350,Gutter,2,static shop => { Install(shop); shop.Get<ShopWaterSupply>().ResetToRustwater(); });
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
                b.Add<IItemContextActions>(tap);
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

    private sealed class Tap : ItemComponent, IShopFixture, IItemDropTarget, IItemContextActions
    {
        private static readonly ResourceId Sound = new("ps","sound","use_faucet");
        public bool CanRelocate => false;
        public ItemDropHandlers OnDropItem { get; }
        internal Tap() => OnDropItem = new ItemDropHandlers(this,Fill,CanFill);
        private ShopSession Shop => (Owner?.Components.Possession?.Owner as Player)?.Inventory?.Session;

        public void GetActions(IGameItem item, Player player, ICollection<ItemContextAction> actions)
        {
            if (Shop is not { } shop || !ReferenceEquals(shop.Player, player)) return;
            var selector = shop.Get<IShopWaterSourceSelector>();
            if (!selector.CanSwitch) return;
            actions.Add(new ItemContextAction(Dialogue.ItemActionText.Toggle, () =>
            {
                if (!selector.TryToggleSource()) return;
                ItemSound.Play(Owner, GameAudio.MechanicalClick);
                Owner.Components.NotifyInformationChanged();
            }));
        }
        private bool CanFill(IGameItem item) => Shop is {} shop &&
            shop.TryGet<IShopWaterSourceSelector>(out var selector) && selector.ActiveSourceId.HasValue &&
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
            var sample = WaterStock.SampleAtPurity(current.Catalog,free,1,shop.Get<IShopWaterSourceSelector>().Purity);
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
