using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

public class HusbandryEquipmentDefinition : MachineDefinition
{
    private readonly Action<ItemBuilder, HusbandryEquipmentDefinition> build;
    public ProbablyOverhaul.Content.HandlerSlot<Func<WorkstationInputCheck, bool>> AcceptsInputHandler { get; }
    public HusbandryEquipmentDefinition(ResourceId id, Action<ItemBuilder, HusbandryEquipmentDefinition> build)
        : this(id, ShapeGrid.Rectangle(3, 3), build) { }
    public HusbandryEquipmentDefinition(ResourceId id, ShapeGrid bodyShape, Action<ItemBuilder, HusbandryEquipmentDefinition> build)
        : base(id, bodyShape)
    {
        this.build = build ?? throw new ArgumentNullException(nameof(build));
        AcceptsInputHandler = CreateHandler<Func<WorkstationInputCheck, bool>>(
            "husbandry_equipment/accepts_input", static check => check.AcceptedByWorkstation);
    }
    protected override void AssembleComponents(ItemBuilder builder)
    {
        builder.Add<IItemShape>(new ItemShape(BodyShape));
        build(builder, this);
    }
}

/// <summary>The physical intake or output grid. A successful player insertion can schedule work on its owner.</summary>
public class EquipmentGrid : ItemMachine, IWorkstationAccess, IItemDocumentStateComponent
{
    public int FindInput(IGameItem item) => WorkstationSlots.FindInput(this, item);
    public int NextExport() => WorkstationSlots.NextExport(Storage, Area.Grid);
    private readonly IItemFactory factory;
    private readonly Func<IGameItem, bool> accepts;
    public AnimalEnclosure Area { get; }
    public Action<IGameItem> Inserted;
    public EquipmentGrid(MachineDefinition definition, IItemFactory factory, int width, int height, Func<IGameItem, bool> accepts)
        : base(definition, Cells(width * height), observeContents: true)
    {
        this.factory = factory; this.accepts = accepts;
        Area = new AnimalEnclosure(Storage, new SlotGrid(0, width, height));
    }
    private static ISlotBase[] Cells(int count)
    {
        var cells = new ISlotBase[count];
        for (int i = 0; i < count; i++) cells[i] = new BasicSlot();
        return cells;
    }
    private bool Admits(IGameItem item, int index)
    {
        bool baseAccepted = accepts(item);
        return Definition is HusbandryEquipmentDefinition equipment
            ? equipment.AcceptsInputHandler.Value(new WorkstationInputCheck(item, index, baseAccepted))
            : baseAccepted;
    }
    public override bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null)
    {
        if (item?.Lifecycle != ItemLifecycle.Alive || item == Owner || !Area.Grid.ContainsIndex(index) ||
            !Admits(item, index)) return false;
        return Storage.CanPutGrid(item, Area.Grid, index % Area.Grid.Width, index / Area.Grid.Width, rotation ?? item.Shape.Rotation);
    }
    public override bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null)
    {
        RequireRuntimeMutation();
        if (!CanPutItem(item, index, rotation)) return false;
        bool newChild = !Storage.ContainsItem(item);
        if (!Put(Storage, item, index, rotation ?? item.Shape.Rotation)) return false;
        if (newChild) Inserted?.Invoke(item);
        return true;
    }
    private bool Put(SlotStorage storage, IGameItem item, int index, int rotation) =>
        storage.TryPutGrid(item, Area.Grid, index % Area.Grid.Width, index / Area.Grid.Width, rotation);

    public override string StateKey => "probablystolen::component/husbandry_equipment_grid";
    public override int SchemaVersion => 1;
    public override JObject SaveData() => SaveData(factory);
    public JObject SaveData(IItemFactory operation)
    {
        var contents = new JArray();
        foreach (var p in Storage.Contents)
            contents.Add(new JObject { ["slot"] = p.OriginIndex, ["item"] = operation.Save(p.Item) });
        return new JObject { ["contents"] = contents };
    }
    public override void ReadData(JObject data, int version) => ReadData(data, version, factory);
    public void ReadData(JObject data, int version, IItemFactory operation)
    {
        if (version != 1 || data["contents"] is not JArray contents) throw new ArgumentException("Invalid equipment grid.");
        var layout = new SlotStorage(Cells(SlotCount));
        var restored = new List<(IGameItem Item, int Slot, int Rotation)>();
        try
        {
            foreach (var p in contents)
            {
                int at = (int)p["slot"];
                var child = operation.Restore((JObject)p["item"]);
                int rot = child.Shape.Rotation;
                restored.Add((child, at, rot));
                if (!Area.Grid.ContainsIndex(at) || !Admits(child, at) || !Put(layout, child, at, rot)) throw new ArgumentException("Invalid equipment placement.");
            }
            Storage.DestroyContents();
            if (Owner?.Lifecycle == ItemLifecycle.Alive) Storage.Start();
            foreach (var row in restored)
            {
                layout.TryGetPlacement(row.Item, out var placement);
                layout.TryExport(placement.MainIndex, out _);
                if (!Put(Storage, row.Item, row.Slot, row.Rotation)) throw new InvalidOperationException("Validated placement failed.");
            }
        }
        finally { foreach (var row in restored) if (!Storage.ContainsItem(row.Item)) row.Item.Destroy(); }
    }
}

/// <summary>The installed socket selects the stock and enclosure for this butcher.</summary>
public interface IButcherSocket : IItemComponent
{
    int ButcherIndex { get; }
    StockHabitat Habitat { get; }
    AnimalEnclosure Enclosure { get; }
}

public interface IInstalledFeedReceiver : IItemComponent
{
    IFeedReceiver FeedReceiver { get; }
}

public interface IFeedReceiver : IItemComponent
{
    int RemainingCalories { get; }
    // Atomically credit these portions without moving or destroying them. The caller owns the items.
    bool TryStoreCuts(IReadOnlyList<IGameItem> portions);
}

public interface IAnimalHarvestLedger : ProbablyOverhaul.Components.IComponent
{
    void RecordAnimalButchered();
}
