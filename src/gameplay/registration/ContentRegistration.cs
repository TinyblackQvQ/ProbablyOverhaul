using System.Collections.Generic;
using System.Threading;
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

public abstract class ContentMod
{
    public string Source { get; }
    public IReadOnlyList<string> Dependencies { get; }
    protected ContentMod(string source, params string[] dependencies)
    {
        Source = ResourceId.NormalizeSource(source);
        var copy = new string[dependencies.Length];
        for (int i = 0; i < copy.Length; i++) copy[i] = ResourceId.NormalizeSource(dependencies[i]);
        Dependencies = Array.AsReadOnly(copy);
    }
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
public sealed class ContentRegistration : IFlowExecution<ContentContext>
{
    private readonly ItemRegistry items;
    private ItemDefinitions draftItems;
    internal object FunctionBatch { get; } = new();
    private readonly List<FunctionPlan> functionPlans = new();
    internal FunctionPlan<T, TArgs, TResult> PlanFunction<T, TArgs, TResult>(HandlerSlot<T> slot,
        Func<T, Func<TArgs, TResult>> unpack, Func<Func<TArgs, TResult>, T> pack) where T : Delegate
    {
        foreach (var plan in functionPlans)
            if (ReferenceEquals(plan.Slot, slot))
                return plan as FunctionPlan<T, TArgs, TResult> ?? throw new InvalidOperationException("Use the same argument and result types for this function.");
        var added = new FunctionPlan<T, TArgs, TResult>(slot, unpack, pack);
        functionPlans.Add(added);
        return added;
    }

    internal bool IsCurrentFunction(HandlerSlot slot) => slot.Batch != null ? ReferenceEquals(slot.Batch, FunctionBatch) : slot.Owner switch
    {
        ItemDefinition item => draftItems != null && draftItems.TryGet(item.Id, out var current) && ReferenceEquals(current, item)
            && (slot.Assembly == null || ReferenceEquals(slot.Assembly, draftItems.AssemblyFor(item)) && slot.IsBound()),
        SceneDefinition scene => Scenes.TryGet(scene.Id, out var current) && ReferenceEquals(current, scene),
        _ => false
    };
    internal IItemRegistry CurrentItems => (IItemRegistry)draftItems ?? items;
    private int loadThread;
    internal bool OnLoadThread => loadThread == Environment.CurrentManagedThreadId;
    internal ItemRegistration ItemEdits { get; private set; }
    private readonly Dictionary<(ResourceId Owner, ResourceId Target, string Operation, object Receiver), Origin> origins = new();
    private readonly List<RegistrationConflict> conflicts = new List<RegistrationConflict>();
    private readonly struct Origin
    {
        internal readonly string Source;
        internal readonly bool Overridden;
        internal Origin(string source, bool overridden) { Source = source; Overridden = overridden; }
    }
    public AssetCatalog Assets { get; }
    public CategoryRegistry Categories { get; }
    public SceneRegistry Scenes { get; } = new SceneRegistry();
    public IItemRegistry Items => items;
    public IItemFactory ItemFactory { get; }
    public IEventBus Events { get; }
    public FlowResults Results { get; } = new FlowResults();
    public ContentFlow CurrentFlow { get; private set; }
    internal ContentContext ActiveContext { get; private set; }
    public ContentPhase Phase { get; private set; }
    public IReadOnlyList<RegistrationConflict> Conflicts { get; }
    public event Action<RegistrationConflict> ConflictDetected;
    public SettingsRegistry Settings { get; } = new SettingsRegistry(true);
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
        Assets = assets ?? throw new ArgumentNullException(nameof(assets));
        this.items = items ?? throw new ArgumentNullException(nameof(items));
        ItemFactory = new ItemFactory(items);
        Events = events ?? throw new ArgumentNullException(nameof(events));
        Perks = new PerkRegistry(PlayerProperties);
        Chemistry = new ChemicalScheduler(Chemicals, true);
        Shop = new ShopCatalog(Texts, Chemistry);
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
        if (Interlocked.CompareExchange(ref loadThread, Environment.CurrentManagedThreadId, 0) != 0)
            throw new InvalidOperationException("This registration batch has already started.");
        try
        {
            Phase = ContentPhase.Configuring;
            var ordered = Order(mods, sharedPackage);
            var schedule = new FlowSchedule();
            BuiltInFlows.Define(schedule, this, savedSettings);
            foreach (var mod in ordered)
            {
                var plan = new RegistrationPlan(schedule, mod.Source);
                try { mod.ConfigureRegistration(plan); }
                finally { plan.Close(); }
            }
            schedule.Run(this, () => {
                foreach (var mod in ordered) Invoke(mod.Source, mod.PostSetupContent);
            });
            Assets.Prepare(Results.Get(BuiltInFlows.Audio));
            Phase = ContentPhase.PreparingAssets;
        }
        catch { AbortLoad(); throw; }
        finally { ItemEdits = null; }
    }

