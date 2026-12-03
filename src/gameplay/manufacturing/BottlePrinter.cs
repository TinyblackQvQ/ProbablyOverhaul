using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Manufacturing;

public enum BottleSize { Small, Normal, Large }
public interface IBottlePrinter : IItemComponent
{
    int Upgrades { get; }
    bool Print(BottleSize size);
    bool TryExpand(IGameItem material);
}

internal sealed class BottlePrinterDefinition : MachineDefinition, IDeclaresSharedComponents
{
    internal static void Configure(RegistrationPlan plan, Func<ResourceId, string, string, string, I18n.TextRef> openingText)
    {
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            var id = new ResourceId(w.Source, "machine", "bottle_printer");
            I18n.TextRef Hint(string field, string fallback) => openingText?.Invoke(id, field, "mech_bottle_printer_tooltip_" + field, fallback)
                ?? w.Texts.ForSource(w.Source).Bind(id, field, fallback);
            var printer = new BottlePrinterDefinition(new[] {
                Hint("print_small", "Small bottle: {0} power"), Hint("print_normal", "Normal bottle: {0} power"),
                Hint("print_large", "Large bottle: {0} power"), Hint("upgrade", "Expansion: {0}/{1} electronics") });
            w.Register(printer);
            w.SetWindowBuilder(printer.Id, new BottlePrinterWindowBuilder());
        });
    }

    internal static int UnlockedSizes(int upgrades) => upgrades >= 9 ? 3 : upgrades >= 3 ? 2 : 1;
    internal static readonly ResourceId Electronic = StockItem.Item("common_electronic");
    internal static readonly ResourceId Expansion = ResourceId.Parse("ps::upgrade/bottle_printer_capacity");
    private static readonly ShopSpriteReference Art = new("Items/items_tool", "bottle_printer");
    private readonly I18n.TextRef[] hints;
    internal BottlePrinterDefinition(I18n.TextRef[] hints) : base(StockItem.Item("bottle_printer"), ShapeGrid.Rectangle(2, 3))
    { this.hints = hints; DefaultName = "Bottle Printer"; DefaultUnitValue = 100; }
    public void DeclareComponents(SharedItemComponents components)
    {
        var expansion = new UpgradeDefinition(Expansion, (rule, target, materials) =>
            materials?.Length == 1 && rule.Matches(materials[0]) && target.Get<IBottlePrinter>().TryExpand(materials[0]),
            target => target.Get<IBottlePrinter>().Upgrades < 9);
        expansion.UseItems.Add(Electronic);
        components.Add<IUpgradable>(new Upgradable(components, expansion));
    }
    protected override void AssembleComponents(ItemBuilder b)
    {
        var trays = new BottleTrays(this, b.Factory);
        var printer = new BottlePrinter(trays, b.Factory, hints);
        b.Add<IItemShape>(new ItemShape(BodyShape)); b.Add<ShopSpriteReference>(Art);
        b.Add<IItemPutReceiver>(trays); b.Add<IItemMachine>(trays); b.Add<IWorkstationAccess>(trays); b.Add<IItemContents>(trays);
        var panel = new BottlePrinterPanel(trays);
        b.Add<IItemInventoryPanel>(panel);
        b.Add<IBottlePrinter>(printer); b.Add<IManualMachineAction>(printer);
        b.Add<IItemDropTarget>(printer); b.Add<IItemCommands>(panel);
        ShabbyItemCondition.AttachTo(b, () => checked(DefaultUnitValue + printer.AddedValue));
    }
}

