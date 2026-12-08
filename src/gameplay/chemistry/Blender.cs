using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Chemistry;

public interface IBlendableIngredient : IItemComponent { IComposableMatter Composition { get; } }
public sealed class BlendableIngredient : IBlendableIngredient, ISharableComponent
{
    public IComposableMatter Composition { get; }
    public BlendableIngredient(IComposableMatter composition) => Composition = composition ?? throw new ArgumentNullException(nameof(composition));
}
public interface IChemistryModule : IItemComponent { }
public interface IBlender : IItemComponent { int Blend(); }

internal sealed class Blender : ItemComponent, IBlender, IManualMachineAction, IItemWindow, IItemPanelCommands, IItemPanelCommandRevision, IItemInfoProvider
{
    public const int Bottle = 0;
    internal static readonly SlotGrid Input = new(1, 4, 4), Modules = new(17, 4, 4);
    private readonly Workstation trays;
    private readonly FarmPanel panel;
    private readonly I18n.TextRef contentLost, startLabel;
    private Blender(Workstation trays, FarmPanel panel, I18n.TextRef contentLost, I18n.TextRef startLabel)
    {
        this.trays = trays; this.panel = panel; this.contentLost = contentLost; this.startLabel = startLabel;
    }
    private sealed class ChemistryModule : ItemComponent, IChemistryModule, IModuleFastening, IItemStateComponent
    {
        private bool stuck;
        public bool Stuck { get => stuck; set { if (stuck != value) { stuck = value; MarkDataChanged(); } } }
        public string StateKey => "ps::component/chem_module_fastening";
        public int SchemaVersion => 1;
        public JObject SaveData() => new() { ["stuck"] = stuck };
        public void ReadData(JObject data, int version)
        {
            if (version != 1 || data?["stuck"]?.Type != JTokenType.Boolean) throw new ArgumentException("Invalid fastening.");
            Stuck = (bool)data["stuck"];
        }
    }
    private sealed class BlenderTrays : Workstation, ISocketStorage
    {
        internal BlenderTrays(MachineDefinition def, IItemFactory factory) : base(def, factory, 33, (item, slot) =>
            slot == Bottle ? item.TryGet<ILiquidContainer>(out _) :
            Modules.ContainsIndex(slot) ? item.TryGet<IChemistryModule>(out _) :
            Input.ContainsIndex(slot) && item.Components.Contents == null, null, new[] { Input, Modules }, observeContents: true) { }
        protected override bool IsModuleSocket(int slot) => Modules.ContainsIndex(slot);
        public bool IsSocketSlot(int slot) => slot == Bottle;
        public override bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null)
        {
            if (!base.TryPutItem(item, index, rotation, side)) return false;
            if (Modules.ContainsIndex(index) && item.TryGet<IModuleFastening>(out var fastening)) fastening.Stuck = true;
            return true;
        }
        protected override bool CanExport(int index, string side) =>
            base.CanExport(index,side) && (!Modules.ContainsIndex(index) || CanRemoveInstalledModule(index));
        protected override int InputPriority(IGameItem item, int slot) => Input.ContainsIndex(slot) ? 0 : 1;
    }

    internal static void Configure(RegistrationPlan plan)
    {
        ModuleStatReader.Register<IChemistryModule>(plan, new("ps", "module_stat_reader", "chemistry"),
            static module => default, priority: 0);
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            var shape = ShapeGrid.Rectangle(2, 2);
            var art = new ShopSpriteReference("Items/items_module", "chem_module");
            w.Register(new ItemDefinition(ResourceId.Parse("ps::item/chem_module"), b =>
            {
                b.Add<IItemShape>(new ItemShape(shape)); b.Add<ShopSpriteReference>(art);
                var module = new ChemistryModule();
                b.Add<IChemistryModule>(module);
                b.Add<IModuleFastening>(module);
            }) { DefaultName = "Chemistry Module", DefaultUnitValue = 250 });
            var machineArt = new ShopSpriteReference("Items/items_tool2", "blender");
            var loadedArt = new ShopSpriteReference("Items/items_tool2", "blender_b");
            var containerBackdrop = new ShopSpriteReference("Items/water_container4", "xl");
            var blenderId = ResourceId.Parse("ps::item/blender");
            var texts = w.Texts.ForSource(blenderId.Source);
            var contentLost = texts.Bind(blenderId, "content_lost", "Content Lost: {0}%");
            var startLabel = texts.Bind(blenderId, "start", "Start");
            var machine = new WorkstationDefinition(blenderId, ShapeGrid.Rectangle(3, 3), (b, d) =>
            {
                Gameplay.ShabbyItemCondition.AttachTo(b);
                var trays = new BlenderTrays(d, b.Factory);
                var panel = FarmPanel.Create(() => trays.Slots, () => trays,
                    new FarmPanel.Section(Modules, "mech_blender_label_module", sectionType: MachineSectionTypes.Modules),
                    new FarmPanel.Section(Input, "mech_blender_label_input", sectionType: MachineSectionTypes.Input),
                    new FarmPanel.Section(FarmPanel.Socket(Bottle), "mech_blender_label_container", containerBackdrop, sectionType: MachineSectionTypes.Container));
                b.Add<IItemMachine>(trays);
                b.Add<IWorkstationAccess>(trays);
                b.Add<IItemContents>(trays);
                b.Add<ISocketStorage>(trays);
                b.Add<IItemInventoryPanel>(panel);
                b.Add<IMachineSectionLayout>(panel);
                b.Add<ShopSpriteReference>(machineArt);
                b.Add<IItemSpriteVariant>(new FarmArtwork(_ => trays.GetSlot(Bottle).Item == null ? machineArt : loadedArt));
                var action = new Blender(trays, panel, contentLost, startLabel);
                b.Add<IBlender>(action);
                b.Add<IManualMachineAction>(action);
                b.Add<IItemWindow>(action);
                b.Add<IItemCommands>(action);
            }) { DefaultName = "Blender", DefaultUnitValue = 200,
                DefaultDescription = "Load a bottle and ingredients, then double-click to blend. Right-click to collect the bottle." };
            machine.AddCategory(w.Categories.Get(ResourceId.Parse("ps::category/container")));
            w.Register(machine);
        });
    }

    public int CommandRevision => Owner.Components.InformationVersion;
    public string TitleKey => "mech_blender_label_control";
    public int Count => 1;
    public string Label(int index) => startLabel.Value;
    public string LabelKey(int index) => "mech_blender_btn_start";
    public bool CanExecute(int index) => index == 0 && CanBlend();
    public bool Execute(int index) => index == 0 && Activate();
    public ItemWindowContent Build(IGameItem item) =>
        new ItemInventoryWindow(panel, this, null, controls => controls.SectionRow(MachineSection.Standard(panel, this)), sectionFrames: true);

    private int YieldPercent()
    {
        int modules = 0;
        foreach (var p in trays.Slots.Contents)
            if (Modules.ContainsIndex(p.OriginIndex)) modules++;
        return modules switch { 0 => 65, 1 => 80, 2 => 90, 3 => 95, _ => 100 };
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        int loss = 100 - YieldPercent();
        output.Add(new ItemInfoEntry(contentLost.Format(loss), null,
            loss > 0 ? Presentation.ItemHintStyle.Warning : Presentation.ItemHintStyle.Complete));
    }

    private bool CanBlend()
    {
        if (trays.Busy || Owner?.Lifecycle != ItemLifecycle.Alive) return false;
        var bottle = trays.GetSlot(Bottle).Item;
        if (bottle == null || !bottle.TryGet<ILiquidContainer>(out var container)) return false;
        int capacity = bottle.TryGet<ILiquidCapacity>(out var limit) ? limit.Microlitres : int.MaxValue;
        return container.Contents.Volume < capacity;
    }

    public bool Activate() => Blend() > 0;
    public int Blend()
    {
        Owner.Runtime?.RequireMainThread();
        if (trays.Busy || Owner.Lifecycle != ItemLifecycle.Alive) return 0;
        var bottle = trays.GetSlot(Bottle).Item;
        if (bottle == null || !bottle.TryGet<ILiquidContainer>(out var container)) return 0;
        int capacity = bottle.TryGet<ILiquidCapacity>(out var limit) ? limit.Microlitres : int.MaxValue;
        if (container.Contents.Volume >= capacity) return 0;
        var ingredients = new List<IGameItem>();
        int modules = 0;
        foreach (var p in trays.Slots.Contents)
        {
            if (Modules.ContainsIndex(p.OriginIndex)) modules++;
            if (Input.ContainsIndex(p.OriginIndex) && p.Item.TryGet<IBlendableIngredient>(out _)) ingredients.Add(p.Item);
        }
        int yieldPercent = modules switch { 0 => 65, 1 => 80, 2 => 90, 3 => 95, _ => 100 };
        int count = 0;
        trays.Busy = true;
        try
        {
            foreach (var item in ingredients)
            {
                var current = container.Contents;
                if (current.Volume >= capacity || bottle.Lifecycle != ItemLifecycle.Alive) break;
                if (item.Lifecycle != ItemLifecycle.Alive || !trays.Slots.ContainsItem(item)) continue;
                var solid = item.Get<IBlendableIngredient>().Composition;
                if (solid.Volume == 0 || !ReferenceEquals(current.Catalog, solid.Catalog)) continue;
                var portion = new GameLiquid(current.Catalog, solid.Temperature);
                for (int i = 0; i < current.Catalog.Count; i++)
                {
                    var chemical = current.Catalog.GetAt(i);
                    long amount = ((long)solid.GetAmount(chemical) * yieldPercent + 50) / 100;
                    portion.SetAmount(chemical, (int)Math.Min(amount, capacity - current.GetAmount(chemical)));
                }
                var mixed = LiquidThermodynamics.Mix(current, portion);
                while (mixed.Volume > capacity)
                    LiquidPortion.Withdraw(mixed, (int)Math.Min(int.MaxValue, mixed.Volume - capacity));
                if (container.SetContents(mixed, () => { item.Destroy(); return true; })) count++;
            }
        }
        finally { trays.Busy = false; }
        if (count > 0) ItemSound.Play(Owner, GameAudio.Blender);
        return count;
    }
}
