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
public class DifficultyDefinition : FunctionDefinition
{
    private int retailMarkupPercent;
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
    private decimal supplierMarkupMultiplier = 1;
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
    private int order;
    public int Order { get => order; set { RequireEditable(); order = value; } }
    private bool unranked;
    public bool Unranked { get => unranked; set { RequireEditable(); unranked = value; } }
    private bool achievementsDisabled;
    public bool AchievementsDisabled { get => achievementsDisabled; set { RequireEditable(); achievementsDisabled = value; } }
    private bool hideEffectLines;
    public bool HideEffectLines { get => hideEffectLines; set { RequireEditable(); hideEffectLines = value; } }
    private ResourceId? matchedPresetId;
    public ResourceId? MatchedPresetId { get => matchedPresetId; set { RequireEditable(); matchedPresetId = value; } }
    private bool isExactPresetMatch;
    public bool IsExactPresetMatch { get => isExactPresetMatch; set { RequireEditable(); isExactPresetMatch = value; } }
    private string customDisplayTitle;
    public string CustomDisplayTitle { get => customDisplayTitle; set { RequireEditable(); customDisplayTitle = value; } }
    private string customDisplaySubtitle;
    public string CustomDisplaySubtitle { get => customDisplaySubtitle; set { RequireEditable(); customDisplaySubtitle = value; } }
    public bool AchievementsDisabledForRun => AchievementsDisabled && !MatchedPresetId.HasValue;
    public bool IsAchievementsDisabledForRun(NewGameCatalog catalog) => AchievementsDisabled && Ranked(catalog) == null;

