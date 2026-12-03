using System;
using System.Collections.Generic;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.NewGame;

public sealed class StartingScenarioDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public TextRef Title { get; }
    public TextRef Description { get; }
    public bool IsAvailable { get; }
    public ResourceId? Icon { get; set; }
    public TextRef Tag { get; set; }
    public IReadOnlyList<TextRef> StartingDetails { get; set; }
    public bool ForceSkipIntro { get; }
    public bool ConfirmOnFirstRun { get; }
    internal Action<GameRun> InitializeNew { get; }
    internal Action<Player> AssemblePlayer { get; }

    public StartingScenarioDefinition(ResourceId id, TextRef title = null, TextRef description = null,
        bool isAvailable = true, bool forceSkipIntro = false, bool confirmOnFirstRun = false,
        Action<GameRun> initializeNew = null, Action<Player> assemblePlayer = null)
    {
        if (id.Kind != "scenario") throw new ArgumentException("A starting scenario ID is required.", nameof(id));
        Id = id;
        Title = title;
        Description = description;
        IsAvailable = isAvailable;
        ForceSkipIntro = forceSkipIntro;
        ConfirmOnFirstRun = confirmOnFirstRun;
        InitializeNew = initializeNew;
        AssemblePlayer = assemblePlayer;
    }
}

/// <summary>Effects selected for the entire run and installed at runtime mount.</summary>
public sealed class DifficultyDefinition : IContentDefinition
{
    internal Action<RunEffectBinding> BindEffects { get; }
    internal Action<GameRun> InitializeNew { get; }
    public ResourceId Id { get; }
    public TextRef Title { get; }
    public TextRef Description { get; }

    public ResourceId? Icon { get; set; }
    public IReadOnlyList<TextRef> RuleDescriptions { get; set; }

    public int PropertyBasePrice { get; set; } = 12000;
    public decimal MortgageDownShare { get; set; } = .15m;
    public int MortgageWeeks { get; set; } = 12;
    public int MortgageInterest { get; set; } = 50;
    public int PropertyDailyStep { get; set; } = 50;
    public int PropertyIncreaseCap { get; set; } = 5000;
    public decimal UpgradePriceMultiplier { get; set; } = 1;
    public int PowerMultiplier { get; set; } = 1;
    public int InitialPowerBonus { get; set; }
    public int InitialJanitorialBonus { get; set; }
    public int InitialInsuranceBonus { get; set; }
    public int InsuranceMultiplier { get; set; } = 1;
    public int AppraisalFeeMultiplier { get; set; } = 1;
    public decimal AppraisalProgressGain { get; set; } = 1;
    public decimal AppraisalProgressLoss { get; set; } = 1;
    public bool ImpostorTell { get; set; } = true;
    public int FirstPurchaseDiscountPercent { get; set; } = 75;
    public int InventorMarkup { get; set; } = 15;
    public int RetiredSupplierMarkup { get; set; } = 15;
    public int SupplierMarkupMultiplier { get; set; } = 1;
    public int MerchantPurchaseDiscount { get; set; } = 15;
    public int NetworkIntroFavor { get; set; } = 200;
    public decimal TradeFavorRate { get; set; } = .05m;
    public decimal ServiceFavorRefund { get; set; } = .5m;
    public int AugKillPresenceDrop { get; set; } = 25;
    public int AugEscapePresenceRise { get; set; } = 10;
    public int LouDemandValue { get; set; } = 750;
    public int BusinessPermitFee { get; set; } = 1500;
    public int RetailMarkupPercent { get; }

    public DifficultyDefinition(ResourceId id, Action<RunEffectBinding> bindEffects = null,
        TextRef title = null, TextRef description = null, Action<GameRun> initializeNew = null, int retailMarkupPercent = 0)
    {
        if (retailMarkupPercent < 0) throw new ArgumentOutOfRangeException(nameof(retailMarkupPercent));
        RetailMarkupPercent = retailMarkupPercent;
        if (id.Kind != "difficulty") throw new ArgumentException("A difficulty ID is required.", nameof(id));
        Id = id;
        Title = title;
        Description = description;
        BindEffects = bindEffects;
        InitializeNew = initializeNew;
    }
}

public sealed class RunEffectBinding : RuntimeEffectBinding
{
    public GameRun Run { get; }
    internal RunEffectBinding(GameRun run, ItemRuntimeContext runtime) : base(runtime) => Run = run;
}

public sealed class NewGameCatalog
{
    private readonly List<StartingScenarioDefinition> scenarios = new List<StartingScenarioDefinition>();
    private readonly List<DifficultyDefinition> difficulties = new List<DifficultyDefinition>();
    public IReadOnlyList<StartingScenarioDefinition> Scenarios { get; }
    public IReadOnlyList<DifficultyDefinition> Difficulties { get; }
    public bool IsReady { get; private set; }
    public int StartingPerkBudget { get; internal set; } = NewGameSetup.PointBudget;

    internal Func<IRunWorldCalendar> CreateCalendar { get; set; }
    private Action<GameRun> onStartingRun;
    private Action<GameRun> onRunCreated;
    internal void OnRunCreated(Action<GameRun> assemble) => onRunCreated += assemble;
    internal void Assemble(GameRun run) => onRunCreated?.Invoke(run);
    internal void OnStartingRun(Action<GameRun> initialize) => onStartingRun += initialize;
    internal void Start(GameRun run) => onStartingRun?.Invoke(run);

    internal NewGameCatalog()
    {
        Scenarios = scenarios.AsReadOnly();
        Difficulties = difficulties.AsReadOnly();
    }

    internal void Register(StartingScenarioDefinition definition) => Register(scenarios, definition);
    internal void Register(DifficultyDefinition definition) => Register(difficulties, definition);

    private void Register<T>(List<T> definitions, T definition) where T : class, IContentDefinition
    {
        if (IsReady) throw new InvalidOperationException("New game registration has ended.");
        for (int i = 0; i < definitions.Count; i++)
            if (definitions[i].Id.Equals(definition.Id)) { definitions[i] = definition; return; }
        definitions.Add(definition);
    }

    public StartingScenarioDefinition GetScenario(ResourceId id) => Get(Scenarios, id);
    public DifficultyDefinition GetDifficulty(ResourceId id) => Get(Difficulties, id);

    private static T Get<T>(IReadOnlyList<T> definitions, ResourceId id) where T : IContentDefinition
    {
        for (int i = 0; i < definitions.Count; i++)
            if (definitions[i].Id.Equals(id)) return definitions[i];
        throw new KeyNotFoundException("New game definition not registered: " + id);
    }

    internal void Publish() => IsReady = true;
}

public static class StartingScenarioRegistration
{
    /// <summary>Initialize shared new-game content after starting perks prepare the player and before the chosen scenario runs.</summary>
    public static void OnStartingRun(this Content.DefinitionWriter<StartingScenarioDefinition> writer, Action<GameRun> initialize)
    {
        writer.RequireActive();
        writer.NewGame.OnStartingRun(initialize ?? throw new ArgumentNullException(nameof(initialize)));
    }

    /// <summary>Set the point allowance for new drafts in this catalog, during scenario registration.</summary>
    public static void SetStartingPerkBudget(this Content.DefinitionWriter<StartingScenarioDefinition> writer, int points)
    {
        writer.RequireActive();
        if (points < 0) throw new ArgumentOutOfRangeException(nameof(points));
        writer.NewGame.StartingPerkBudget = points;
    }
}
