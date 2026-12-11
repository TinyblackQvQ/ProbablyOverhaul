using System;
using ProbablyOverhaul.Content;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

public class CustomerDefinition : FunctionDefinition
{
    private Dialogue.DialogueText localizedName;
    private bool requiresVisitBeforeClosing;
    private bool isMinorVisitor;
    private ResourceId? randomWarrant;

    public string Name { get; }
    public HandlerSlot<Func<ShopSession, bool>> Available { get; }
    public HandlerSlot<Action<ShopSession>> Arrive { get; }
    public HandlerSlot<Action<ShopSession>> Depart { get; }
    public Dialogue.DialogueText LocalizedName { get => localizedName; set { RequireEditable(); localizedName = value; } }
    public bool RequiresInvitation { get; private set; }
    public bool RequiresVisitBeforeClosing { get => requiresVisitBeforeClosing; set { RequireEditable(); requiresVisitBeforeClosing = value; } }
    public Components.IWritableBaseProperty<int> RevisitInterval { get; } = new Components.ModifiableProperty<int>(1,
        static (a, b) => checked(a + b), static value => { if (value < 1) throw new ArgumentOutOfRangeException(nameof(value)); });
    /// <summary>Earliest interval between regular draws, measured from admission to the shop queue.
    /// Authored and explicitly requested visits may still be queued during this interval.</summary>
    public int RevisitDays
    {
        get => RevisitInterval.Value;
        set => RevisitInterval.SetBase(value);
    }
    /// <summary>Draw once per player from the daily minor visitor pool.</summary>
    public bool IsMinorVisitor { get => isMinorVisitor; set { RequireEditable(); isMinorVisitor = value; } }
    /// <summary>Eligibility for the random warrant pool, keyed to the notice used for arrest records.</summary>
    public ResourceId? RandomWarrant { get => randomWarrant; set { RequireEditable(); randomWarrant = value; } }
    private CustomerTrade trade;
    private bool published;
    public CustomerTrade Trade
    {
        get => trade;
        set
        {
            if (published) throw new InvalidOperationException("Assign trade terms during customer registration.");
            trade = value;
        }
    }
    internal void Seal()
    {
        trade?.Freeze();
        Freeze();
        published = true;
    }
    public HandlerSlot<Func<ShopVisit, CustomerTrade, bool>> BargainingEligibility { get; }
    public HandlerSlot<Func<ShopVisit, IGameItem, long?>> Bid { get; }
    public HandlerSlot<Func<ShopVisit, IGameItem, long?>> AgreedPayment { get; }
    public HandlerSlot<Func<ShopSession, long?>> StartingBudget { get; }
    public HandlerSlot<Func<ShopSession, int>> SupplierMarkupPercent { get; }
    public HandlerSlot<Func<ShopVisit, IGameItem, int>> BidAdjustmentPercent { get; }
    public HandlerSlot<Func<ShopSession, int?>> RefuseContrabandChance { get; }
    private Action<ShopSession, ShopVisit> assemble;
    public void Extend(Action<ShopVisit> configure)
    {
        if (configure == null) throw new ArgumentNullException(nameof(configure));
        Extend((_, visit) => configure(visit));
    }
    public void Extend(Action<ShopSession, ShopVisit> configure)
    {
        if (published) throw new InvalidOperationException("Extend visits during customer registration.");
        assemble += configure ?? throw new ArgumentNullException(nameof(configure));
    }
    public HandlerSlot<Action<ShopSession, ShopVisit>> Assemble { get; }

    public static CustomerDefinition Invited(ResourceId id, string name, Action<ShopSession> arrive,
        Action<ShopSession> depart = null, Func<ShopSession, bool> available = null) =>
        new CustomerDefinition(id, name, arrive, depart, available) { RequiresInvitation = true };

