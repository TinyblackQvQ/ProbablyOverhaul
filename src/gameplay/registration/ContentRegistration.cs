using System.Collections.Generic;
using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Settings;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;

namespace ProbablyOverhaul.Content;

public abstract class ContentMod : RegistrationModule
{
    protected ContentMod(string source, params string[] dependencies) : base(source, dependencies) { }
    /// <summary>Declare this mod's flows and contributions before the batch is ordered.</summary>
    public virtual void ConfigureRegistration(RegistrationPlan plan) { }
    public virtual void PostSetupContent(ContentContext context) { }
}

public sealed class RegistrationConflict
{
    public ResourceId OwnerId { get; }
    public ResourceId TargetId { get; }
    public string Operation { get; }
    public string PreviousSource { get; }
    public string WinningSource { get; }
    internal RegistrationConflict(ResourceId owner, ResourceId target, string operation, string previous, string winner)
    { OwnerId = owner; TargetId = target; Operation = operation; PreviousSource = previous; WinningSource = winner; }
}

/// <summary>Composes the host services and loads the declared content flows once.</summary>
public sealed class ContentRegistration : IRunContent, IRegistrationDomain<ContentMod, ContentContext>
{
    [ThreadStatic] internal static ContentRegistration Loading;
    private readonly ItemRegistry items;
    private ItemDefinitions draftItems;
    internal readonly List<Action<ItemDefinition>> FinalItemBindings = new();
    internal ContentMod CurrentMod { get; set; }
    internal FunctionBatch Functions { get; } = new();

    private Dictionary<(ContentFlow, ResourceId), IContentDefinition> registeredDefinitions = new();

    internal void RegisterDefinition(IContentDefinition definition)
    {
        if (definition is FunctionDefinition editable)
            editable.BindRegistration(CurrentFlow, Functions.Identity);
        registeredDefinitions[(CurrentFlow, definition.Id)] = definition;
    }

    internal void RemoveDefinition(ResourceId id) => registeredDefinitions.Remove((CurrentFlow, id));

    internal bool TryGetDefinition<T>(ResourceId id, out T definition) where T : class, IContentDefinition
    {
        registeredDefinitions.TryGetValue((CurrentFlow, id), out var entry);
        definition = entry as T;
        return definition != null;
    }

    internal bool IsCurrentFunction(HandlerSlot slot) => slot.Batch != null ? ReferenceEquals(slot.Batch, Functions.Identity) : slot.Owner switch
    {
        ItemDefinition item => draftItems != null && draftItems.TryGet(item.Id, out var current) && ReferenceEquals(current, item)
            && (slot.BindingOwner == null || ReferenceEquals(slot.BindingOwner, draftItems.AssemblyFor(item)) && slot.IsBound()),
        FunctionDefinition d => ReferenceEquals(d.RegistrationBatch, Functions.Identity) &&
            registeredDefinitions.TryGetValue((d.OwningFlow, d.Id), out var registered) && ReferenceEquals(d, registered),
        SceneDefinition scene => Scenes.TryGet(scene.Id, out var current) && ReferenceEquals(current, scene),
        _ => false
    };
    internal IItemRegistry CurrentItems => (IItemRegistry)draftItems ?? items;
    internal RegistrationRuntime<ContentMod, ContentContext> Runtime { get; }
    internal bool OnLoadThread => Runtime.OnLoadThread;
    internal ItemRegistration ItemEdits { get; private set; }
    private readonly Dictionary<(ResourceId Owner, ResourceId Target, string Operation, object Receiver), Origin> origins = new();
    private readonly List<RegistrationConflict> conflicts = new List<RegistrationConflict>();
    private readonly struct Origin
    {
        internal string Source { get; }
        internal bool Overridden { get; }
        internal Origin(string source, bool overridden) { Source = source; Overridden = overridden; }
    }
    public AssetCatalog Assets { get; }
    public CategoryRegistry Categories { get; }
    public SceneRegistry Scenes { get; } = new SceneRegistry();
    public IItemRegistry Items => items;
    public IItemFactory ItemFactory { get; }
    public IEventBus Events { get; }
    public FlowResults Results => Runtime.Results;
    public ContentFlow CurrentFlow => Runtime.CurrentFlow;
    internal ContentContext ActiveContext => Runtime.ActiveContext;
    public ContentPhase Phase => Runtime.Phase;
    public IReadOnlyList<RegistrationConflict> Conflicts { get; }
    public event Action<RegistrationConflict> ConflictDetected;
    public SettingsRegistry Settings { get; } = new SettingsRegistry(true);
    public double? DefaultTicksPerSecond { get; internal set; }
    public I18n.I18n Texts { get; } = new();
    public ChemicalCatalog Chemicals { get; } = new ChemicalCatalog(true);
    public ChemicalScheduler Chemistry { get; }
    public NewGameCatalog NewGame { get; } = new NewGameCatalog();
    public PlayerPropertyRegistry PlayerProperties { get; } = new();
    public PerkRegistry Perks { get; }
    public ShopCatalog Shop { get; }
    public StoryCatalog Stories { get; } = new();
    public WineRecipeCatalog WineRecipes { get; } = new WineRecipeCatalog(true);

