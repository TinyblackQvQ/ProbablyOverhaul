using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Per-registration immutable catalog of scannable print programs indexed by chip item ID.</summary>
public class ProgrammableChipCatalog
{
    private readonly Dictionary<ResourceId, Entry> entries;
    private readonly Func<IGameItem, IGameItem, bool> canScanTarget;

    public readonly struct Entry
    {
        public ResourceId ChipId { get; }
        public IPrintProgram Program { get; }
        public TextRef Name { get; }
        public bool Scannable { get; }
        public Entry(ResourceId chipId, IPrintProgram program, TextRef name, bool scannable)
        {
            ChipId = chipId;
            Program = program;
            Name = name;
            Scannable = scannable;
        }
    }

    public ProgrammableChipCatalog(Dictionary<ResourceId, Entry> entries, Func<IGameItem, IGameItem, bool> canScanTarget)
    {
        this.entries = entries ?? throw new ArgumentNullException(nameof(entries));
        this.canScanTarget = canScanTarget ?? (static (_, _) => true);
    }

    public bool TryGet(ResourceId chipId, out Entry entry) => entries.TryGetValue(chipId, out entry);
    public bool AllowsScan(IGameItem chip, IGameItem target) => canScanTarget(chip, target);
}

/// <summary>Cached localization bindings for <see cref="ProgrammablePrintChip"/> tooltips and window rows.</summary>
public class ProgrammableChipTexts
{
    public TextRef ActiveTooltip { get; }
    public TextRef BlankTooltip { get; }
    public TextRef MemoryTooltip { get; }
    public TextRef WindowTitle { get; }
    public TextRef ActiveLabel { get; }
    public TextRef ActivateButton { get; }
    public TextRef DeleteButton { get; }
    public TextRef ScanAllButton { get; }
    public TextRef UnknownRecipe { get; }

    public ProgrammableChipTexts(TextCatalog texts, ResourceId itemId)
    {
        ActiveTooltip = texts.Bind(itemId, "tooltip_active", "Active Recipe: {0}");
        BlankTooltip = texts.Bind(itemId, "tooltip_blank", "No Active Recipe");
        MemoryTooltip = texts.Bind(itemId, "tooltip_memory", "Recipes in Memory: {0}");
        WindowTitle = texts.Bind(itemId, "window_title", "Recipes in Memory: {0}");
        ActiveLabel = texts.Bind(itemId, "active_label", "Active");
        ActivateButton = texts.Bind(itemId, "btn_activate", "Activate");
        DeleteButton = texts.Bind(itemId, "btn_delete", "Delete");
        ScanAllButton = texts.Bind(itemId, "btn_scan_all", "Scan All Owned Chips");
        UnknownRecipe = texts.Bind(itemId, "unknown_recipe", "Unknown recipe ({0})");
    }
}

/// <summary>Programmable 3D printer chip implementation mirroring upstream 101-rev2 ProgrammableChipHelper.</summary>
public class ProgrammablePrintChip : ItemComponent, IProgrammablePrintChip, IItemDropSource, IItemStateComponent, IItemStateReadComplete, IItemInfoProvider
{
    private static readonly IReadOnlyList<PrintMaterial> EmptyMaterials = Array.Empty<PrintMaterial>();
    private readonly Func<ProgrammableChipCatalog> catalogProvider;
    private readonly ProgrammableChipTexts texts;
    private readonly List<ResourceId> memory = new();
    private ResourceId? activeChipId;
    private IPrintProgram activeProgram;

    public IReadOnlyList<ResourceId> Memory { get; }
    public ResourceId? ActiveChipId => activeChipId;
    public bool HasActiveProgram => activeProgram != null;
    public ProgrammableChipTexts Texts => texts;
    public event Action Changed;

    public ProgrammablePrintChip(Func<ProgrammableChipCatalog> catalogProvider, ProgrammableChipTexts texts)
    {
        this.catalogProvider = catalogProvider ?? throw new ArgumentNullException(nameof(catalogProvider));
        this.texts = texts ?? throw new ArgumentNullException(nameof(texts));
        Memory = memory.AsReadOnly();
    }

    private ProgrammableChipCatalog Catalog => catalogProvider();

    public bool IsBusy
    {
        get
        {
            if (Owner == null || Owner.Lifecycle != ItemLifecycle.Alive) return false;
            var cursor = Owner.ImmediateHolder() as IItemOwnedComponent;
            while (cursor?.Owner is { } ancestor)
            {
                if (ancestor.Storage is ILockableStorage { IsLocked: true }) return true;
                if (ancestor.TryGet<Printer>(out var printer) && printer.IsActive) return true;
                if (ancestor.TryGet<IPrintJob>(out var job) && (job.ProductsRemaining > 0 || job.WorkRemaining > 0)) return true;
                cursor = ancestor.ImmediateHolder() as IItemOwnedComponent;
            }
            return false;
        }
    }

