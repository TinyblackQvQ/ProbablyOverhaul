using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;

namespace ProbablyOverhaul.Agriculture;

public sealed class StockBlade : ItemComponent, IItemTargetTool
{
    private readonly IItemFactory factory;
    private readonly bool clearsPlants;
    public StockBlade(IItemFactory factory, bool clearsPlants = false)
    { this.factory = factory ?? throw new System.ArgumentNullException(nameof(factory)); this.clearsPlants = clearsPlants; }

    public bool CanUseOn(IGameItem target)
    {
        if (target?.Lifecycle != ItemLifecycle.Alive || Owner?.Lifecycle != ItemLifecycle.Alive || Owner == target) return false;
        if (clearsPlants && target.TryGet<IHydroponicMachine>(out var bed))
            return bed.GetSlot(HydroponicDefinition.SeedSlot).Item?.TryGet<IItemHydroponicSeed>(out var seed) == true && seed.IsGrowing;
        return target.TryGet<IHarvestableStock>(out var stock) && (!stock.Dead || AnimalEnclosure.Of(target).Contains(target));
    }
    public bool TryUseOn(IGameItem target)
    {
        Owner.Runtime?.RequireMainThread();
        if (target?.Lifecycle != ItemLifecycle.Alive || Owner.Lifecycle != ItemLifecycle.Alive || Owner == target) return false;
        if (clearsPlants && target.TryGet<IHydroponicMachine>(out var cultivator))
            return cultivator.TryRemovePlant();
        if (!target.TryGet<IHarvestableStock>(out var stock)) return false;
        if (!stock.Dead) { stock.Kill(); return true; }
        var area = AnimalEnclosure.Of(target);
        if (!area.Contains(target)) return false;
        var holder = StockProcessing.OuterHolder(target);
        return StockProcessing.Cut(target, stock, factory, area, null, false,
            (holder as IAnimalRoamingArea)?.OverflowAreas, holder as IAnimalHarvestLedger);
    }
}
