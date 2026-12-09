using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

public interface IWaterFilter : IItemComponent
{
    /// <summary>Propose removals against this cycle's working sample. Convert returns the quantity actually
    /// removed. The receiving device defines the fate of that material. Commit wear only after acceptance.</summary>
    Action Prepare(IItemLiquid sample, Func<Chemical, int, int> convert);
}

/// <summary>A cartridge suitable for an inlet socket such as a water pitcher.</summary>
public interface IInletWaterFilter : IWaterFilter { }
/// <summary>A newly harvested cartridge can be initialized with a trait-adjusted maximum durability.</summary>
public interface IHarvestFilterCapacity : IItemComponent { void SetCapacity(int amount); }

public interface IWaterFilterWear : IItemComponent
{
    int Remaining { get; }
    void SetRemaining(int amount);
}

public sealed class WaterFilterPrepareContext
{
    public IGameItem FilterItem { get; }
    public IWaterFilter Filter { get; }
    public IItemLiquid Sample { get; }
    public Func<Chemical, int, int> Convert { get; }

    public WaterFilterPrepareContext(IGameItem filterItem, IWaterFilter filter, IItemLiquid sample, Func<Chemical, int, int> convert)
    {
        FilterItem = filterItem;
        Filter = filter;
        Sample = sample;
        Convert = convert;
    }
}

/// <summary>Durability-based valuation curve for water filter cartridges.</summary>
public enum FilterWearPricing { None, HalfAtZero, LinearToOne }

/// <summary>An item definition for inlet or target-tool water filters with editable runtime handlers.</summary>
public sealed class WaterFilterDefinition : ItemDefinition
{
    public HandlerSlot<Func<WaterFilterPrepareContext, Action>> PrepareHandler { get; }
    public HandlerSlot<Func<IGameItem, IWaterFilter, int, bool>> OvernightRecoveryHandler { get; }
    public HandlerSlot<Func<IGameItem, long, int, int, long>> UnitValueHandler { get; }

    public WaterFilterDefinition(ResourceId id, ShapeGrid bodyShape, Action<ItemBuilder> assemble,
        Func<WaterFilterPrepareContext, Action> defaultPrepare = null,
        Func<IGameItem, IWaterFilter, int, bool> defaultOvernightRecovery = null,
        Func<IGameItem, long, int, int, long> defaultUnitValue = null)
        : base(id, bodyShape, assemble)
    {
        PrepareHandler = CreateHandler("filter/prepare", defaultPrepare ?? (static _ => null));
        OvernightRecoveryHandler = CreateHandler("filter/overnight_recovery", defaultOvernightRecovery ?? DefaultRecovery);
        UnitValueHandler = CreateHandler("filter/unit_value", defaultUnitValue ?? CalculateDefaultUnitValue);
    }

    public static bool DefaultRecovery(IGameItem item, IWaterFilter filter, int remaining) => false;

    public static long CalculateDefaultUnitValue(IGameItem item, long basePrice, int durability, int capacity) => basePrice;
}