    public CustomerDefinition(ResourceId id, string name, Action<ShopSession> arrive,
        Action<ShopSession> depart = null, Func<ShopSession, bool> available = null) : base(id)
    {
        if (id.Kind != "customer" || string.IsNullOrEmpty(id.Id)) throw new ArgumentException("A customer resource ID is required.", nameof(id));
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Assemble = DefineFunction<Action<ShopSession, ShopVisit>>((shop, visit) => assemble?.Invoke(shop, visit), nameof(Assemble));
        BargainingEligibility = DefineFunction<Func<ShopVisit, CustomerTrade, bool>>(
            static (visit, terms) => terms.AllowsBargainingOn(visit), nameof(BargainingEligibility));
        Bid = DefineFunction<Func<ShopVisit, IGameItem, long?>>((visit, item) => Trade?.Bid?.Invoke(visit, item), nameof(Bid));
        AgreedPayment = DefineFunction<Func<ShopVisit, IGameItem, long?>>((visit, item) => Trade?.AgreedPayment?.Invoke(visit, item), nameof(AgreedPayment));
        StartingBudget = DefineFunction<Func<ShopSession, long?>>(shop => Trade?.StartingBudget?.Invoke(shop), nameof(StartingBudget));
        SupplierMarkupPercent = DefineFunction<Func<ShopSession, int>>(shop => Trade?.SupplierMarkupPercent?.Invoke(shop) ?? 0, nameof(SupplierMarkupPercent));
        BidAdjustmentPercent = DefineFunction<Func<ShopVisit, IGameItem, int>>((visit, item) => Trade?.BidAdjustmentPercent?.Invoke(visit, item) ?? 0, nameof(BidAdjustmentPercent));
        RefuseContrabandChance = DefineFunction<Func<ShopSession, int?>>(shop => Trade?.RefuseContrabandChance?.Invoke(shop), nameof(RefuseContrabandChance));
        Arrive = DefineFunction<Action<ShopSession>>(arrive ?? throw new ArgumentNullException(nameof(arrive)), nameof(Arrive));
        Depart = DefineFunction<Action<ShopSession>>(depart ?? (static _ => { }), nameof(Depart));
        Available = DefineFunction<Func<ShopSession, bool>>(available ?? (static _ => true), nameof(Available));
    }
}

public class PhoneServiceDefinition : FunctionDefinition
{
    private Dialogue.DialogueText localizedName;

    public string Name { get; }
    public string Description { get; }
    public string Group { get; }
    /// <summary>Per-definition additive price adjustments in credits. The effective fee must stay nonnegative.</summary>
    public Components.IWritableBaseProperty<long> Price { get; }
    public long Cost => Price.Value;
    public bool OneTime { get; }
    public IReadOnlyList<ResourceId> Prerequisites { get; }
    public HandlerSlot<Func<ShopSession, bool>> Available { get; }
    public HandlerSlot<Action<ShopSession>> Apply { get; }

    public Dialogue.DialogueText LocalizedName { get => localizedName; set { RequireEditable(); localizedName = value; } }
    public PhoneServiceDefinition(ResourceId id, string name, Action<ShopSession> apply, long cost = 0,
        bool oneTime = false, IEnumerable<ResourceId> prerequisites = null, Func<ShopSession, bool> available = null,
        string group = null, string description = null) : base(id)
    {
        if (id.Kind != "phone_service" || string.IsNullOrEmpty(id.Id)) throw new ArgumentException("A phone service resource ID is required.", nameof(id));
        if (cost < 0) throw new ArgumentOutOfRangeException(nameof(cost));
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Apply = DefineFunction<Action<ShopSession>>(apply ?? throw new ArgumentNullException(nameof(apply)), nameof(Apply));
        Price = new Components.ModifiableProperty<long>(cost, static (a, b) => checked(a + b),
            static value => { if (value < 0) throw new ArgumentOutOfRangeException(nameof(value)); });
        OneTime = oneTime;
        Prerequisites = new List<ResourceId>(prerequisites ?? Array.Empty<ResourceId>()).AsReadOnly();
        Available = DefineFunction<Func<ShopSession, bool>>(available ?? (static _ => true), nameof(Available));
        Group = group;
        Description = description;
    }
}

public class OutsideDestinationDefinition : FunctionDefinition
{
    private Dialogue.DialogueText title;
    private Dialogue.DialogueText leaveWarning;
    private ResourceId? sceneId;
    private ResourceId? ambience;
    private string imageKey;
    private ResourceId? previewSprite;
    private string stageArtwork;
    private ResourceId? stageBackdropSprite;
    private OutingActivity activity;
    private DestinationMerchant merchant;
    private ResourceId? activityWindow;
    private bool allowsHazardousWaste;
    private bool usesCarriedInventory = true;

