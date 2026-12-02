using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Story;

namespace ProbablyOverhaul.NewGame;

/// <summary>Owns the opening choices and one player across scene changes.</summary>
public sealed class GameRun : Components.StatefulComponentHost
{
    private const int SnapshotVersion = 2;

    public StartingScenarioDefinition Scenario { get; }
    public DifficultyDefinition Difficulty { get; }
    public bool SkipIntro { get; }
    public bool Endless { get; }
    public Player Player { get; }
    public ShopSession Shop { get; private set; }
    private RunEffectBinding effects;
    private bool binding;
    public int Day { get; private set; } = 1;
    public string Ending { get; private set; }
    internal void Finish(string ending) => Ending ??= ending ?? throw new ArgumentNullException(nameof(ending));
    internal bool CanResumeAfterPurchase => Shop.Lease?.Purchased == true &&
        (Ending == "buyout" || Ending == ShopLease.MortgagePaid.FullId);
    internal bool ResumeAfterPurchase()
    {
        if (!CanResumeAfterPurchase) return false;
        Ending = null;
        return true;
    }
    public WorldMarketCalendar Market { get; }
    public StoryProgress Stories => Get<StoryProgress>();
    internal void SetDay(int day)
    {
        if (day < 1 || day > int.MaxValue - 14) throw new ArgumentOutOfRangeException(nameof(day));
        Day = day;
        Market.BeginDay(day, SkipIntro, Shop);
        Shop.ReceiveMarketOrders(Market);
    }
    internal void AdvanceDay()
    {
        Day = checked(Day + 1);
        Player.AdvanceDay();
        Market.BeginDay(Day, SkipIntro, Shop);
        Shop.ReceiveMarketOrders(Market);
    }

    private GameRun(StartingScenarioDefinition scenario, DifficultyDefinition difficulty, bool skipIntro, bool endless, Player player, WorldMarketCalendar market)
    {
        Market = market ?? new WorldMarketCalendar();
        Scenario = scenario;
        Difficulty = difficulty;
        SkipIntro = skipIntro;
        Endless = endless;
        Player = player;
    }

    public static GameRun Create(NewGameRequest request, ContentRegistration content, Func<GameRun, ShopSession> createShop = null)
        => Create(request, content, createShop, null);

