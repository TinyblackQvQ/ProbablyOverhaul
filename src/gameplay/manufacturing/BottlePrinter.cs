using System;
using System.Collections.Generic;
using System.Linq;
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

/// <summary>Queries the printing rule without making a product or drawing power.</summary>
public interface IBottlePrintAvailability
{
    bool CanPrint(int recipeIndex);
}

public interface IBottlePrinter : IItemComponent
{
    int Upgrades { get; }
    bool Print(BottleSize size);
    bool Print(int index);
    bool TryExpand(IGameItem material);
}

public readonly struct BottlePrintRecipeContext
{
    public IBottlePrinter Printer { get; }
    public BottlePrinterRecipeDefinition Recipe { get; }
    public IItemFactory Factory { get; }
    public ResourceId ProductId { get; }

    public BottlePrintRecipeContext(IBottlePrinter printer, BottlePrinterRecipeDefinition recipe, IItemFactory factory, ResourceId productId)
    {
        Printer = printer;
        Recipe = recipe;
        Factory = factory;
        ProductId = productId;
    }
}

public readonly struct BottlePrinterPrintCheck
{
    public IBottlePrinter Printer { get; }
    public BottlePrinterRecipeDefinition Recipe { get; }
    public int Index { get; }
    public bool CanPrint { get; }

    public BottlePrinterPrintCheck(IBottlePrinter printer, BottlePrinterRecipeDefinition recipe, int index, bool canPrint)
    {
        Printer = printer;
        Recipe = recipe;
        Index = index;
        CanPrint = canPrint;
    }
}

public readonly struct BottlePrinterExpandCheck
{
    public IBottlePrinter Printer { get; }
    public IGameItem Material { get; }
    public bool CanExpand { get; }

    public BottlePrinterExpandCheck(IBottlePrinter printer, IGameItem material, bool canExpand)
    {
        Printer = printer;
        Material = material;
        CanExpand = canExpand;
    }
}

public sealed class BottlePrinterRecipeDefinition : FunctionDefinition
{
    private ResourceId productId;
    public ResourceId ProductId { get => productId; set { RequireEditable(); productId = value; } }
    private int powerCost;
    public int PowerCost { get => powerCost; set { RequireEditable(); powerCost = value; } }
    private int requiredUpgrades;
    public int RequiredUpgrades { get => requiredUpgrades; set { RequireEditable(); requiredUpgrades = value; } }
    private int sortOrder;
    public int SortOrder { get => sortOrder; set { RequireEditable(); sortOrder = value; } }
    private string tooltipField;
    public string TooltipField { get => tooltipField; set { RequireEditable(); tooltipField = value; } }
    private string tooltipFallback;
    public string TooltipFallback { get => tooltipFallback; set { RequireEditable(); tooltipFallback = value; } }
    private string buttonKey;
    public string ButtonKey { get => buttonKey; set { RequireEditable(); buttonKey = value; } }
    private string buttonFallback;
    public string ButtonFallback { get => buttonFallback; set { RequireEditable(); buttonFallback = value; } }
    public HandlerSlot<Func<BottlePrintRecipeContext, IGameItem>> CreateBottleHandler { get; }

    public BottlePrinterRecipeDefinition(ResourceId id, ResourceId productId, int powerCost, int requiredUpgrades,
        int sortOrder, string tooltipField, string tooltipFallback, string buttonKey, string buttonFallback)
        : base(id)
    {
        ProductId = productId;
        PowerCost = powerCost;
        RequiredUpgrades = requiredUpgrades;
        SortOrder = sortOrder;
        TooltipField = tooltipField;
        TooltipFallback = tooltipFallback;
        ButtonKey = buttonKey;
        ButtonFallback = buttonFallback;
        CreateBottleHandler = DefineFunction<Func<BottlePrintRecipeContext, IGameItem>>(
            static ctx =>
            {
                var bottle = ctx.Factory.Create(ctx.ProductId);
                if (bottle.TryGet<IItemCondition>(out var condition)) condition.SetShabby(true);
                return bottle;
            }, "bottle_printer/create_bottle");
    }
}

