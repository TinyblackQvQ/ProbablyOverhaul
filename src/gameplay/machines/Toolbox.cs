using System;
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

/// <summary>Numbered sockets from which a player can select a held tool.</summary>
public interface IQuickToolSlots : IItemStorageAccess
{
    int UnlockedCount { get; }
    bool TryUnlockSlot(long addedValue);
}

internal sealed class Toolbox : Workstation, ISocketStorage, IQuickToolSlots, IItemDropTarget, IMaterialUpgradeTarget, IItemInfoProvider, IItemWindow
{
    private static readonly ResourceId ScrapDrop = new("ps", "sound", "scrap_metal_drop");
    private readonly ItemDefinition scrap;
    private readonly TextRef[] labels;
    private readonly FarmPanel panel;
    private int unlocked = 3;
    private long upgrades;
    public ItemDropHandlers OnDropItem { get; }
    public ItemDropResult UseMaterial(IGameItem material, ItemDropPhase phase) => OnDropItem.Invoke(material,phase);
    public int UnlockedCount => unlocked;
    private Toolbox(WorkstationDefinition def, ItemBuilder b, ItemDefinition scrap, Predicate<IGameItem> accepts, TextRef[] labels)
        : base(def, b.Factory, 9, (item, _) => accepts(item))
    {
        this.scrap = scrap;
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
        var scrap = w.Items.Get(StockItem.Item("scrap_metal"));
        var compatible = Array.ConvertAll(new[] { "tool", "melee_weapon", "toolbox_item" }, key => w.Categories.Get(StockItem.Category(key)));
        var extras = Array.ConvertAll(new[] { "labeler", "labeler_blue", "surgery_tool", "uv_filter" }, StockItem.Item);
        bool Compatible(IGameItem item)
        {
            foreach (var category in compatible) if (item.Categories.Contains(category)) return true;
            return Array.IndexOf(extras, item.Definition.Id) >= 0 || item.TryGet<IItemInspectionTool>(out _) ||
                item.TryGet<Chemistry.LiquidDropper>(out _);
        }
        var labels = Array.ConvertAll(new[] { "slot", "locked", "slots", "upgrade" }, field => w.Texts.Bind(id, field));
        var normal = HeavyEquipment.Sprite("toolbox");
        var full = HeavyEquipment.Sprite("toolbox_expanded");
        var def = new WorkstationDefinition(id, ShapeGrid.Rectangle(4, 3), (b,d) =>
        {
            var box = new Toolbox(d, b, scrap, Compatible, labels);
            b.Add<IItemMachine>(box); b.Add<IWorkstationAccess>(box); b.Add<ISocketStorage>(box);
            b.Add<IQuickToolSlots>(box); b.Add<IItemInfoProvider>(box); b.Add<IItemContents>(box); b.Add<IItemDropTarget>(box);
            b.Add<IMaterialUpgradeTarget>(box);
            b.Add<IItemWindow>(box); b.Add<IItemInventoryPanel>(box.panel);
            b.Add<IItemSpriteVariant>(new FarmArtwork(_ => box.unlocked == 9 ? full : normal));
            ShabbyItemCondition.AttachTo(b, () => checked(d.DefaultUnitValue + box.upgrades));
        });
        HeavyEquipment.Register(w, def, "Toolbox", 150, "toolbox", "container", "protected_property");
        foreach (var tool in startingTools) w.Items.Get(StockItem.Item(tool)).Extend(b => ShabbyItemCondition.AttachTo(b));
    }
    private static readonly string[] startingTools = { "screwdriver", "wire_cutter", "crowbar", "welder" };
    internal static void GrantStartingKit(ShopSession shop) => shop.AddStartingItem(StockItem.Item("toolbox"), prepare: item =>
    {
        item.Get<IItemCondition>().SetShabby(true);
        var box = item.Get<IQuickToolSlots>();
        box.TryUnlockSlot(0);
        foreach (string tool in startingTools)
            StockItem.Fill(shop.ItemFactory, box, tool, 1, i => i.Get<IItemCondition>().SetShabby(true));
    });
    public override ISlotBase GetSlot(int index) => IsSlotUsable(index) ? base.GetSlot(index) : null;
    public bool IsSocketSlot(int index) => (uint)index < 9;
    protected override bool IsSlotUsable(int index) => (uint)index < (uint)unlocked;
    private bool CanExpand(IGameItem item) => !Busy && unlocked < 9 && item.Definition == scrap;
    private bool Expand(IGameItem item)
    {
        if (!CanExpand(item) || !TryUnlockSlot(item.UnitValue)) return false;
        UpgradeMaterial.Consume(item);
        ItemSound.Play(Owner, ScrapDrop);
        return true;
    }
    public bool TryUnlockSlot(long addedValue)
    {
        if (unlocked >= 9 || Busy || addedValue < 0) return false;
        RequireRuntimeMutation();
        upgrades = checked(upgrades + addedValue);
        unlocked++;
        RefreshLayout();
        return true;
    }
    private int shownSlots;
    private long shownLanguage;
    private string info;
    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output)
    {
        if (shownSlots != unlocked || shownLanguage != labels[2].Revision)
        {
            info = labels[2].Format(unlocked, 9); shownSlots = unlocked; shownLanguage = labels[2].Revision;
        }
        output.Add(new ItemInfoEntry(info));
        if (unlocked < 9) output.Add(new ItemInfoEntry(labels[3].Value));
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
        if (data?["unlocked"]?.Type != JTokenType.Integer || (int)data["unlocked"] is < 3 or > 9 ||
            data["addedValue"]?.Type != JTokenType.Integer || (long)data["addedValue"] < 0)
            throw new ArgumentException("Invalid toolbox.");
        int previous = unlocked; unlocked = (int)data["unlocked"];
        try { base.ReadData(data,version,f); }
        catch { unlocked = previous; throw; }
        upgrades = (long)data["addedValue"];
    }
}
