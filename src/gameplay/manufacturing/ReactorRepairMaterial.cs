using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Manufacturing;

public interface IReactorIntegrity : IItemComponent
{
    bool CanRepair(int integrityRestored, int maximumIntegrityLost);
    bool TryRepair(int integrityRestored, int maximumIntegrityLost);
}

public class ReactorRepairMaterial : Upgrades.UpgradeMaterialTool
{
    public int IntegrityRestored { get; set; }
    public int MaximumIntegrityLoss { get; set; }
    public ReactorRepairMaterial(int restore, int maximumLoss)
    {
        IntegrityRestored = restore;
        MaximumIntegrityLoss = maximumLoss;
    }

    public override bool UseOnDrop(IGameItem target, ItemDropPhase phase)
    {
        if (Owner?.Lifecycle != ItemLifecycle.Alive || target?.Lifecycle != ItemLifecycle.Alive ||
            !target.TryGet<IReactorIntegrity>(out var integrity)) return false;
        if (phase == ItemDropPhase.Preview) return integrity.CanRepair(IntegrityRestored, MaximumIntegrityLoss);
        if (!integrity.TryRepair(IntegrityRestored, MaximumIntegrityLoss)) return false;
        Owner.Destroy();
        return true;
    }
}
