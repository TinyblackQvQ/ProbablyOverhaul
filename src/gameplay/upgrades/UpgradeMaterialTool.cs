using System.Collections.Generic;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Upgrades;

/// <summary>A material action offered by a target which manages upgrades outside a registered upgrade list.</summary>
public interface IMaterialUpgradeTarget : IItemComponent
{
    ItemDropResult UseMaterial(IGameItem material, ItemDropPhase phase);
}

internal class UpgradeMaterialTool : ItemComponent, IItemDropSource
{
    private List<Upgrade> matches;

    private bool UseMaterial(IGameItem target, ItemDropPhase phase)
    {
        if (Owner?.Lifecycle != ItemLifecycle.Alive || target?.Lifecycle != ItemLifecycle.Alive || ReferenceEquals(Owner, target)) return false;
        if (target.TryGet<IMaterialUpgradeTarget>(out var materialTarget))
            return materialTarget.UseMaterial(Owner, phase) == ItemDropResult.Accept;
        if (!target.TryGet<IUpgradable>(out var rules) || !target.TryGet<IItemDropTarget>(out var drop)) return false;
        matches ??= new List<Upgrade>();
        rules.CollectUpgrades(Owner, matches);
        foreach (var upgrade in matches)
            if (rules.CanUpgrade(target, upgrade.Id, Owner))
                return drop.OnDropItem.Invoke(Owner, phase) == ItemDropResult.Accept;
        return false;
    }

    public bool CanUseOn(IGameItem target) => UseMaterial(target, ItemDropPhase.Preview) || UseOnDrop(target, ItemDropPhase.Preview);
    public bool TryUseOn(IGameItem target) => UseMaterial(target, ItemDropPhase.Use) || UseOnDrop(target, ItemDropPhase.Use);
    public virtual bool UseOnDrop(IGameItem target, ItemDropPhase phase) => false;
}
