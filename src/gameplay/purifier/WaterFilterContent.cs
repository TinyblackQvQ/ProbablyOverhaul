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

internal static class WaterFilterContent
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
            var uv = new UvFilter(microbe, writer.Chemicals.Get(ResourceId.Parse("ps::chemical/water")));
            var definition = DefineFilter(writer, "uv_filter", 5, 1, b => { b.Add<IWaterFilter>(uv); b.Add<IItemTargetTool>(uv); });
            definition.DefaultName = "UV Filter";
            definition.DefaultUnitValue = 150;
            definition.AddCategory(writer.Categories.Get(StockItem.Category("water_purification_supply")));
            new ShopSpriteReference("Items/items_amenities", "uv").Bind(definition);
            writer.Register(definition);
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
    private static ItemDefinition DefineFilter(ItemWriter writer, string name, int width, int height, Action<ItemBuilder> assemble)
    {
        var shape = ShapeGrid.Rectangle(width, height);
        var def = new ItemDefinition(new ResourceId(writer.Source, "item", name), b =>
        {
            b.Add<IItemShape>(new ItemShape(shape)); assemble(b);
        });
        def.AddCategory(writer.Categories.Get(ResourceId.Parse("ps::category/water_filter")));
        return def;
    }
    internal static ItemDefinition Cartridge(ItemWriter writer, string name, int height, int durability, bool rechargeable, int minimumParticleSize = 22, int width = 1, bool priceByWear = false, bool cropCapacity = false)
    {
        var rules = new List<(Chemical Matter, int Step, int Cost, double Floor)>();
        foreach (var rule in StockWaterTreatment.Rules)
        {
            if (rule.ParticleSize < minimumParticleSize || rule.Id == "microbe") continue;
            (int step, int cost, double floor) = rule.Id switch
            {
                "organic_waste" => (1000, 1, .0016),
                "microplastic" => (1500, 2, .002),
                "physical_contaminant" => (1500, 2, .0016),
                "mineral" => (2000, 1, .0016),
                _ => (1000, 2, 0d)
            };
            rules.Add((writer.Chemicals.Get(new ResourceId(writer.Source, "chemical", rule.Id)), step, cost, floor));
        }
        var bound = rules.ToArray();
        var recovery = rechargeable ? writer.Texts.ForSource(writer.Source).Bind(StockItem.Item("water_filter_adv"),"recovery","Restores 50 durability per night.") : null;
        // REV13 filter wear follows the liquid directory order when several substances compete for the last charge.
        return DefineFilter(writer, name, width, height, b =>
        {
            var filter = new WaterFilter(bound, durability, recovery);
            b.Add<IWaterFilter>(filter);
            b.Add<IInletWaterFilter>(filter);
            b.Add<IWaterFilterWear>(filter);
            if (cropCapacity) b.Add<IHarvestFilterCapacity>(filter);
            if (priceByWear) b.Add<IItemUnitValue>(filter);
            if (rechargeable) b.Add<IItemProcessor>(filter);
        });
    }

    private sealed class UvFilter : IWaterFilter, IItemTargetTool, ISharableComponent
    {
        private readonly Chemical microbe, water;
        internal UvFilter(Chemical microbe, Chemical water) { this.microbe = microbe; this.water = water; }
        public bool CanUseOn(IGameItem target) => target?.Lifecycle == ItemLifecycle.Alive &&
            target.TryGet<ILiquidContainer>(out var liquid) && liquid.Contents.Catalog == microbe.Catalog &&
            liquid.Contents.Volume > 0 && liquid.Contents.GetAmount(water) <= int.MaxValue - liquid.Contents.GetAmount(microbe);
        public bool TryUseOn(IGameItem target)
        {
            if (!CanUseOn(target)) return false;
            var container = target.Get<ILiquidContainer>();
            if (container.Contents.GetAmount(microbe) == 0) return true;
            var next = new GameLiquid(microbe.Catalog);
            next.CopyFrom(container.Contents);
            next.SetAmount(water, next.GetAmount(water) + next.GetAmount(microbe));
            next.SetAmount(microbe, 0);
            return container.SetContents(next);
        }
        public Action Prepare(IItemLiquid sample, Func<Chemical, int, int> convert)
        {
            convert(microbe, sample.GetAmount(microbe));
            return null;
        }
    }

    internal sealed class WaterFilter : ItemComponent, IInletWaterFilter, IWaterFilterWear, IHarvestFilterCapacity, IItemProcessor, IItemStateComponent, IItemUnitValue, IItemInfoProvider
    {
        private readonly (Chemical Matter, int Step, int Cost, double Floor)[] rules;
        private int capacity;
        private readonly I18n.TextRef recovery;
        internal bool Regenerates => recovery != null;
        internal ItemInfoEntry RecoveryHint => new(recovery.Value,null,Presentation.ItemHintStyle.Recovery);
        private int durability;
        private ItemInfoEntry wear;
        public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output)
        {
            output.Add(wear);
            if (Regenerates) output.Add(RecoveryHint);
        }
        internal ItemInfoEntry Durability => wear;
        private ItemInfoEntry Wear(int amount) => new($"{amount} / {capacity}", amount, capacity, "Durability");
        public int Remaining => durability;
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
                int modifier = Regenerates ? -(100 - durability * 100 / capacity) / 2 :
                    (int)Math.Round((1 + (price - 1) * (float)durability / capacity - price) / price * 100f);
                return (long)Math.Round(price * (1 + modifier / 100d));
            }
        }
        public WaterFilter((Chemical, int, int, double)[] rules, int capacity, I18n.TextRef recovery)
        { this.rules = rules; durability = this.capacity = capacity; this.recovery = recovery; wear = Wear(durability); }
        public Action Prepare(IItemLiquid sample, Func<Chemical, int, int> convert)
        {
            int remaining = durability;
            foreach (var rule in rules)
            {
                if (remaining == 0) break;
                int available = sample.GetAmount(rule.Matter);
                int removable = available - (int)(available * rule.Floor);
                int steps = (int)Math.Min(((long)removable + rule.Step - 1) / rule.Step, (remaining + rule.Cost - 1) / rule.Cost);
                if (steps == 0) continue;
                int removed = convert(rule.Matter, Math.Min(removable, steps * rule.Step));
                int used = (removed + rule.Step - 1) / rule.Step;
                remaining = Math.Max(0, remaining - used * rule.Cost);
            }
            return remaining == durability ? null : () => SetDurability(remaining);
        }
        public bool ProcessOnce(ItemProcessTrigger trigger)
        {
            if (!Regenerates || trigger != ItemProcessTrigger.Overnight || durability == capacity) return false;
            SetDurability(Math.Min(capacity, durability + 50));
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
