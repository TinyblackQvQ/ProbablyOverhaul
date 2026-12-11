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
    public TextRef Title { get; }
    public TextRef Description { get; }
    public bool IsAvailable { get; }
    public ResourceId? Icon { get; set; }
    public TextRef Tag { get; set; }
    public IReadOnlyList<TextRef> StartingDetails { get; set; }
    public bool ForceSkipIntro { get; }
    public bool ConfirmOnFirstRun { get; }
    /// <summary>When true (default), base game opening grants the standard dossier documents (mentor contract, skip-intro cards and handbook).</summary>
    public bool IncludeStandardDossier { get; set; } = true;
    /// <summary>When true (default), base game opening grants standard starter tools, guides and cassettes (opted out by minimalist starts such as Rock Bottom).</summary>
    public bool IncludeStandardSupplies { get; set; } = true;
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
public class DifficultyDefinition : FunctionDefinition
{
    private int retailMarkupPercent;

    public HandlerSlot<Action<RunEffectBinding>> BindEffects { get; }
    public HandlerSlot<Action<GameRun>> InitializeNew { get; }
    public TextRef Title { get; }
    public TextRef Description { get; }

    public ResourceId? Icon { get; set; }
    public IReadOnlyList<TextRef> RuleDescriptions { get; set; }
    public int Order { get; set; }
    public bool Unranked { get; set; }
    public bool AchievementsDisabled { get; set; }
    public bool HideEffectLines { get; set; }
    public ResourceId? MatchedPresetId { get; set; }
    public bool IsExactPresetMatch { get; set; }
    public string CustomDisplayTitle { get; set; }
    public string CustomDisplaySubtitle { get; set; }
    public bool AchievementsDisabledForRun => AchievementsDisabled && !MatchedPresetId.HasValue;
    public bool IsAchievementsDisabledForRun(NewGameCatalog catalog) => AchievementsDisabled && Ranked(catalog) == null;

    public int PropertyBasePrice { get; set; } = 12000;
    public int PropertyPriceIncreaseStartDay { get; set; } = 50;
    public decimal MortgageDownShare { get; set; } = .15m;
    public int MortgageWeeks { get; set; } = 12;
    public int MortgageInterest { get; set; } = 50;
    public int PropertyDailyStep { get; set; } = 50;
    public int PropertyIncreaseCap { get; set; } = 5000;
    public decimal UpgradePriceMultiplier { get; set; } = 1m;
    public int StartingRent { get; set; } = 200;
    public float RentIncreaseMultiplier { get; set; } = 1.05f;
    public bool LandlordGraceOwnedAtStart { get; set; } = true;
    public double ReputationGainMultiplier { get; set; } = 1d;
    public double ReputationLossMultiplier { get; set; } = 1d;
    public int PowerMultiplier { get; set; } = 1;
    public int InitialPowerBonus { get; set; }
    public int InitialJanitorialBonus { get; set; }
    public int InitialInsuranceBonus { get; set; }
    public int InsuranceMultiplier { get; set; } = 1;
    public decimal ServiceCostMultiplier { get; set; } = 1m;
    public int AppraisalFeeMultiplier { get; set; } = 1;
    public decimal AppraisalProgressGain { get; set; } = 1m;
    public decimal AppraisalProgressLoss { get; set; } = 1m;
    public bool ImpostorTell { get; set; } = true;
    public int FirstPurchaseDiscountPercent { get; set; } = 75;
    public int InventorMarkup { get; set; } = 15;
    public int RetiredSupplierMarkup { get; set; } = 15;
    public int ScalperMarkupBase { get; set; } = 15;
    public float ScalperMarkupPerDay { get; set; } = 1f;
    public decimal SupplierMarkupMultiplier { get; set; } = 1m;
    public int MerchantPurchaseDiscount { get; set; } = 15;
    public int StreetDealerDiscount { get; set; } = 15;
    public decimal ContrabandMarkupMultiplier { get; set; } = 1m;
    public int NetworkIntroFavor { get; set; } = 200;
    public decimal TradeFavorRate { get; set; } = .05m;
    public decimal ServiceFavorRefund { get; set; } = .5m;
    public decimal WildFavorGainMultiplier { get; set; } = 1m;
    public decimal CrimeGainMultiplier { get; set; } = 1m;
    public decimal EvidenceGainMultiplier { get; set; } = 1m;
    public decimal PermitBribeMultiplier { get; set; } = 1m;
    public decimal InspectorBribeMultiplier { get; set; } = 1m;
    public int AugKillPresenceDrop { get; set; } = 25;
    public int AugEscapePresenceRise { get; set; } = 10;
    public bool AugWarning { get; set; } = true;
    public bool AugGameOverAtFullPresence { get; set; }
    public int LouDemandValue { get; set; } = 750;
    public int BusinessPermitFee { get; set; } = 1500;
    public bool WildBailout { get; set; } = true;
    public bool WildReminders { get; set; } = true;
    public bool DisplayCaseTip { get; set; } = true;
    public bool EventEndCountdown { get; set; } = true;
    public int RetailMarkupPercent
    {
        get => retailMarkupPercent;
        set
        {
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            retailMarkupPercent = value;
        }
    }

