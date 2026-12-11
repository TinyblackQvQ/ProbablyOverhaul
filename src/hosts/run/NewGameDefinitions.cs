using System;
using ProbablyOverhaul.Content;
using System.Collections.Generic;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.NewGame;

public sealed class StartingScenarioDefinition : FunctionDefinition
{
    private ResourceId? icon;
    private TextRef tag;
    private IReadOnlyList<TextRef> startingDetails;
    private bool includeStandardDossier = true;
    private bool includeStandardSupplies = true;

    public TextRef Title { get; }
    public TextRef Description { get; }
    public bool IsAvailable { get; }
    public ResourceId? Icon { get => icon; set { RequireEditable(); icon = value; } }
    public TextRef Tag { get => tag; set { RequireEditable(); tag = value; } }
    public IReadOnlyList<TextRef> StartingDetails { get => startingDetails; set { RequireEditable(); startingDetails = value == null ? null : new List<TextRef>(value).AsReadOnly(); } }
    public bool ForceSkipIntro { get; }
    public bool ConfirmOnFirstRun { get; }
    /// <summary>When true (default), base game opening grants the standard dossier documents (mentor contract, skip-intro cards and handbook).</summary>
    public bool IncludeStandardDossier { get => includeStandardDossier; set { RequireEditable(); includeStandardDossier = value; } }
    /// <summary>When true (default), base game opening grants standard starter tools, guides and cassettes (opted out by minimalist starts such as Rock Bottom).</summary>
    public bool IncludeStandardSupplies { get => includeStandardSupplies; set { RequireEditable(); includeStandardSupplies = value; } }
    public HandlerSlot<Action<GameRun>> InitializeNew { get; }
    public HandlerSlot<Action<Player>> AssemblePlayer { get; }

    public StartingScenarioDefinition(ResourceId id, TextRef title = null, TextRef description = null,
        bool isAvailable = true, bool forceSkipIntro = false, bool confirmOnFirstRun = false,
        Action<GameRun> initializeNew = null, Action<Player> assemblePlayer = null) : base(id)
    {
        if (id.Kind != "scenario") throw new ArgumentException("A starting scenario ID is required.", nameof(id));
        Title = title;
        Description = description;
        IsAvailable = isAvailable;
        ForceSkipIntro = forceSkipIntro;
        ConfirmOnFirstRun = confirmOnFirstRun;
        InitializeNew = DefineFunction(initializeNew ?? (static _ => { }), nameof(InitializeNew));
        AssemblePlayer = DefineFunction(assemblePlayer ?? (static _ => { }), nameof(AssemblePlayer));
    }
}

/// <summary>Effects selected for the entire run and installed at runtime mount.</summary>
public sealed class DifficultyDefinition : FunctionDefinition
{
    private ResourceId? icon;
    private IReadOnlyList<TextRef> ruleDescriptions;
    private int propertyBasePrice = 12000;
    private decimal mortgageDownShare = .15m;
    private int mortgageWeeks = 12;
    private int mortgageInterest = 50;
    private int propertyDailyStep = 50;
    private int propertyIncreaseCap = 5000;
    private decimal upgradePriceMultiplier = 1;
    private int powerMultiplier = 1;
    private int initialPowerBonus;
    private int initialJanitorialBonus;
    private int initialInsuranceBonus;
    private int insuranceMultiplier = 1;
    private int appraisalFeeMultiplier = 1;
    private decimal appraisalProgressGain = 1;
    private decimal appraisalProgressLoss = 1;
    private bool impostorTell = true;
    private int firstPurchaseDiscountPercent = 75;
    private int inventorMarkup = 15;
    private int retiredSupplierMarkup = 15;
    private int scalperMarkupBase = 15;
    private float scalperMarkupPerDay = 1f;
    private int supplierMarkupMultiplier = 1;
    private int merchantPurchaseDiscount = 15;
    private int networkIntroFavor = 200;
    private decimal tradeFavorRate = .05m;
    private decimal serviceFavorRefund = .5m;
    private int augKillPresenceDrop = 25;
    private int augEscapePresenceRise = 10;
    private int louDemandValue = 750;
    private int businessPermitFee = 1500;

    public HandlerSlot<Action<RunEffectBinding>> BindEffects { get; }
    public HandlerSlot<Action<GameRun>> InitializeNew { get; }
    public TextRef Title { get; }
    public TextRef Description { get; }

    public ResourceId? Icon { get => icon; set { RequireEditable(); icon = value; } }
    public IReadOnlyList<TextRef> RuleDescriptions { get => ruleDescriptions; set { RequireEditable(); ruleDescriptions = value == null ? null : new List<TextRef>(value).AsReadOnly(); } }

