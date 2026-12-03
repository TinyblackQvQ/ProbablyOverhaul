using System;
using ProbablyOverhaul.Content;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed class CustomerDefinition : FunctionDefinition
{
    public string Name { get; }
    public HandlerSlot<Func<ShopSession, bool>> Available { get; }
    public HandlerSlot<Action<ShopSession>> Arrive { get; }
    public HandlerSlot<Action<ShopSession>> Depart { get; }
    public Dialogue.DialogueText LocalizedName { get; set; }
    public bool RequiresInvitation { get; private set; }
    public bool RequiresVisitBeforeClosing { get; set; }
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
    public bool IsMinorVisitor { get; set; }
    /// <summary>Eligibility for the random warrant pool, keyed to the notice used for arrest records.</summary>
    public ResourceId? RandomWarrant { get; set; }
    public CustomerTrade Trade { get; set; }
    private Action<ShopSession, ShopVisit> assemble;
    public void Extend(Action<ShopVisit> configure)
    {
        if (configure == null) throw new ArgumentNullException(nameof(configure));
        assemble += (_, visit) => configure(visit);
    }
    public void Extend(Action<ShopSession, ShopVisit> configure) => assemble += configure ?? throw new ArgumentNullException(nameof(configure));
    internal void Assemble(ShopSession shop, ShopVisit visit) => assemble?.Invoke(shop, visit);

    public static CustomerDefinition Invited(ResourceId id, string name, Action<ShopSession> arrive,
        Action<ShopSession> depart = null, Func<ShopSession, bool> available = null) =>
        new CustomerDefinition(id, name, arrive, depart, available) { RequiresInvitation = true };

    public CustomerDefinition(ResourceId id, string name, Action<ShopSession> arrive,
        Action<ShopSession> depart = null, Func<ShopSession, bool> available = null) : base(id)
    {
        if (id.Kind != "customer" || string.IsNullOrEmpty(id.Id)) throw new ArgumentException("A customer resource ID is required.", nameof(id));
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Arrive = DefineFunction<Action<ShopSession>>(arrive ?? throw new ArgumentNullException(nameof(arrive)), nameof(Arrive));
        Depart = DefineFunction<Action<ShopSession>>(depart ?? (static _ => { }), nameof(Depart));
        Available = DefineFunction<Func<ShopSession, bool>>(available ?? (static _ => true), nameof(Available));
    }
}

public sealed class PhoneServiceDefinition : FunctionDefinition
{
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

    public Dialogue.DialogueText LocalizedName { get; set; }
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

public sealed class OutsideDestinationDefinition : FunctionDefinition
{
    public string Name { get; }
    public HandlerSlot<Func<ShopSession, bool>> Available { get; }
    public Dialogue.DialogueText Title { get; set; }
    public Dialogue.DialogueText LeaveWarning { get; set; }
    public Func<ShopSession, bool> Discovered { get; set; }
    public ResourceId? SceneId { get; set; }
    /// <summary>Supply the travelling player to this particular scene instance before it mounts, including after loading a save.</summary>
    public Action<Scenes.IScene, Players.Player> PrepareScene { get; set; }
    public ResourceId? Ambience { get; set; }
    public string ImageKey { get; set; }
    /// <summary>Optional backdrop from the scene's transit artwork. A registered SceneId supplies its own scene.</summary>
    public string StageArtwork { get; set; }
    public OutingActivity Activity { get; set; }
    public DestinationMerchant Merchant { get; set; }
    /// <summary>Optional registered window for this destination’s actions and return control.</summary>
    public ResourceId? ActivityWindow { get; set; }
    public bool AllowsHazardousWaste { get; set; }
    public bool UsesCarriedInventory { get; set; } = true;
    public HandlerSlot<Action<ShopSession>> Enter { get; }
    public HandlerSlot<Action<ShopSession>> Return { get; }

    public OutsideDestinationDefinition(ResourceId id, string name, Action<ShopSession> enter,
        Action<ShopSession> onReturn = null, Func<ShopSession, bool> available = null) : base(id)
    {
        if (id.Kind != "outside_destination" || string.IsNullOrEmpty(id.Id)) throw new ArgumentException("An outside destination resource ID is required.", nameof(id));
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Enter = DefineFunction<Action<ShopSession>>(enter ?? throw new ArgumentNullException(nameof(enter)), nameof(Enter));
        Return = DefineFunction<Action<ShopSession>>(onReturn ?? (static _ => { }), nameof(Return));
        Available = DefineFunction<Func<ShopSession, bool>>(available ?? (static _ => true), nameof(Available));
    }
}

/// <summary>Published definitions shared by shop sessions in the same content registration.</summary>
public sealed class ShopCatalog : ProbablyOverhaul.Components.IComponent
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
    public HandlerSlot<Func<Items.IGameItem, bool>> AreaAdmission(ShopArea area) => areaAdmission[(int)area];
    internal void BindAreaAdmission(FunctionWriter writer)
    {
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
    public HandlerSlot<Func<ShopSession, Items.IGameItem, bool>> AllowsNewOffer { get; internal set; }
    public HandlerSlot<Func<SupplierQuote, decimal>> SupplierMarketAdjustment { get; internal set; }
    public HandlerSlot<Func<SupplierQuote, int>> SupplierPlayerAdjustment { get; internal set; }
    public HandlerSlot<Func<ShopSession, bool>> ResumeVisit { get; internal set; }
    public HandlerSlot<Func<ShopSession, bool>> OpenTransit { get; internal set; }
    public HandlerSlot<Func<ShopSession, OutsideDestinationDefinition, bool>> EnterDestination { get; internal set; }
    internal Action<VisitAssembly> PreparingVisit { get; set; }
    internal Action<VisitAssembly> PreparedVisit { get; set; }

    internal Action<ShopVisit, Newtonsoft.Json.Linq.JObject, string> WriteVisitSnapshot { get; set; }
    internal Action<ShopVisit, Newtonsoft.Json.Linq.JObject> ReadVisitSnapshot { get; set; }
    private Action<ShopSession, Newtonsoft.Json.Linq.JObject> writeState, readState;
    internal void OnSnapshot(Action<ShopSession, Newtonsoft.Json.Linq.JObject> write, Action<ShopSession, Newtonsoft.Json.Linq.JObject> read)
    { writeState += write; readState += read; }
    internal void WriteState(ShopSession shop, Newtonsoft.Json.Linq.JObject data) => writeState?.Invoke(shop, data);
    internal void ReadState(ShopSession shop, Newtonsoft.Json.Linq.JObject data) => readState?.Invoke(shop, data);

    private Action<ShopSession> assembleShop;
    internal void OnShopCreated(Action<ShopSession> assemble) => assembleShop += assemble;
    internal void Assemble(ShopSession shop) => assembleShop?.Invoke(shop);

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
        Customers = all.AsReadOnly();
        RegularCustomers = all.Exists(entry => entry.RequiresInvitation)
            ? all.FindAll(entry => !entry.RequiresInvitation).AsReadOnly() : Customers;
        return Customers;
    }
    internal IReadOnlyList<PhoneServiceDefinition> ClosePhoneServices()
    {
        var depths = new Dictionary<ResourceId, bool>();
        foreach (var definition in services.Values) ValidatePrerequisites(definition, depths);
        return PhoneServices = new List<PhoneServiceDefinition>(services.Values).AsReadOnly();
    }
    internal IReadOnlyList<OutsideDestinationDefinition> CloseDestinations() =>
        OutsideDestinations = new List<OutsideDestinationDefinition>(destinations.Values).AsReadOnly();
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
