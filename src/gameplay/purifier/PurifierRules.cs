using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.I18n;

namespace ProbablyOverhaul.Gameplay;

public static class PurifierRules
{
    public static readonly ResourceId PurifierId = ResourceId.Parse("ps::item/water_purifier");
    private static readonly ResourceId PurifierNote = ResourceId.Parse("ps::item/postit");

    internal static void Configure(RegistrationPlan plan, Func<ResourceId,string,string,string,TextRef> bind)
    {
        ModuleStatReader.Register<IPurifierModule>(plan, new("ps", "module_stat_reader", "purifier"),
            static module => new(module.PerformanceBonus, 0, module.QualityBonus), priority: 50);
        plan.OnRegister(BuiltInFlows.Items, writer => Register(writer, bind));
    }
    private static void Register(ItemWriter writer, Func<ResourceId,string,string,string,TextRef> bind)
    {
        var treatments = writer.Results.Get(BuiltInFlows.WaterTreatments);
        Chemical Substance(string name) => writer.Chemicals.Get(new ResourceId(ResourceId.VanillaSource, "chemical", name));
        var definition = new PurifierDefinition(PurifierId, ShapeGrid.Rectangle(3, 4), Substance("water"),
            treatments.CreatePurifierContaminants(writer.Chemicals),
            GetPurifierLimits, AcceptPurifierNote, removalMode: PurifierRemovalMode.OthersThenPurifierOnly);
        var id = new ResourceId("ps", "machine", "purifier");
        TextRef Hint(string field, string fallback) => bind?.Invoke(id, field, "mech_purifier_tooltip_" + field, fallback)
            ?? writer.Texts.ForSource(id.Source).Bind(id, field, fallback);
        definition.RemovedText = Hint("removed", "Removed last cycle: {0} mL");
        definition.PurityText = Hint("max_purity", "Max purity: {0}%");
        definition.DefaultName = "Water Purifier";
        definition.DefaultUnitValue = 250;
        foreach (var category in new[] { "container", "standard_machine", "manufacture" })
            definition.AddCategory(writer.Categories.Get(StockItem.Category(category)));
        var empty = new ShopSpriteReference("Items/items_tool2", "purifier");
        var filled = new ShopSpriteReference("Items/items_tool2", "purifier_w");
        empty.Bind(definition);
        definition.Extend(b => b.Add<IItemSpriteVariant>(new PurifierArt(empty, filled)));
        StockItem.Define(writer, "postit", "Note", 0, "Items/items_tool", "postit", 2, 2, null, "document", "protected_property");

        writer.Register(definition);
        writer.SetWindowBuilder(definition.Id, ItemInventoryWindow.FromItem);
    }

    private sealed class PurifierArt : ItemComponent, IItemSpriteVariant, Unity.Visuals.IRenderState
    {
        private readonly ShopSpriteReference empty, filled;
        internal PurifierArt(ShopSpriteReference empty, ShopSpriteReference filled) { this.empty = empty; this.filled = filled; }
        private IPurifierMachine machine;
        public ShopSpriteReference Art { get; private set; }
        public event Action Changed;
        protected override void OnCreated()
        {
            machine = Owner.Get<IPurifierMachine>();
            Owner.Components.InformationChanged += Refresh;
            Refresh();
        }
        protected override void OnDestroyed() { if (Owner != null) Owner.Components.InformationChanged -= Refresh; }
        private void Refresh()
        {
            var slot = PurifierDefinition.ContainerIndex < machine.SlotCount ? machine.GetSlot(PurifierDefinition.ContainerIndex) : null;
            var next = slot?.Item == null ? empty : filled;
            if (next == Art) return;
            Art = next;
            Changed?.Invoke();
        }
    }

    public static bool AcceptPurifierNote(IGameItem item) => item.Definition.Id.Equals(PurifierNote);

    public static PurifierCycleLimits GetPurifierLimits(PurifierCycleInput input)
    {
        double multiplier = 1.25 * Math.Max(0, DirtBonus(input.PurityBasisPoints) + input.PerformanceBonus / 100d);
        double capacity = (Math.Min(input.VolumeMicroliters, 10_000_000) * 3 / 1000 + 25_000) * multiplier;
        long budget = capacity >= long.MaxValue ? long.MaxValue : (long)capacity;
        return new PurifierCycleLimits(budget, GetMaximumPurity(input.QualityBonus));
    }

    private static readonly (int Purity, double Bonus)[] DirtCurve =
    {
        (9800, 1), (9400, 2), (8850, 5), (8000, 10), (6250, 15), (3750, 20)
    };

    public static int GetMaximumPurity(long qualityBonus)
    {
        double remaining = qualityBonus switch
        {
            >= 200 => 0,
            >= 100 => .09,
            >= 75 => .2,
            >= 50 => .35,
            >= 25 => .65,
            >= 15 => .85,
            _ => 1
        };
        return 10000 - (int)Math.Round(99 * remaining);
    }

    private static double DirtBonus(int purity)
    {
        if (purity >= DirtCurve[0].Purity) return DirtCurve[0].Bonus;
        for (int i = 1; i < DirtCurve.Length; i++)
        {
            var high = DirtCurve[i - 1];
            var low = DirtCurve[i];
            if (purity >= low.Purity)
                return high.Bonus + (high.Purity - purity) / (double)(high.Purity - low.Purity) * (low.Bonus - high.Bonus);
        }
        return DirtCurve[DirtCurve.Length - 1].Bonus;
    }
}
