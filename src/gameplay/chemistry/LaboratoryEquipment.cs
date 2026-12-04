using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Chemistry;

public sealed class FinishingRecipe : IContentDefinition
{
    public static readonly ContentFlow<DefinitionWriter<FinishingRecipe>, IReadOnlyDictionary<ResourceId,FinishingRecipe>> Definitions =
        new(new ResourceId("ps","flow","chemical_finishing"));
    internal static FlowOrdering DefineFlow(RegistrationPlan plan) => plan.DefineDefinitions(Definitions);
    public ResourceId Id { get; }
    public ResourceId Product { get; }
    public TextRef Name { get; }
    public int Volume { get; }
    public bool RequiresDry { get; }
    public Chemical ActiveIngredient { get; }
    public ShopSpriteReference Sprite { get; }
    /// <summary>The finished item's unrotated output footprint.</summary>
    public ShapeGrid Footprint { get; }
    /// <summary>Grade and sale value of a newly dispensed dose. Uses the product's published base price.</summary>
    public Func<IItemLiquid, long, FinishingQuote> Quote { get; }
    public FinishingRecipe(ResourceId id, ResourceId product, TextRef name, int microlitres, bool requiresDry,
        Chemical activeIngredient, ShopSpriteReference sprite, ShapeGrid footprint, Func<IItemLiquid, long, FinishingQuote> quote)
    {
        if (id.Kind != "finishing_recipe" || product.Kind != "item" || microlitres <= 0)
            throw new ArgumentException("Expected a finishing recipe, product and positive batch volume.");
        Id = id; Product = product; Name = name ?? throw new ArgumentNullException(nameof(name));
        Volume = microlitres; RequiresDry = requiresDry;
        ActiveIngredient = activeIngredient ?? throw new ArgumentNullException(nameof(activeIngredient));
        Sprite = sprite ?? throw new ArgumentNullException(nameof(sprite));
        Footprint = footprint ?? throw new ArgumentNullException(nameof(footprint));
        Quote = quote ?? throw new ArgumentNullException(nameof(quote));
    }
}

public readonly struct FinishingQuote
{
    public Dialogue.DialogueText Grade { get; }
    public long UnitValue { get; }
    public FinishingQuote(Dialogue.DialogueText grade, long unitValue)
    {
        Grade = grade ?? throw new ArgumentNullException(nameof(grade));
        UnitValue = unitValue >= 0 ? unitValue : throw new ArgumentOutOfRangeException(nameof(unitValue));
    }
}

/// <summary>The product owns the resulting batch and the label used for sale.</summary>
public interface IFinishedChemical : IBlendableIngredient
{
    Chemical ActiveIngredient { get; }
    int ActualGrade { get; }
    /// <summary>The printed claim remains readable by scanners after a customer exposes it.</summary>
    int LabelGrade { get; }
    /// <summary>Grade visible to buyers, reflecting a successful confrontation.</summary>
    int EffectiveGrade { get; }
    bool PurityExposed { get; }
    /// <summary>Expose an overstated purity once and value the item at its actual grade.</summary>
    bool TryExposePurity();
    void SetBatch(IItemLiquid batch);
    bool MatchLabel();
}

public interface ISolventRecovery : IItemComponent
{
    bool Recovers(Chemical chemical);
    ModuleStats Contribution => default;
}

internal sealed class LaboratoryText
{
    private readonly Dictionary<string,TextRef> fields = new();
    internal LaboratoryText(ItemWriter writer, ResourceId id, params (string Field,string Default)[] entries)
    {
        var texts = writer.Texts.ForSource(id.Source);
        foreach (var entry in entries) fields.Add(entry.Field,texts.Bind(id,entry.Field,entry.Default));
    }
    internal string Get(string field) => fields[field].Value;
    internal TextRef this[string field] => fields[field];
    internal void Set(string field, TextRef text) => fields[field] = text;
    internal WindowCaption Caption(string field) => new(_ => Get(field));
}