    public int PropertyBasePrice { get => propertyBasePrice; set { RequireEditable(); propertyBasePrice = value; } }
    private int propertyPriceIncreaseStartDay = 50;
    public int PropertyPriceIncreaseStartDay { get => propertyPriceIncreaseStartDay; set { RequireEditable(); propertyPriceIncreaseStartDay = value; } }
    public decimal MortgageDownShare { get => mortgageDownShare; set { RequireEditable(); mortgageDownShare = value; } }
    public int MortgageWeeks { get => mortgageWeeks; set { RequireEditable(); mortgageWeeks = value; } }
    public int MortgageInterest { get => mortgageInterest; set { RequireEditable(); mortgageInterest = value; } }
    public int PropertyDailyStep { get => propertyDailyStep; set { RequireEditable(); propertyDailyStep = value; } }
    public int PropertyIncreaseCap { get => propertyIncreaseCap; set { RequireEditable(); propertyIncreaseCap = value; } }
    public decimal UpgradePriceMultiplier { get => upgradePriceMultiplier; set { RequireEditable(); upgradePriceMultiplier = value; } }
    private int startingRent = 200;
    public int StartingRent { get => startingRent; set { RequireEditable(); startingRent = value; } }
    private float rentIncreaseMultiplier = 1.05f;
    public float RentIncreaseMultiplier { get => rentIncreaseMultiplier; set { RequireEditable(); rentIncreaseMultiplier = value; } }
    private bool landlordGraceOwnedAtStart = true;
    public bool LandlordGraceOwnedAtStart { get => landlordGraceOwnedAtStart; set { RequireEditable(); landlordGraceOwnedAtStart = value; } }
    private double reputationGainMultiplier = 1d;
    public double ReputationGainMultiplier { get => reputationGainMultiplier; set { RequireEditable(); reputationGainMultiplier = value; } }
    private double reputationLossMultiplier = 1d;
    public double ReputationLossMultiplier { get => reputationLossMultiplier; set { RequireEditable(); reputationLossMultiplier = value; } }
    public int PowerMultiplier { get => powerMultiplier; set { RequireEditable(); powerMultiplier = value; } }
    public int InitialPowerBonus { get => initialPowerBonus; set { RequireEditable(); initialPowerBonus = value; } }
    public int InitialJanitorialBonus { get => initialJanitorialBonus; set { RequireEditable(); initialJanitorialBonus = value; } }
    public int InitialInsuranceBonus { get => initialInsuranceBonus; set { RequireEditable(); initialInsuranceBonus = value; } }
    public int InsuranceMultiplier { get => insuranceMultiplier; set { RequireEditable(); insuranceMultiplier = value; } }
    private decimal serviceCostMultiplier = 1m;
    public decimal ServiceCostMultiplier { get => serviceCostMultiplier; set { RequireEditable(); serviceCostMultiplier = value; } }
    public int AppraisalFeeMultiplier { get => appraisalFeeMultiplier; set { RequireEditable(); appraisalFeeMultiplier = value; } }
    public decimal AppraisalProgressGain { get => appraisalProgressGain; set { RequireEditable(); appraisalProgressGain = value; } }
    public decimal AppraisalProgressLoss { get => appraisalProgressLoss; set { RequireEditable(); appraisalProgressLoss = value; } }
    public bool ImpostorTell { get => impostorTell; set { RequireEditable(); impostorTell = value; } }
    public int FirstPurchaseDiscountPercent { get => firstPurchaseDiscountPercent; set { RequireEditable(); firstPurchaseDiscountPercent = value; } }
    public int InventorMarkup { get => inventorMarkup; set { RequireEditable(); inventorMarkup = value; } }
    public int RetiredSupplierMarkup { get => retiredSupplierMarkup; set { RequireEditable(); retiredSupplierMarkup = value; } }
    public int ScalperMarkupBase { get => scalperMarkupBase; set { RequireEditable(); scalperMarkupBase = value; } }
    public float ScalperMarkupPerDay { get => scalperMarkupPerDay; set { RequireEditable(); scalperMarkupPerDay = value; } }
    public decimal SupplierMarkupMultiplier { get => supplierMarkupMultiplier; set { RequireEditable(); supplierMarkupMultiplier = value; } }
    public int MerchantPurchaseDiscount { get => merchantPurchaseDiscount; set { RequireEditable(); merchantPurchaseDiscount = value; } }
    private int streetDealerDiscount = 15;
    public int StreetDealerDiscount { get => streetDealerDiscount; set { RequireEditable(); streetDealerDiscount = value; } }
    private decimal contrabandMarkupMultiplier = 1m;
    public decimal ContrabandMarkupMultiplier { get => contrabandMarkupMultiplier; set { RequireEditable(); contrabandMarkupMultiplier = value; } }
    public int NetworkIntroFavor { get => networkIntroFavor; set { RequireEditable(); networkIntroFavor = value; } }
    public decimal TradeFavorRate { get => tradeFavorRate; set { RequireEditable(); tradeFavorRate = value; } }
    public decimal ServiceFavorRefund { get => serviceFavorRefund; set { RequireEditable(); serviceFavorRefund = value; } }
    private decimal wildFavorGainMultiplier = 1m;
    public decimal WildFavorGainMultiplier { get => wildFavorGainMultiplier; set { RequireEditable(); wildFavorGainMultiplier = value; } }
    private decimal crimeGainMultiplier = 1m;
    public decimal CrimeGainMultiplier { get => crimeGainMultiplier; set { RequireEditable(); crimeGainMultiplier = value; } }
    private decimal evidenceGainMultiplier = 1m;
    public decimal EvidenceGainMultiplier { get => evidenceGainMultiplier; set { RequireEditable(); evidenceGainMultiplier = value; } }
    private decimal permitBribeMultiplier = 1m;
    public decimal PermitBribeMultiplier { get => permitBribeMultiplier; set { RequireEditable(); permitBribeMultiplier = value; } }
    private decimal inspectorBribeMultiplier = 1m;
    public decimal InspectorBribeMultiplier { get => inspectorBribeMultiplier; set { RequireEditable(); inspectorBribeMultiplier = value; } }
    public int AugKillPresenceDrop { get => augKillPresenceDrop; set { RequireEditable(); augKillPresenceDrop = value; } }
    public int AugEscapePresenceRise { get => augEscapePresenceRise; set { RequireEditable(); augEscapePresenceRise = value; } }
    private bool augWarning = true;
    public bool AugWarning { get => augWarning; set { RequireEditable(); augWarning = value; } }
    private bool augGameOverAtFullPresence;
    public bool AugGameOverAtFullPresence { get => augGameOverAtFullPresence; set { RequireEditable(); augGameOverAtFullPresence = value; } }
    public int LouDemandValue { get => louDemandValue; set { RequireEditable(); louDemandValue = value; } }
    public int BusinessPermitFee { get => businessPermitFee; set { RequireEditable(); businessPermitFee = value; } }
    private bool wildBailout = true;
    public bool WildBailout { get => wildBailout; set { RequireEditable(); wildBailout = value; } }
    private bool wildReminders = true;
    public bool WildReminders { get => wildReminders; set { RequireEditable(); wildReminders = value; } }
    private bool displayCaseTip = true;
    public bool DisplayCaseTip { get => displayCaseTip; set { RequireEditable(); displayCaseTip = value; } }
    private bool eventEndCountdown = true;
    public bool EventEndCountdown { get => eventEndCountdown; set { RequireEditable(); eventEndCountdown = value; } }
    public int RetailMarkupPercent
    {
        get => retailMarkupPercent;
        set
        {
            RequireEditable();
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
    public int StartingPerkLimit { get; internal set; } = NewGameSetup.BasePerkLimit;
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

    internal NewGameCatalog CloseScenarios()
    {
        foreach (var definition in scenarios) definition.Freeze();
        return this;
    }

    internal void Publish()
    {
        foreach (var definition in difficulties) definition.Freeze();
        IsReady = true;
    }
}
