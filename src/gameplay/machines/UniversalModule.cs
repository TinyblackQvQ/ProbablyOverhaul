using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Components;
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
    private bool hasCustomStats;
    private ModuleStats? SavedStats => hasCustomStats ? BaseStats : null;
    private sealed class StatProperty : ModifiableProperty<ModuleStats, ModuleStatModifier>
    {
        private readonly UniversalModule module;
        internal StatProperty(UniversalModule module) :
            base(module.OriginalStats, static (basis, current, rule) => current + rule.Evaluate(basis)) => this.module = module;
        protected override void RequireWrite()
        {
            var item = module.Owner ?? throw new ObjectDisposedException(nameof(UniversalModule));
            item.Runtime?.RequireMainThread();
        }
    }
    private long priceAdjustment;
    private sealed class Affix
    {
        internal ModuleAffixDefinition Def { get; }
        internal JObject Data { get; }
        internal ModuleAffixBinding Binding { get; set; }
        internal Affix(ModuleAffixDefinition def, JObject data) { Def = def; Data = data; }
    }
    private List<Affix> affixes = new(2);
    private readonly ModifiableProperty<ModuleStats, ModuleStatModifier> bonuses;
    private bool created;

    private UniversalModule(ShopSpriteReference[] art, int performance, int efficiency, int quality, bool ruined,
        int tier, ResourceId ruinedProduct, IItemFactory factory, IReadOnlyDictionary<ResourceId,ModuleAffixDefinition> catalog)
    {
        this.art = art; this.performance = performance; this.efficiency = efficiency; this.quality = quality;
        this.ruined = ruined; this.ruinedProduct = ruinedProduct; this.tier = tier; this.factory = factory; this.catalog = catalog;
        bonuses = new StatProperty(this);
        bonuses.Changed += (_, _) => MarkDataChanged();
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
    public event Action BaseStatsChanged;
    private ModuleStats OriginalStats => new(Stat(performance),Stat(efficiency),Stat(quality));
    public ModuleStats BaseStats => bonuses.BaseValue;
    public ModuleStats Contribution => bonuses.Value;
    public IModifiableProperty<ModuleStats, ModuleStatModifier> Bonuses => bonuses;
    public void SetBaseStats(ModuleStats stats) => SetPermanentStats(stats);

    private void SetPermanentStats(ModuleStats? stored)
    {
        int before = Owner?.Components.InformationVersion ?? 0;
        ModuleStats basis = stored ?? OriginalStats;
        bool changed = !basis.Equals(BaseStats);
        bool previouslyCustom = hasCustomStats;
        hasCustomStats = stored.HasValue;
        bool completed = false;
        try { bonuses.SetBase(basis); completed = true; }
        finally
        {
            // A value observer can fail after the property has committed its new base.
            bool baseChanged = changed && basis.Equals(BaseStats);
            if (!completed && !baseChanged) hasCustomStats = previouslyCustom;
            if (baseChanged) BaseStatsChanged?.Invoke();
            if ((completed || baseChanged) && Owner?.Components.InformationVersion == before) MarkDataChanged();
        }
    }
    private sealed class ModuleNode : IModuleNode, ISharableComponent
    {
        internal static readonly ModuleNode Instance = new();
    }
    private bool stuck;
    public bool Stuck { get => stuck; set { if (stuck != value) { stuck = value; MarkDataChanged(); } } }

    protected override void OnCreated()
    {
        created = true;
        foreach (var effect in affixes) Mount(effect);
    }

    private void Mount(Affix effect)
    {
        if (effect.Def.OnMount.Value == ModuleAffixDefinition.NoBinding && effect.Def.OnUnmount.Value == ModuleAffixDefinition.NoBinding) return;
        var binding = new ModuleAffixBinding(Owner, effect.Data, bonuses);
        effect.Binding = binding;
        try { effect.Def.OnMount.Value(binding); }
        catch (Exception error)
        {
            try { Unmount(effect); }
            catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
            throw;
        }
    }

    private static void Unmount(Affix effect)
    {
        if (effect.Binding is not { } binding) return;
        effect.Binding = null;
        try { effect.Def.OnUnmount.Value(binding); }
        finally { binding.Release(); }
    }

    private void ReleaseAffixes()
    {
        List<Exception> failures = null;
        for (int i = affixes.Count - 1; i >= 0; i--)
            try { Unmount(affixes[i]); }
            catch (Exception error) { (failures ??= new()).Add(error); }
        if (failures != null) throw new AggregateException(failures);
    }
    protected override void OnDestroyed()
    {
        try { ReleaseAffixes(); }
        finally { affixes.Clear(); BaseStatsChanged = null; }
    }
    public long UnitValue => Math.Max(1,(long)(Owner.Definition.DefaultUnitValue * (form switch { 0 => 1f, 3 => .85f, _ => .92f })) + priceAdjustment);
    /// <summary>Returns a defensive copy of the persistent state object stored for the affix at <paramref name="index"/>.</summary>
    public JObject ReadAffixData(int index) => (uint)index < (uint)affixes.Count ? (JObject)affixes[index].Data?.DeepClone() : null;
    public string StateKey => "ps::component/system_module";
    public int SchemaVersion => 2;
    public JObject SaveData()
    {
        var effects = new JArray();
        foreach (var effect in affixes) effects.Add(new JObject { ["id"] = effect.Def.Id.FullId, ["data"] = effect.Data.DeepClone() });
        return new JObject { ["form"] = form, ["rotation"] = rotation, ["flipped"] = Flipped, ["stats"] = SavedStats?.Save(),
            ["stuck"] = stuck, ["priceAdjustment"] = priceAdjustment, ["affixes"] = effects };
    }
    public void ReadData(JObject data, int version)
    {
        int index = data.Value<int>("form");
        if (version != SchemaVersion || (uint)index >= art.Length || data["affixes"] is not JArray rows || rows.Count > 2)
            throw new ArgumentException("Invalid module snapshot.");
        int orientation = data.Value<int>("rotation");
        ShapeGrid.ValidateRotation(orientation);
        var next = new List<Affix>(2);
        foreach (var row in rows)
        {
            var def = catalog[ResourceId.Parse(row.Value<string>("id"))];
            if (row["data"] is not JObject state || !CanAdd(def, next)) throw new ArgumentException("Invalid saved affix.");
            next.Add(new Affix(def, (JObject)state.DeepClone()));
        }
        var stored = data["stats"] is JArray stats ? ModuleStats.Read(stats) : (ModuleStats?)null;
        var previous = (form, rotation, Flipped, SavedStats, stuck, priceAdjustment, affixes);
        using var transfer = ItemPossession.BeginTransfer();
        try { Install(index, orientation, data.Value<bool>("flipped"), stored, data.Value<bool>("stuck"), data.Value<long>("priceAdjustment"), next); }
        catch (Exception error) when (created)
        {
            try { Install(previous.form, previous.rotation, previous.Flipped, previous.SavedStats, previous.stuck, previous.priceAdjustment, previous.affixes); }
            catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
            throw;
        }
    }

    private void Install(int shape, int orientation, bool flipped, ModuleStats? stats, bool jammed, long price, List<Affix> next)
    {
        ReleaseAffixes();
        form = shape; rotation = orientation; Flipped = flipped; stuck = jammed; priceAdjustment = price;
        affixes = next;
        SetPermanentStats(stats);
        if (created) foreach (var effect in affixes) Mount(effect);
    }
    public int Count => affixes.Count;
    public ModuleAffixDefinition GetAffix(int index) => affixes[index].Def;
    public bool TryAddAffix(ResourceId id) => catalog.TryGetValue(id,out var definition) && Add(definition);

    public bool CanRemoveAffix(ResourceId id) => !ruined && FindAffixIndex(id) is >= 0 and int i && affixes[i].Def.IsReversible;

    public bool TryRemoveAffix(ResourceId id)
    {
        var owner = Owner ?? throw new ObjectDisposedException(nameof(UniversalModule));
        owner.Runtime?.RequireMainThread();
        if (ruined) return false;
        int index = FindAffixIndex(id);
        if (index < 0) return false;
        var existing = affixes[index];
        if (!existing.Def.IsReversible) return false;
        var undoState = new ModuleAffixState(tier, (JObject)existing.Data.DeepClone()) { Stats = BaseStats, PriceAdjustment = priceAdjustment };
        existing.Def.Remove.Value(undoState);
        var previousStats = SavedStats;
        long previousPrice = priceAdjustment;
        using var transfer = ItemPossession.BeginTransfer();
        bool removed = false;
        try
        {
            Unmount(existing);
            affixes.RemoveAt(index);
            removed = true;
            priceAdjustment = undoState.PriceAdjustment;
            SetPermanentStats(undoState.Stats);
            return true;
        }
        catch (Exception error)
        {
            List<Exception> failures = null;
            if (removed) affixes.Insert(index, existing);
            priceAdjustment = previousPrice;
            try { SetPermanentStats(previousStats); }
            catch (Exception cleanup) { (failures ??= new() { error }).Add(cleanup); }
            if (created && existing.Binding == null)
            {
                try { Mount(existing); }
                catch (Exception cleanup) { (failures ??= new() { error }).Add(cleanup); }
            }
            if (failures != null) throw new AggregateException(failures);
            throw;
        }
    }

    public bool TryReplaceAffix(ResourceId currentId, ResourceId replacementId)
    {
        var owner = Owner ?? throw new ObjectDisposedException(nameof(UniversalModule));
        owner.Runtime?.RequireMainThread();
        if (ruined || currentId.Equals(replacementId) || !catalog.TryGetValue(replacementId, out var nextDef)) return false;
        int index = FindAffixIndex(currentId);
        if (index < 0) return false;
        var existing = affixes[index];
        if (!existing.Def.IsReversible) return false;
        var remaining = new List<Affix>(affixes.Count - 1);
        for (int i = 0; i < affixes.Count; i++)
            if (i != index) remaining.Add(affixes[i]);
        if (!CanAdd(nextDef, remaining)) return false;

        var undoState = new ModuleAffixState(tier, (JObject)existing.Data.DeepClone()) { Stats = BaseStats, PriceAdjustment = priceAdjustment };
        existing.Def.Remove.Value(undoState);
        var nextData = new JObject();
        var nextState = new ModuleAffixState(tier, nextData) { Stats = undoState.Stats, PriceAdjustment = undoState.PriceAdjustment };
        nextDef.Initialize.Value(nextState);
        var replacement = new Affix(nextDef, nextData);

        var previousStats = SavedStats;
        long previousPrice = priceAdjustment;
        using var transfer = ItemPossession.BeginTransfer();
        bool replaced = false;
        try
        {
            Unmount(existing);
            affixes[index] = replacement;
            replaced = true;
            priceAdjustment = nextState.PriceAdjustment;
            SetPermanentStats(nextState.Stats);
            if (created) Mount(replacement);
            return true;
        }
        catch (Exception error)
        {
            List<Exception> failures = null;
            try { Unmount(replacement); }
            catch (Exception cleanup) { (failures ??= new() { error }).Add(cleanup); }
            if (replaced) affixes[index] = existing;
            priceAdjustment = previousPrice;
            try { SetPermanentStats(previousStats); }
            catch (Exception cleanup) { (failures ??= new() { error }).Add(cleanup); }
            if (created && existing.Binding == null)
            {
                try { Mount(existing); }
                catch (Exception cleanup) { (failures ??= new() { error }).Add(cleanup); }
            }
            if (failures != null) throw new AggregateException(failures);
            throw;
        }
    }

    private int FindAffixIndex(ResourceId id)
    {
        for (int i = 0; i < affixes.Count; i++)
            if (affixes[i].Def.Id.Equals(id)) return i;
        return -1;
    }
    private bool CanAdd(ModuleAffixDefinition def, List<Affix> installed)
    {
        if (ruined || installed.Count >= 2 || !AcceptsAffix(def)) return false;
        foreach (var existing in installed)
        {
            if (existing.Def.Id.Equals(def.Id)) return false;
            foreach (var conflict in existing.Def.Excludes) if (conflict.Equals(def.Id)) return false;
            foreach (var conflict in def.Excludes) if (conflict.Equals(existing.Def.Id)) return false;
        }
        return true;
    }
    private bool Add(ModuleAffixDefinition def)
    {
        if (!CanAdd(def, affixes)) return false;
        var data = new JObject();
        var state = State(data);
        def.Initialize.Value(state);
        var effect = new Affix(def, data);
        var previous = SavedStats;
        long previousPrice = priceAdjustment;
        affixes.Add(effect);
        priceAdjustment = state.PriceAdjustment;
        try
        {
            SetPermanentStats(state.Stats);
            if (created) Mount(effect);
        }
        catch
        {
            affixes.Remove(effect);
            priceAdjustment = previousPrice;
            SetPermanentStats(previous);
            throw;
        }
        return true;
    }
    private bool AcceptsAffix(ModuleAffixDefinition definition) => definition.Target == ModuleAffixTarget.Both ||
        (definition.Target == ModuleAffixTarget.Node) == Owner.TryGet<IModuleNode>(out _);
    private ModuleAffixState State(JObject data) => new(tier,data) { Stats = BaseStats, PriceAdjustment = priceAdjustment };
    public void AfterMachineRun(ModuleRunContext run)
    {
        using var transfer = ItemPossession.BeginTransfer();
        bool ruin = false;
        foreach (var effect in affixes)
        {
            if (effect.Def.OnUse.Value == ModuleAffixDefinition.NoUse) continue;
            var state = State(effect.Data);
            effect.Def.OnUse.Value(state,GameplayRandom.Current);
            ruin |= state.Ruined;
            priceAdjustment = state.PriceAdjustment;
            SetPermanentStats(state.Stats);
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
        SetPermanentStats(SavedStats);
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
        b.Add<IModuleAffixInfoProvider>(ModuleAffixInfoProvider.Instance);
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