internal static class LaboratoryEquipment
{
    private sealed class Recovery : ISolventRecovery, ISharableComponent
    {
        private readonly Chemical solvent;
        internal Recovery(Chemical solvent) => this.solvent = solvent;
        public ModuleStats Contribution => new(0, -25, 50);
        public bool Recovers(Chemical chemical) => ReferenceEquals(chemical,solvent);
    }
    internal static void Configure(RegistrationPlan plan, Func<ResourceId, string, string, string, TextRef> bind = null)
    {
        plan.OnRegister(BuiltInFlows.Assets, w =>
        {
            if (!w.Assets.HasHost) return;
            w.RegisterSprite(FinisherWindow.SortAscending.Id, "assets/drawable/sort-ascending.png");
            w.RegisterSprite(FinisherWindow.SortDescending.Id, "assets/drawable/sort-descending.png");
        });
        ModuleStatReader.Register<ISolventRecovery>(plan, new("ps", "module_stat_reader", "solvent_recovery"),
            static module => module.Contribution, priority: 20);
        plan.OnRegister(BuiltInFlows.Items,(w,results) =>
        {
            var recovery = new Recovery(w.Chemicals.Get(new ResourceId(w.Source,"chemical","alcohol")));
            StockItem.Define(w,"evaporator_module_solvent_recovery","Solvent Recovery Module",275,
                StockItem.Art("evaporator_module_solvent_recovery"),1,4,b => b.Add<ISolventRecovery>(recovery),"module").WithModuleEffect(w);
            HeatingPlate.Register(w);
            Evaporator.Register(w);
            ChemicalFinisher.Register(w,results.Get(FinishingRecipe.Definitions));
            ChemicalScanner.Register(w);
        });
        plan.OnPostRegister(BuiltInFlows.Items, w => ChemicalSupplies.Register(w, bind));
    }
    internal static void Register(ItemWriter w,string id,int value,LaboratoryText texts,
        Func<WorkstationDefinition,ItemBuilder,LaboratoryStation> assemble)
    {
        var resource = StockItem.Item(id);
        var idle = StockItem.Art(id);
        var loaded = StockItem.Art(id, "loaded");
        var def = new WorkstationDefinition(resource,ShapeGrid.Rectangle(3,3),(b,d) =>
        {
            var station = assemble(d,b);
            ShabbyItemCondition.AttachTo(b);
            b.Add<IItemMachine>(station);
            b.Add<IWorkstationAccess>(station);
            b.Add<IItemContents>(station);
            b.Add<ISocketStorage>(station);
            b.Add<IItemInventoryPanel>(station.Panel);
            b.Add<IItemWindow>(station);
            b.Add<IItemSpriteVariant>(new FarmArtwork(_ => station.Bottle == null ? idle : loaded));
        }) { DefaultName = id.Replace('_',' '), DefaultUnitValue = value };
        idle.Bind(def);
        def.AddCategory(w.Categories.Get(StockItem.Category("machine")));
        def.AddCategory(w.Categories.Get(StockItem.Category("container")));
        w.Register(def);
    }
}

internal abstract class LaboratoryStation : Workstation, ISocketStorage, IItemWindow
{
    protected static readonly SlotGrid Modules = new(1,4,4);
    internal readonly LaboratoryText Texts;
    internal FarmPanel Panel { get; }
    internal IGameItem Bottle => GetSlot(0).Item;
    protected ILiquidContainer Liquid => Bottle?.TryGet<ILiquidContainer>(out var liquid) == true ? liquid : null;
    private int observedVersion = -1, moduleCount;
    protected int ModuleCount
    {
        get
        {
            if (observedVersion == Storage.Version) return moduleCount;
            moduleCount = 0;
            foreach (var p in Storage.Contents) if (Modules.ContainsIndex(p.OriginIndex)) moduleCount++;
            observedVersion = Storage.Version;
            return moduleCount;
        }
    }
    protected LaboratoryStation(WorkstationDefinition d,ItemBuilder b,int count,Func<IGameItem,int,bool> accepts,
        LaboratoryText texts,SlotGrid[] grids,params FarmPanel.Section[] sections)
        : base(d,b.Factory,count,accepts,null,grids,true)
    {
        Texts = texts;
        Panel = new FarmPanel(() => Storage,sections);
    }
    protected static bool ChemistrySlot(IGameItem item,int slot) => slot == 0 ? item.TryGet<ILiquidContainer>(out _) :
        Modules.ContainsIndex(slot) && item.TryGet<IChemistryModule>(out _);
    protected override bool IsModuleSocket(int slot) => Modules.ContainsIndex(slot);
    public virtual bool IsSocketSlot(int slot) => slot == 0;
    public override bool TryPutItem(IGameItem item,int index,int? rotation=null,string side=null)
    {
        if (!base.TryPutItem(item,index,rotation,side)) return false;
        if (Modules.ContainsIndex(index) && item.TryGet<IChemistryModule>(out _) && item.TryGet<IModuleFastening>(out var mount))
            mount.Stuck = true;
        return true;
    }
    protected override bool CanExport(int index,string side) =>
        base.CanExport(index,side) && (!Modules.ContainsIndex(index) || CanRemoveInstalledModule(index));
    protected static readonly FarmPanel.Section BottleSection = new(FarmPanel.Socket(0),"container",
        new ShopSpriteReference(new ResourceId("ps","sprite","slot/laboratory_bottle")));
    protected static readonly FarmPanel.Section ModuleSection = new(Modules,"modules");
    public virtual ItemWindowContent Build(IGameItem item) => new ItemInventoryWindow(Panel,null,Texts.Get);
    protected MachineSection Inventory(int section) => MachineSection.Inventory(Panel,section);
}
