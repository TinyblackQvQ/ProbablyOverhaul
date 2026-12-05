using System;
using System.Globalization;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Runtime;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Chemistry;

/// <summary>Usable liquid capacity of this item, including installed tank expansions.</summary>
public interface ILiquidCapacity : IItemComponent { int Microlitres { get; } }

public sealed class LiquidCapacity : ISharableComponent, ILiquidCapacity
{
    public int Microlitres { get; }
    public LiquidCapacity(int microlitres) => Microlitres = microlitres > 0 ? microlitres : throw new ArgumentOutOfRangeException(nameof(microlitres));
}

/// <summary>The label currently visible to the player. The component owning identification supplies this text.</summary>
public interface ILiquidLabel : IItemComponent
{
    string DisplayName { get; }
}

public interface ILiquidContainer : IItemComponent
{
    IItemLiquid Contents { get; }
    /// <summary>Synchronous notification of this container's committed change. Prefer subscriptions within its item.
    /// A system that pours between two containers reads their combined result after Pour returns.</summary>
    event Action<ILiquidContainer> Changed;
    /// <summary>Replace one sample. Validate it first, then invoke the optional callback synchronously, at most once.
    /// A refusal or unchanged sample returns false without charging or notifying. After the callback succeeds,
    /// commit the replacement and raise Changed. Retain an owned copy of any mutable input.</summary>
    bool SetContents(IItemLiquid contents, Func<bool> commitCost = null);
}

public static class LiquidContainerEdits
{
    public static bool SetAmount(this ILiquidContainer container, Chemical chemical, int amount)
    {
        var current = container.Contents;
        if (current.GetAmount(chemical) == amount) return false;
        var edited = new GameLiquid(current.Catalog);
        edited.CopyFrom(current);
        edited.SetAmount(chemical, amount);
        return container.SetContents(edited);
    }
}

public readonly struct ChemicalRunResult
{
    public int Rounds { get; }
    public bool Stable { get; }
    public bool Changed { get; }
    internal ChemicalRunResult(int rounds, bool stable, bool changed)
    { Rounds = rounds; Stable = stable; Changed = changed; }
}

/// <summary>Owns sample data and reaction timing. Its holder, not a global chemical scheduler, drives updates.</summary>
public sealed class LiquidContainer : ItemComponent, ILiquidContainer, IItemTemperature, IThermalExchangeBody, IItemDocumentStateComponent, IFixedUpdatable, ISimulatedItemUpdate, IItemInfoProvider
{
    private ItemInfoEntry contentsInfo;
    private ILiquidCapacity capacity;
    private int shownCapacity;
    private string shownLabel, shownTitle;
    private readonly I18n.TextRef contentsTitle, labelTitle;
    internal ItemInfo BuildDetails(I18n.TextRef contents, I18n.TextRef label) =>
        BuildDetails(Owner, null, contents, label);
    private CultureInfo shownCulture;
    public const int DefaultMaximumRounds = 120;
    private readonly ChemicalScheduler scheduler;
    private LiquidReaction work;
    private double elapsedSinceRound;
    private double pendingPhaseHeat;
    private bool released;
    public GameLiquid Contents { get; }
    IItemLiquid ILiquidContainer.Contents => Contents;
    private readonly long maximumVolume;
    private readonly Func<bool> acceptsIncrease;
    public double Temperature => Contents.Temperature;
    public bool HasThermalMass => Contents.Volume > 0;
    private long retentionVolume = -1;
    private double retention;
    public double AmbientRetentionPerSecond
    {
        get
        {
            long volume = Contents.Volume;
            if (volume != retentionVolume)
            {
                retention = volume == 0 ? 1 : Math.Exp(-6.25 / (Math.Sqrt(volume) + 11));
                retentionVolume = volume;
            }
            return retention;
        }
    }
    /// <summary>One sample backs both the liquid and the item-temperature contracts.</summary>
    public void Register(ItemBuilder builder)
    {
        builder.Add<ILiquidContainer>(this);
        builder.Add<IItemTemperature>(this);
    }
    public bool NeedsReaction { get; private set; } = true;
    public event Action<ILiquidContainer> Changed;
    public string StateKey => "probablystolen::component/item_liquid";
    public int SchemaVersion => 2;