    public string Name { get; }
    public HandlerSlot<Func<ShopSession, bool>> Available { get; }
    public Dialogue.DialogueText Title { get => title; set { RequireEditable(); title = value; } }
    public Dialogue.DialogueText LeaveWarning { get => leaveWarning; set { RequireEditable(); leaveWarning = value; } }
    public HandlerSlot<Func<ShopSession, bool>> Discovered { get; }
    public ResourceId? SceneId { get => sceneId; set { RequireEditable(); sceneId = value; } }
    /// <summary>Supply the travelling player to this particular scene instance before it mounts, including after loading a save.</summary>
    public HandlerSlot<Action<Scenes.IScene, Players.Player>> PrepareScene { get; }
    public ResourceId? Ambience { get => ambience; set { RequireEditable(); ambience = value; } }
    public string ImageKey { get => imageKey; set { RequireEditable(); imageKey = value; } }
    /// <summary>Optional registered preview sprite for the transit selection card.</summary>
    public ResourceId? PreviewSprite { get => previewSprite; set { RequireEditable(); previewSprite = value; } }
    /// <summary>Optional backdrop from the scene's transit artwork. A registered SceneId supplies its own scene.</summary>
    public string StageArtwork { get => stageArtwork; set { RequireEditable(); stageArtwork = value; } }
    /// <summary>Optional registered stage backdrop sprite overriding the scene backdrop when no custom SceneId is used.</summary>
    public ResourceId? StageBackdropSprite { get => stageBackdropSprite; set { RequireEditable(); stageBackdropSprite = value; } }
    public OutingActivity Activity { get => activity; set { RequireEditable(); activity = value; } }
    public DestinationMerchant Merchant { get => merchant; set { RequireEditable(); merchant = value; } }
    /// <summary>Optional registered window for this destination’s actions and return control.</summary>
    public ResourceId? ActivityWindow { get => activityWindow; set { RequireEditable(); activityWindow = value; } }
    public bool AllowsHazardousWaste { get => allowsHazardousWaste; set { RequireEditable(); allowsHazardousWaste = value; } }
    public bool UsesCarriedInventory { get => usesCarriedInventory; set { RequireEditable(); usesCarriedInventory = value; } }
    public HandlerSlot<Action<ShopSession>> Enter { get; }
    public HandlerSlot<Action<ShopSession>> Return { get; }
    /// <summary>Runs after this outing ends successfully, before the returning player's carry slots are unpacked.</summary>
    public HandlerSlot<Action<ShopSession>> CarriedItemsReturned { get; }

    public OutsideDestinationDefinition(ResourceId id, string name, Action<ShopSession> enter,
        Action<ShopSession> onReturn = null, Func<ShopSession, bool> available = null, Func<ShopSession, bool> discovered = null,
        Action<Scenes.IScene, Players.Player> prepareScene = null, Action<ShopSession> carriedItemsReturned = null) : base(id)
    {
        if (id.Kind != "outside_destination" || string.IsNullOrEmpty(id.Id)) throw new ArgumentException("An outside destination resource ID is required.", nameof(id));
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Discovered = DefineFunction<Func<ShopSession, bool>>(discovered ?? (static _ => true), nameof(Discovered));
        PrepareScene = DefineFunction<Action<Scenes.IScene, Players.Player>>(prepareScene ?? (static (_, _) => { }), nameof(PrepareScene));
        Enter = DefineFunction<Action<ShopSession>>(enter ?? throw new ArgumentNullException(nameof(enter)), nameof(Enter));
        Return = DefineFunction<Action<ShopSession>>(onReturn ?? (static _ => { }), nameof(Return));
        CarriedItemsReturned = DefineFunction<Action<ShopSession>>(carriedItemsReturned ?? (static _ => { }), nameof(CarriedItemsReturned));
        Available = DefineFunction<Func<ShopSession, bool>>(available ?? (static _ => true), nameof(Available));
    }
}

public readonly struct CustomerBudgetContext
{
    public ShopSession Shop { get; }
    public ShopVisit Visit { get; }
    public long Basis { get; }

    public CustomerBudgetContext(ShopSession shop, ShopVisit visit, long basis)
    {
        Shop = shop;
        Visit = visit;
        Basis = basis;
    }
}

/// <summary>Published definitions shared by shop sessions in the same content registration.</summary>
public class ShopCatalog : ProbablyOverhaul.Components.IComponent
{
    internal I18n.I18n Texts { get; }
    public FlowResults Results { get; }
    public HandlerSlot<Func<ShopSession, Items.IGameItem, bool>> GroundAdmission { get; internal set; }
    public HandlerSlot<Func<ShopGrid, Items.IGameItem, bool>> TryRouteOverflow { get; internal set; }
    public ShopNightSchedule Night { get; internal set; }
    internal Items.IItemSimulationRate SimulationRate { get; }
    internal ShopCatalog(FlowResults results, I18n.I18n texts, Items.IItemSimulationRate simulationRate)
    {
        Results = results;
        Texts = texts;
        SimulationRate = simulationRate;
    }

