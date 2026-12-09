using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Machines;

public readonly struct ToolboxExpandCheck
{
    public Toolbox Box { get; }
    public IGameItem Material { get; }
    public bool AcceptedByDefault { get; }

    public ToolboxExpandCheck(Toolbox box, IGameItem material, bool acceptedByDefault)
    {
        Box = box;
        Material = material;
        AcceptedByDefault = acceptedByDefault;
    }
}

public class ToolboxDefinition : WorkstationDefinition
{
    public HashSet<ResourceId> AcceptedCategories { get; } = new();
    public HashSet<ResourceId> AcceptedItems { get; } = new();
    public List<ResourceId> StartingTools { get; } = new();
    public ResourceId ExpandMaterialId { get; set; }
    public int MaxSlots { get; set; } = 9;
    public HandlerSlot<Func<ToolboxExpandCheck, bool>> CanExpandHandler { get; }

    public ToolboxDefinition(ResourceId id, ShapeGrid body, ResourceId expandMaterialId,
        Action<ItemBuilder, WorkstationDefinition> assemble) : base(id, body, assemble)
    {
        ExpandMaterialId = expandMaterialId;
        CanExpandHandler = CreateHandler<Func<ToolboxExpandCheck, bool>>(
            "toolbox/can_expand", static check => check.AcceptedByDefault);
    }

    public bool IsCompatibleItem(IGameItem item)
    {
        if (item == null) return false;
        foreach (var category in AcceptedCategories)
            if (item.Categories.Contains(category))
                return true;
        return AcceptedItems.Contains(item.Definition.Id) ||
            item.TryGet<IItemInspectionTool>(out _) ||
            item.TryGet<Chemistry.LiquidDropper>(out _);
    }
}

public class Toolbox : Workstation, ISocketStorage, IQuickToolSlots, IItemDropTarget, IMaterialUpgradeTarget, IItemInfoProvider, IItemWindow
{
    private static readonly ResourceId ScrapDrop = new("ps", "sound", "scrap_metal_drop");
    private readonly ToolboxDefinition toolboxDef;
    private readonly TextRef[] labels;
    private readonly FarmPanel panel;
    private int unlocked = 3;
    private long upgrades;
    public ItemDropHandlers OnDropItem { get; }
    public ItemDropResult UseMaterial(IGameItem material, ItemDropPhase phase) => OnDropItem.Invoke(material,phase);
    public int UnlockedCount => unlocked;

    protected Toolbox(ToolboxDefinition def, ItemBuilder b, TextRef[] labels)
        : base(def, b.Factory, 9, (item, _) => def.IsCompatibleItem(item))
    {
        toolboxDef = def;
        this.labels = labels;
        OnDropItem = new ItemDropHandlers(this, Expand, CanExpand);
        var sections = new FarmPanel.Section[9];
        var icon = HeavyEquipment.Sprite("screwdriver");
        for (int i = 0; i < sections.Length; i++) sections[i] = new FarmPanel.Section(FarmPanel.Socket(i), i.ToString(), icon);
        panel = new FarmPanel(() => Storage, sections);
    }

    internal static void Register(ItemWriter w)
    {
        var id = StockItem.Item("toolbox");
        var labels = Array.ConvertAll(new[] { "slot", "locked", "slots", "upgrade" }, field => w.Texts.Bind(id, field));
        var normal = HeavyEquipment.Sprite("toolbox");
        var full = HeavyEquipment.Sprite("toolbox_expanded");
        var def = new ToolboxDefinition(id, ShapeGrid.Rectangle(4, 3), StockItem.Item("scrap_metal"), (b, d) =>
        {
            var box = new Toolbox((ToolboxDefinition)d, b, labels);
            b.Add<IItemMachine>(box); b.Add<IWorkstationAccess>(box); b.Add<ISocketStorage>(box);
            b.Add<IQuickToolSlots>(box); b.Add<IItemInfoProvider>(box); b.Add<IItemContents>(box); b.Add<IItemDropTarget>(box);
            b.Add<IMaterialUpgradeTarget>(box);
            b.Add<IItemWindow>(box); b.Add<IItemInventoryPanel>(box.panel);
            b.Add<IItemSpriteVariant>(new FarmArtwork(_ => box.unlocked == ((ToolboxDefinition)d).MaxSlots ? full : normal));
            ShabbyItemCondition.AttachTo(b, () => checked(d.DefaultUnitValue + box.upgrades));
        });
        foreach (var key in new[] { "tool", "melee_weapon", "toolbox_item" })
            def.AcceptedCategories.Add(StockItem.Category(key));
        foreach (var key in new[] { "labeler", "labeler_blue", "surgery_tool", "uv_filter" })
            def.AcceptedItems.Add(StockItem.Item(key));
        foreach (var tool in startingTools)
            def.StartingTools.Add(StockItem.Item(tool));
        HeavyEquipment.Register(w, def, "Toolbox", 150, "toolbox", "container", "protected_property");
        if (w.Categories.TryGet(StockItem.Category("nestable_device"), out var nestable)) def.AddCategory(nestable);
        foreach (var tool in def.StartingTools) w.Items.Get(tool).Extend(b => ShabbyItemCondition.AttachTo(b));
    }