    public int Work => activeProgram?.Work ?? 0;
    public IReadOnlyList<PrintMaterial> Materials => activeProgram?.Materials ?? EmptyMaterials;
    public bool AcceptsModules(IReadOnlyList<IPrinterModule> modules) => activeProgram != null && activeProgram.AcceptsModules(modules);
    public PrintBatch MakeBatch(IReadOnlyList<IGameItem> inputs, IReadOnlyList<IPrinterModule> modules) =>
        activeProgram != null ? activeProgram.MakeBatch(inputs, modules) : default;

    public bool IsRecipeKnown(ResourceId chipId) => Catalog.TryGet(chipId, out _);

    public string ResolveRecipeDisplayName(ResourceId chipId) =>
        Catalog.TryGet(chipId, out var entry) ? entry.Name.Value : texts.UnknownRecipe.Format(chipId.Id);

    private static bool IsEffectivelyOwnedBy(IGameItem item, Player player)
    {
        if (item == null || player == null || item.Lifecycle != ItemLifecycle.Alive) return false;
        if (!ReferenceEquals(item.Components.Possession?.Owner, player)) return false;
        var cursor = item.ImmediateHolder() as IItemOwnedComponent;
        while (cursor?.Owner is { } ancestor)
        {
            if (!ReferenceEquals(ancestor.Components.Possession?.Owner, player)) return false;
            if (ancestor.Storage is ILockableStorage { IsLocked: true }) return false;
            cursor = ancestor.ImmediateHolder() as IItemOwnedComponent;
        }
        return true;
    }

    public bool CanScan(IGameItem target)
    {
        if (Owner == null || Owner.Lifecycle != ItemLifecycle.Alive || target == null || ReferenceEquals(target, Owner))
            return false;
        if (Owner.Components.Possession?.Owner is not Player player) return false;
        if (!IsEffectivelyOwnedBy(target, player)) return false;
        var catalog = Catalog;
        if (target.TryGet<IProgrammablePrintChip>(out var other))
            return HasMissingRecipe(catalog, other) && catalog.AllowsScan(Owner, target);
        var chipId = target.Definition.Id;
        if (memory.Contains(chipId)) return false;
        if (!catalog.TryGet(chipId, out var entry) || !entry.Scannable || entry.Program == null || entry.Program.Work <= 0)
            return false;
        return catalog.AllowsScan(Owner, target);
    }

    private bool HasMissingRecipe(ProgrammableChipCatalog catalog, IProgrammablePrintChip other)
    {
        var otherMemory = other.Memory;
        for (int i = 0; i < otherMemory.Count; i++)
        {
            var id = otherMemory[i];
            if (memory.Contains(id)) continue;
            if (catalog.TryGet(id, out var entry) && !entry.Scannable) continue;
            return true;
        }
        return false;
    }

    private int CopyMemorySilent(ProgrammableChipCatalog catalog, IProgrammablePrintChip other)
    {
        var otherMemory = other.Memory;
        List<ResourceId> missing = null;
        for (int i = 0; i < otherMemory.Count; i++)
        {
            var id = otherMemory[i];
            if (memory.Contains(id)) continue;
            if (catalog.TryGet(id, out var entry) && !entry.Scannable) continue;
            missing ??= new List<ResourceId>();
            if (!missing.Contains(id)) missing.Add(id);
        }
        if (missing == null || missing.Count == 0) return 0;
        memory.AddRange(missing);
        if (!activeChipId.HasValue && !IsBusy)
        {
            if (other.ActiveChipId is { } srcActive && memory.Contains(srcActive) &&
                catalog.TryGet(srcActive, out var srcEntry) && srcEntry.Program is { Work: > 0 })
            {
                activeChipId = srcActive;
                activeProgram = srcEntry.Program;
            }
            else
            {
                for (int i = 0; i < missing.Count; i++)
                {
                    if (catalog.TryGet(missing[i], out var entry) && entry.Program is { Work: > 0 })
                    {
                        activeChipId = missing[i];
                        activeProgram = entry.Program;
                        break;
                    }
                }
            }
        }
        MarkDataChanged();
        return missing.Count;
    }

    public bool TryScan(IGameItem target)
    {
        if (TryScanCountSilent(target) <= 0) return false;
        ItemSound.Play(Owner, GameAudio.Scan);
        NotifyChanged();
        return true;
    }

    private int TryScanCountSilent(IGameItem target)
    {
        Owner?.Runtime?.RequireMainThread();
        if (!CanScan(target)) return 0;
        var catalog = Catalog;
        if (target.TryGet<IProgrammablePrintChip>(out var other))
            return CopyMemorySilent(catalog, other);
        var chipId = target.Definition.Id;
        memory.Add(chipId);
        if (!activeChipId.HasValue && !IsBusy && catalog.TryGet(chipId, out var entry))
        {
            activeChipId = chipId;
            activeProgram = entry.Program;
        }
        MarkDataChanged();
        return 1;
    }