public class BottlePrinterDefinition : MachineDefinition, IDeclaresSharedComponents
{
    internal static void Configure(RegistrationPlan plan, Func<ResourceId, string, string, string, I18n.TextRef> openingText)
    {
        plan.OnRegister(BuiltInFlows.BottlePrinterRecipes, w =>
        {
            w.Register(new BottlePrinterRecipeDefinition(
                new ResourceId(w.Source, "bottle_recipe", "small"),
                StockItem.Item("small_bottled_water"), 4, 0, 0,
                "print_small", "Small bottle: {0} power",
                "mech_bottle_printer_btn_print_small", "Print small bottle (4)"));
            w.Register(new BottlePrinterRecipeDefinition(
                new ResourceId(w.Source, "bottle_recipe", "normal"),
                StockItem.Item("bottled_water"), 5, 3, 1,
                "print_normal", "Normal bottle: {0} power",
                "mech_bottle_printer_btn_print_normal", "Print bottle (5)"));
            w.Register(new BottlePrinterRecipeDefinition(
                new ResourceId(w.Source, "bottle_recipe", "large"),
                StockItem.Item("large_bottled_water"), 9, 9, 2,
                "print_large", "Large bottle: {0} power",
                "mech_bottle_printer_btn_print_large", "Print large bottle (9)"));
        });
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            var id = new ResourceId(w.Source, "machine", "bottle_printer");
            I18n.TextRef Hint(string field, string fallback) => openingText?.Invoke(id, field, "mech_bottle_printer_tooltip_" + field, fallback)
                ?? w.Texts.ForSource(w.Source).Bind(id, field, fallback);

            var catalog = w.Results.Get(BuiltInFlows.BottlePrinterRecipes);
            var ordered = catalog.OrderBy(r => r.RequiredUpgrades).ThenBy(r => r.SortOrder).ThenBy(r => r.Id.FullId, StringComparer.Ordinal).ToArray();
            var recipeHints = new I18n.TextRef[ordered.Length];
            for (int i = 0; i < ordered.Length; i++)
                recipeHints[i] = Hint(ordered[i].TooltipField ?? ("print_" + i), ordered[i].TooltipFallback ?? ("Bottle: {0} power"));
            var upgradeHint = Hint("upgrade", "Expansion: {0}/{1} electronics");

            var printer = new BottlePrinterDefinition(ordered, recipeHints, upgradeHint);
            w.Register(printer);
            w.SetWindowBuilder(printer.Id, new BottlePrinterWindowBuilder());
        });
    }

    public static readonly ResourceId Electronic = StockItem.Item("common_electronic");
    public static readonly ResourceId Expansion = ResourceId.Parse("ps::upgrade/bottle_printer_capacity");
    private static readonly ShopSpriteReference Art = new("Items/items_tool", "bottle_printer");

    private readonly IReadOnlyList<BottlePrinterRecipeDefinition> recipes;
    private readonly I18n.TextRef[] recipeHints;
    private readonly I18n.TextRef upgradeHint;

    public IReadOnlyList<BottlePrinterRecipeDefinition> Recipes => recipes;
    private int maxUpgrades;
    public int MaxUpgrades { get => maxUpgrades; set { RequireEditable(); maxUpgrades = value; } }
    public HandlerSlot<Func<BottlePrinterPrintCheck, bool>> PrintHandler { get; }
    public HandlerSlot<Func<BottlePrinterExpandCheck, bool>> TryExpandHandler { get; }
    public HandlerSlot<Func<WorkstationInputCheck, bool>> AcceptsInputHandler { get; }

    public int UnlockedCount(int upgrades)
    {
        int count = 0;
        for (int i = 0; i < recipes.Count; i++)
            if (recipes[i].RequiredUpgrades <= upgrades) count++;
        return count;
    }

    public BottlePrinterDefinition(IReadOnlyList<BottlePrinterRecipeDefinition> recipes, I18n.TextRef[] recipeHints, I18n.TextRef upgradeHint)
        : base(StockItem.Item("bottle_printer"), ShapeGrid.Rectangle(2, 3))
    {
        this.recipes = Array.AsReadOnly((recipes ?? throw new ArgumentNullException(nameof(recipes))).ToArray());
        this.recipeHints = (I18n.TextRef[])(recipeHints ?? throw new ArgumentNullException(nameof(recipeHints))).Clone();
        this.upgradeHint = upgradeHint ?? throw new ArgumentNullException(nameof(upgradeHint));
        MaxUpgrades = Math.Max(9, recipes.Count > 0 ? recipes.Max(r => r.RequiredUpgrades) : 0);
        PrintHandler = CreateHandler<Func<BottlePrinterPrintCheck, bool>>("bottle_printer/can_print", static c => c.CanPrint);
        TryExpandHandler = CreateHandler<Func<BottlePrinterExpandCheck, bool>>("bottle_printer/can_expand", static c => c.CanExpand);
        AcceptsInputHandler = CreateHandler<Func<WorkstationInputCheck, bool>>("bottle_printer/accepts_input", static c => c.AcceptedByWorkstation);
        DefaultName = "Bottle Printer";
        DefaultUnitValue = 100;
    }

    public void DeclareComponents(SharedItemComponents components)
    {
        var expansion = new UpgradeDefinition(Expansion, (rule, target, materials) =>
            materials?.Length == 1 && rule.Matches(materials[0]) && target.Get<IBottlePrinter>().TryExpand(materials[0]),
            target => target.Get<IBottlePrinter>().Upgrades < MaxUpgrades);
        expansion.UseItems.Add(Electronic);
        components.Add<IUpgradable>(new Upgradable(components, expansion));
    }

    protected override void AssembleComponents(ItemBuilder b)
    {
        var trays = new BottleTrays(this, b.Factory);
        var printer = new BottlePrinter(this, trays, b.Factory, recipes, recipeHints, upgradeHint);
        b.Add<IItemShape>(new ItemShape(BodyShape)); b.Add<ShopSpriteReference>(Art);
        b.Add<IItemPutReceiver>(trays); b.Add<IItemMachine>(trays); b.Add<IWorkstationAccess>(trays); b.Add<IItemContents>(trays);
        var panel = new BottlePrinterPanel(trays, recipes);
        b.Add<IItemInventoryPanel>(panel);
        b.Add<IMachineSectionLayout>(panel);
        b.Add<IBottlePrinter>(printer); b.Add<IManualMachineAction>(printer);
        b.Add<IItemDropTarget>(printer); b.Add<IItemCommands>(panel);
        ShabbyItemCondition.AttachTo(b, () => checked(DefaultUnitValue + printer.AddedValue));
    }
}

