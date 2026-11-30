using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Manufacturing;

public interface IReactorIntegrity : IItemComponent
{
    bool CanRepair(int integrityRestored, int maximumIntegrityLost);
    bool TryRepair(int integrityRestored, int maximumIntegrityLost);
}

internal sealed class ReactorRepairMaterial : ItemComponent, IItemTargetTool
{
    private readonly int restore, maximumLoss;
    internal ReactorRepairMaterial(int restore, int maximumLoss)
    {
        this.restore = restore;
        this.maximumLoss = maximumLoss;
    }

    public bool CanUseOn(IGameItem target) => Owner?.Lifecycle == ItemLifecycle.Alive && target?.Lifecycle == ItemLifecycle.Alive &&
        target.TryGet<IReactorIntegrity>(out var integrity) && integrity.CanRepair(restore, maximumLoss);
    public bool TryUseOn(IGameItem target)
    {
        if (Owner?.Lifecycle != ItemLifecycle.Alive || target?.Lifecycle != ItemLifecycle.Alive ||
            !target.TryGet<IReactorIntegrity>(out var integrity) || !integrity.TryRepair(restore, maximumLoss)) return false;
        Owner.Destroy();
        return true;
    }
}