    private readonly HandlerSlot<Func<Items.IGameItem, bool>>[] areaAdmission = new HandlerSlot<Func<Items.IGameItem, bool>>[(int)ShopArea.Facilities + 1];
    /// <summary>Session-aware admission after the host has checked custody and protected areas.</summary>
    public HandlerSlot<Func<(ShopSession Shop, ShopArea Area, Items.IGameItem Item), bool>> AdmitAreaItem { get; private set; }
    /// <summary>Registration-time item classifications used by the default area policy.</summary>
    public HandlerSlot<Func<Items.IGameItem, bool>> AreaAdmission(ShopArea area) => areaAdmission[(int)area];
    internal void BindAreaAdmission(FunctionWriter writer)
    {
        AdmitAreaItem = writer.DeclareFunction<Func<(ShopSession Shop, ShopArea Area, Items.IGameItem Item), bool>>(
            static request => request.Shop.Catalog.AreaAdmission(request.Area).Value(request.Item) ||
                request.Area == ShopArea.Dossier && request.Shop.IsDossierItem(request.Item), nameof(AdmitAreaItem));
        for (int i = 0; i < areaAdmission.Length; i++)
        {
            var area = (ShopArea)i;
            bool reserved = area is ShopArea.Dossier or ShopArea.CassetteDeck or ShopArea.CassetteStorage;
            areaAdmission[i] = writer.DeclareFunction<Func<Items.IGameItem, bool>>(
                reserved ? static _ => false : static _ => true, "Admission/" + area);
        }
    }
    public HandlerSlot<Func<ShopSession, bool>> CanSettleDay { get; internal set; }
    public HandlerSlot<Func<ShopSession, bool>> VisitInteractive { get; internal set; }
    /// <summary>Whether to move a newly purchased barter item from the counter to inventory.</summary>
    public HandlerSlot<Func<ShopSession, Items.IGameItem, bool>> CollectBarterReward { get; internal set; }
    /// <summary>Choose the admission position for a visit from the current queue length and requested index.</summary>
    public HandlerSlot<Func<ShopVisit, int, int, int>> VisitQueuePosition { get; internal set; }
    public HandlerSlot<Func<ShopSession, ShopVisit, ICustomerStock>> CreateCustomerStock { get; internal set; }
    public HandlerSlot<Func<ShopSession, Items.IGameItem, bool>> AllowsNewOffer { get; internal set; }
    public HandlerSlot<Func<SupplierQuote, decimal>> SupplierMarketAdjustment { get; internal set; }
    public HandlerSlot<Func<SupplierQuote, int>> SupplierPlayerAdjustment { get; internal set; }
    public HandlerSlot<Func<CustomerBudgetContext, long>> CustomerBudgetAdjustment { get; internal set; }
    public HandlerSlot<Func<ShopSession, bool>> ResumeVisit { get; internal set; }
    public HandlerSlot<Func<ShopSession, bool>> OpenTransit { get; internal set; }
    public HandlerSlot<Func<ShopSession, OutsideDestinationDefinition, bool>> EnterDestination { get; internal set; }
    internal Action<VisitAssembly> PreparingVisit { get; set; }
    internal Action<VisitAssembly> PreparedVisit { get; set; }

    internal Dictionary<string, Action<ShopSession, ShopVisit, Newtonsoft.Json.Linq.JObject, Items.IItemFactory>> VisitStateReaders { get; } = new(StringComparer.Ordinal);

    private Action<ShopSession> initializeShop;
    internal void BeforeAssembly(Action<ShopSession> initialize) => initializeShop += initialize;
    private Action<ShopSession> assembleShop;
    internal void OnShopCreated(Action<ShopSession> assemble) => assembleShop += assemble;
    internal void Assemble(ShopSession shop)
    {
        initializeShop?.Invoke(shop);
        assembleShop?.Invoke(shop);
    }