    public static GameRun Create(NewGameRequest request, ContentRegistration content, Func<GameRun, ShopSession> createShop, WorldMarketCalendar sharedMarket)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (content == null) throw new ArgumentNullException(nameof(content));
        var scenario = content.NewGame.GetScenario(request.Scenario.Id);
        var difficulty = content.NewGame.GetDifficulty(request.Difficulty.Id);
        if (!ReferenceEquals(scenario, request.Scenario) || !ReferenceEquals(difficulty, request.Difficulty))
            throw new ArgumentException("Opening choices must come from this content registry.", nameof(request));
        if (sharedMarket != null && sharedMarket.Day != 1) throw new ArgumentException("A new store starts on day one.", nameof(sharedMarket));
        var player = Player.Assemble(content.Perks, request.Perks, scenario.AssemblePlayer);
        player.Reputation.Definitions = content.Shop.Factions;
        var run = new GameRun(scenario, difficulty, request.SkipIntro, request.Endless, player, sharedMarket);
        try
        {
            content.NewGame.Assemble(run);
            run.CreateShop(content, createShop);
            difficulty.InitializeNew?.Invoke(run);
            // Apply the confirmed perks even if an initializer grants another perk.
            foreach (var id in request.Perks) content.Perks.Get(id).BeforeStartingItems?.Invoke(run);
            content.NewGame.Start(run);
            scenario.InitializeNew?.Invoke(run);
            foreach (var id in request.Perks)
            {
                var perk = content.Perks.Get(id);
                perk.InitializeNew(player);
                perk.AfterStartingItems?.Invoke(run);
            }
            run.Market.BeginDay(run.Day, run.SkipIntro, run.Shop);
            run.Shop.ReceiveMarketOrders(run.Market);
            return run;
        }
        catch { run.Dispose(); throw; }
    }

    private void CreateShop(ContentRegistration content, Func<GameRun, ShopSession> create)
    {
        var shop = create == null ? ShopSession.ForRun(this, content, ShopSession.StoreScene,
            storageWidth: Player.ShopStorage?.Width ?? 0, storageHeight: Player.ShopStorage?.Height ?? 10) : create(this);
        if (shop == null || !shop.BelongsTo(this)) throw new InvalidOperationException("Expected a shop created for this run.");
        Shop = shop;
    }

    public static GameRun Restore(JObject data, ContentRegistration content, Func<GameRun, ShopSession> createShop = null)
        => Restore(data, content, createShop, null);

    public static GameRun Restore(JObject data, ContentRegistration content, Func<GameRun, ShopSession> createShop, WorldMarketCalendar sharedMarket)
    {
        if (content == null) throw new ArgumentNullException(nameof(content));
        return content.ItemFactory.WithSharedReferences(snapshot => Restore(data, content, createShop, sharedMarket, snapshot));
    }

    private static GameRun Restore(JObject data, ContentRegistration content, Func<GameRun, ShopSession> createShop,
        WorldMarketCalendar sharedMarket, IItemFactory snapshot)
    {
        var catalog = content.NewGame;
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (!catalog.IsReady) throw new InvalidOperationException("Publish new game definitions before loading a run.");
        if (data["version"]?.Type != JTokenType.Integer || data.Value<int>("version") != SnapshotVersion ||
            data["scenario"]?.Type != JTokenType.String || data["difficulty"]?.Type != JTokenType.String ||
            data["skipIntro"]?.Type != JTokenType.Boolean || data["endless"]?.Type != JTokenType.Boolean ||
            !(data["player"] is JObject player))
            throw new ArgumentException("Unsupported or incomplete run snapshot.", nameof(data));

        if (player["inventory"] is not JObject || data["shop"] is not JObject shop)
            throw new ArgumentException("Expected separate player inventory and shop fixtures.", nameof(data));

        var scenario = catalog.GetScenario(ResourceId.Parse(data.Value<string>("scenario")));
        var difficulty = catalog.GetDifficulty(ResourceId.Parse(data.Value<string>("difficulty")));
        if (data["day"] != null && (data["day"].Type != JTokenType.Integer || data.Value<int>("day") < 1) ||
            data["story"] != null && !(data["story"] is JObject))
            throw new ArgumentException("Invalid run day or story progress.", nameof(data));
        if (sharedMarket != null && sharedMarket.Day != (data.Value<int?>("day") ?? 1))
            throw new ArgumentException("Store and world must be on the same day.", nameof(sharedMarket));
        var restoredPlayer = Player.Restore(content.Perks, player, content.ItemFactory, scenario.AssemblePlayer, snapshot);
        restoredPlayer.Reputation.Definitions = content.Shop.Factions;
        var run = new GameRun(scenario, difficulty, data.Value<bool>("skipIntro"), data.Value<bool>("endless"), restoredPlayer, sharedMarket)
        { Day = data.Value<int?>("day") ?? 1, Ending = data.Value<string>("ending") };
        try
        {
            if (sharedMarket == null) run.Market.Restore(data["market"] as JObject, run.Day, content.Shop);
            catalog.Assemble(run);
            run.Stories.ReadSnapshot((JObject)data["story"]);
            run.ReadComponentState(data["components"], snapshot);
            run.CreateShop(content, createShop);
            run.Shop.ReadData(shop, snapshot);
            run.Shop.ReceiveMarketOrders(run.Market);
            return run;
        }
        catch { run.Dispose(); throw; }
    }

    public void Mount(ItemRuntimeContext runtime)
    {
        if (runtime == null) throw new ArgumentNullException(nameof(runtime));
        runtime.RequireMainThread();
        if (binding) throw new InvalidOperationException("Run binding is already in progress.");
        if (effects != null)
        {
            if (!ReferenceEquals(effects.Runtime, runtime)) throw new InvalidOperationException("Unmount the run before changing runtime.");
            return;
        }
        binding = true;
        try
        {
            Player.Mount(runtime);
            effects = new RunEffectBinding(this, runtime);
            try { Difficulty.BindEffects?.Invoke(effects); }
            finally { effects.Seal(); }
        }
        catch { ReleaseEffects(); throw; }
        finally { binding = false; }
    }

    public void Unmount()
    {
        if (binding) throw new InvalidOperationException("Run binding is already in progress.");
        effects?.Runtime.RequireMainThread();
        binding = true;
        try { ReleaseEffects(); }
        finally { binding = false; }
    }

    private void ReleaseEffects()
    {
        effects?.Release();
        effects = null;
        Player.Unmount();
    }

    public JObject SaveData() => Shop.ItemFactory.WithSharedReferences(snapshot =>
    {
        var data = new JObject
        {
            ["version"] = SnapshotVersion,
            ["scenario"] = Scenario.Id.FullId,
            ["difficulty"] = Difficulty.Id.FullId,
            ["skipIntro"] = SkipIntro,
            ["endless"] = Endless,
            ["day"] = Day,
            ["market"] = Market.Save(),
            ["ending"] = Ending,
            ["story"] = Stories.SaveData()
        };
        WriteComponentState(data, snapshot);
        data["player"] = Player.SaveData(snapshot);
        data["shop"] = Shop.SaveData(snapshot);
        return data;
    });

    private bool disposed;
    protected override void RequireComponentChange()
    {
        base.RequireComponentChange();
        Player.Runtime?.RequireMainThread();
    }

    public override void Dispose()
    {
        if (disposed) return;
        TryGet<StoryProgress>(out var stories);
        stories?.RequireIdle();
        Shop?.Dispose();
        stories?.Close();
        Unmount();
        try { base.Dispose(); }
        finally { Player.Dispose(); disposed = true; }
    }
}
