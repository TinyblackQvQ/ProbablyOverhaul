using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Content;

namespace ProbablyOverhaul.Chemistry;

public enum NumberRelation { Less, LessOrEqual, Equal, MoreOrEqual, More }

public readonly struct ChemicalRecipeEntryTemperature
{
    public NumberRelation Relation { get; }
    public double Condition { get; }
    public ChemicalRecipeEntryTemperature(NumberRelation relation, double condition)
    {
        if ((uint)relation > (uint)NumberRelation.More) throw new ArgumentOutOfRangeException(nameof(relation));
        GameLiquid.ValidateTemperature(condition);
        Relation = relation; Condition = condition;
    }
    public bool CheckValid(double temperature) => Relation switch {
        NumberRelation.Less => temperature < Condition,
        NumberRelation.LessOrEqual => temperature <= Condition,
        NumberRelation.Equal => Math.Abs(temperature - Condition) < 0.0001,
        NumberRelation.MoreOrEqual => temperature >= Condition,
        NumberRelation.More => temperature > Condition,
        _ => false
    };
}

/// <summary>Reusable private calculation data. A recipe may write here, never to the live LiquidContainer.</summary>
public sealed class LiquidReaction
{
    public GameLiquid Contents { get; }
    /// <summary>Optional container item owning this liquid sample during scheduled reactions.</summary>
    public IGameItem Container { get; private set; }
    /// <summary>Optional thermal conditions of the container's active slot or shop environment.</summary>
    public TemperatureConditions? Environment { get; private set; }
    /// <summary>Optional thermal zone tag (for example <see cref="ThermalZones.FridgeFreeze"/>).</summary>
    public ResourceId? EnvironmentZone => Environment?.Zone;
    internal List<LiquidPhaseChangeEvent> PhaseChanges { get; } = new();
    internal long VolumeLimit { get; private set; } = long.MaxValue;
    internal double PendingPhaseHeat { get; set; }
    internal bool RetainPendingPhaseHeat { get; set; }
    public long Volume => Contents.Volume;
    public long EnergyMillijoules => Contents.EnergyMillijoules;
    public double Temperature
    {
        get => Contents.Temperature;
        set { if (Contents.SetTemperature(value)) WriteVersion++; }
    }
    internal long WriteVersion { get; private set; }
    public LiquidReaction(ChemicalCatalog catalog) { Contents = new GameLiquid(catalog); }
    internal LiquidReaction(GameLiquid workingSample) { Contents = workingSample; }
    internal void BindContext(IGameItem container, TemperatureConditions? environment, long volumeLimit = long.MaxValue, double pendingPhaseHeat = 0)
    {
        Container = container;
        Environment = environment;
        VolumeLimit = volumeLimit;
        PendingPhaseHeat = pendingPhaseHeat;
        RetainPendingPhaseHeat = false;
        PhaseChanges.Clear();
    }
    internal void RecordPhaseChange(LiquidPhaseChangeEvent change) => PhaseChanges.Add(change);
    public void Load(IItemLiquid source) { if (Contents.CopyFrom(source)) WriteVersion++; }
    public int GetAmount(Chemical chemical) => Contents.GetAmount(chemical);
    public void SetAmount(Chemical chemical, int amount)
    {
        if (Contents.SetAmount(chemical, amount)) WriteVersion++;
    }
    public bool AddAmount(Chemical chemical, long delta)
    {
        int previous = GetAmount(chemical);
        int next = GameLiquid.CheckedAmount(checked((long)previous + delta));
        if (next == previous) return false;
        SetAmount(chemical, next); return true;
    }
    public bool TryConsume(Chemical chemical, int amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        if (GetAmount(chemical) < amount) return false;
        AddAmount(chemical, -(long)amount); return true;
    }
    public bool AddEnergyMillijoules(long delta)
    {
        if (!Contents.AddEnergyMillijoules(delta)) return false;
        MarkChanged(); return true;
    }
    public bool TryConvert(Chemical input, int consumed, Chemical output, int produced)
    {
        if (consumed < 0 || produced < 0) throw new ArgumentOutOfRangeException(nameof(consumed));
        int inputIndex = Contents.Catalog.GetIndex(input), outputIndex = Contents.Catalog.GetIndex(output);
        int previous = Contents.AmountAt(inputIndex);
        if (previous < consumed) return false;
        int nextInput = previous - consumed;
        int nextOutput = GameLiquid.CheckedAmount((long)(inputIndex == outputIndex ? nextInput : Contents.AmountAt(outputIndex)) + produced);
        long volume = Contents.Volume + (long)produced - consumed;
        var capacitySum = Contents.ThermalState.HeatCapacity;
        capacitySum = inputIndex == outputIndex ? capacitySum.Add(((long)produced - consumed) * input.VolumetricHeatCapacity) :
            capacitySum.Add(-consumed * input.VolumetricHeatCapacity).Add(produced * output.VolumetricHeatCapacity);
        var capacity = LiquidThermodynamics.CapacityForVolume(capacitySum, volume);
        var state = LiquidThermodynamics.AtTemperature(capacity, Contents.Temperature);
        bool changed = inputIndex == outputIndex ? previous != nextOutput : consumed != 0 || produced != 0;
        if (changed)
        {
            if (inputIndex != outputIndex) Contents.WriteAmount(inputIndex, nextInput);
            Contents.WriteAmount(outputIndex, nextOutput); Contents.WriteSummary(volume, state); MarkChanged();
        }
        return true;
    }
    internal void MarkChanged() => WriteVersion++;
}

