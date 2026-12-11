using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Purifier;

/// <summary>Installed Gutterflow Press attachment mounted on a Water Purifier (converts removed organic_waste into gutterflow_pellet feed).</summary>
public class GutterflowPressAttachment : ItemComponent, IGutterflowPressSocket, IItemUnitValue, IItemStateComponent, IItemInfoProvider
{
    public static readonly ResourceId OrganicWasteId = new(ResourceId.VanillaSource, "chemical", "organic_waste");
    public static readonly ResourceId PelletId = StockItem.Item("gutterflow_pellet");
    public static int DefaultKcalPerMl { get; } = 20;
    public static int DefaultKcalStep { get; } = 100;
    public static int DefaultMicrolitresPerStep { get; } = 5000;
    public static int DefaultPelletCapKcal { get; } = 4000;

    private readonly IItemFactory factory;
    private readonly long basePurifierValue;
    private readonly TextRef rateText;
    private readonly TextRef lastNightText;
    private bool installed;
    private bool registered;
    private int pendingMicrolitres;
    private long pendingKcal;
    private int lastNightKcal;
    private int addedUnitValue;

    public bool IsInstalled => installed;
    public bool UsesByproductTray => installed;
    public int PendingMicrolitres => pendingMicrolitres;
    private int InputPerStep
    {
        get
        {
            int rate = KcalPerMl.Value;
            int baseline = MicrolitresPerStep.Value;
            if (rate <= 0 || baseline <= 0) return 0;
            return (int)Math.Min(int.MaxValue, ((long)baseline * DefaultKcalPerMl + rate - 1) / rate);
        }
    }
    public int LastNightKcal => lastNightKcal;
    public int AddedUnitValue => addedUnitValue;
    public long UnitValue => basePurifierValue + (installed ? Math.Min(long.MaxValue - basePurifierValue, addedUnitValue) : 0);
    public IModifiableProperty<int> KcalPerMl { get; } = new ModifiableProperty<int>(DefaultKcalPerMl, static (a, b) => checked(a + b));
    public IModifiableProperty<int> KcalStep { get; } = new ModifiableProperty<int>(DefaultKcalStep, static (a, b) => checked(a + b));
    public IModifiableProperty<int> MicrolitresPerStep { get; } = new ModifiableProperty<int>(DefaultMicrolitresPerStep, static (a, b) => checked(a + b));
    public IModifiableProperty<int> PelletCapKcal { get; } = new ModifiableProperty<int>(DefaultPelletCapKcal, static (a, b) => checked(a + b));
    public event Action InstalledChanged;
    public event Action<int> PelletsProduced;

    public GutterflowPressAttachment(IItemFactory factory, long basePurifierValue, TextRef rateText, TextRef lastNightText)
    {
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        this.basePurifierValue = Math.Max(0, basePurifierValue);
        this.rateText = rateText ?? throw new ArgumentNullException(nameof(rateText));
        this.lastNightText = lastNightText ?? throw new ArgumentNullException(nameof(lastNightText));
    }

    protected override void OnCreated() => RegisterWithHost();

    private void RegisterWithHost()
    {
        if (registered || Owner == null || !Owner.TryGet<IPurifierMachine>(out var machine) || machine is not IPurifierByproductHost host ||
            !Owner.TryGet<IPurifierByproductAttachment>(out var attachment)) return;
        host.AttachByproduct(attachment);
        registered = true;
    }

    public bool TryInstall(int pressUnitValue)
    {
        Owner?.Runtime?.RequireMainThread();
        if (installed || Owner == null || Owner.Lifecycle != ItemLifecycle.Alive) return false;
        installed = true;
        addedUnitValue = Math.Max(0, pressUnitValue);
        pendingMicrolitres = 0;
        lastNightKcal = 0;
        MarkDataChanged();
        Owner.Components.NotifyInformationChanged();
        InstalledChanged?.Invoke();
        return true;
    }

    public bool AcceptsOutputItem(IGameItem item) =>
        installed && item != null && item.Definition.Id.Equals(PelletId) &&
        (Owner?.Components.Possession?.Owner == null || ReferenceEquals(item.Components.Possession?.Owner, Owner.Components.Possession.Owner));

    public void OnBeginCycle(PurifierMachine purifier, ItemProcessTrigger trigger) => OnBeginCycle((IPurifierByproductHost)purifier, trigger);

    public void OnBeginCycle(IPurifierByproductHost purifier, ItemProcessTrigger trigger)
    {
        if (!installed || trigger != ItemProcessTrigger.Overnight) return;
        if (lastNightKcal != 0)
        {
            lastNightKcal = 0;
            MarkDataChanged();
            Owner?.Components.NotifyInformationChanged();
        }
        if (purifier != null && pendingKcal > 0) FlushPellets(purifier);
    }

    public void OnChemicalsRemoved(PurifierMachine purifier, IReadOnlyDictionary<ResourceId, int> removedByChemical, ItemProcessTrigger trigger) =>
        OnChemicalsRemoved((IPurifierByproductHost)purifier, removedByChemical, trigger);