public class BottleTrays : Workstation, ISocketStorage, IItemPutReceiver
{
    protected override bool IsBatterySocket(int index) => index == 0;
    public bool IsSocketSlot(int index) => index == 0;
    public static readonly SlotGrid Output = new(1, 6, 4);
    private int UnlockedCount => Definition is BottlePrinterDefinition def
        ? def.UnlockedCount(Owner.Get<IBottlePrinter>().Upgrades)
        : 1;
    public int OutputWidth => Math.Min(Output.Width, 3 + UnlockedCount);

    public BottleTrays(MachineDefinition definition, IItemFactory factory) : base(definition, factory, 25,
        (item, slot) =>
        {
            bool accepted = slot == 0 ? item.TryGet<IItemPower>(out _) : item.TryGet<ILiquidContainer>(out _);
            return definition is BottlePrinterDefinition printerDef
                ? printerDef.AcceptsInputHandler.Value(new WorkstationInputCheck(item, slot, accepted))
                : accepted;
        }, Output)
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

public class BottlePrinter : ItemComponent, IBottlePrinter, IBottlePrintAvailability, IManualMachineAction, IItemDropTarget, IItemStateComponent, IItemInfoProvider
{
    public ItemDropHandlers OnDropItem { get; }
    private readonly BottlePrinterDefinition definition;
    private readonly BottleTrays trays;
    private readonly IItemFactory factory;
    private readonly IReadOnlyList<BottlePrinterRecipeDefinition> recipes;
    private readonly I18n.TextRef[] recipeHints;
    private readonly I18n.TextRef upgradeHint;
    private readonly string[] recipeTemplates, recipeLines;
    private string upgradeTemplate, upgradeLine;
    private int shownUpgrades = -1;
    private bool printing;