    public static ItemInfo BuildDefaultInfo(LiquidContainer liquid) => BuildDefaultInfo(liquid, null);

    public static ItemInfo BuildDefaultInfo(LiquidContainer liquid, IItemInfoPresentation contentsPresentation) =>
        liquid.BuildDetails(liquid.Owner, contentsPresentation);

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output) =>
        WriteInfo(context.Item, context.View, output, null);

    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output, IItemInfoPresentation contentsPresentation)
    {
        if (view == ItemInfoView.Details) BuildDefaultInfo(this, contentsPresentation).Write(view, output);
    }

    private ItemInfo BuildDetails(IGameItem item, IItemInfoPresentation contentsPresentation,
        I18n.TextRef contents = null, I18n.TextRef labelHeading = null)
    {
        string label = item.TryGet<ILiquidLabel>(out var marking) ? marking.DisplayName : null;
        var culture = CultureInfo.CurrentCulture;
        string title = (contents ?? contentsTitle)?.Value ?? LiquidContainerContent.ContentsHeading;
        if (shownCapacity != (capacity?.Microlitres ?? 0) || shownTitle != title || shownCulture == null || !ReferenceEquals(culture, shownCulture) || shownLabel != label)
        {
            shownCapacity = capacity?.Microlitres ?? 0;
            shownTitle = title;
            RebuildContentsInfo(culture, label);
        }
        var amount = contentsPresentation == null ? contentsInfo : contentsInfo.WithPresentation(contentsPresentation);
        return string.IsNullOrEmpty(label) ? new ItemInfo(amount)
            : new ItemInfo(new ItemInfoEntry(label, (labelHeading ?? labelTitle)?.Value ?? LiquidContainerContent.LabelHeading).OnlyIn(ItemInfoView.Details), amount);
    }

    private void RebuildContentsInfo(CultureInfo culture, string label)
    {
        long volume = Contents.Volume;
        string amount = (volume / 1000m).ToString("F0", culture) + "mL";
        string suffix = volume > 0 && !string.IsNullOrEmpty(label) ? " " + label : "";
        contentsInfo = capacity != null
            ? new ItemInfoEntry(amount + "/" + (capacity.Microlitres / 1000m).ToString("F0", culture) + "mL" + suffix,
                volume, capacity.Microlitres, shownTitle)
            : new ItemInfoEntry(amount + suffix, shownTitle);
        contentsInfo = contentsInfo.OnlyIn(ItemInfoView.Details);
        shownLabel = label;
        shownCulture = culture;
    }

    public LiquidContainer(ChemicalScheduler scheduler, IItemLiquid initialContents = null, long maximumVolume = long.MaxValue,
        I18n.TextRef contentsTitle = null, I18n.TextRef labelTitle = null, Func<bool> acceptsIncrease = null)
    {
        this.acceptsIncrease = acceptsIncrease;
        this.contentsTitle = contentsTitle;
        this.labelTitle = labelTitle;
        this.scheduler = scheduler ?? throw new ArgumentNullException(nameof(scheduler));
        if (!scheduler.IsReady) throw new InvalidOperationException("Complete recipe registration before assembling items.");
        if (maximumVolume < 0 || initialContents?.Volume > maximumVolume) throw new ArgumentOutOfRangeException(nameof(maximumVolume));
        this.maximumVolume = maximumVolume;
        Contents = new GameLiquid(scheduler.Catalog);
        if (initialContents != null) Contents.CopyFrom(initialContents);
        work = new LiquidReaction(scheduler.Catalog);
    }
    public bool SetAmount(Chemical chemical, int amount)
    {
        EnsureAvailable();
        int previous = Contents.GetAmount(chemical);
        if (amount > previous && acceptsIncrease?.Invoke() == false) return false;
        if (Contents.Volume - previous + amount > VolumeLimit) return false;
        if (!Contents.SetAmount(chemical, amount)) return false;
        pendingPhaseHeat = 0;
        InvalidateAndNotify();
        return true;
    }
    public bool SetTemperature(double temperature)
    {
        EnsureAvailable();
        if (!Contents.SetTemperature(temperature)) return false;
        pendingPhaseHeat = 0;
        NeedsReaction = true;
        Notify(volumeChanged: false);
        return true;
    }
    bool IThermalExchangeBody.ExchangeTo(double nextTemperature)
    {
        EnsureAvailable();
        long previousVolume = Contents.Volume;
        if (!LiquidThermodynamics.TransferHeatWithPhaseChange(Contents, nextTemperature, VolumeLimit, ref pendingPhaseHeat))
            return false;
        NeedsReaction = true;
        Notify(volumeChanged: Contents.Volume != previousVolume);
        return true;
    }
    public bool AddEnergyMillijoules(long delta)
    {
        EnsureAvailable();
        if (!Contents.AddEnergyMillijoules(delta)) return false;
        pendingPhaseHeat = 0;
        InvalidateAndNotify(); return true;
    }
    /// <summary>Publish one actual batch change. The caller's sample data is copied, never adopted as live state.</summary>
    private long VolumeLimit => Math.Min(maximumVolume, capacity?.Microlitres ?? long.MaxValue);
    public bool SetContents(IItemLiquid contents, Func<bool> commitCost = null)
    {
        EnsureAvailable();
        if (contents != null && (contents.Volume > VolumeLimit || contents.Volume > Contents.Volume && acceptsIncrease?.Invoke() == false)) return false;
        return ReplaceContents(contents, commitCost);
    }

    private bool ReplaceContents(IItemLiquid contents, Func<bool> commitCost)
    {
        if (contents == null) throw new ArgumentNullException(nameof(contents));
        if (contents.Volume > maximumVolume || !ReferenceEquals(contents.Catalog, Contents.Catalog)) return false;
        var sample = GameLiquid.Materialize(contents);
        if (commitCost != null && (!Contents.DiffersFrom(sample) || !commitCost())) return false;
        if (!Contents.CopyFrom(sample)) return false;
        pendingPhaseHeat = 0;
        InvalidateAndNotify();
        return true;
    }
    public void OnFixedUpdate(double elapsedSeconds)
    {
        if (released) return;
        if (double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds) || elapsedSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(elapsedSeconds));
        AdvanceSimulation(elapsedSeconds * scheduler.Speed);
    }

    IItemSimulationRate ISimulatedItemUpdate.Rate => scheduler;
    void ISimulatedItemUpdate.AdvanceSimulation(double seconds) => AdvanceSimulation(seconds);

    private void AdvanceSimulation(double elapsedSeconds)
    {
        if (released) return;
        double interval = scheduler.BaseDuration;
        if (!NeedsReaction)
        {
            elapsedSinceRound = Math.Min(interval,elapsedSinceRound + elapsedSeconds);
            return;
        }
        if (Contents.Volume == 0) { NeedsReaction = false; elapsedSinceRound = 0; return; }
        elapsedSinceRound += elapsedSeconds;
        if (elapsedSinceRound < interval) return;
        int limit = scheduler.MaximumRoundsPerUpdate;
        int rounds = (int)Math.Min(limit,Math.Floor(elapsedSinceRound / interval));
        // Keep partial progress when a fixed update crosses a boundary.
        // The default single-round policy skips missed whole intervals after a stall.
        elapsedSinceRound = limit == 1 && elapsedSinceRound >= 2 * interval
            ? elapsedSinceRound % interval
            : elapsedSinceRound - rounds * interval;
        work.Load(Contents);
        for (int round = 0; round < rounds && NeedsReaction; round++)
            NeedsReaction = scheduler.CalculateNext(work) && work.Volume != 0;
        if (!NeedsReaction) elapsedSinceRound = 0;
        if (Contents.CopyFrom(work.Contents)) Notify();
    }
    /// <summary>Explicit batch operation (for example a static simulation), never called from a read.</summary>
    public ChemicalRunResult ReactToEnd(int maximumRounds = DefaultMaximumRounds)
    {
        EnsureAvailable();
        if (maximumRounds <= 0) throw new ArgumentOutOfRangeException(nameof(maximumRounds));
        work.Load(Contents);
        int rounds = 0;
        bool reacted = work.Volume != 0;
        while (reacted && rounds < maximumRounds)
        {
            reacted = scheduler.CalculateNext(work);
            rounds++;
            if (work.Volume == 0) reacted = false;
        }
        NeedsReaction = reacted;
        elapsedSinceRound = 0;
        bool changed = Contents.CopyFrom(work.Contents);
        if (changed) Notify();
        return new ChemicalRunResult(rounds, !reacted, changed);
    }
    private void InvalidateAndNotify() { NeedsReaction = true; Notify(); }
    private void Notify(bool volumeChanged = true)
    {
        var owner = Owner;
        if (owner?.Lifecycle != ItemLifecycle.Alive) return;
        // Publish the data and its previously requested readout together, before any subscriber reads them.
        if (volumeChanged && shownCulture != null) RebuildContentsInfo(shownCulture, shownLabel);
        owner.Components.NotifyInformationChanged();
        Changed?.Invoke(this);
    }
    protected override void OnCreated() { Owner.TryGet(out capacity); NeedsReaction = true; }
    protected override void OnDestroyed() { released = true; Changed = null; work = null; }
    private void EnsureAvailable()
    {
        if (released) throw new ObjectDisposedException(nameof(LiquidContainer));
        Owner?.Runtime?.RequireMainThread();
    }
    public JObject SaveData()
    {
        var document = new ItemDataDocument();
        var result = SaveData(document); document.AddHeaders(result); return result;
    }
    public JObject SaveData(IItemFactory operationFactory) => SaveData(operationFactory.Document);
    private JObject SaveData(ItemDataDocument document)
    {
        EnsureAvailable();
        return LiquidSampleData.Write(Contents, document);
    }

    public void ReadData(JObject data, int schemaVersion) => ReadData(data, schemaVersion, new ItemDataDocument(data));
    public void ReadData(JObject data, int schemaVersion, IItemFactory operationFactory) => ReadData(data, schemaVersion, operationFactory.Document);
    private void ReadData(JObject data, int schemaVersion, ItemDataDocument document)
    {
        EnsureAvailable();
        if (schemaVersion != SchemaVersion) throw new ArgumentException("Unsupported liquid schema version.", nameof(schemaVersion));
        var restored = LiquidSampleData.Read(data, Contents.Catalog, document);
        if (restored.Volume > maximumVolume) throw new ArgumentException("Saved contents exceed container capacity.", nameof(data));
        ReplaceContents(restored, null);
    }
}

