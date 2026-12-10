using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Semantic role definition for a machine space (power, modules, input, output, chemical buffers, custom mod roles).</summary>
public class MachineSectionType : FunctionDefinition, IEquatable<MachineSectionType>
{
    private bool isInput;
    private bool isOutput;
    private bool isService;
    private TextRef label;

    public bool IsInput { get => isInput; set { RequireEditable(); isInput = value; } }
    public bool IsOutput { get => isOutput; set { RequireEditable(); isOutput = value; } }
    public bool IsService { get => isService; set { RequireEditable(); isService = value; } }
    public TextRef Label { get => label; set { RequireEditable(); label = value; } }

    public MachineSectionType(ResourceId id, bool isInput = false, bool isOutput = false, bool isService = false, TextRef label = null) : base(id)
    {
        if (id.Kind != "section_type" || string.IsNullOrEmpty(id.Id))
            throw new ArgumentException("Expected a section_type resource ID.", nameof(id));
        IsInput = isInput;
        IsOutput = isOutput;
        IsService = isService;
        Label = label;
    }

    public bool Equals(MachineSectionType other) => other != null && Id.Equals(other.Id);
    public override bool Equals(object obj) => obj is MachineSectionType other && Equals(other);
    public override int GetHashCode() => Id.GetHashCode();
    public override string ToString() => Id.FullId;
}

/// <summary>Standard built-in machine section types and inference helpers.</summary>
public static class MachineSectionTypes
{
    private static ResourceId TypeId(string name) => new(ResourceId.VanillaSource, "section_type", name);
    public static ResourceId Custom(string source, string name) => new(source, "section_type", name);

    public static readonly ResourceId PowerId = TypeId("power");
    public static readonly ResourceId ModulesId = TypeId("modules");
    public static readonly ResourceId InputId = TypeId("input");
    public static readonly ResourceId OutputId = TypeId("output");
    public static readonly ResourceId StorageId = TypeId("storage");
    public static readonly ResourceId ContainerId = TypeId("container");
    public static readonly ResourceId ManualId = TypeId("manual");
    public static readonly ResourceId FilterId = TypeId("filter");
    public static readonly ResourceId DispenserId = TypeId("dispenser");
    public static readonly ResourceId ProcessingId = TypeId("processing");

    public static readonly MachineSectionType Power = new(PowerId, isService: true);
    public static readonly MachineSectionType Modules = new(ModulesId, isService: true);
    public static readonly MachineSectionType Input = new(InputId, isInput: true);
    public static readonly MachineSectionType Output = new(OutputId, isOutput: true);
    public static readonly MachineSectionType Storage = new(StorageId, isInput: true, isOutput: true);
    public static readonly MachineSectionType Container = new(ContainerId, isInput: true, isOutput: true);
    public static readonly MachineSectionType Manual = new(ManualId, isService: true);
    public static readonly MachineSectionType Filter = new(FilterId, isService: true);
    public static readonly MachineSectionType Dispenser = new(DispenserId, isService: true);
    public static readonly MachineSectionType Processing = new(ProcessingId, isInput: true, isOutput: true);

    private static readonly MachineSectionType[] defaults =
        { Power, Modules, Input, Output, Storage, Container, Manual, Filter, Dispenser, Processing };

    static MachineSectionTypes()
    {
        foreach (var prototype in defaults) prototype.Freeze();
    }

    public static void RegisterDefaults(Action<MachineSectionType> register)
    {
        if (register == null) throw new ArgumentNullException(nameof(register));
        foreach (var prototype in defaults)
            register(new MachineSectionType(prototype.Id, prototype.IsInput, prototype.IsOutput, prototype.IsService, prototype.Label));
    }