    public int Upgrades { get; private set; }
    public long AddedValue { get; private set; }

    public BottlePrinter(BottlePrinterDefinition definition, BottleTrays trays, IItemFactory factory,
        IReadOnlyList<BottlePrinterRecipeDefinition> recipes, I18n.TextRef[] recipeHints, I18n.TextRef upgradeHint)
    {
        this.definition = definition;
        this.trays = trays;
        this.factory = factory;
        this.recipes = recipes;
        this.recipeHints = recipeHints;
        this.upgradeHint = upgradeHint;
        recipeTemplates = new string[recipes.Count];
        recipeLines = new string[recipes.Count];
        OnDropItem = new ItemDropHandlers(this, TryDrop, CanUpgrade);
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        int prevThreshold = 0;
        int nextThreshold = -1;
        for (int i = 0; i < recipes.Count; i++)
        {
            var recipe = recipes[i];
            if (recipe.RequiredUpgrades > Upgrades)
            {
                nextThreshold = recipe.RequiredUpgrades;
                break;
            }
            prevThreshold = recipe.RequiredUpgrades;
            if (recipeTemplates[i] != recipeHints[i].Value)
            {
                recipeTemplates[i] = recipeHints[i].Value;
                recipeLines[i] = recipeHints[i].Format(recipe.PowerCost);
            }
            output.Add(new ItemInfoEntry(recipeLines[i]));
        }
        if (nextThreshold < 0) return;
        if (shownUpgrades != Upgrades || upgradeTemplate != upgradeHint.Value)
        {
            shownUpgrades = Upgrades;
            upgradeTemplate = upgradeHint.Value;
            upgradeLine = upgradeHint.Format(Upgrades - prevThreshold, nextThreshold - prevThreshold);
        }
        output.Add(new ItemInfoEntry(upgradeLine));
    }

    public bool Activate() => Print(0);
    public bool Print(BottleSize size)
    {
        string name = size switch { BottleSize.Small => "small", BottleSize.Normal => "normal", BottleSize.Large => "large", _ => null };
        if (name == null) return false;
        var id = new ResourceId(ResourceId.VanillaSource, "bottle_recipe", name);
        for (int i = 0; i < recipes.Count; i++)
            if (recipes[i].Id.Equals(id)) return Print(i);
        return false;
    }

    public bool CanPrint(int index)
    {
        if (printing || (uint)index >= (uint)recipes.Count) return false;
        var recipe = recipes[index];
        if (trays.GetSlot(0).Item?.TryGet<IItemPower>(out var power) != true || !power.CanSupply(recipe.PowerCost)) return false;
        return definition.PrintHandler.Value(new BottlePrinterPrintCheck(this, recipe, index, recipe.RequiredUpgrades <= Upgrades));
    }