    public DifficultyDefinition(ResourceId id, Action<RunEffectBinding> bindEffects = null,
        TextRef title = null, TextRef description = null, Action<GameRun> initializeNew = null, int retailMarkupPercent = 0) : base(id)
    {
        if (retailMarkupPercent < 0) throw new ArgumentOutOfRangeException(nameof(retailMarkupPercent));
        this.retailMarkupPercent = retailMarkupPercent;
        if (id.Kind != "difficulty") throw new ArgumentException("A difficulty ID is required.", nameof(id));
        Title = title;
        Description = description;
        BindEffects = DefineFunction(bindEffects ?? (static _ => { }), nameof(BindEffects));
        InitializeNew = DefineFunction(initializeNew ?? (static _ => { }), nameof(InitializeNew));
    }

    public DifficultyDefinition Ranked(NewGameCatalog catalog)
    {
        if (!Unranked) return this;
        if (catalog == null || !MatchedPresetId.HasValue) return null;
        return catalog.TryGetDifficulty(MatchedPresetId.Value, out var matched) && !matched.Unranked ? matched : null;
    }

    public bool IsAtLeast(NewGameCatalog catalog, ResourceId difficultyId)
    {
        if (catalog == null || !catalog.TryGetDifficulty(difficultyId, out var target)) return false;
        if (target.Id.Equals(Id)) return true;
        if (target.Unranked) return false;
        var ranked = Ranked(catalog);
        return ranked != null && ranked.Order >= target.Order;
    }

