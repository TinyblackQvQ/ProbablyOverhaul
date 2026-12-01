using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Agriculture;

public interface ILivestockAnimal : IItemComponent
{
    bool Dead { get; }
    int Overcrowding { get; }
}

public interface ILivestockCrowdingTarget : IItemComponent
{
    bool Dead { get; }
    float Weight { get; }
    void ReceiveCrowdingAttack();
}

public interface IRatCage : IAnimalBreedMachine
{
    int Health { get; }
    int MaxHealth { get; }
    int EscapeChance { get; }
    IFeedDispenser Dispenser { get; }
    bool Expand();
    bool Repair();
}

public sealed class RatCageDefinition : MachineDefinition, IDeclaresSharedComponents
{
    public RatCageDefinition(ResourceId id, ShapeGrid shape) : base(id, shape) { }
    public void DeclareComponents(SharedItemComponents components)
    {
        var size = new UpgradeDefinition(new ResourceId(Id.Source, "machine_upgrade", "animal_cage/size"), (rule, owner, items) =>
            Apply(rule, owner, items, cage => cage.Expand(), expansion: true), owner => owner.Get<IRatCage>().Enclosure.Grid.Height < 8);
        size.UseItems.Add(new ResourceId(ResourceId.VanillaSource, "item", "metal_ingot"));
        var repair = new UpgradeDefinition(new ResourceId(Id.Source, "machine_upgrade", "animal_cage/repair"), (rule, owner, items) =>
            Apply(rule, owner, items, cage => cage.Repair(), expansion: false), owner =>
            { var cage = owner.Get<IRatCage>(); return cage.Health < cage.MaxHealth; });
        repair.UseItems.Add(new ResourceId(ResourceId.VanillaSource, "item", "scrap_metal"));
        components.Add<IUpgradable>(new Upgradable(components, size, repair));
    }
    private static bool Apply(Upgrade rule, IGameItem owner, IGameItem[] items, Func<IRatCage, bool> apply, bool expansion)
    {
        if (items == null || items.Length != 1 || !rule.Matches(items[0]) || !apply(owner.Get<IRatCage>())) return false;
        if (expansion) UpgradeMaterial.Consume(items[0]); else items[0].Destroy();
        return true;
    }
    protected override void AssembleComponents(ItemBuilder b)
    {
        var cage = new RatCage(this, b.Factory);
        Gameplay.ShabbyItemCondition.AttachTo(b, () => checked(DefaultUnitValue + cage.ExpansionValue));
        b.Add<IItemShape>(new ItemShape(BodyShape));
        b.Add<IItemMachine>(cage); b.Add<IRatCage>(cage); b.Add<IWorkstationAccess>(cage);
        b.Add<Shop.IItemInventoryPanel>(cage.Panel());
        b.Add<IItemContents>(cage);
        b.Add<IButcherSocket>(cage);
        b.Add<IAnimalBreedMachine>(cage);
        b.Add<IItemDropTarget>(cage);
        b.Add<IItemProcessor>(cage);
        b.Add<ICheckedItemProcessor>(cage);
    }
}

internal static class UpgradableDrop
{

    internal static bool Accepts(IGameItem owner, IGameItem material, List<Upgrade> buffer)
    {
        if (owner?.Lifecycle != ItemLifecycle.Alive || material?.Lifecycle != ItemLifecycle.Alive || ReferenceEquals(material, owner)) return false;
        if (!owner.TryGet<IUpgradable>(out var upgradable)) return false;
        upgradable.CollectUpgrades(material, buffer);
        foreach (var rule in buffer) if (rule.Available?.Invoke(owner) != false) return true;
        return false;
    }

    internal static bool TryApply(IGameItem owner, IGameItem material, List<Upgrade> buffer)
    {
        if (!Accepts(owner, material, buffer)) return false;
        var upgradable = owner.Get<IUpgradable>();
        for (int i = 0; i < buffer.Count; i++)
        {
            if (!upgradable.TryUpgrade(owner, buffer[i].Id, new[] { material })) continue;
            ItemSound.Play(owner, GameAudio.Ratchet);
            return true;
        }
        return false;
    }
}