    public int PropertyBasePrice { get => propertyBasePrice; set { RequireEditable(); propertyBasePrice = value; } }
    public decimal MortgageDownShare { get => mortgageDownShare; set { RequireEditable(); mortgageDownShare = value; } }
    public int MortgageWeeks { get => mortgageWeeks; set { RequireEditable(); mortgageWeeks = value; } }
    public int MortgageInterest { get => mortgageInterest; set { RequireEditable(); mortgageInterest = value; } }
    public int PropertyDailyStep { get => propertyDailyStep; set { RequireEditable(); propertyDailyStep = value; } }
    public int PropertyIncreaseCap { get => propertyIncreaseCap; set { RequireEditable(); propertyIncreaseCap = value; } }
    public decimal UpgradePriceMultiplier { get => upgradePriceMultiplier; set { RequireEditable(); upgradePriceMultiplier = value; } }
    public int PowerMultiplier { get => powerMultiplier; set { RequireEditable(); powerMultiplier = value; } }
    public int InitialPowerBonus { get => initialPowerBonus; set { RequireEditable(); initialPowerBonus = value; } }
    public int InitialJanitorialBonus { get => initialJanitorialBonus; set { RequireEditable(); initialJanitorialBonus = value; } }
    public int InitialInsuranceBonus { get => initialInsuranceBonus; set { RequireEditable(); initialInsuranceBonus = value; } }
    public int InsuranceMultiplier { get => insuranceMultiplier; set { RequireEditable(); insuranceMultiplier = value; } }
    public int AppraisalFeeMultiplier { get => appraisalFeeMultiplier; set { RequireEditable(); appraisalFeeMultiplier = value; } }
    public decimal AppraisalProgressGain { get => appraisalProgressGain; set { RequireEditable(); appraisalProgressGain = value; } }
    public decimal AppraisalProgressLoss { get => appraisalProgressLoss; set { RequireEditable(); appraisalProgressLoss = value; } }
    public bool ImpostorTell { get => impostorTell; set { RequireEditable(); impostorTell = value; } }
    public int FirstPurchaseDiscountPercent { get => firstPurchaseDiscountPercent; set { RequireEditable(); firstPurchaseDiscountPercent = value; } }
    public int InventorMarkup { get => inventorMarkup; set { RequireEditable(); inventorMarkup = value; } }
    public int RetiredSupplierMarkup { get => retiredSupplierMarkup; set { RequireEditable(); retiredSupplierMarkup = value; } }
    public int ScalperMarkupBase { get => scalperMarkupBase; set { RequireEditable(); scalperMarkupBase = value; } }
    public float ScalperMarkupPerDay { get => scalperMarkupPerDay; set { RequireEditable(); scalperMarkupPerDay = value; } }
    public int SupplierMarkupMultiplier { get => supplierMarkupMultiplier; set { RequireEditable(); supplierMarkupMultiplier = value; } }
    public int MerchantPurchaseDiscount { get => merchantPurchaseDiscount; set { RequireEditable(); merchantPurchaseDiscount = value; } }
    public int NetworkIntroFavor { get => networkIntroFavor; set { RequireEditable(); networkIntroFavor = value; } }
    public decimal TradeFavorRate { get => tradeFavorRate; set { RequireEditable(); tradeFavorRate = value; } }
    public decimal ServiceFavorRefund { get => serviceFavorRefund; set { RequireEditable(); serviceFavorRefund = value; } }
    public int AugKillPresenceDrop { get => augKillPresenceDrop; set { RequireEditable(); augKillPresenceDrop = value; } }
    public int AugEscapePresenceRise { get => augEscapePresenceRise; set { RequireEditable(); augEscapePresenceRise = value; } }
    public int LouDemandValue { get => louDemandValue; set { RequireEditable(); louDemandValue = value; } }
    public int BusinessPermitFee { get => businessPermitFee; set { RequireEditable(); businessPermitFee = value; } }
    public int RetailMarkupPercent { get; }

    public DifficultyDefinition(ResourceId id, Action<RunEffectBinding> bindEffects = null,
        TextRef title = null, TextRef description = null, Action<GameRun> initializeNew = null, int retailMarkupPercent = 0) : base(id)
    {
        if (retailMarkupPercent < 0) throw new ArgumentOutOfRangeException(nameof(retailMarkupPercent));
        RetailMarkupPercent = retailMarkupPercent;
        if (id.Kind != "difficulty") throw new ArgumentException("A difficulty ID is required.", nameof(id));
        Title = title;
        Description = description;
        BindEffects = DefineFunction(bindEffects ?? (static _ => { }), nameof(BindEffects));
        InitializeNew = DefineFunction(initializeNew ?? (static _ => { }), nameof(InitializeNew));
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
    private readonly List<RunModeDefinition> modes = new();
    private readonly Dictionary<ResourceId, RunEndingDefinition> endings = new();
    public IReadOnlyList<RunModeDefinition> Modes { get; }
    public IReadOnlyDictionary<ResourceId, RunEndingDefinition> Endings { get; }
    public RunModeDefinition GetMode(ResourceId id) => Get(Modes, id);
    internal void Register(RunModeDefinition mode) => Register(modes, mode);
    internal void Register(RunEndingDefinition ending) => endings[ending.Id] = ending;
    public bool IsReady { get; private set; }
    public int StartingPerkLimit { get; internal set; } = NewGameSetup.BasePerkLimit;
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
        Modes = modes.AsReadOnly();
        Endings = new System.Collections.ObjectModel.ReadOnlyDictionary<ResourceId, RunEndingDefinition>(endings);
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

    internal NewGameCatalog CloseScenarios()
    {
        foreach (var definition in scenarios) definition.Freeze();
        return this;
    }

    internal void Publish()
    {
        foreach (var definition in modes) definition.Freeze();
        foreach (var definition in endings.Values) definition.Freeze();
        foreach (var definition in difficulties) definition.Freeze();
        IsReady = true;
    }
}
