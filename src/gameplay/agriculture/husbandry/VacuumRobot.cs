using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Agriculture;

public interface IVacuumRobot : IItemComponent
{
    bool HasIncinerator { get; }
    bool IncineratorEnabled { get; }
    bool Install(IGameItem material);
}

internal sealed class VacuumRobotDefinition : MachineDefinition, IDeclaresSharedComponents
{
    internal static readonly ResourceId UpgradeId = new("ps", "upgrade", "vacuum_incinerator");
    internal readonly TextRef Hint, On, Off, Description;
    internal VacuumRobotDefinition(ItemWriter writer) : base(StockItem.Item("vacuum_robot"), ShapeGrid.Rectangle(3, 2))
    {
        FarmArtwork.Stock(this, "Vacuum Robot", 250, "Items/items_husbandry", "vacuum_robot");
        foreach (string key in new[] { "important_tag", "allowed_in_cage", "container" })
            AddCategory(writer.Categories.Get(StockItem.Category(key)));
        var texts = writer.Texts.ForSource(Id.Source);
        Hint = texts.Bind(Id, "upgrade_hint", "Install electronic components to add an incinerator.");
        On = texts.Bind(Id, "incinerator_on", "Incinerator on");
        Off = texts.Bind(Id, "incinerator_off", "Incinerator off");
        Description = texts.Bind(Id, "incinerator_description", "Collected droppings are incinerated.");
    }
    public void DeclareComponents(SharedItemComponents components)
    {
        var rule = new UpgradeDefinition(UpgradeId, (upgrade, owner, materials) =>
            materials?.Length == 1 && upgrade.Matches(materials[0]) && owner.Get<IVacuumRobot>().Install(materials[0]));
        rule.UseItems.Add(StockItem.Item("common_electronic"));
        components.Add<IUpgradable>(new Upgradable(components, rule));
    }
    protected override void AssembleComponents(ItemBuilder b)
    {
        var grid = new EquipmentGrid(this, b.Factory, 8, 4, item => item.TryGet<IAnimalWaste>(out _));
        var robot = new VacuumRobot(this, grid.Area);
        b.Add<IItemShape>(new ItemShape(BodyShape));
        b.Add<IItemMachine>(grid);
        b.Add<IWorkstationAccess>(grid);
        b.Add<IItemContents>(grid);
        b.Add<IItemInventoryPanel>(new FarmPanel(grid.Area.Storage, new FarmPanel.Section(grid.Area.Grid, "type_storage")));
        b.Add<IVacuumRobot>(robot);
        b.Add<ILateNightProcessor>(robot);
        b.Add<IManualMachineAction>(robot);
        b.Add<IItemDropTarget>(robot);
        b.Add<IItemContextActions>(robot);
        b.Add<IItemUnitValue>(robot);
    }
}

internal sealed class VacuumRobot : ItemComponent, IVacuumRobot, IManualMachineAction, ILateNightProcessor, IItemContextActions,
    IItemDropTarget, IItemStateComponent, IItemUnitValue, IItemInfoProvider
{
    public ItemDropHandlers OnDropItem { get; }
    private readonly AnimalEnclosure tray;
    private readonly VacuumRobotDefinition definition;
    private readonly List<Upgrade> matches = new();
    private long? installedValue;
    private bool burning;
    internal VacuumRobot(VacuumRobotDefinition definition, AnimalEnclosure tray)
    {
        this.definition = definition;
        this.tray = tray;
        OnDropItem = new ItemDropHandlers(this, TryDrop, AcceptsDrop);
    }
    public long UnitValue => checked(definition.DefaultUnitValue + installedValue.GetValueOrDefault());
    public bool AcceptsDrop(IGameItem item)
    {
        if (installedValue.HasValue || item == Owner) return false;
        Owner.Get<IUpgradable>().CollectUpgrades(item, matches);
        return matches.Exists(rule => rule.Id.Equals(VacuumRobotDefinition.UpgradeId));
    }
    public bool TryDrop(IGameItem material) => Owner.Get<IUpgradable>().TryUpgrade(Owner, VacuumRobotDefinition.UpgradeId, new[] { material });
    public bool HasIncinerator => installedValue.HasValue;
    public bool IncineratorEnabled => burning;
    public bool Install(IGameItem material)
    {
        if (material?.Lifecycle != ItemLifecycle.Alive || !AcceptsDrop(material)) return false;
        long value = material.UnitValue;
        _ = checked(definition.DefaultUnitValue + value);
        installedValue = value; burning = true;
        try { UpgradeMaterial.Consume(material); }
        finally { MarkDataChanged(); }
        return true;
    }
    public void GetActions(IGameItem item, Player player, ICollection<ItemContextAction> actions)
    {
        if (!installedValue.HasValue) return;
        bool Owned() => player.HeldItems.Contains(item);
        actions.Add(new ItemContextAction(ItemActionText.Toggle,
            () => { if (Owned()) { burning = !burning; MarkDataChanged(); } }, Owned));
    }
    public void ProcessLateNight() => Activate();
    public bool Activate()
    {
        Owner.Runtime?.RequireMainThread();
        var source = AnimalEnclosure.Of(Owner);
        bool changed = false;
        foreach (var item in source.Residents())
        {
            if (!item.TryGet<IAnimalWaste>(out _) || !ReferenceEquals(item.Components.Possession, Owner.Components.Possession)) continue;
            if (!source.TryTransfer(item, tray)) break;
            changed = true;
        }
        if (burning)
            foreach (var item in tray.Residents())
                if (item.TryGet<IAnimalWaste>(out _)) { item.Destroy(); changed = true; }
        return changed;
    }
    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output)
    {
        output.Add(new ItemInfoEntry((installedValue.HasValue ? burning ? definition.On : definition.Off : definition.Hint).Value));
        if (burning) output.Add(new ItemInfoEntry(definition.Description.Value));
    }
    public string StateKey => "ps::component/vacuum_robot";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["upgradeValue"] = installedValue, ["incinerating"] = burning };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["incinerating"]?.Type != JTokenType.Boolean ||
            data["upgradeValue"]?.Type is not (JTokenType.Integer or JTokenType.Null)) throw new ArgumentException("Invalid vacuum state.");
        long? value = (long?)data["upgradeValue"];
        bool enabled = (bool)data["incinerating"];
        if (value < 0 || value > long.MaxValue - definition.DefaultUnitValue || enabled && !value.HasValue)
            throw new ArgumentException("Invalid incinerator upgrade.");
        installedValue = value; burning = enabled;
        MarkDataChanged();
    }
}
