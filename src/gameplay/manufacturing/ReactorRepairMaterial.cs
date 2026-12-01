using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Manufacturing;

public interface IReactorIntegrity : IItemComponent
{
    bool CanRepair(int integrityRestored, int maximumIntegrityLost);
    bool TryRepair(int integrityRestored, int maximumIntegrityLost);
}

internal sealed class ReactorRepairMaterial : Upgrades.UpgradeMaterialTool
{
    private readonly int restore, maximumLoss;
    internal ReactorRepairMaterial(int restore, int maximumLoss)
    {
        this.restore = restore;
        this.maximumLoss = maximumLoss;
    }

    public override bool UseOnDrop(IGameItem target, ItemDropPhase phase)
    {
        if (Owner?.Lifecycle != ItemLifecycle.Alive || target?.Lifecycle != ItemLifecycle.Alive ||
            !target.TryGet<IReactorIntegrity>(out var integrity)) return false;
        if (phase == ItemDropPhase.Preview) return integrity.CanRepair(restore, maximumLoss);
        if (!integrity.TryRepair(restore, maximumLoss)) return false;
        Owner.Destroy();
        return true;
    }
}
