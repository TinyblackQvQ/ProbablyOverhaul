using System;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Gameplay;

public static class HydroponicRules
{
    public static readonly ResourceId HydroponicId = ResourceId.Parse("ps::item/hydroponic");

    private static readonly ResourceId Manual = StockItem.Item("postit");

    internal static void Configure(RegistrationPlan plan, Unity.Visuals.ISpriteLayerSource sprites)
    {
        plan.OnRegister(BuiltInFlows.Categories, w =>
        {
            w.RegisterCategory("seed");
            w.RegisterCategory("hydroponic_module");
        });
        plan.OnRegister(BuiltInFlows.Items, w => Register(w, sprites));
    }

    internal static void Register(ItemWriter writer, Unity.Visuals.ISpriteLayerSource sprites = null)
    {
        Chemical Substance(string name) => writer.Chemicals.Get(new ResourceId(ResourceId.VanillaSource, "chemical", name));
        var machine = new HydroponicDefinition(HydroponicId, ShapeGrid.Rectangle(3, 4), Substance("water"), Substance("mineral"),
            new[] { Substance("heavy_metal"), Substance("chemical_contaminant"), Substance("microbe"), Substance("organic_waste"),
                Substance("acid"), Substance("base") }, harvestCount: GetHydroponicHarvestCount, acceptManual: item => item.Definition.Id.Equals(Manual));
        machine.AddCategory(writer.Categories.Get(ResourceId.Parse("ps::category/container")));
        machine.AddCategory(writer.Categories.Get(StockItem.Category("standard_machine")));
        machine.AddCategory(writer.Categories.Get(StockItem.Category("manufacture")));
        FarmArtwork.Stock(machine, "Hydroponic Machine", 300, "Items/items_hydroponic_plant", "hydroponic_off");
        var active = new ShopSpriteReference("Items/items_hydroponic_plant", "hydroponic");
        var idle = new ShopSpriteReference("Items/items_hydroponic_plant", "hydroponic_off");
        machine.Extend(b => b.Add<IItemSpriteVariant>(new FarmArtwork(item =>
        {
            var hydro = item.Get<IHydroponicMachine>();
            return hydro.GetSlot(HydroponicDefinition.SeedSlot).Item?.TryGet<IItemHydroponicSeed>(out var seed) == true &&
                seed.IsGrowing && hydro.HasGrowingSupplies ? active : idle;
        })));
        if (sprites != null) PlantCanopy.BindMachine(machine, sprites);
        writer.Register(machine);
        writer.SetWindowBuilder(machine.Id, ItemInventoryWindow.FromItem);
    }

    public const int MaxHarvestCount = HydroponicCrop.MaxStandardHarvestCount;

    public static int GetHydroponicHarvestCount(HydroponicCrop crop, int qualityBonus)
    {
        if (crop == null) throw new ArgumentNullException(nameof(crop));
        double scaled = crop.HarvestCount + crop.HarvestCount * (qualityBonus / 100.0);
        if (double.IsNaN(scaled) || scaled <= 0) return 0;
        if (scaled >= MaxHarvestCount) return MaxHarvestCount;
        return (int)Math.Round(scaled, MidpointRounding.AwayFromZero);
    }
}