    private static readonly string[] startingTools = { "screwdriver", "wire_cutter", "crowbar", "welder" };
    internal static void GrantStartingKit(ShopSession shop) => shop.AddStartingItem(StockItem.Item("toolbox"), prepare: item =>
    {
        item.Get<IItemCondition>().SetShabby(true);
        var box = item.Get<IQuickToolSlots>();
        box.TryUnlockSlot(0);
        if (item.Definition is ToolboxDefinition def)
        {
            foreach (var tool in def.StartingTools)
            {
                var placed = shop.ItemFactory.Create(tool);
                try
                {
                    placed.Get<IItemCondition>().SetShabby(true);
                    int slot = WorkstationSlots.FindInput((IItemMachine)box, placed);
                    if (slot < 0 || !((IItemMachine)box).TryPutItem(placed, slot))
                    {
                        placed.Destroy();
                        throw new InvalidOperationException("Toolbox has no room for starting tool: " + tool);
                    }
                }
                catch { if (placed.Lifecycle == ItemLifecycle.Alive && !placed.IsHeld()) placed.Destroy(); throw; }
            }
        }
    });

    public override ISlotBase GetSlot(int index) => IsSlotUsable(index) ? base.GetSlot(index) : null;
    public bool IsSocketSlot(int index) => (uint)index < 9;
    protected override bool IsSlotUsable(int index) => (uint)index < (uint)unlocked;
    private bool CanExpand(IGameItem item)
    {
        bool baseValid = !Busy && unlocked < toolboxDef.MaxSlots && item != null && item.Definition.Id.Equals(toolboxDef.ExpandMaterialId);
        return toolboxDef.CanExpandHandler.Value(new ToolboxExpandCheck(this, item, baseValid));
    }
    private bool Expand(IGameItem item)
    {
        if (!CanExpand(item) || !TryUnlockSlot(item.UnitValue)) return false;
        UpgradeMaterial.Consume(item);
        ItemSound.Play(Owner, ScrapDrop);
        return true;
    }
    public bool TryUnlockSlot(long addedValue)
    {
        if (unlocked >= toolboxDef.MaxSlots || Busy || addedValue < 0) return false;
        RequireRuntimeMutation();
        upgrades = checked(upgrades + addedValue);
        unlocked++;
        RefreshLayout();
        return true;
    }
    private int shownSlots;
    private long shownLanguage;
    private string info;
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (shownSlots != unlocked || shownLanguage != labels[2].Revision)
        {
            info = labels[2].Format(unlocked, toolboxDef.MaxSlots); shownSlots = unlocked; shownLanguage = labels[2].Revision;
        }
        output.Add(new ItemInfoEntry(info));
        if (unlocked < toolboxDef.MaxSlots) output.Add(new ItemInfoEntry(labels[3].Value));
    }
    public ItemWindowContent Build(IGameItem item)
    {
        string Label(string key)
        {
            int index = int.Parse(key, System.Globalization.CultureInfo.InvariantCulture);
            return index < unlocked ? labels[0].Format(index+1) : labels[1].Value;
        }
        MachineSection[] Row(int start) => new[] { MachineSection.Inventory(panel, start),
            MachineSection.Inventory(panel, start+1), MachineSection.Inventory(panel,start+2) };
        return new ItemInventoryWindow(panel,null,Label, c => WindowUI.Column(c.SectionRow(Row(0)),c.SectionRow(Row(3)),c.SectionRow(Row(6))));
    }
    public override JObject SaveData(IItemFactory f)
    {
        var data = base.SaveData(f); data["unlocked"] = unlocked; data["addedValue"] = upgrades; return data;
    }
    public override void ReadData(JObject data, int version, IItemFactory f)
    {
        if (data?["unlocked"]?.Type != JTokenType.Integer || (int)data["unlocked"] < 3 || (int)data["unlocked"] > toolboxDef.MaxSlots ||
            data["addedValue"]?.Type != JTokenType.Integer || (long)data["addedValue"] < 0)
            throw new ArgumentException("Invalid toolbox.");
        int previous = unlocked; unlocked = (int)data["unlocked"];
        try { base.ReadData(data,version,f); }
        catch { unlocked = previous; throw; }
        upgrades = (long)data["addedValue"];
    }
}