    public void OnChemicalsRemoved(IPurifierByproductHost purifier, IReadOnlyDictionary<ResourceId, int> removedByChemical, ItemProcessTrigger trigger)
    {
        if (!installed || purifier == null || removedByChemical == null) return;
        if (!removedByChemical.TryGetValue(OrganicWasteId, out int organicRemovedUl) || organicRemovedUl <= 0) return;
        int ulStep = InputPerStep;
        int kcalStep = KcalStep.Value;
        if (ulStep <= 0 || kcalStep <= 0) return;

        long total = (long)pendingMicrolitres + organicRemovedUl;
        int maxSteps = int.MaxValue / kcalStep;
        int steps = (int)Math.Min(maxSteps, total / ulStep);
        pendingMicrolitres = (int)Math.Min(int.MaxValue, total - (long)steps * ulStep);
        int kcal = checked(steps * kcalStep);
        pendingKcal += Math.Min((long)kcal, long.MaxValue - pendingKcal);
        FlushPellets(purifier);
        MarkDataChanged();
    }

    private void FlushPellets(IPurifierByproductHost purifier)
    {
        int requested = (int)Math.Min(int.MaxValue, pendingKcal);
        int produced = requested - AddPellets(purifier, requested);
        if (produced == 0) return;
        pendingKcal -= produced;
        lastNightKcal = (int)Math.Min(int.MaxValue, (long)lastNightKcal + produced);
        MarkDataChanged();
        Owner?.Components.NotifyInformationChanged();
        PelletsProduced?.Invoke(produced);
    }

    private int AddPellets(IPurifierByproductHost purifier, int kcal)
    {
        int cap = Math.Max(1, PelletCapKcal.Value);
        int remaining = kcal;
        foreach (var item in purifier.ByproductItems)
        {
            if (remaining <= 0) break;
            if (item.Definition.Id.Equals(PelletId) && item.TryGet<IPortionedFishFeed>(out var portioned) && portioned is IRefillableFishFeed feed)
                remaining -= Math.Clamp(feed.AddCalories(remaining, cap), 0, remaining);
        }
        while (remaining > 0)
        {
            int chunk = Math.Min(remaining, cap);
            var pellet = factory.Create(PelletId);
            bool placed = false;
            try
            {
                if (!pellet.TryGet<IPortionedFishFeed>(out var portioned)) return remaining;
                if (portioned is IRefillableFishFeed feed) feed.SetCalories(chunk);
                else
                {
                    // Old portions can supply a bag from their starting balance but cannot be refilled in place.
                    if (!pellet.TryGet<IItemCalories>(out var gauge) || gauge.Calories is not int initial || initial <= 0) return remaining;
                    chunk = Math.Min(chunk, initial);
                    if (chunk < initial) portioned.Draw(initial - chunk);
                    if (gauge.Calories != chunk) return remaining;
                }
                placed = purifier.TryStoreByproduct(pellet);
                remaining -= chunk;
            }
            finally
            {
                if (!placed && !pellet.IsHeld() && pellet.Lifecycle == ItemLifecycle.Alive)
                    pellet.Destroy();
            }
        }
        return remaining;
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (!installed) return;
        int input = InputPerStep;
        decimal rate = input <= 0 ? 0 : Math.Round(Math.Max(0, KcalStep.Value) * 1000m / input, 3);
        output.Add(new ItemInfoEntry(rateText.Format(rate), null, Presentation.ItemHintStyle.Progress));
        if (lastNightKcal > 0)
            output.Add(new ItemInfoEntry(lastNightText.Format(lastNightKcal), null, Presentation.ItemHintStyle.Complete));
    }

    public string StateKey => "ps::component/gutterflow_press";
    public int SchemaVersion => 1;

    public JObject SaveData()
    {
        if (!installed) return new JObject();
        return new JObject
        {
            ["installed"] = true,
            ["pendingUl"] = pendingMicrolitres,
            ["pendingKcal"] = pendingKcal,
            ["lastNightKcal"] = lastNightKcal,
            ["addedValue"] = addedUnitValue
        };
    }

    public void ReadData(JObject data, int version)
    {
        if (version != 1) throw new ArgumentException("Invalid gutterflow press schema version.");
        bool nextInstalled = data?["installed"] is { Type: JTokenType.Boolean } flag && (bool)flag;
        int nextPending = ReadNonNegative(data, "pendingUl");
        long nextKcal = 0;
        if (data?["pendingKcal"] is { Type: not JTokenType.Null } remainder)
        {
            if (remainder.Type != JTokenType.Integer || (nextKcal = (long)remainder) < 0)
                throw new ArgumentException("Invalid pending gutterflow press calories.");
        }
        int nextLast = ReadNonNegative(data, "lastNightKcal");
        int nextAdded = ReadNonNegative(data, "addedValue");
        if (data?["installed"] != null && data["installed"].Type != JTokenType.Null && data["installed"].Type != JTokenType.Boolean)
            throw new ArgumentException("Invalid gutterflow press installed flag.");
        bool changed = installed != nextInstalled;
        installed = nextInstalled;
        pendingMicrolitres = nextInstalled ? nextPending : 0;
        pendingKcal = nextInstalled ? nextKcal : 0;
        lastNightKcal = nextInstalled ? nextLast : 0;
        addedUnitValue = nextInstalled ? nextAdded : 0;
        // The machine restores its output slots after every component has read its state, before OnCreated.
        RegisterWithHost();
        if (changed) InstalledChanged?.Invoke();
    }

    private static int ReadNonNegative(JObject data, string key)
    {
        var token = data?[key];
        if (token == null || token.Type == JTokenType.Null) return 0;
        if (token.Type != JTokenType.Integer) throw new ArgumentException($"Invalid gutterflow press field '{key}'.");
        int value = (int)token;
        if (value < 0) throw new ArgumentException($"Gutterflow press field '{key}' cannot be negative.");
        return value;
    }
}
