using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.NewGame;

/// <summary>Owns the opening choices and one player across scene changes.</summary>
public sealed class GameRun : Components.StatefulComponentHost
{
    private const int SnapshotVersion = 3;

    public StartingScenarioDefinition Scenario { get; }
    public DifficultyDefinition Difficulty { get; }
    public string CustomDifficultyCode { get; }
    public bool AchievementsDisabledForRun => Difficulty.AchievementsDisabledForRun;
    public IReadOnlyList<ResourceId> StartingPerks { get; private set; } = Array.Empty<ResourceId>();
    public bool SkipIntro { get; }
    public bool Endless { get; }
    public Player Player { get; }
    public ShopSession Shop { get; private set; }
    private RunEffectBinding effects;
    private bool binding;
    public int Day { get; private set; } = 1;
    public string Ending { get; private set; }
    internal void Finish(string ending) => Ending ??= ending ?? throw new ArgumentNullException(nameof(ending));
    /// <summary>Clear only the ending the caller has finished handling.</summary>
    public bool TryResume(string expectedEnding)
    {
        Player.RequireAccess();
        if (expectedEnding == null || Ending != expectedEnding) return false;
        Ending = null;
        return true;
    }
    public IRunWorldCalendar Calendar { get; }
    /// <summary>Fires for this store after its calendar is ready, including after a restore into a shared world.</summary>
    public event Action<GameRun> DayReady;
    private void BeginDay()
    {
        Calendar?.BeginDay(this);
        DayReady?.Invoke(this);
    }
    /// <summary>Validate that this run can close before any scene or player is torn down.</summary>
    public event Action CheckingClose;
    internal void SetDay(int day)
    {
        if (day < 1 || day > int.MaxValue - 14) throw new ArgumentOutOfRangeException(nameof(day));
        Day = day;
        BeginDay();
    }
    internal void AdvanceDay()
    {
        Day = checked(Day + 1);
        Player.AdvanceDay();
        BeginDay();
    }

    private GameRun(StartingScenarioDefinition scenario, DifficultyDefinition difficulty, string customDifficultyCode, bool skipIntro, bool endless, Player player, IRunWorldCalendar calendar)
    {
        Calendar = calendar;
        Scenario = scenario;
        Difficulty = difficulty;
        CustomDifficultyCode = customDifficultyCode;
        SkipIntro = skipIntro;
        Endless = endless;
        Player = player;
    }

    private static (DifficultyDefinition Difficulty, string Code) ResolveDifficulty(NewGameCatalog catalog, DifficultyDefinition difficulty, string code, bool collapseExactMatch)
    {
        if (catalog.GetDifficultyResolver(difficulty.Id) is { } resolver)
        {
            var resolved = resolver(code, catalog, collapseExactMatch);
            if (resolved.Resolved != null) return resolved;
            return (difficulty, string.IsNullOrWhiteSpace(code) ? null : code);
        }
        return (difficulty, collapseExactMatch ? null : code);
    }

    public static GameRun Create(NewGameRequest request, IRunContent content, Func<GameRun, ShopSession> createShop = null)
        => Create(request, content, createShop, null);