    public static MachineSectionType Infer(string titleKey, SlotGrid region, string backdropSprite = null, string iconSprite = null)
    {
        if (!string.IsNullOrEmpty(titleKey))
        {
            if (titleKey.IndexOf("output", StringComparison.OrdinalIgnoreCase) >= 0) return Output;
            if (titleKey.IndexOf("input", StringComparison.OrdinalIgnoreCase) >= 0) return Input;
            if (titleKey.IndexOf("module", StringComparison.OrdinalIgnoreCase) >= 0) return Modules;
            if (titleKey.IndexOf("power", StringComparison.OrdinalIgnoreCase) >= 0 ||
                titleKey.IndexOf("battery", StringComparison.OrdinalIgnoreCase) >= 0) return Power;
            if (titleKey.IndexOf("note", StringComparison.OrdinalIgnoreCase) >= 0 ||
                titleKey.IndexOf("manual", StringComparison.OrdinalIgnoreCase) >= 0) return Manual;
            if (titleKey.IndexOf("filter", StringComparison.OrdinalIgnoreCase) >= 0) return Filter;
            if (titleKey.IndexOf("dispenser", StringComparison.OrdinalIgnoreCase) >= 0) return Dispenser;
            if (titleKey.IndexOf("container", StringComparison.OrdinalIgnoreCase) >= 0 ||
                titleKey.IndexOf("bottle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                titleKey.IndexOf("rack", StringComparison.OrdinalIgnoreCase) >= 0 ||
                titleKey.IndexOf("tank", StringComparison.OrdinalIgnoreCase) >= 0) return Container;
            if (titleKey.IndexOf("storage", StringComparison.OrdinalIgnoreCase) >= 0) return Storage;
        }
        if (!string.IsNullOrEmpty(iconSprite))
        {
            if (iconSprite.IndexOf("power", StringComparison.OrdinalIgnoreCase) >= 0) return Power;
            if (iconSprite.IndexOf("note", StringComparison.OrdinalIgnoreCase) >= 0) return Manual;
        }
        if (!string.IsNullOrEmpty(backdropSprite))
        {
            if (backdropSprite.IndexOf("battery", StringComparison.OrdinalIgnoreCase) >= 0) return Power;
            if (backdropSprite.IndexOf("postit", StringComparison.OrdinalIgnoreCase) >= 0) return Manual;
            if (backdropSprite.IndexOf("filter", StringComparison.OrdinalIgnoreCase) >= 0) return Filter;
            if (backdropSprite.IndexOf("feeder", StringComparison.OrdinalIgnoreCase) >= 0) return Dispenser;
        }
        return region.Width * region.Height == 1 && region.Start == 0 ? Power : Processing;
    }
}

/// <summary>Optional typed push endpoint for non-item virtual buffers (e.g. fluids, chemicals, gases).</summary>
public interface ISlotContentSink<in TContent>
{
    bool CanPut(TContent content, string side = null);
    bool TryPut(TContent content, string side = null);
}

/// <summary>Optional typed pull endpoint for non-item virtual buffers.</summary>
public interface ISlotContentSource<TContent>
{
    bool TryPull(out TContent content, string side = null);
}

/// <summary>Optional parameterized pull endpoint (e.g. request a specific volume or species) for virtual buffers.</summary>
public interface ISlotContentQuerySource<in TRequest, TResult>
{
    bool TryPull(TRequest request, out TResult result, string side = null);
}

/// <summary>
/// Virtual logic handler for a typed space inside a machine (grid slot slices, virtual internal chemical/fluid buffers, etc.).
/// Owns content holding and logical put/pull/drop interactions only; UI presentation is owned separately by UI builders.
/// </summary>
public abstract class SlotsHandler
{
    public MachineSectionType Type { get; }
    public virtual int Revision => 0;
    public virtual int SlotCount => 0;
    public virtual SlotGrid? PhysicalRegion => null;

    protected SlotsHandler(MachineSectionType type)
    {
        Type = type ?? throw new ArgumentNullException(nameof(type));
    }

    public virtual bool ContainsRawSlot(int rawSlot) => false;
    public virtual ISlotBase GetSlot(int localIndex) => null;
    public virtual ISlotBase GetRawSlot(int rawSlot) => null;
    public virtual IEnumerable<SlotPlacement> Contents => Array.Empty<SlotPlacement>();
    public virtual IEnumerable<IGameItem> Items => Array.Empty<IGameItem>();

    // Drag-drop / indexed slot operations
    public virtual bool CanPutItem(IGameItem item, int localIndex = 0, int? rotation = null, string side = null) => false;
    public virtual bool TryPutItem(IGameItem item, int localIndex = 0, int? rotation = null, string side = null) => false;
    public virtual bool TryAddItem(IGameItem item, int? rotation = null, string side = null) => false;
    public virtual bool TryExportItem(int localIndex, out IGameItem item, string side = null)
    {
        item = null;
        return false;
    }

    // Generic automation / external module push-pull interface (items & typed virtual payloads)
    public virtual bool CanPut(IGameItem item, string side = null) => CanPutItem(item, 0, side: side);
    public virtual bool TryPut(IGameItem item, string side = null) => TryAddItem(item, side: side);

    public virtual bool TryPull(out IGameItem item, Func<IGameItem, bool> match = null, string side = null)
    {
        int count = SlotCount;
        for (int i = 0; i < count; i++)
        {
            var slot = GetSlot(i);
            var candidate = slot?.Item;
            if (candidate == null) continue;
            if (match != null && !match(candidate)) continue;
            if (TryExportItem(i, out item, side)) return true;
        }
        item = null;
        return false;
    }