/// <summary>A shared recipe with pre-bound chemical references and no item owner or lifecycle.</summary>
public sealed class ChemicalRecipe : FunctionDefinition
{
    private Chemical[] entries;
    public IReadOnlyList<Chemical> EntryComponents { get; private set; }
    public HandlerSlot<Action<LiquidReaction>> Handler { get; }
    private int order;
    private ChemicalRecipeEntryTemperature? entryTemperature;
    public int Order { get => order; set { RequireEditable(); order = value; } }
    public ChemicalRecipeEntryTemperature? EntryTemperature { get => entryTemperature; set { RequireEditable(); entryTemperature = value; } }
    public ChemicalRecipe(ResourceId id, int order, Chemical[] entryComponents,
        Action<LiquidReaction> calculateNext, ChemicalRecipeEntryTemperature? entryTemperature = null) : base(id)
    {
        if (id.Kind != "chemical_recipe" || string.IsNullOrEmpty(id.Id)) throw new ArgumentException("A chemical recipe ID is required.", nameof(id));
        Order = order;
        SetEntryComponents(entryComponents);
        Handler = DefineFunction(calculateNext ?? throw new ArgumentNullException(nameof(calculateNext)), nameof(Handler));
        EntryTemperature = entryTemperature;
    }
    /// <summary>Definition setup only. Runtime matching reads the bound array directly.</summary>
    public void SetEntryComponents(params Chemical[] entryComponents)
    {
        RequireEditable();
        if (entryComponents != null)
            foreach (var entry in entryComponents)
                if (entry == null) throw new ArgumentException("Null entry chemical.", nameof(entryComponents));
        entries = entryComponents == null || entryComponents.Length == 0 ? Array.Empty<Chemical>() : (Chemical[])entryComponents.Clone();
        EntryComponents = Array.AsReadOnly(entries);
    }
    internal void ValidateCatalog(ChemicalCatalog catalog)
    {
        foreach (var entry in entries) catalog.GetIndex(entry);
    }
    internal void Run(LiquidReaction liquid)
    {
        if (EntryTemperature.HasValue && !EntryTemperature.Value.CheckValid(liquid.Temperature)) return;
        foreach (var entry in entries) if (liquid.GetAmount(entry) == 0) return;
        Handler.Value(liquid);
    }
}