internal static class LiquidSampleData
{
    internal static JObject Write(IItemLiquid sample, ItemDataDocument document)
    {
        var table = document.UseChemicals(sample.Catalog);
        var components = new JArray();
        for (int i = 0; i < sample.Catalog.Count; i++)
        {
            var chemical = sample.Catalog.GetAt(i);
            int amount = sample.GetAmount(chemical);
            if (amount != 0) { components.Add(table.GetOrAdd(chemical)); components.Add(amount); }
        }
        return new JObject { ["temperature"] = sample.Temperature, ["components"] = components };
    }
    internal static GameLiquid Read(JObject data, ChemicalCatalog catalog, ItemDataDocument document)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        var restored = new GameLiquid(catalog, data.Value<double?>("temperature") ?? 20);
        var table = document.UseChemicals(catalog);
        if (!(data["components"] is JArray amounts) || (amounts.Count & 1) != 0)
            throw new ArgumentException("Expected chemical index/amount pairs.", nameof(data));
        for (int i = 0; i < amounts.Count; i += 2)
        {
            if (amounts[i].Type != JTokenType.Integer || amounts[i + 1].Type != JTokenType.Integer)
                throw new ArgumentException("Chemical indices and amounts must be integers.", nameof(data));
            var chemical = table.Resolve(amounts[i].Value<int>());
            int amount = amounts[i + 1].Value<int>();
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(data));
            if (amount == 0 || restored.GetAmount(chemical) != 0)
                throw new ArgumentException("Expected a single positive amount for " + chemical.Id.FullId, nameof(data));
            restored.SetAmount(chemical, amount);
        }
        return restored;
    }
}