    public virtual bool CanPut<T>(T content, string side = null) =>
        this is ISlotContentSink<T> sink && sink.CanPut(content, side);

    public virtual bool TryPut<T>(T content, string side = null) =>
        this is ISlotContentSink<T> sink && sink.TryPut(content, side);

    public virtual bool TryPull<T>(out T content, string side = null)
    {
        if (this is ISlotContentSource<T> src) return src.TryPull(out content, side);
        content = default;
        return false;
    }

    public virtual bool TryPull<TRequest, TResult>(TRequest request, out TResult result, string side = null)
    {
        if (this is ISlotContentQuerySource<TRequest, TResult> src) return src.TryPull(request, out result, side);
        result = default;
        return false;
    }
}

/// <summary>Physical <see cref="SlotStorage"/> region adapter mapping a <see cref="SlotGrid"/> slice into a <see cref="SlotsHandler"/>.</summary>
public class GridSlotsHandler : SlotsHandler
{
    private readonly Func<SlotStorage> storage;
    private readonly Func<IItemSlotTransfer> transfer;
    private readonly Func<SlotGrid> region;

    public Func<IGameItem, int, bool> Filter { get; }
    public SlotGrid Region => region();
    public override SlotGrid? PhysicalRegion => region();
    public override int Revision => storage()?.Version ?? 0;
    public override int SlotCount
    {
        get
        {
            var r = Region;
            return r.Width * r.Height;
        }
    }

    public GridSlotsHandler(
        Func<SlotStorage> storage,
        Func<SlotGrid> region,
        MachineSectionType type,
        Func<IGameItem, int, bool> filter = null,
        Func<IItemSlotTransfer> transfer = null)
        : base(type)
    {
        this.storage = storage ?? throw new ArgumentNullException(nameof(storage));
        this.region = region ?? throw new ArgumentNullException(nameof(region));
        Filter = filter;
        this.transfer = transfer;
    }

    public GridSlotsHandler(
        Func<SlotStorage> storage,
        SlotGrid region,
        MachineSectionType type,
        Func<IGameItem, int, bool> filter = null,
        Func<IItemSlotTransfer> transfer = null)
        : this(storage, () => region, type, filter, transfer)
    {
    }

    public override bool ContainsRawSlot(int rawSlot) => Region.ContainsIndex(rawSlot);

    public int ToRawIndex(int localIndex)
    {
        var r = Region;
        int count = r.Width * r.Height;
        if ((uint)localIndex >= (uint)count) throw new ArgumentOutOfRangeException(nameof(localIndex));
        return r.Start + localIndex;
    }

    public int ToLocalIndex(int rawSlot)
    {
        var r = Region;
        if (!r.ContainsIndex(rawSlot)) throw new ArgumentOutOfRangeException(nameof(rawSlot));
        return rawSlot - r.Start;
    }

    public override ISlotBase GetSlot(int localIndex)
    {
        int raw = ToRawIndex(localIndex);
        return transfer?.Invoke()?.GetSlot(raw) ?? storage()?.GetSlot(raw);
    }

    public override ISlotBase GetRawSlot(int rawSlot)
    {
        if (!ContainsRawSlot(rawSlot)) throw new ArgumentOutOfRangeException(nameof(rawSlot));
        return transfer?.Invoke()?.GetSlot(rawSlot) ?? storage()?.GetSlot(rawSlot);
    }

    public override IEnumerable<SlotPlacement> Contents
    {
        get
        {
            var s = storage();
            if (s == null) yield break;
            var r = Region;
            foreach (var p in s.Contents)
                if (r.ContainsIndex(p.OriginIndex))
                    yield return p;
        }
    }

    public override IEnumerable<IGameItem> Items
    {
        get
        {
            foreach (var p in Contents) yield return p.Item;
        }
    }

    public override bool CanPut(IGameItem item, string side = null)
    {
        int count = SlotCount;
        for (int i = 0; i < count; i++)
            if (CanPutItem(item, i, side: side))
                return true;
        return false;
    }

    public override bool CanPutItem(IGameItem item, int localIndex = 0, int? rotation = null, string side = null)
    {
        var r = Region;
        int count = r.Width * r.Height;
        if ((uint)localIndex >= (uint)count) return false;
        if (Filter != null && !Filter(item, localIndex)) return false;
        var slotTransfer = transfer?.Invoke();
        int raw = r.Start + localIndex;
        if (slotTransfer is IItemSlotAdmission admission)
            return admission.CanPutItem(item, raw, rotation, side);
        var s = storage();
        if (s == null) return false;
        if (r.Width == 1 && r.Height == 1) return s.CanPutSingle(item, raw);
        return s.CanPutGrid(item, r, localIndex % r.Width, localIndex / r.Width, rotation ?? 0);
    }