    internal bool TryPublish()
    {
        if (!OnLoadThread || Phase != ContentPhase.PreparingAssets) throw new InvalidOperationException("Registration is not awaiting assets.");
        try
        {
            if (!Assets.TryPublish()) return false;
            if (functionPlans.Count != 0)
            {
                var bindings = new List<Action>(functionPlans.Count);
                foreach (var plan in functionPlans)
                    if (IsCurrentFunction(plan.Slot)) bindings.Add(plan.Prepare());
                foreach (var bind in bindings) bind();
                functionPlans.Clear();
            }
            items.Publish(draftItems);
            draftItems = null;
            Phase = ContentPhase.Published;
            origins.Clear();
        }
        catch { AbortLoad(); throw; }
        foreach (var conflict in conflicts) ConflictDetected?.Invoke(conflict);
        return true;
    }

    private void AbortLoad()
    {
        CurrentFlow = null; Phase = ContentPhase.Failed; draftItems = null;
        Results.Clear(); origins.Clear(); conflicts.Clear(); functionPlans.Clear();
        Assets.Dispose();
    }
    private static List<ContentMod> Order(IEnumerable<ContentMod> input, Func<ContentMod, bool> sharedPackage)
    {
        if (input == null) throw new ArgumentNullException(nameof(input));
        var mods = new List<ContentMod>(input);
        var bySource = new Dictionary<string, List<ContentMod>>(StringComparer.Ordinal);
        foreach (var mod in mods)
        {
            if (mod == null) throw new ArgumentException("Missing content mod.", nameof(input));
            if (!bySource.TryGetValue(mod.Source, out var group)) bySource.Add(mod.Source, group = new());
            else if (mod.Source == ResourceId.VanillaSource || sharedPackage?.Invoke(group[0]) != true || !sharedPackage(mod) || group.Contains(mod))
                throw new ArgumentException($"Duplicate normalized mod source '{mod.Source}'.", nameof(input));
            group.Add(mod);
        }
        if (!bySource.ContainsKey(ResourceId.VanillaSource)) throw new ArgumentException("The base-game content entry is required.", nameof(input));
        var states = new Dictionary<string, byte>(StringComparer.Ordinal);
        var ordered = new List<ContentMod>();
        void Visit(string source)
        {
            if (states.TryGetValue(source, out byte state))
            { if (state == 1) throw new InvalidOperationException("Cyclic Mod dependency: " + source); return; }
            if (!bySource.TryGetValue(source, out var group)) throw new InvalidOperationException("Missing Mod dependency: " + source);
            states[source] = 1;
            if (source != ResourceId.VanillaSource) Visit(ResourceId.VanillaSource);
            foreach (var entry in group)
                foreach (string dependency in entry.Dependencies) Visit(dependency);
            states[source] = 2;
            ordered.AddRange(group);
        }
        foreach (var mod in mods) Visit(mod.Source);
        return ordered;
    }
    void IFlowExecution<ContentContext>.EnterFlow(ContentFlow flow, ContentPhase phase)
    {
        CurrentFlow = flow;
        Phase = phase;
    }
    void IFlowExecution<ContentContext>.Invoke(string source, Action<ContentContext> action) => Invoke(source, action);
    private void Invoke(string source, Action<ContentContext> action)
    {
        var context = new ContentContext(this, source);
        ActiveContext = context;
        try { action(context); }
        finally { ActiveContext = null; }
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