internal sealed class BottleTrays : Workstation, ISocketStorage, IItemPutReceiver
{
    protected override bool IsBatterySocket(int index) => index == 0;
    public bool IsSocketSlot(int index) => index == 0;
    internal static readonly SlotGrid Output = new(1, 6, 4);
    internal int OutputWidth => 3 + BottlePrinterDefinition.UnlockedSizes(Owner.Get<IBottlePrinter>().Upgrades);
    internal BottleTrays(MachineDefinition definition, IItemFactory factory) : base(definition, factory, 25,
        (item, slot) => slot == 0 ? item.TryGet<IItemPower>(out _) : item.TryGet<ILiquidContainer>(out _), Output)
    { PreferredOutput = Output; }
    public SlotPutResult PreviewPut(SlotPutRequest request, IGameItem vacating = null)
    {
        if (request.Index != 0 && request.PreviewFootprint is { } footprint && AdmitsItem(request.Item, request.Index, null))
        {
            int offset = request.Index - Output.Start, x = offset % Output.Width, y = offset / Output.Width;
            int rotation = request.Rotation ?? request.Item.Shape.Rotation;
            return x + footprint.GetWidth(rotation) <= OutputWidth &&
                Slots.CanPutGridAfterRemoval(request.Item, Output, x, y, rotation, vacating, SlotUsable, footprint)
                ? SlotPutResult.Accept() : SlotPutResult.InsufficientSpace();
        }
        if (CanPutItem(request.Item, request.Index, request.Rotation)) return SlotPutResult.Accept();
        if (request.Index != 0 || !AdmitsItem(request.Item, 0, null) ||
            GetSlot(0).Item is not IGameItem installed || Slots.ContainsItem(request.Item))
            return SlotPutResult.Reject("incompatible_slot");
        if (ReferenceEquals(installed, vacating)) return SlotPutResult.Accept();
        return request.AllowReplacement ? SlotPutResult.Accept(installed) : SlotPutResult.Reject("slot_occupied");
    }

    public SlotPutResult TryPut(SlotPutRequest request)
    {
        RequireRuntimeMutation();
        var preview = PreviewPut(request);
        if (!preview.Accepted) return preview;
        var previous = preview.ReturnedItem;
        try
        {
            if (previous != null && !TryExportItem(request.Index, out _)) return SlotPutResult.Reject("slot_locked");
            return TryPutItem(request.Item, request.Index, request.Rotation) ? SlotPutResult.Accept(previous) : SlotPutResult.Reject("placement_failed");
        }
        catch
        {
            if (ReferenceEquals(GetSlot(request.Index).Item, request.Item)) TryExportItem(request.Index, out _);
            throw;
        }
        finally
        {
            if (previous != null && GetSlot(request.Index).IsEmpty && !TryPutItem(previous, request.Index))
                throw new InvalidOperationException("Could not restore battery to its socket.");
        }
    }

    // The stride stays six across upgrades so saved coordinates never move. Restore reads all slots
    // before sibling components have necessarily read their state.
    public override bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null)
    {
        if (!base.CanPutItem(item, index, rotation, side)) return false;
        if (index == 0) return true;
        var shape = item.Shape;
        return (index - 1) % 6 + shape.Grid.GetWidth(rotation ?? shape.Rotation) <= OutputWidth;
    }
}