internal sealed class CageConditionInfo : ItemComponent, IItemInfoProvider
{
    private readonly IRatCage cage;
    private readonly I18n.TextRef durability, repair, expand, maximum, repaired, feed;
    private (int health,int maximum,int height,int stored,int capacity,long language)? previous;
    private ItemInfoEntry healthRow, feedRow, sizeRow, repairRow;
    private CageConditionInfo(IRatCage cage,I18n.TextRef durability,I18n.TextRef repair,I18n.TextRef expand,
        I18n.TextRef maximum,I18n.TextRef repaired,I18n.TextRef feed)
    {
        this.cage=cage; this.durability=durability; this.repair=repair; this.expand=expand;
        this.maximum=maximum; this.repaired=repaired; this.feed=feed;
    }
    internal static void Register(RatCageDefinition definition,I18n.TextCatalog texts)
    {
        var durability=texts.Bind(definition.Id,"durability","Durability");
        var repair=texts.Bind(definition.Id,"repair_hint","[Use Scrap Metal to Repair]");
        var expand=texts.Bind(definition.Id,"expand_hint","[Use Metal Ingot to Expand ({0} upgrade(s) remaining)]");
        var maximum=texts.Bind(definition.Id,"max_size","[Max Size Reached]");
        var repaired=texts.Bind(definition.Id,"fully_repaired","[Fully Repaired]");
        var feed=texts.Bind(new ResourceId("ps","item","livestock_feed_dispenser"),"stored","Stored: {0}/{1} kcal");
        definition.Extend(builder =>
        {
            if (builder.TryGet<IRatCage>(out var cage))
                builder.Add<IItemInfoProvider>(new CageConditionInfo(cage,durability,repair,expand,maximum,repaired,feed));
        });
    }
    public void WriteInfo(IGameItem item,ItemInfoView view,IItemInfoWriter output)
    {
        var dispenser = cage.Dispenser;
        var current = (health:cage.Health,maximum:cage.MaxHealth,height:cage.Enclosure.Grid.Height,
            stored:dispenser?.StoredCalories ?? -1,capacity:dispenser?.CapacityCalories ?? 0,language:durability.Revision);
        if (previous != current)
        {
            healthRow = new ItemInfoEntry($"({current.health}/{current.maximum})",current.health,current.maximum,durability.Value,Presentation.ItemHintStyle.Durability);
            if (current.stored >= 0) feedRow = new ItemInfoEntry(feed.Format(current.stored,current.capacity));
            sizeRow = new ItemInfoEntry(current.height<8 ? expand.Format(8-current.height) : maximum.Value);
            repairRow = new ItemInfoEntry(current.health<current.maximum ? repair.Value : repaired.Value);
            previous = current;
        }
        output.Add(healthRow);
        if (current.stored >= 0) output.Add(feedRow);
        if (current.health < current.maximum) output.Add(repairRow);
        output.Add(sizeRow);
        if (current.health >= current.maximum) output.Add(repairRow);
    }
}

public sealed class RatCage : ItemMachine, IRatCage, IWorkstationAccess, ISocketStorage, IButcherSocket, ICheckedItemProcessor, IItemDocumentStateComponent, IItemDropTarget
{
    public ItemDropHandlers OnDropItem { get; }
    private readonly List<Upgrades.Upgrade> upgrades = new();
    public bool IsSocketSlot(int index) => index is FeederSlot or ButcherSlot;
    internal Shop.IItemInventoryPanel Panel() => new FarmPanel(Storage,
        new(FarmPanel.Socket(FeederSlot), "mech_ras_label_dispenser", FarmPanel.Dispenser),
        new(FarmPanel.Socket(ButcherSlot), "mech_auto_butcher_label_slot", FarmPanel.Butcher),
        new(() => Enclosure.Grid, "type_storage"));
    public int FindInput(IGameItem item) => WorkstationSlots.FindInput(this, item);
    public int NextExport() => WorkstationSlots.NextExport(Storage, Enclosure.Grid);