    public bool Print(int index)
    {
        Owner.Runtime?.RequireMainThread();
        if (!CanPrint(index)) return false;
        var recipe = recipes[index];
        if (printing || trays.GetSlot(0).Item is not IGameItem verifiedCell ||
            !verifiedCell.TryGet<IItemPower>(out var verifiedPower) || !verifiedPower.CanSupply(recipe.PowerCost))
            return false;

        printing = true;
        try
        {
            var bottle = recipe.CreateBottleHandler.Value(new BottlePrintRecipeContext(this, recipe, factory, recipe.ProductId));
            int slot = -1;
            bool paid = false;
            try
            {
                for (int i = 1; i < trays.SlotCount; i++)
                    if (trays.TryPutItem(bottle, i)) { slot = i; break; }
                if (slot < 0) return false;
                trays.Busy = true;
                return paid = verifiedPower.TrySupply(recipe.PowerCost);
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
        Owner.Get<IUpgradable>().CanUpgrade(Owner, BottlePrinterDefinition.Expansion, material);

    public bool TryExpand(IGameItem material)
    {
        bool baseValid = !printing && Upgrades < definition.MaxUpgrades && material != Owner && material?.Lifecycle == ItemLifecycle.Alive;
        if (!definition.TryExpandHandler.Value(new BottlePrinterExpandCheck(this, material, baseValid))) return false;
        if (material == null || material == Owner || material.Lifecycle != ItemLifecycle.Alive) return false;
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
            (int)data["upgrades"] < 0 || (int)data["upgrades"] > definition.MaxUpgrades || (long)data["addedValue"] < 0)
            throw new ArgumentException("Invalid bottle printer upgrades.");
        Upgrades = (int)data["upgrades"]; AddedValue = (long)data["addedValue"];
    }
}

public class BottlePrinterPanel : ItemComponent, IMachineInventoryPanel, IMachineSectionLayout, IItemContentBinding, IItemPanelCommands, IItemPanelCommandRevision
{
    private readonly BottleTrays trays;
    private readonly IReadOnlyList<BottlePrinterRecipeDefinition> recipes;
    private MachineSectionLayout sectionLayout;
    private Content.PublishedDefinitions<MachineSectionType> sectionTypes;
    void IItemContentBinding.BindContent(Content.FlowResults content)
    {
        sectionTypes = content.Get(Content.BuiltInFlows.MachineSectionTypes);
        sectionLayout = null;
    }
    private MachineSectionType Resolve(MachineSectionType type) =>
        sectionTypes != null && sectionTypes.TryGet(type.Id, out var registered) ? registered : type;

    public BottlePrinterPanel(BottleTrays trays, IReadOnlyList<BottlePrinterRecipeDefinition> recipes)
    {
        this.trays = trays;
        this.recipes = recipes;
    }

    private MachineSectionLayout EnsureLayout() => sectionLayout ??= new MachineSectionLayout(new SlotsHandler[]
    {
        new GridSlotsHandler(() => trays.Slots, new SlotGrid(0, 1, 1), Resolve(MachineSectionTypes.Power), null, () => trays),
        new GridSlotsHandler(() => trays.Slots, BottleTrays.Output, Resolve(MachineSectionTypes.Output), null, () => trays)
    });

    public IReadOnlyDictionary<MachineSectionType, SlotsHandler> Sections => EnsureLayout().Sections;
    public IReadOnlyList<SlotsHandler> Handlers => EnsureLayout().Handlers;
    public bool TryGetSection(MachineSectionType type, out SlotsHandler handler) => EnsureLayout().TryGetSection(type, out handler);
    public bool TryGetSection(Resources.ResourceId typeId, out SlotsHandler handler) => EnsureLayout().TryGetSection(typeId, out handler);
    public bool TryGetSectionForSlot(int rawSlotIndex, out MachineSectionType type, out SlotsHandler handler) =>
        EnsureLayout().TryGetSectionForSlot(rawSlotIndex, out type, out handler);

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

    public int CommandRevision
    {
        get
        {
            var cell = trays.GetSlot(0).Item;
            int charge = cell?.TryGet<IItemPower>(out var power) == true ? power.Available : -1;
            return HashCode.Combine(Owner.Components.InformationVersion, cell?.Components.InformationVersion ?? 0, charge);
        }
    }
    public int Count => recipes.Count;
    public string TitleKey => "mech_bottle_printer_label_control";
    public string LabelKey(int index) => (uint)index < (uint)recipes.Count ? recipes[index].ButtonKey : null;
    public bool CanExecute(int index) => (uint)index < (uint)recipes.Count &&
        (Owner.Get<IBottlePrinter>() is IBottlePrintAvailability printer ? printer.CanPrint(index) : recipes[index].RequiredUpgrades <= Owner.Get<IBottlePrinter>().Upgrades);
    public string Label(int index) => (uint)index < (uint)recipes.Count ? recipes[index].ButtonFallback : null;
    public bool Execute(int index) => Owner.Get<IBottlePrinter>().Print(index);
}