internal sealed class BottlePrinter : ItemComponent, IBottlePrinter, IManualMachineAction, IItemDropTarget, IItemStateComponent, IItemInfoProvider
{
    public ItemDropHandlers OnDropItem { get; }
    private readonly BottleTrays trays;
    private readonly IItemFactory factory;
    private bool printing;
    private static readonly ResourceId[] Bottles = { StockItem.Item("small_bottled_water"), StockItem.Item("bottled_water"), StockItem.Item("large_bottled_water") };
    private static readonly int[] Costs = { 4, 6, 11 };
    public int Upgrades { get; private set; }
    public long AddedValue { get; private set; }
    private readonly I18n.TextRef[] hints;
    private readonly string[] templates = new string[4], lines = new string[4];
    private int shownUpgrades = -1;
    internal BottlePrinter(BottleTrays trays, IItemFactory factory, I18n.TextRef[] hints)
    {
        this.trays = trays;
        this.factory = factory;
        this.hints = hints;
        OnDropItem = new ItemDropHandlers(this,TryDrop,CanUpgrade);
    }

    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output)
    {
        int count = BottlePrinterDefinition.UnlockedSizes(Upgrades);
        for (int i = 0; i < count; i++)
        {
            if (templates[i] != hints[i].Value)
            {
                templates[i] = hints[i].Value;
                lines[i] = hints[i].Format(Costs[i]);
            }
            output.Add(new ItemInfoEntry(lines[i]));
        }
        if (count == Costs.Length) return;
        if (shownUpgrades != Upgrades || templates[3] != hints[3].Value)
        {
            shownUpgrades = Upgrades;
            templates[3] = hints[3].Value;
            lines[3] = count == 1 ? hints[3].Format(Upgrades, 3) : hints[3].Format(Upgrades - 3, 6);
        }
        output.Add(new ItemInfoEntry(lines[3]));
    }
    public bool Activate() => Print(BottleSize.Small);
    public bool Print(BottleSize size)
    {
        int index = (int)size;
        Owner.Runtime?.RequireMainThread();
        if (printing || (uint)index >= (uint)BottlePrinterDefinition.UnlockedSizes(Upgrades) || trays.GetSlot(0).Item is not IGameItem cell ||
            !cell.TryGet<IItemPower>(out var power) || !power.CanSupply(Costs[index])) return false;
        printing = true;
        try
        {
            var bottle = factory.Create(Bottles[index]);
            int slot = -1;
            bool paid = false;
            try
            {
                for (int i = 1; i < trays.SlotCount; i++)
                    if (trays.TryPutItem(bottle, i)) { slot = i; break; }
                if (slot < 0) return false;
                trays.Busy = true;
                return paid = power.TrySupply(Costs[index]);
            }
            finally
            {
                trays.Busy = false;
                if (!paid)
                {
                    if (slot >= 0) trays.TryExportItem(slot, out _);
                    if (!trays.Slots.ContainsItem(bottle)) bottle.Destroy();
                }
            }
        }
        finally { printing = false; }
    }
    public bool TryDrop(IGameItem item) => Owner.Get<IUpgradable>().TryUpgrade(Owner, BottlePrinterDefinition.Expansion, new[] { item });
    private bool CanUpgrade(IGameItem material) => !printing &&
        Owner.Get<IUpgradable>().CanUpgrade(Owner,BottlePrinterDefinition.Expansion,material);
    public bool TryExpand(IGameItem material)
    {
        if (printing || Upgrades >= 9 || material == Owner || material?.Lifecycle != ItemLifecycle.Alive) return false;
        long value = checked(AddedValue + material.UnitValue);
        Upgrades++; AddedValue = value; MarkDataChanged(); UpgradeMaterial.Consume(material);
        ItemSound.Play(Owner, GameAudio.Ratchet);
        return true;
    }
    public string StateKey => "ps::component/bottle_printer";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["upgrades"] = Upgrades, ["addedValue"] = AddedValue };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["upgrades"]?.Type != JTokenType.Integer || data["addedValue"]?.Type != JTokenType.Integer ||
            (int)data["upgrades"] is < 0 or > 9 || (long)data["addedValue"] < 0)
            throw new ArgumentException("Invalid bottle printer upgrades.");
        Upgrades = (int)data["upgrades"]; AddedValue = (long)data["addedValue"];
    }
}

internal sealed class BottlePrinterPanel : ItemComponent, IMachineInventoryPanel, IItemPanelCommands, IItemPanelCommandRevision
{
    private readonly BottleTrays trays;
    internal BottlePrinterPanel(BottleTrays trays) => this.trays = trays;

    public int SectionCount => 2;
    private static readonly ShopSpriteReference PowerIcon = new("Window/machinery", "icon_power");
    private static readonly ShopSpriteReference EmptyBattery = new("Items/items_tool", "battery100");
    public ShopSpriteReference HeaderIcon(int section) => section == 0 ? PowerIcon : null;
    public ShopSpriteReference SocketBackdrop(int section) => section == 0 ? EmptyBattery : null;
    public string SectionTitleKey(int section) => section == 0 ? null : "mech_bottle_printer_label_output";
    public SlotGrid Region(int section) => section == 0 ? new SlotGrid(0, 1, 1) : BottleTrays.Output;
    public int VisibleWidth(int section) => section == 0 ? 1 : trays.OutputWidth;
    public int Revision => unchecked(trays.Slots.Version + CommandRevision);
    public bool TryGetPlacement(IGameItem item, out SlotPlacement placement) => trays.Slots.TryGetPlacement(item, out placement);

    private static readonly string[] Labels = { "Print small bottle (4)", "Print bottle (6)", "Print large bottle (11)" };
    private static readonly string[] ButtonKeys = { "mech_bottle_printer_btn_print_small", "mech_bottle_printer_btn_print_normal", "mech_bottle_printer_btn_print_large" };
    public int CommandRevision => Owner.Get<IBottlePrinter>().Upgrades;
    public int Count => ButtonKeys.Length;
    public string TitleKey => "mech_bottle_printer_label_control";
    public string LabelKey(int index) => ButtonKeys[index];
    public bool CanExecute(int index) => (uint)index < (uint)BottlePrinterDefinition.UnlockedSizes(CommandRevision);
    public string Label(int index) => Labels[index];
    public bool Execute(int index) => Owner.Get<IBottlePrinter>().Print((BottleSize)index);
}