/// <summary>Recipe service only. It owns no liquid queue, Unity callback, workload or refresh-rate timer.</summary>
public sealed class ChemicalScheduler : Items.IItemSimulationRate
{
    private readonly List<ChemicalRecipe> registration = new List<ChemicalRecipe>();
    private readonly bool contentManaged;
    private ChemicalRecipe[] recipes;
    private double speed = 1, baseDuration = 1;
    public ChemicalCatalog Catalog { get; }
    public bool IsReady => recipes != null;
    public int RecipeCount => recipes == null ? registration.Count : recipes.Length;
    /// <summary>Simulated seconds per elapsed second, shared by reactions and item heat exchange.</summary>
    public double Speed { get => speed; set { ValidatePositive(value); speed = value; } }
    public double BaseDuration { get => baseDuration; set { ValidatePositive(value); baseDuration = value; } }
    private int maximumRoundsPerUpdate = 1;
    /// <summary>Bound work per active liquid callback. One keeps the original fixed-update timing.</summary>
    public int MaximumRoundsPerUpdate
    {
        get => maximumRoundsPerUpdate;
        set => maximumRoundsPerUpdate = value >= 1 && value <= 64 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }
    /// <summary>When true, volatiles without an explicit BoilingProduct/FreezingProduct use vanilla REV13 percentage evaporation without latent heat or temperature clamping.</summary>
    public bool UseVanillaBoiling { get; set; }
    public double ReactionInterval => baseDuration / speed;
    public ChemicalScheduler(ChemicalCatalog catalog) : this(catalog, false) { }
    internal ChemicalScheduler(ChemicalCatalog catalog, bool contentManaged)
    { Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog)); this.contentManaged = contentManaged; }
    public void Register(ChemicalRecipe recipe)
    {
        RequireStandaloneRegistration();
        RegisterRecipe(recipe);
    }
    internal void RegisterRecipe(ChemicalRecipe recipe)
    {
        if (IsReady) throw new InvalidOperationException("Recipe registration has ended.");
        if (recipe == null) throw new ArgumentNullException(nameof(recipe));
        recipe.ValidateCatalog(Catalog);
        for (int i = 0; i < registration.Count; i++)
            if (registration[i].Id.Equals(recipe.Id)) { registration[i] = recipe; return; }
        registration.Add(recipe);
    }
    public bool Remove(ResourceId id)
    {
        RequireStandaloneRegistration();
        return RemoveRecipe(id);
    }
    internal bool RemoveRecipe(ResourceId id)
    {
        if (IsReady) throw new InvalidOperationException("Recipe registration has ended.");
        for (int i = 0; i < registration.Count; i++)
        {
            if (!registration[i].Id.Equals(id)) continue;
            registration.RemoveAt(i);
            return true;
        }
        return false;
    }
    public void CompleteRegistration()
    {
        RequireStandaloneRegistration();
        PublishRecipes();
    }
    private void RequireStandaloneRegistration()
    {
        if (contentManaged) throw new InvalidOperationException("This scheduler is registered and published through ContentContext/ContentRegistration.");
    }
    internal void PublishRecipes()
    {
        if (IsReady) return;
        if (!Catalog.IsReady) throw new InvalidOperationException("Complete chemical registration first.");
        foreach (var recipe in registration) recipe.ValidateCatalog(Catalog);
        // Stable insertion sort, once at registration. Equal Order retains registration position.
        recipes = registration.ToArray();
        foreach (var recipe in recipes) recipe.Freeze();
        for (int i = 1; i < recipes.Length; i++)
        {
            var current = recipes[i];
            int j = i - 1;
            while (j >= 0 && recipes[j].Order > current.Order) { recipes[j + 1] = recipes[j]; j--; }
            recipes[j + 1] = current;
        }
        registration.Clear();
    }
    public ChemicalRecipe GetRecipeAt(int index)
    {
        if (!IsReady) throw new InvalidOperationException("Complete recipe registration first.");
        return recipes[index];
    }
    /// <summary>Definition lookup during setup. Simulation uses the published, pre-bound array.</summary>
    public bool TryGetRecipe(ResourceId id, out ChemicalRecipe recipe)
    {
        for (int i = 0; i < RecipeCount; i++)
        {
            var candidate = recipes == null ? registration[i] : recipes[i];
            if (candidate.Id.Equals(id)) { recipe = candidate; return true; }
        }
        recipe = null;
        return false;
    }
    public ChemicalRecipe GetRecipe(ResourceId id) => TryGetRecipe(id, out var recipe) ? recipe :
        throw new KeyNotFoundException("Chemical recipe not registered: " + id);
    /// <summary>Advance private work data once. Later recipes see earlier results; no live item is modified.</summary>
    public bool CalculateNext(LiquidReaction liquid)
    {
        if (!IsReady) throw new InvalidOperationException("Complete recipe registration first.");
        if (liquid == null || !ReferenceEquals(liquid.Contents.Catalog, Catalog)) throw new ArgumentException("Wrong reaction catalog.", nameof(liquid));
        if (liquid.Volume == 0) return false;
        long before = liquid.WriteVersion;
        foreach (var recipe in recipes) recipe.Run(liquid); // never short-circuit later recipes
        return liquid.WriteVersion != before;
    }
    private static void ValidatePositive(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
    }
}