    public static GameRun Create(NewGameRequest request, IRunContent content, Func<GameRun, ShopSession> createShop, IRunWorldCalendar sharedCalendar)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (content == null) throw new ArgumentNullException(nameof(content));
        var scenario = content.NewGame.GetScenario(request.Scenario.Id);
        var difficulty = content.NewGame.GetDifficulty(request.Difficulty.Id);
        if (!ReferenceEquals(scenario, request.Scenario) || !ReferenceEquals(difficulty, request.Difficulty))
            throw new ArgumentException("Opening choices must come from this content registry.", nameof(request));
        if (sharedCalendar != null && sharedCalendar.Day != 1) throw new ArgumentException("A new store starts on day one.", nameof(sharedCalendar));
        (difficulty, string customCode) = ResolveDifficulty(content.NewGame, difficulty, request.CustomDifficultyCode, collapseExactMatch: true);
        var calendar = sharedCalendar ?? content.NewGame.CreateCalendar?.Invoke();
        var player = Player.Assemble(content.Perks, request.Perks, scenario.AssemblePlayer.Value);
        var run = new GameRun(scenario, difficulty, customCode, request.SkipIntro, request.Endless, player, calendar)
        { StartingPerks = Array.AsReadOnly(request.Perks.ToArray()) };
        try
        {
            content.NewGame.Assemble(run);
            run.CreateShop(content, createShop);
            difficulty.InitializeNew.Value(run);
            // Apply the confirmed perks even if an initializer grants another perk.
            foreach (var id in request.Perks) content.Perks.Get(id).BeforeStartingItems.Value(run);
            content.NewGame.Start(run);
            scenario.InitializeNew.Value(run);
            foreach (var id in request.Perks)
            {
                var perk = content.Perks.Get(id);
                perk.InitializeNew.Value(player);
                perk.AfterStartingItems.Value(run);
            }
            run.BeginDay();
            return run;
        }
        catch { run.Dispose(); throw; }
    }

    private void CreateShop(IRunContent content, Func<GameRun, ShopSession> create)
    {
        var shop = create == null ? ShopSession.ForRun(this, content, ShopSession.StoreScene,
            storageWidth: Player.Inventory?.Width ?? 0, storageHeight: Player.Inventory?.Height ?? 10) : create(this);
        if (shop == null || !shop.BelongsTo(this)) throw new InvalidOperationException("Expected a shop created for this run.");
        Shop = shop;
    }

    public static GameRun Restore(JObject data, IRunContent content, Func<GameRun, ShopSession> createShop = null)
        => Restore(data, content, createShop, null);

    public static GameRun Restore(JObject data, IRunContent content, Func<GameRun, ShopSession> createShop, IRunWorldCalendar sharedCalendar)
    {
        if (content == null) throw new ArgumentNullException(nameof(content));
        return content.ItemFactory.WithSharedReferences(snapshot => Restore(data, content, createShop, sharedCalendar, snapshot));
    }

    private static GameRun Restore(JObject data, IRunContent content, Func<GameRun, ShopSession> createShop,
        IRunWorldCalendar sharedCalendar, IItemFactory snapshot)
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
        var customCodeToken = data["customDifficultyCode"];
        if (customCodeToken != null && customCodeToken.Type != JTokenType.Null && customCodeToken.Type != JTokenType.String)
            throw new ArgumentException("Invalid custom difficulty code.", nameof(data));
        (difficulty, string customCode) = ResolveDifficulty(catalog, difficulty, customCodeToken?.Type == JTokenType.String ? customCodeToken.Value<string>() : null, collapseExactMatch: false);
        if (data["day"] != null && (data["day"].Type != JTokenType.Integer || data.Value<int>("day") < 1))
            throw new ArgumentException("Invalid run day.", nameof(data));
        if (sharedCalendar != null && sharedCalendar.Day != (data.Value<int?>("day") ?? 1))
            throw new ArgumentException("Store and world must be on the same day.", nameof(sharedCalendar));
        var world = sharedCalendar ?? catalog.CreateCalendar?.Invoke();
        var restoredPlayer = Player.Restore(content.Perks, player, content.ItemFactory, scenario.AssemblePlayer.Value, snapshot);
        var run = new GameRun(scenario, difficulty, customCode, data.Value<bool>("skipIntro"), data.Value<bool>("endless"), restoredPlayer, world)
        { Day = data.Value<int?>("day") ?? 1, Ending = data.Value<string>("ending") };
        try
        {
            if (data["startingPerks"] is JArray initial)
            {
                var selected = initial.Select(t => t.Type == JTokenType.String ? ResourceId.Parse((string)t) :
                    throw new ArgumentException("Invalid starting perk ID in run snapshot.")).ToArray();
                if (selected.Any(id => id.Kind != "perk") || selected.Distinct().Count() != selected.Length)
                    throw new ArgumentException("Invalid starting perk list in run snapshot.");
                run.StartingPerks = Array.AsReadOnly(selected);
            }
            else if (data["startingPerks"] != null) throw new ArgumentException("Invalid starting perk list in run snapshot.");
            if (sharedCalendar == null && run.Calendar is { } calendar) calendar.Restore((JObject)data[calendar.SnapshotKey], run.Day);
            catalog.Assemble(run);
            run.ReadComponentState(data["components"], snapshot);
            run.CreateShop(content, createShop);
            run.Shop.ReadData(shop, snapshot);
            run.DayReady?.Invoke(run);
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
            try { Difficulty.BindEffects.Value(effects); }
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
        try
        {
            effects?.Release();
            effects = null;
        }
        catch (Exception runError)
        {
            try { Player.Unmount(); }
            catch (Exception playerError) { throw new AggregateException(runError, playerError); }
            throw;
        }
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
            ["ending"] = Ending
        };
        if (!string.IsNullOrEmpty(CustomDifficultyCode)) data["customDifficultyCode"] = CustomDifficultyCode;
        if (Calendar != null) data.Add(Calendar.SnapshotKey, Calendar.Save());
        WriteComponentState(data, snapshot);
        data["startingPerks"] = new JArray(StartingPerks.Select(id => id.FullId));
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
        CheckingClose?.Invoke();
        Shop?.Dispose();
        Unmount();
        try { base.Dispose(); }
        finally { Player.Dispose(); disposed = true; }
    }
}