public static class WaterFilterContent
{
    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.NightServices, w =>
            w.Edit(w.Shop.Night.Normal).RegBefore(static (ref FunctionCall<(Shop.ShopSession Shop, System.Collections.Generic.IReadOnlyList<IGameItem> Items), System.ValueTuple> call) =>
                Machines.MoistureFarm.MeasureSharedAir(call.Arguments.Items)));

        plan.OnRegister(BuiltInFlows.Categories, writer => writer.RegisterCategory("water_filter").ShowInTooltip = false);
        plan.OnRegister(BuiltInFlows.Items, writer =>
        {
            Machines.MoistureFarm.Register(writer);
            var microbe = writer.Chemicals.Get(ResourceId.Parse("ps::chemical/microbe"));
            writer.Chemicals.TryGet(ResourceId.Parse("ps::chemical/catalytic_culture"), out var catalyticCulture);
            var uv = new UvFilter(microbe, writer.Chemicals.Get(ResourceId.Parse("ps::chemical/water")), catalyticCulture);
            WaterFilterDefinition uvDef = null;
            uvDef = DefineFilter(writer, new ResourceId(writer.Source, "item", "uv_filter"), 5, 1,
                b => { b.Add<IWaterFilter>(uv); b.Add<IItemTargetTool>(uv); uv.AttachDefinition(uvDef); },
                defaultPrepare: ctx => uv.PrepareDefault(ctx.Sample, ctx.Convert));
            uvDef.DefaultName = "UV Filter";
            uvDef.DefaultUnitValue = 150;
            uvDef.AddCategory(writer.Categories.Get(StockItem.Category("water_purification_supply")));
            new ShopSpriteReference("Items/items_amenities", "uv").Bind(uvDef);
            writer.Register(uvDef);
            RegisterCartridge("water_filter", "Water Filter", 2, 25, false);
            RegisterCartridge("water_filter_adv", "Advanced Water Filter", 3, 350, true);
            void RegisterCartridge(string id, string name, int height, int price, bool rechargeable)
            {
                var def = Cartridge(writer, id, height, 400, rechargeable, priceByWear: true);
                var art = new ShopSpriteReference("Items/items_amenities", id);
                def.DefaultName = name; def.DefaultUnitValue = price;
                def.Extend(b => b.Add<ShopSpriteReference>(art));
                foreach (var category in new[] { "household_good", "filter", "water_purification_supply" })
                    def.AddCategory(writer.Categories.Get(new ResourceId(writer.Source, "category", category)));
                if (rechargeable) def.AddCategory(writer.Categories.Get(new ResourceId(writer.Source, "category", "luxury_item")));
                writer.Register(def);
            }
        });
    }

    public static WaterFilterDefinition DefineFilter(ItemWriter writer, ResourceId id, int width, int height,
        Action<ItemBuilder> assemble, Func<WaterFilterPrepareContext, Action> defaultPrepare = null,
        Func<IGameItem, IWaterFilter, int, bool> defaultOvernightRecovery = null,
        Func<IGameItem, long, int, int, long> defaultUnitValue = null)
    {
        var shape = ShapeGrid.Rectangle(width, height);
        var def = new WaterFilterDefinition(id, shape, assemble, defaultPrepare, defaultOvernightRecovery, defaultUnitValue);
        def.AddCategory(writer.Categories.Get(ResourceId.Parse("ps::category/water_filter")));
        return def;
    }

    public static WaterFilterDefinition Cartridge(ItemWriter writer, string name, int height, int durability,
        bool rechargeable, int minimumParticleSize = 22, int width = 1, bool priceByWear = false,
        bool cropCapacity = false, int recoveryPerNight = 50, Predicate<WaterTreatmentRule> filter = null,
        FilterWearPricing? wearPricing = null) =>
        Cartridge(writer, new ResourceId(writer.Source, "item", name), height, durability, rechargeable,
            minimumParticleSize, width, priceByWear, cropCapacity, recoveryPerNight, filter, wearPricing);

    public static WaterFilterDefinition Cartridge(ItemWriter writer, ResourceId id, int height, int durability,
        bool rechargeable, int minimumParticleSize = 22, int width = 1, bool priceByWear = false,
        bool cropCapacity = false, int recoveryPerNight = 50, Predicate<WaterTreatmentRule> filter = null,
        FilterWearPricing? wearPricing = null)
    {
        var pricing = wearPricing ?? (priceByWear
            ? (rechargeable ? FilterWearPricing.HalfAtZero : FilterWearPricing.LinearToOne)
            : FilterWearPricing.None);
        var treatments = writer.Results.Get(BuiltInFlows.WaterTreatments);
        var bound = treatments.CreateCartridgeRules(writer.Chemicals, minimumParticleSize, filter);
        var recovery = rechargeable ? writer.Texts.ForSource(writer.Source).Bind(StockItem.Item("water_filter_adv"), "recovery", "Restores 50 durability per night.") : null;
        // REV13 filter wear follows the liquid directory order when several substances compete for the last charge.
        WaterFilterDefinition def = null;
        def = DefineFilter(writer, id, width, height, b =>
        {
            var filterComponent = new WaterFilter(bound, durability, recovery, recoveryPerNight, def, minimumParticleSize);
            b.Add<IWaterFilter>(filterComponent);
            b.Add<IInletWaterFilter>(filterComponent);
            b.Add<IWaterFilterRules>(filterComponent);
            b.Add<IWaterFilterWear>(filterComponent);
            if (cropCapacity) b.Add<IHarvestFilterCapacity>(filterComponent);
            if (pricing != FilterWearPricing.None) b.Add<IItemUnitValue>(filterComponent);
            if (rechargeable) b.Add<IItemProcessor>(filterComponent);
        },
        defaultPrepare: ctx => ((WaterFilter)ctx.Filter).PrepareDefault(ctx.Sample, ctx.Convert),
        defaultOvernightRecovery: (_, filterInstance, _) => ((WaterFilter)filterInstance).RecoverDefault(),
        defaultUnitValue: (item, price, remaining, cap) => WaterFilter.CalculateUnitValue(price, remaining, cap, pricing));
        return def;
    }

    public sealed class UvFilter : IWaterFilter, IItemTargetTool, ISharableComponent
    {
        private readonly Chemical microbe, water, catalyticCulture;
        private WaterFilterDefinition definition;
        public UvFilter(Chemical microbe, Chemical water, Chemical catalyticCulture = null)
        {
            this.microbe = microbe ?? throw new ArgumentNullException(nameof(microbe));
            this.water = water ?? throw new ArgumentNullException(nameof(water));
            this.catalyticCulture = catalyticCulture;
        }
        internal void AttachDefinition(WaterFilterDefinition def) => definition = def;
        public bool CanUseOn(IGameItem target) => target?.Lifecycle == ItemLifecycle.Alive &&
            target.TryGet<ILiquidContainer>(out var liquid) && liquid.Contents.Catalog == microbe.Catalog &&
            liquid.Contents.Volume > 0 && liquid.Contents.GetAmount(water) <= int.MaxValue - liquid.Contents.GetAmount(microbe);
        public bool TryUseOn(IGameItem target)
        {
            if (!CanUseOn(target)) return false;
            var container = target.Get<ILiquidContainer>();
            bool hasMicrobe = container.Contents.GetAmount(microbe) > 0;
            bool hasCulture = catalyticCulture != null && container.Contents.Catalog.Contains(catalyticCulture) &&
                container.Contents.GetAmount(catalyticCulture) > 0;
            if (!hasMicrobe && !hasCulture) return true;
            var next = new GameLiquid(microbe.Catalog);
            next.CopyFrom(container.Contents);
            if (hasMicrobe)
            {
                next.SetAmount(water, next.GetAmount(water) + next.GetAmount(microbe));
                next.SetAmount(microbe, 0);
            }
            if (hasCulture) next.SetAmount(catalyticCulture, 0);
            return container.SetContents(next);
        }
        public Action Prepare(IItemLiquid sample, Func<Chemical, int, int> convert) =>
            definition != null
                ? definition.PrepareHandler.Value(new WaterFilterPrepareContext(null, this, sample, convert))
                : PrepareDefault(sample, convert);
        internal Action PrepareDefault(IItemLiquid sample, Func<Chemical, int, int> convert)
        {
            convert(microbe, sample.GetAmount(microbe));
            if (catalyticCulture != null && sample.Catalog.Contains(catalyticCulture))
            {
                int culture = sample.GetAmount(catalyticCulture);
                if (culture > 0)
                {
                    if (sample is GameLiquid mutable) mutable.SetAmount(catalyticCulture, 0);
                    else convert(catalyticCulture, culture);
                }
            }
            return null;
        }
    }

    public sealed class WaterFilter : ItemComponent, IInletWaterFilter, IWaterFilterRules, IWaterFilterWear, IHarvestFilterCapacity, IItemProcessor, IItemStateComponent, IItemUnitValue, IItemInfoProvider
    {
        private readonly WaterFilterRule[] rules;
        private readonly IReadOnlyList<WaterFilterRule> readOnlyRules;
        private readonly WaterFilterDefinition definition;
        private readonly int recoveryPerNight;
        private int capacity;
        private readonly I18n.TextRef recovery;
        public int? MinimumParticleSize { get; }
        public IReadOnlyList<WaterFilterRule> Rules => readOnlyRules;
        public bool Regenerates => recovery != null;
        public ItemInfoEntry RecoveryHint => new(recovery.Value, null, Presentation.ItemHintStyle.Recovery);
        private int durability;
        private ItemInfoEntry wear;
        public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
        {
            output.Add(wear);
            if (Regenerates) output.Add(RecoveryHint);
        }
        public ItemInfoEntry Durability => wear;
        private ItemInfoEntry Wear(int amount) => new($"{amount} / {capacity}", amount, capacity, null);
        public int Remaining => durability;
        public int Capacity => capacity;
        public void SetRemaining(int amount)
        {
            if (amount < 0 || amount > capacity) throw new ArgumentOutOfRangeException(nameof(amount));
            SetDurability(amount);
        }
        public long UnitValue
        {
            get
            {
                long price = Owner.Definition.DefaultUnitValue;
                if (price <= 0) return 0;
                return definition != null
                    ? definition.UnitValueHandler.Value(Owner, price, durability, capacity)
                    : CalculateDefaultUnitValue(price, durability, capacity, Regenerates);
            }
        }
        public static long CalculateUnitValue(long price, int durability, int capacity, FilterWearPricing pricing)
        {
            if (price <= 0 || pricing == FilterWearPricing.None || capacity <= 0) return Math.Max(0, price);
            int clamped = Math.Clamp(durability, 0, capacity);
            int modifier = pricing == FilterWearPricing.HalfAtZero
                ? -(100 - (int)((long)clamped * 100 / capacity)) / 2
                : (int)Math.Round((1 + (price - 1) * (float)clamped / capacity - price) / price * 100f);
            return (long)Math.Clamp(Math.Round(price * (1 + modifier / 100d)), 0, long.MaxValue);
        }
        public static long CalculateDefaultUnitValue(long price, int durability, int capacity, bool regenerates) =>
            CalculateUnitValue(price, durability, capacity, regenerates ? FilterWearPricing.HalfAtZero : FilterWearPricing.LinearToOne);
        public WaterFilter(WaterFilterRule[] rules, int capacity, I18n.TextRef recovery = null,
            int recoveryPerNight = 50, WaterFilterDefinition definition = null)
            : this(rules, capacity, recovery, recoveryPerNight, definition, minimumParticleSize: null) { }

        public WaterFilter(WaterFilterRule[] rules, int capacity, I18n.TextRef recovery,
            int recoveryPerNight, WaterFilterDefinition definition, int? minimumParticleSize)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            var copy = (WaterFilterRule[])rules.Clone();
            this.rules = copy;
            readOnlyRules = Array.AsReadOnly(copy);
            MinimumParticleSize = minimumParticleSize;
            this.definition = definition;
            this.recoveryPerNight = Math.Max(0, recoveryPerNight);
            durability = this.capacity = capacity;
            this.recovery = recovery;
            wear = Wear(durability);
        }
        public Action Prepare(IItemLiquid sample, Func<Chemical, int, int> convert) =>
            definition != null
                ? definition.PrepareHandler.Value(new WaterFilterPrepareContext(Owner, this, sample, convert))
                : PrepareDefault(sample, convert);
        internal Action PrepareDefault(IItemLiquid sample, Func<Chemical, int, int> convert)
        {
            int remaining = durability;
            foreach (var rule in rules)
            {
                if (remaining == 0) break;
                var step = rule.Evaluate(sample, remaining);
                if (step.RequestedMicroliters <= 0) continue;
                int removed = convert(rule.Matter, step.RequestedMicroliters);
                if (removed <= 0 || step.CostPerStep == 0) continue;
                int used = (removed + step.StepMicroliters - 1) / step.StepMicroliters;
                remaining = Math.Max(0, remaining - used * step.CostPerStep);
            }
            return remaining == durability ? null : () => SetDurability(remaining);
        }
        public bool ProcessOnce(ItemProcessTrigger trigger)
        {
            if (!Regenerates || trigger != ItemProcessTrigger.Overnight) return false;
            return definition != null
                ? definition.OvernightRecoveryHandler.Value(Owner, this, durability)
                : RecoverDefault();
        }
        internal bool RecoverDefault()
        {
            if (durability >= capacity || recoveryPerNight <= 0) return false;
            SetDurability(Math.Min(capacity, durability + recoveryPerNight));
            return true;
        }
        public void SetCapacity(int amount)
        {
            Owner?.Runtime?.RequireMainThread();
            if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
            capacity = durability = amount;
            wear = Wear(amount);
            MarkDataChanged();
        }
        private void SetDurability(int value)
        {
            if (value == durability) return;
            durability = value;
            wear = Wear(value);
            MarkDataChanged();
        }
        public string StateKey => "probablystolen::component/filter";
        public int SchemaVersion => 1;
        public JObject SaveData() => new JObject { ["capacity"] = capacity, ["durability"] = durability };
        public void ReadData(JObject data, int version)
        {
            if (version != 1) throw new ArgumentException("Unknown filter state.");
            if (data?["capacity"]?.Type != JTokenType.Integer || data["durability"]?.Type != JTokenType.Integer)
                throw new ArgumentException("Missing filter durability.");
            int max = (int)data["capacity"], value = (int)data["durability"];
            if (max <= 0 || value < 0 || value > max) throw new ArgumentException("Invalid filter durability.");
            capacity = max;
            durability = value;
            wear = Wear(value);
            MarkDataChanged();
        }
    }


}
