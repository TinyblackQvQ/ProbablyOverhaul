using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Machines;

public sealed class UniversalModule : ItemComponent, IModuleLootRoll,
    IMachineModule, IConfigurableModuleStats, IModuleAffixes, IModuleOnUse, IModuleFastening, IItemUnitValue, IItemSpriteVariant, IDynamicItemShape, IItemFlip
{
    private static readonly ShapeGrid[] footprints = {
        ShapeGrid.Rectangle(2,2), new(3,2,new byte[] { 1,1,1,0,0,1 }),
        new(2,3,new byte[] { 0,1,1,1,0,1 }), new(2,2,new byte[] { 1,1,0,1 }) };
    private int form, rotation;
    private ShapeGrid fixedShape;
    private readonly int performance, efficiency, quality;
    private readonly ShopSpriteReference[] art;
    private readonly bool ruined;
    private readonly IReadOnlyDictionary<ResourceId,ModuleAffixDefinition> catalog;
    private readonly IItemFactory factory;
    private readonly ResourceId ruinedProduct;
    private readonly int tier;
    private ModuleStats? modified;
    private long priceAdjustment;
    private readonly List<(ModuleAffixDefinition Def, JObject Data)> affixes = new(2);
    private bool layoutDependent;
    private SlotStorage previousStorage;
    private int layoutVersion;
    private ModuleLayout layout;

    private UniversalModule(ShopSpriteReference[] art, int performance, int efficiency, int quality, bool ruined,
        int tier, ResourceId ruinedProduct, IItemFactory factory, IReadOnlyDictionary<ResourceId,ModuleAffixDefinition> catalog)
    {
        this.art = art; this.performance = performance; this.efficiency = efficiency; this.quality = quality;
        this.ruined = ruined; this.ruinedProduct = ruinedProduct; this.tier = tier; this.factory = factory; this.catalog = catalog;
    }
    public IItemFlip Flip => this;
    public bool Flipped { get; set; }
    public ShapeGrid Grid
    {
        get { var shape = fixedShape ?? footprints[ruined ? 3 : form]; return Flipped ? shape.Mirrored() : shape; }
    }
    public int Rotation { get => rotation; set { ShapeGrid.ValidateRotation(value); rotation = value; } }
    public ShopSpriteReference Art => art[form];
    private int Stat(int value) => form == 3 ? (int)(value * .75f) : value;
    public ModuleStats BaseStats => modified ?? new ModuleStats(Stat(performance),Stat(efficiency),Stat(quality));
    public void SetBaseStats(ModuleStats stats)
    {
        if (affixes.Count != 0) throw new InvalidOperationException("Set base stats before applying affixes.");
        modified = stats;
        MarkDataChanged();
    }
    private sealed class AffixReadout : IItemInfoProvider, ISharableComponent
    {
        internal static readonly AffixReadout Instance = new();
        public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output)
        {
            var affixes = item.Get<IModuleAffixes>();
            for (int i = 0; i < affixes.Count; i++)
                affixes.GetAffix(i).BuildInfo?.Invoke().Write(view, output);
        }
    }
    private sealed class ModuleNode : IModuleNode, ISharableComponent
    {
        internal static readonly ModuleNode Instance = new();
    }
    public ModuleStats Contribution
    {
        get
        {
            var basis = BaseStats;
            if (!layoutDependent) return basis;
            var storage = Owner.Slots();
            if (storage?.Holder is not IModuleLayoutHost machine || !storage.TryGetPlacement(Owner, out var placed) || !machine.AcceptsLayoutEffect(placed.OriginIndex))
            {
                previousStorage = null; layout = default;
                return basis;
            }
            if (!ReferenceEquals(storage,previousStorage) || storage.Version != layoutVersion)
            {
                layout = new ModuleLayout(Owner); previousStorage = storage; layoutVersion = storage.Version;
            }
            var total = basis;
            foreach (var affix in affixes)
                if (affix.Def.LayoutBonus != null) total += affix.Def.LayoutBonus(basis,layout);
            return total;
        }
    }
    private bool stuck;
    public bool Stuck { get => stuck; set { if (stuck != value) { stuck = value; MarkDataChanged(); } } }
    protected override void OnDestroyed() { previousStorage = null; layout = default; }
    public long UnitValue => Math.Max(1,(long)(Owner.Definition.DefaultUnitValue * (form switch { 0 => 1f, 3 => .85f, _ => .92f })) + priceAdjustment);
    public string StateKey => "ps::component/system_module";
    public int SchemaVersion => 2;
    public JObject SaveData()
    {
        var effects = new JArray();
        foreach (var effect in affixes) effects.Add(new JObject { ["id"] = effect.Def.Id.FullId, ["data"] = effect.Data.DeepClone() });
        return new JObject { ["form"] = form, ["rotation"] = rotation, ["flipped"] = Flipped, ["stats"] = modified?.Save(),
            ["stuck"] = stuck, ["priceAdjustment"] = priceAdjustment, ["affixes"] = effects };
    }
    public void ReadData(JObject data, int version)
    {
        int index = data.Value<int>("form");
        if (version != SchemaVersion || (uint)index >= art.Length) throw new ArgumentException("Invalid module form.");
        Rotation = data.Value<int>("rotation"); Flipped = data.Value<bool>("flipped"); form = index;
        affixes.Clear(); layoutDependent = false; previousStorage = null; layout = default;
        modified = data["stats"] is JArray stats ? ModuleStats.Read(stats) : null;
        stuck = data.Value<bool>("stuck");
        priceAdjustment = data.Value<long>("priceAdjustment");
        if (data["affixes"] is JArray rows)
            foreach (var row in rows)
            {
                var def = catalog[ResourceId.Parse(row.Value<string>("id"))];
                affixes.Add((def,(JObject)row["data"].DeepClone()));
                layoutDependent |= def.LayoutBonus != null;
            }
        MarkDataChanged();
    }
    public int Count => affixes.Count;
    public ModuleAffixDefinition GetAffix(int index) => affixes[index].Def;
    public bool TryAddAffix(ResourceId id) => catalog.TryGetValue(id,out var definition) && Add(definition);
    private bool Add(ModuleAffixDefinition def)
    {
        if (ruined || affixes.Count >= 2 || !AcceptsAffix(def)) return false;
        foreach (var existing in affixes)
        {
            if (existing.Def.Id.Equals(def.Id)) return false;
            foreach (var conflict in existing.Def.Excludes) if (conflict.Equals(def.Id)) return false;
            foreach (var conflict in def.Excludes) if (conflict.Equals(existing.Def.Id)) return false;
        }
        var data = new JObject();
        var state = State(data);
        def.Initialize?.Invoke(state);
        modified = state.Stats; priceAdjustment = state.PriceAdjustment;
        affixes.Add((def,data)); layoutDependent |= def.LayoutBonus != null;
        MarkDataChanged();
        return true;
    }
    private bool AcceptsAffix(ModuleAffixDefinition definition) => definition.Target == ModuleAffixTarget.Both ||
        (definition.Target == ModuleAffixTarget.Node) == Owner.TryGet<IModuleNode>(out _);
    private ModuleAffixState State(JObject data) => new(tier,data) { Stats = BaseStats, PriceAdjustment = priceAdjustment };
    public void AfterMachineRun(ModuleRunContext run)
    {
        bool ruin = false;
        foreach (var effect in affixes)
        {
            if (effect.Def.OnUse == null) continue;
            var state = State(effect.Data);
            effect.Def.OnUse(state,GameplayRandom.Current);
            ruin |= state.Ruined;
            modified = state.Stats; priceAdjustment = state.PriceAdjustment;
            MarkDataChanged();
        }
        if (ruin) run.TryReplaceWith(factory, ruinedProduct);
    }
    public void Roll(Random random, bool withAffixes)
    {
        if (Owner?.Lifecycle != ItemLifecycle.Alive || Owner.Components.InventoryHolder != null)
            throw new InvalidOperationException("Roll a detached, live module.");
        RandomizeShape(random);
        if (Owner.TryGet<IModuleNode>(out _)) DrawAffixes(random, 1);
        else if (withAffixes) DrawAffixes(random, random.Next(3));
    }

    private void RandomizeShape(Random random)
    {
        if (art.Length <= 1) return;
        int roll = random.Next(101);
        form = roll <= 25 ? 1 : roll <= 50 ? 2 : roll <= 75 ? 3 : 0;
        MarkDataChanged();
    }

    private void DrawAffixes(Random random, int count)
    {
        if (count == 0) return;
        var choices = new List<ModuleAffixDefinition>();
        foreach (var definition in catalog.Values) if (AcceptsAffix(definition)) choices.Add(definition);
        for (int i = 0; i < count && choices.Count > 0; i++)
        {
            int index = random.Next(choices.Count);
            Add(choices[index]);
            choices.RemoveAt(index);
        }
    }

    /// <summary>Assemble a stock-shaped module with the supplied stats, affixes, art and breakdown product.</summary>
    public static void Attach(ItemBuilder b, ShopSpriteReference[] art, ModuleStats stats, int tier, ResourceId ruinedProduct,
        IReadOnlyDictionary<ResourceId, ModuleAffixDefinition> catalog, bool ruined = false, ShapeGrid fixedShape = null)
    {
        if (art == null || (art.Length != 1 && art.Length != footprints.Length)) throw new ArgumentException("Expected one or four module sprites.", nameof(art));
        if (ruinedProduct.Kind != "item") throw new ArgumentException("Expected a breakdown item.", nameof(ruinedProduct));
        var module = new UniversalModule(art, stats.Performance, stats.Efficiency, stats.Quality, ruined, tier, ruinedProduct,
            b.Factory, catalog ?? throw new ArgumentNullException(nameof(catalog)));
        module.fixedShape = fixedShape;
        b.Add<IConfigurableModuleStats>(module); b.Add<IModuleLootRoll>(module); b.Add<IMachineModule>(module); b.Add<IModuleAffixes>(module);
        b.Add<IModuleOnUse>(module); b.Add<IModuleFastening>(module);
        b.Add<IItemInfoProvider>(AffixReadout.Instance);
        b.Add<IDynamicItemShape>(module); b.Add<IItemUnitValue>(module); b.Add<IItemSpriteVariant>(module);
    }

    internal static void Register(ItemWriter writer, IReadOnlyDictionary<ResourceId,ModuleAffixDefinition> catalog)
    {
        void Add(string id, string name, string sprite, int value, int performance = 0, int efficiency = 0,
            int quality = 0, bool variants = false, bool ruined = false)
        {
            var art = Array.ConvertAll(variants ? new[] { "", "_l", "_t", "_c" } : new[] { "" },
                suffix => new ShopSpriteReference("Items/items_module",sprite + suffix));
            var definition = new ItemDefinition(StockItem.Item(id), b =>
            {
                Attach(b, art, new ModuleStats(performance, efficiency, quality), variants ? 1 : 2,
                    StockItem.Item("system_module_ruined"), catalog, ruined);
                if (ruined) b.Add<ISalvageTarget>(new SalvageContent.RuinedModule(b.Factory));
            }) { DefaultName = name, DefaultUnitValue = value };
            definition.AddCategory(writer.Categories.Get(StockItem.Category("module")));
            writer.Register(definition);
        }
        Add("system_module_performance","Performance Module","module_red",70,performance:16,variants:true);
        Add("system_module_efficiancy","Efficiency Module","module_green",70,efficiency:16,variants:true);
        Add("system_module_quality","Quality Module","module_yellow",70,quality:8,variants:true);
        var nodeShape = ShapeGrid.Rectangle(1, 2);
        var nodeArt = new[] { new ShopSpriteReference("Items/items_module", "node_m") };
        var node = new ItemDefinition(StockItem.Item("node_medium"), b =>
        {
            Attach(b, nodeArt, default, 1, StockItem.Item("system_module_ruined"), catalog, fixedShape: nodeShape);
            b.Add<IModuleNode>(ModuleNode.Instance);
        })
            { DefaultName = "Medium Node", DefaultUnitValue = 50 };
        node.AddCategory(writer.Categories.Get(StockItem.Category("node")));
        writer.Register(node);
        Add("system_module_overclock", "Overclock Module", "module_red_2", 100, 36, -44);
        Add("system_module_eco","Eco Module","module_green_2",100,-16,32);
        Add("system_module_fineness","Fineness Module","module_yellow_2",100,-8,-15,25);
        Add("system_module_corrupt","Corrupted Module","module_corrupt",45,-8,-5);
        Add("system_module_ruined","Ruined Module","module_ruined",30,ruined:true);
    }
}