    public int ScanAllOwned(Player player)
    {
        Owner?.Runtime?.RequireMainThread();
        if (Owner == null || player == null || !ReferenceEquals(Owner.Components.Possession?.Owner, player))
            return 0;
        var session = SalvageContent.ShopHolder(Owner)?.Session ?? player.Inventory?.Session;
        if (session == null) return 0;
        int scanned = 0;
        foreach (var candidate in session.OwnedItems())
            if (player.HeldItems.Contains(candidate)) scanned += TryScanCountSilent(candidate);
        if (session.IsOutside)
            foreach (var candidate in session.OutingItems())
                if (player.HeldItems.Contains(candidate)) scanned += TryScanCountSilent(candidate);
        if (scanned > 0)
        {
            ItemSound.Play(Owner, GameAudio.Scan);
            NotifyChanged();
        }
        return scanned;
    }

    public bool CanActivate(ResourceId chipId) =>
        Owner != null && Owner.Lifecycle == ItemLifecycle.Alive &&
        !IsBusy && memory.Contains(chipId) &&
        Catalog.TryGet(chipId, out var entry) && entry.Program != null;

    public bool TryActivate(ResourceId chipId)
    {
        Owner?.Runtime?.RequireMainThread();
        if (!CanActivate(chipId)) return false;
        var entry = Catalog.TryGet(chipId, out var found) ? found : default;
        if (entry.Program == null) return false;
        activeChipId = chipId;
        activeProgram = entry.Program;
        MarkDataChanged();
        NotifyChanged();
        return true;
    }

    public bool CanDelete(ResourceId chipId)
    {
        if (Owner == null || Owner.Lifecycle != ItemLifecycle.Alive || !memory.Contains(chipId))
            return false;
        return !(activeChipId?.Equals(chipId) == true && IsBusy);
    }

    public bool TryDelete(ResourceId chipId)
    {
        Owner?.Runtime?.RequireMainThread();
        if (!CanDelete(chipId)) return false;
        if (activeChipId?.Equals(chipId) == true)
        {
            activeChipId = null;
            activeProgram = null;
        }
        memory.Remove(chipId);
        MarkDataChanged();
        NotifyChanged();
        return true;
    }

    public bool CanUseOn(IGameItem target) => CanScan(target);
    public bool TryUseOn(IGameItem target) => TryScan(target);
    public bool UseOnDrop(IGameItem target, ItemDropPhase phase) =>
        phase == ItemDropPhase.Preview ? CanScan(target) : TryScan(target);

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (activeChipId is { } id && activeProgram != null)
            output.Add(new ItemInfoEntry(texts.ActiveTooltip.Format(ResolveRecipeDisplayName(id)), null, Presentation.ItemHintStyle.Complete));
        else
            output.Add(new ItemInfoEntry(texts.BlankTooltip.Value, null, Presentation.ItemHintStyle.Warning));
        output.Add(new ItemInfoEntry(texts.MemoryTooltip.Format(memory.Count), null, Presentation.ItemHintStyle.Progress));
        if (activeProgram is IItemInfoProvider provider)
            provider.WriteInfo(in context, output);
    }

    private void NotifyChanged()
    {
        Owner?.Components.NotifyInformationChanged();
        Changed?.Invoke();
    }

    public string StateKey => "ps::component/programmable_print_chip";
    public int SchemaVersion => 1;

    public JObject SaveData()
    {
        var arr = new JArray();
        for (int i = 0; i < memory.Count; i++) arr.Add(memory[i].FullId);
        var data = new JObject { ["memory"] = arr };
        if (activeChipId is { } id) data["active"] = id.FullId;
        return data;
    }

    public void ReadData(JObject data, int version)
    {
        if (version != 1) throw new ArgumentException("Invalid programmable print chip schema version.");
        var parsed = new List<ResourceId>();
        var seen = new HashSet<ResourceId>();
        if (data?["memory"] is { } memToken && memToken.Type != JTokenType.Null)
        {
            if (memToken is not JArray arr) throw new ArgumentException("Invalid programmable chip memory array.");
            for (int i = 0; i < arr.Count; i++)
            {
                if (arr[i].Type != JTokenType.String) throw new ArgumentException("Invalid programmable chip memory entry.");
                var id = ResourceId.Parse((string)arr[i]);
                if (seen.Add(id)) parsed.Add(id);
            }
        }
        ResourceId? nextActive = null;
        if (data?["active"] is { } actToken && actToken.Type != JTokenType.Null)
        {
            if (actToken.Type != JTokenType.String) throw new ArgumentException("Invalid programmable chip active recipe.");
            string raw = (string)actToken;
            if (!string.IsNullOrEmpty(raw)) nextActive = ResourceId.Parse(raw);
        }
        memory.Clear();
        memory.AddRange(parsed);
        activeChipId = nextActive.HasValue && seen.Contains(nextActive.Value) ? nextActive : null;
        ResolveActiveProgram();
    }

    public void AfterRead() => ResolveActiveProgram();

    private void ResolveActiveProgram()
    {
        if (activeChipId is { } id && Catalog.TryGet(id, out var entry) && entry.Program != null)
            activeProgram = entry.Program;
        else
        {
            // Upstream 101-rev2 DropUnknownActiveRecipe: clear unknown active selection while keeping ID in memory for display/deletion.
            activeChipId = null;
            activeProgram = null;
        }
    }
}