    private readonly Dictionary<ResourceId, Players.FactionDefinition> factions = new();
    private readonly Dictionary<ResourceId, PhoneContactDefinition> contacts = new();
    private readonly Dictionary<long, PhoneContactDefinition> numbers = new();
    public IReadOnlyList<Players.FactionDefinition> Factions { get; private set; } = Array.Empty<Players.FactionDefinition>();
    internal void Register(Players.FactionDefinition definition) => factions[definition.Id] = definition;
    internal IReadOnlyList<Players.FactionDefinition> CloseFactions() => Factions = new List<Players.FactionDefinition>(factions.Values).AsReadOnly();
    internal void Register(PhoneContactDefinition definition) => contacts[definition.Id] = definition;
    public IReadOnlyList<PhoneContactDefinition> PhoneContacts { get; private set; } = Array.Empty<PhoneContactDefinition>();
    internal IReadOnlyList<PhoneContactDefinition> CloseContacts()
    {
        foreach (var contact in contacts.Values) contact.Freeze();
        foreach (var contact in contacts.Values)
            if (!numbers.TryAdd(contact.Number, contact)) throw new InvalidOperationException("Duplicate phone number " + contact.Number);
        return PhoneContacts = new List<PhoneContactDefinition>(contacts.Values).AsReadOnly();
    }
    public bool TryGetPhoneContact(long number, out PhoneContactDefinition contact) => numbers.TryGetValue(number, out contact);
    private readonly Dictionary<ResourceId, CustomerDefinition> customers = new Dictionary<ResourceId, CustomerDefinition>();
    private readonly Dictionary<ResourceId, PhoneServiceDefinition> services = new Dictionary<ResourceId, PhoneServiceDefinition>();
    private readonly Dictionary<ResourceId, OutsideDestinationDefinition> destinations = new Dictionary<ResourceId, OutsideDestinationDefinition>();
    public IReadOnlyList<CustomerDefinition> Customers { get; private set; } = Array.Empty<CustomerDefinition>();
    internal IReadOnlyList<CustomerDefinition> RegularCustomers { get; private set; } = Array.Empty<CustomerDefinition>();
    public IReadOnlyList<PhoneServiceDefinition> PhoneServices { get; private set; } = Array.Empty<PhoneServiceDefinition>();
    public IReadOnlyList<OutsideDestinationDefinition> OutsideDestinations { get; private set; } = Array.Empty<OutsideDestinationDefinition>();
    public bool IsReady { get; private set; }

    internal void Register(CustomerDefinition definition)
    {
        definition.LocalizedName ??= Texts.ForSource(definition.Id.Source).Bind(definition.Id, "name", definition.Name);
        customers[definition.Id] = definition;
    }
    internal void Register(PhoneServiceDefinition definition) => services[definition.Id] = definition;
    internal void Register(OutsideDestinationDefinition definition) => destinations[definition.Id] = definition;
    public bool TryGetCustomer(ResourceId id, out CustomerDefinition definition) => customers.TryGetValue(id, out definition);
    public bool TryGetPhoneService(ResourceId id, out PhoneServiceDefinition definition) => services.TryGetValue(id, out definition);
    public bool TryGetOutsideDestination(ResourceId id, out OutsideDestinationDefinition definition) => destinations.TryGetValue(id, out definition);

    internal IReadOnlyList<CustomerDefinition> CloseCustomers()
    {
        var all = new List<CustomerDefinition>(customers.Values);
        foreach (var entry in all) entry.Seal();
        Customers = all.AsReadOnly();
        RegularCustomers = all.Exists(entry => entry.RequiresInvitation)
            ? all.FindAll(entry => !entry.RequiresInvitation).AsReadOnly() : Customers;
        return Customers;
    }
    internal IReadOnlyList<PhoneServiceDefinition> ClosePhoneServices()
    {
        var depths = new Dictionary<ResourceId, bool>();
        foreach (var definition in services.Values)
        {
            ValidatePrerequisites(definition, depths);
            definition.Freeze();
        }
        return PhoneServices = new List<PhoneServiceDefinition>(services.Values).AsReadOnly();
    }
    internal IReadOnlyList<OutsideDestinationDefinition> CloseDestinations()
    {
        foreach (var definition in destinations.Values) definition.Freeze();
        return OutsideDestinations = new List<OutsideDestinationDefinition>(destinations.Values).AsReadOnly();
    }
    internal void Publish() => IsReady = true;

    private void ValidatePrerequisites(PhoneServiceDefinition definition, Dictionary<ResourceId, bool> visited)
    {
        if (visited.TryGetValue(definition.Id, out bool complete))
        {
            if (!complete) throw new InvalidOperationException("Cyclic phone upgrade prerequisite at " + definition.Id);
            return;
        }
        visited.Add(definition.Id, false);
        foreach (var prerequisite in definition.Prerequisites)
        {
            if (!TryGetPhoneService(prerequisite, out var required) || !required.OneTime)
                throw new InvalidOperationException(definition.Id + " requires an unknown or repeatable phone service: " + prerequisite);
            ValidatePrerequisites(required, visited);
        }
        visited[definition.Id] = true;
    }
}