    public void CopyRulesFrom(DifficultyDefinition source)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        PropertyBasePrice = source.PropertyBasePrice;
        PropertyPriceIncreaseStartDay = source.PropertyPriceIncreaseStartDay;
        MortgageDownShare = source.MortgageDownShare;
        MortgageWeeks = source.MortgageWeeks;
        MortgageInterest = source.MortgageInterest;
        PropertyDailyStep = source.PropertyDailyStep;
        PropertyIncreaseCap = source.PropertyIncreaseCap;
        UpgradePriceMultiplier = source.UpgradePriceMultiplier;
        StartingRent = source.StartingRent;
        RentIncreaseMultiplier = source.RentIncreaseMultiplier;
        LandlordGraceOwnedAtStart = source.LandlordGraceOwnedAtStart;
        ReputationGainMultiplier = source.ReputationGainMultiplier;
        ReputationLossMultiplier = source.ReputationLossMultiplier;
        PowerMultiplier = source.PowerMultiplier;
        InitialPowerBonus = source.InitialPowerBonus;
        InitialJanitorialBonus = source.InitialJanitorialBonus;
        InitialInsuranceBonus = source.InitialInsuranceBonus;
        InsuranceMultiplier = source.InsuranceMultiplier;
        ServiceCostMultiplier = source.ServiceCostMultiplier;
        AppraisalFeeMultiplier = source.AppraisalFeeMultiplier;
        AppraisalProgressGain = source.AppraisalProgressGain;
        AppraisalProgressLoss = source.AppraisalProgressLoss;
        ImpostorTell = source.ImpostorTell;
        FirstPurchaseDiscountPercent = source.FirstPurchaseDiscountPercent;
        InventorMarkup = source.InventorMarkup;
        RetiredSupplierMarkup = source.RetiredSupplierMarkup;
        ScalperMarkupBase = source.ScalperMarkupBase;
        ScalperMarkupPerDay = source.ScalperMarkupPerDay;
        SupplierMarkupMultiplier = source.SupplierMarkupMultiplier;
        MerchantPurchaseDiscount = source.MerchantPurchaseDiscount;
        StreetDealerDiscount = source.StreetDealerDiscount;
        ContrabandMarkupMultiplier = source.ContrabandMarkupMultiplier;
        NetworkIntroFavor = source.NetworkIntroFavor;
        TradeFavorRate = source.TradeFavorRate;
        ServiceFavorRefund = source.ServiceFavorRefund;
        WildFavorGainMultiplier = source.WildFavorGainMultiplier;
        CrimeGainMultiplier = source.CrimeGainMultiplier;
        EvidenceGainMultiplier = source.EvidenceGainMultiplier;
        PermitBribeMultiplier = source.PermitBribeMultiplier;
        InspectorBribeMultiplier = source.InspectorBribeMultiplier;
        AugKillPresenceDrop = source.AugKillPresenceDrop;
        AugEscapePresenceRise = source.AugEscapePresenceRise;
        AugWarning = source.AugWarning;
        AugGameOverAtFullPresence = source.AugGameOverAtFullPresence;
        LouDemandValue = source.LouDemandValue;
        BusinessPermitFee = source.BusinessPermitFee;
        WildBailout = source.WildBailout;
        WildReminders = source.WildReminders;
        DisplayCaseTip = source.DisplayCaseTip;
        EventEndCountdown = source.EventEndCountdown;
        RetailMarkupPercent = source.RetailMarkupPercent;
    }

    public virtual DifficultyDefinition CloneWithId(ResourceId id, TextRef title = null, TextRef description = null)
    {
        var copy = new DifficultyDefinition(id, BindEffects.Value, title ?? Title, description ?? Description,
            InitializeNew.Value, RetailMarkupPercent)
        {
            Icon = Icon,
            RuleDescriptions = RuleDescriptions,
            Order = Order,
            Unranked = Unranked,
            AchievementsDisabled = AchievementsDisabled,
            HideEffectLines = HideEffectLines,
            MatchedPresetId = MatchedPresetId,
            IsExactPresetMatch = IsExactPresetMatch,
            CustomDisplayTitle = CustomDisplayTitle,
            CustomDisplaySubtitle = CustomDisplaySubtitle
        };
        copy.CopyRulesFrom(this);
        return copy;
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
    private static readonly ResourceId LegacyCustomDifficulty = new(ResourceId.VanillaSource, "difficulty", "custom");
    private readonly Dictionary<ResourceId, Func<string, NewGameCatalog, bool, (DifficultyDefinition Resolved, string CanonicalCode)>> resolvers = new();
    public IReadOnlyList<StartingScenarioDefinition> Scenarios { get; }
    public IReadOnlyList<DifficultyDefinition> Difficulties { get; }
    public bool IsReady { get; private set; }
    public int StartingPerkBudget { get; internal set; } = NewGameSetup.PointBudget;

    public Func<string, NewGameCatalog, bool, (DifficultyDefinition Resolved, string CanonicalCode)> CustomDifficultyResolver
    {
        get => GetDifficultyResolver(LegacyCustomDifficulty);
        set => SetDifficultyResolver(LegacyCustomDifficulty, value);
    }

    internal Func<string, NewGameCatalog, bool, (DifficultyDefinition Resolved, string CanonicalCode)> GetDifficultyResolver(ResourceId id) =>
        resolvers.TryGetValue(id, out var value) ? value : null;

    internal void SetDifficultyResolver(ResourceId id, Func<string, NewGameCatalog, bool, (DifficultyDefinition Resolved, string CanonicalCode)> resolver)
    {
        if (IsReady) throw new InvalidOperationException("New game registration has ended.");
        if (resolver == null) resolvers.Remove(id);
        else resolvers[id] = resolver;
    }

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

    public bool TryGetDifficulty(ResourceId id, out DifficultyDefinition definition)
    {
        for (int i = 0; i < difficulties.Count; i++)
            if (difficulties[i].Id.Equals(id)) { definition = difficulties[i]; return true; }
        definition = null;
        return false;
    }

    private static T Get<T>(IReadOnlyList<T> definitions, ResourceId id) where T : IContentDefinition
    {
        for (int i = 0; i < definitions.Count; i++)
            if (definitions[i].Id.Equals(id)) return definitions[i];
        throw new KeyNotFoundException("New game definition not registered: " + id);
    }

    internal void Publish() => IsReady = true;
}