    public ContentRegistration(ItemRegistry items, IEventBus events) : this(items, events, Gameplay.GameDataFiles.LocalCatalog()) { }
    internal ContentRegistration(ItemRegistry items, IEventBus events, AssetCatalog assets)
    {
        Runtime = new RegistrationRuntime<ContentMod, ContentContext>(this, ResourceId.VanillaSource);
        Assets = assets ?? throw new ArgumentNullException(nameof(assets));
        this.items = items ?? throw new ArgumentNullException(nameof(items));
        ItemFactory = new ItemFactory(items);
        Events = events ?? throw new ArgumentNullException(nameof(events));
        Perks = new PerkRegistry(PlayerProperties);
        Chemistry = new ChemicalScheduler(Chemicals, true);
        Shop = new ShopCatalog(Results, Texts, Chemistry);
        Conflicts = conflicts.AsReadOnly();
        Categories = new CategoryRegistry(true);
        draftItems = items.BeginManagedRegistration(Categories);
    }

    internal ItemFlow OpenItems()
    {
        ItemEdits = new ItemRegistration(draftItems, Categories);
        ItemEdits.Open();
        return new ItemFlow(ItemEdits);
    }

    public void Load(IEnumerable<ContentMod> mods, JObject savedSettings = null)
    {
        BeginLoad(mods, savedSettings);
        Assets.WaitForReads();
        TryPublish();
    }

    internal void BeginLoad(IEnumerable<ContentMod> mods, JObject savedSettings = null, Func<ContentMod, bool> sharedPackage = null)
    {
        if (mods == null) throw new ArgumentNullException(nameof(mods));
        BeginRegistration(() => savedSettings, sharedPackage, null, mods);
    }

    internal void BeginRegistration(Func<JObject> readSettings, Func<ContentMod, bool> sharedPackage,
        Action<IReadOnlyList<ContentMod>> initialize, IEnumerable<ContentMod> mods = null)
    {
        var previous = Loading;
        Loading = this;
        try { Runtime.Begin(schedule => BuiltInFlows.Define(schedule, this, readSettings()), ConfigureModule, mods, sharedPackage, initialize); }
        finally { Loading = previous; }
    }

    private static void ConfigureModule(FlowSchedule<ContentContext> schedule, ContentMod mod)
    {
        var plan = new RegistrationPlan(schedule, mod.Source, mod);
        try { mod.ConfigureRegistration(plan); }
        finally { plan.Close(); }
    }

    ContentContext IRegistrationDomain<ContentMod, ContentContext>.OpenContext(string source) => new(this, source);
    void IRegistrationDomain<ContentMod, ContentContext>.Setup(ContentMod mod, ContentContext context) => mod.PostSetupContent(context);

    void IRegistrationDomain<ContentMod, ContentContext>.Prepare()
    {
        ItemEdits = null;
        Assets.Prepare(Results.Get(BuiltInFlows.Audio));
    }

    bool IRegistrationDomain<ContentMod, ContentContext>.FinishPreparation() => Assets.TryPublish();

    void IRegistrationDomain<ContentMod, ContentContext>.Publish()
    {
        Functions.Publish(IsCurrentFunction);
        foreach (var bind in FinalItemBindings)
            foreach (var definition in draftItems.Definitions) bind(definition);
        FinalItemBindings.Clear();
        registeredDefinitions = null;
        items.Publish(draftItems, Results);
        draftItems = null;
        origins.Clear();
    }

    internal bool TryPublish() => Runtime.TryActivate();

    void IRegistrationDomain<ContentMod, ContentContext>.Published()
    {
        foreach (var conflict in conflicts) ConflictDetected?.Invoke(conflict);
    }

    void IRegistrationDomain<ContentMod, ContentContext>.Release()
    {
        ItemEdits = null;
        draftItems = null;
        FinalItemBindings.Clear();
        origins.Clear(); conflicts.Clear(); Functions.Clear(); registeredDefinitions = null;
        try { Assets.Dispose(); }
        finally { Texts.Dispose(); }
    }

    internal bool CanEdit(ContentFlow flow) => ActiveContext != null && (CurrentFlow == flow || Results.Contains(flow));
    internal void RequireItemSetup()
    {
        if (!CanEdit(BuiltInFlows.Items) || (Phase != ContentPhase.PostRegister && Phase != ContentPhase.Setup))
            throw new InvalidOperationException("Item post-registration editing is not available in this phase.");
    }
    internal void Record(ResourceId owner, ResourceId target, string operation, string source, bool replacesDefault = false, object receiver = null)
    {
        var key = (owner, target, operation, receiver);
        bool replacing = origins.TryGetValue(key, out var old);
        if (replacing && old.Overridden) conflicts.Add(new RegistrationConflict(owner, target, operation, old.Source, source));
        origins[key] = new Origin(source, replacing || replacesDefault);
    }
}