    public override bool TryPutItem(IGameItem item, int localIndex = 0, int? rotation = null, string side = null)
    {
        var r = Region;
        int count = r.Width * r.Height;
        if ((uint)localIndex >= (uint)count) return false;
        if (Filter != null && !Filter(item, localIndex)) return false;
        int raw = r.Start + localIndex;
        var slotTransfer = transfer?.Invoke();
        if (slotTransfer != null)
            return slotTransfer.TryPutItem(item, raw, rotation, side);
        var s = storage();
        if (s == null) return false;
        if (r.Width == 1 && r.Height == 1) return s.TryPutSingle(item, raw);
        return s.TryPutGrid(item, r, localIndex % r.Width, localIndex / r.Width, rotation ?? 0);
    }

    public override bool TryAddItem(IGameItem item, int? rotation = null, string side = null)
    {
        int count = SlotCount;
        for (int i = 0; i < count; i++)
            if (TryPutItem(item, i, rotation, side))
                return true;
        return false;
    }

    public override bool TryExportItem(int localIndex, out IGameItem item, string side = null)
    {
        item = null;
        int raw = ToRawIndex(localIndex);
        var slotTransfer = transfer?.Invoke();
        if (slotTransfer != null)
            return slotTransfer.TryExportItem(raw, out item, side);
        var s = storage();
        return s != null && s.TryExport(raw, out item);
    }
}

/// <summary>Exposes a machine's semantic spaces as &lt;MachineSectionType, SlotsHandler&gt;.</summary>
public interface IMachineSectionLayout : IItemComponent
{
    IReadOnlyDictionary<MachineSectionType, SlotsHandler> Sections { get; }
    IReadOnlyList<SlotsHandler> Handlers { get; }
    bool TryGetSection(MachineSectionType type, out SlotsHandler handler);
    bool TryGetSection(ResourceId typeId, out SlotsHandler handler);
    bool TryGetSectionForSlot(int rawSlotIndex, out MachineSectionType type, out SlotsHandler handler);
}

/// <summary>Builds and caches &lt;MachineSectionType, SlotsHandler&gt; maps from ordered section handlers.</summary>
public class MachineSectionLayout : IMachineSectionLayout
{
    private readonly Dictionary<MachineSectionType, SlotsHandler> byType = new();
    private readonly Dictionary<ResourceId, SlotsHandler> byId = new();
    private readonly List<SlotsHandler> handlers = new();

    public IReadOnlyDictionary<MachineSectionType, SlotsHandler> Sections { get; }
    public IReadOnlyList<SlotsHandler> Handlers { get; }

    public MachineSectionLayout(IEnumerable<SlotsHandler> entries)
    {
        if (entries != null)
        {
            foreach (var h in entries)
            {
                if (h == null) continue;
                handlers.Add(h);
                if (!byType.ContainsKey(h.Type)) byType.Add(h.Type, h);
                if (!byId.ContainsKey(h.Type.Id)) byId.Add(h.Type.Id, h);
            }
        }
        Sections = new ReadOnlyDictionary<MachineSectionType, SlotsHandler>(byType);
        Handlers = handlers.AsReadOnly();
    }

    public bool TryGetSection(MachineSectionType type, out SlotsHandler handler)
    {
        if (type == null) { handler = null; return false; }
        return byType.TryGetValue(type, out handler);
    }

    public bool TryGetSection(ResourceId typeId, out SlotsHandler handler) => byId.TryGetValue(typeId, out handler);

    public bool TryGetSectionForSlot(int rawSlotIndex, out MachineSectionType type, out SlotsHandler handler)
    {
        for (int i = 0; i < handlers.Count; i++)
        {
            var candidate = handlers[i];
            if (candidate.ContainsRawSlot(rawSlotIndex))
            {
                handler = candidate;
                type = candidate.Type;
                return true;
            }
        }
        type = null;
        handler = null;
        return false;
    }
}

public static class MachineSectionExtensions
{
    public static bool TryGetSectionLayout(this IGameItem item, out IMachineSectionLayout layout)
    {
        if (item == null) { layout = null; return false; }
        if (item.TryGet(out layout)) return true;
        if (item.TryGet<IItemInventoryPanel>(out var panel) && panel is IMachineSectionLayout fallback)
        {
            layout = fallback;
            return true;
        }
        layout = null;
        return false;
    }
}