    public const int FeederSlot = 0, ButcherSlot = 1;
    private const int GridStart = 2, Width = 10;
    private static readonly ResourceId Container = Category("container"), AllowedMachine = Category("allowed_in_cage"),
        Feeder = Category("feed_dispenser"), Butcher = Category("auto_butcher");
    private readonly IItemFactory factory;
    private int Rows => (SlotCount - GridStart) / Width;
    internal long ExpansionValue => (Rows - 3) * 40L;
    public int Health { get; private set; } = 100;
    public int MaxHealth => 100 + (Rows - 3) * 20;
    public int EscapeChance => Health >= 20 ? 0 : 25 - Health;
    public AnimalEnclosure Enclosure => new AnimalEnclosure(Storage, new SlotGrid(GridStart, Width, Rows));
    int IButcherSocket.ButcherIndex => ButcherSlot;
    StockHabitat IButcherSocket.Habitat => StockHabitat.Land;
    public IFeedDispenser Dispenser => GetSlot(FeederSlot).Item?.TryGet<IFeedDispenser>(out var d) == true ? d : null;
    private static ResourceId Category(string name) => new ResourceId(ResourceId.VanillaSource, "category", name);
    internal RatCage(MachineDefinition definition, IItemFactory factory) : base(definition, Cells(3), observeContents: true)
    {
        this.factory = factory;
        OnDropItem = new ItemDropHandlers(this, material => UpgradableDrop.TryApply(Owner, material, upgrades),
            material => UpgradableDrop.Accepts(Owner, material, upgrades));
    }
    private static ISlotBase[] Cells(int rows)
    {
        var cells = new ISlotBase[GridStart + Width * rows];
        for (int i = 0; i < cells.Length; i++) cells[i] = new BasicSlot();
        return cells;
    }
    public override bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null)
    {
        if (item?.Lifecycle != ItemLifecycle.Alive || ReferenceEquals(item, Owner) || (uint)index >= SlotCount) return false;
        if (index < GridStart) return item.Categories.Contains(index == FeederSlot ? Feeder : Butcher) && Storage.CanPutSingle(item, index);
        if (item.Categories.Contains(Container) || ((item.Definition is MachineDefinition || item.TryGet<IItemMachine>(out _)) &&
            !item.Categories.Contains(AllowedMachine))) return false;
        return Storage.CanPutGrid(item, Enclosure.Grid, (index - GridStart) % Width, (index - GridStart) / Width, rotation ?? item.Shape.Rotation);
    }
    public override bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null)
    {
        if (!CanPutItem(item, index, rotation, side)) return false;
        if (index < GridStart) return Storage.TryPutSingle(item, index);
        return Storage.TryPutGrid(item, Enclosure.Grid, (index - GridStart) % Width, (index - GridStart) / Width, rotation ?? item.Shape.Rotation);
    }
    public bool ProcessOnce(ItemProcessTrigger trigger) => TryProcess(trigger).CanRun;
    public ProcessCheck CheckProcess(ItemProcessTrigger trigger) => CheckWear(trigger, false);
    public ProcessCheck TryProcess(ItemProcessTrigger trigger) => CheckWear(trigger, true);
    private ProcessCheck CheckWear(ItemProcessTrigger trigger, bool execute)
    {
        if (trigger != ItemProcessTrigger.Overnight) return ProcessCheck.Blocked("The cage only runs overnight.", "cage_overnight_only");
        if (Owner?.Lifecycle != ItemLifecycle.Alive) return ProcessCheck.Blocked("The cage is unavailable.", "cage_unavailable");
        RequireRuntimeMutation();
        if (Health == 0) return ProcessCheck.Blocked("The cage is damaged. Repair it to restore its condition.", "cage_damaged");
        int occupied = 0;
        bool crowded = false;
        foreach (var p in Storage.Contents)
            if (p.IsGrid && p.Item.TryGet<ILivestockAnimal>(out var animal) && !animal.Dead)
            {
                occupied += p.Item.Shape.Grid.OccupiedCount;
                crowded |= animal.Overcrowding > 0;
            }
        int wear = occupied * (crowded ? 2 : 1) / 4;
        if (wear == 0) return ProcessCheck.Blocked("No cage wear is due. Animals settle separately.", "cage_no_wear");
        if (execute)
        {
            Health = Math.Max(0, Health - wear);
            MarkDataChanged();
        }
        return ProcessCheck.Ready();
    }
    private bool Resize(int height)
    {
        var mapping = new int[SlotCount];
        var cells = Cells(height);
        for (int i = 0; i < mapping.Length; i++) mapping[i] = i < cells.Length ? i : -1;
        return Storage.Reconfigure(cells, mapping, _ => new SlotGrid(GridStart, Width, height));
    }
    public bool Expand()
    {
        RequireRuntimeMutation();
        if (Rows >= 8 || !Resize(Rows + 1)) return false;
        Health += 20;
        MarkDataChanged();
        return true;
    }
    public bool Repair()
    {
        RequireRuntimeMutation();
        if (Health >= MaxHealth) return false;
        Health = Math.Min(MaxHealth, Health + MaxHealth / 2);
        MarkDataChanged();
        return true;
    }
    public override string StateKey => "probablystolen::component/rat_cage";
    public override int SchemaVersion => 1;
    public override JObject SaveData() => SaveData(factory);
    public JObject SaveData(IItemFactory operation)
    {
        var children = new JArray();
        foreach (var p in Storage.Contents) children.Add(new JObject { ["slot"] = p.OriginIndex, ["item"] = operation.Save(p.Item) });
        return new JObject { ["rows"] = Rows, ["health"] = Health, ["contents"] = children };
    }
    public override void ReadData(JObject data, int schemaVersion) => ReadData(data, schemaVersion, factory);
    public void ReadData(JObject data, int schemaVersion, IItemFactory operation)
    {
        int height = data.Value<int>("rows"), health = data.Value<int>("health");
        if (schemaVersion != 1 || height < 3 || height > 8 || health < 0 || health > 100 + (height - 3) * 20 || !(data["contents"] is JArray entries))
            throw new ArgumentException("Invalid cage state.");
        // Check the entire saved layout before replacing the live holder.
        var draft = new SlotStorage(Cells(height));
        var restored = new List<(int Slot, IGameItem Item)>();
        try
        {
            foreach (var entry in entries)
            {
                int slot = entry.Value<int>("slot");
                var child = operation.Restore((JObject)entry["item"]);
                restored.Add((slot, child));
                if ((uint)slot >= draft.Count || !(slot < GridStart ? draft.TryPutSingle(child, slot) :
                    draft.TryPutGrid(child, new SlotGrid(GridStart, Width, height), (slot - GridStart) % Width, (slot - GridStart) / Width, child.Shape.Rotation)))
                    throw new ArgumentException("Invalid cage placement.");
            }
            foreach (var p in restored) { draft.TryGetPlacement(p.Item, out var at); draft.TryExport(at.MainIndex, out _); }
            Storage.DestroyContents();
            if (!Resize(height)) throw new InvalidOperationException("Cannot restore the cage dimensions.");
            Health = health;
            foreach (var p in restored)
            {
                bool placed = p.Slot < GridStart ? Storage.TryPutSingle(p.Item, p.Slot) :
                    Storage.TryPutGrid(p.Item, Enclosure.Grid, (p.Slot - GridStart) % Width, (p.Slot - GridStart) / Width, p.Item.Shape.Rotation);
                if (!placed) throw new InvalidOperationException("The validated cage placement changed during restore.");
            }
        }
        finally
        {
            if (Owner?.Lifecycle == ItemLifecycle.Alive) Storage.Start();
            foreach (var p in restored) if (!Storage.ContainsItem(p.Item)) p.Item.Destroy();
        }
    }
}
